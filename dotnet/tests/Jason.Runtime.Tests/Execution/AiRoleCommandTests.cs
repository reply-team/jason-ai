using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;
using Jason.Contracts.Hosts;
using Jason.Contracts.Json;
using Jason.Runtime.Configuration;
using Jason.Runtime.Execution;
using Jason.Runtime.Execution.Hosts;
using Jason.Runtime.Hosting;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.WorkItems;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jason.Runtime.Tests.Execution;

/// <summary>
/// The launcher against a real child process. Nothing here needs a runtime: the point is what the operating
/// system sees — the envelope on stdin, the environment, the working directory, the pipes, the kill — and what
/// is left on disk afterwards.
/// </summary>
public class AiRoleCommandTests
{
    private const string Token = "tok-4f3a-canary";
    private const string WorkItemId = "wi_one";
    private const string AttemptId = "att_one";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_host_that_exits_quietly_is_reported_with_its_exit_code_and_its_output_kept()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"));

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        Assert.NotNull(exited.Launch.Pid);
        Assert.Equal(0, exited.Launch.ExitCode);
        Assert.Equal(workDir, exited.Launch.WorkDir);

        var stderr = await File.ReadAllTextAsync(Path.Combine(workDir, "stderr.log"), Ct);
        Assert.Contains("behaviour=silent", stderr, StringComparison.Ordinal);
        Assert.Contains("data-dir=set", stderr, StringComparison.Ordinal);

        // The host reports the directory it really runs in. On macOS the temporary directory is reached through
        // a symbolic link, so the spelling can differ from the path the test built; the directory is the same
        // one when the launcher's own files are visible through it.
        var cwd = CurrentDirectoryReportedIn(stderr);
        Assert.True(File.Exists(Path.Combine(cwd, "stderr.log")), $"The host ran in '{cwd}', not in the attempt's work directory '{workDir}'.");
        Assert.EndsWith(Path.Combine(WorkItemId, AttemptId), cwd.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Combine(workDir, "stdout.log")));
    }

    [Fact]
    public async Task A_host_that_dies_hands_back_the_exit_code_and_the_tail_of_what_it_said()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("crash"));

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(3, exited.ExitCode);
        Assert.Equal(3, exited.Launch.ExitCode);
        Assert.Contains("behaviour=crash", exited.Trace!, StringComparison.Ordinal);
    }

    /// <summary>
    /// The host the claim named is asked what its end means, and what it says is its own sentence; the tail it wrote
    /// stays where the launcher keeps the child's output.
    /// </summary>
    [Fact]
    public async Task A_host_that_says_it_cannot_run_here_hands_back_its_sentence()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("crash"), host: new SentenceHost());

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(3, exited.ExitCode);
        Assert.Equal(SentenceHost.Sentence, exited.Unavailable);
        Assert.Contains("behaviour=crash", exited.Trace!, StringComparison.Ordinal);
    }

    /// <summary>
    /// The allow rules a host writes into the work directory travel where its deny rules do: handed to the host that
    /// writes them and kept on the attempt's launch beside the deny, and absent there where a host allows nothing that way.
    /// </summary>
    [Fact]
    public async Task The_work_directory_allow_reaches_the_host_and_is_kept_beside_the_deny()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        var host = new SentenceHost();

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("crash"), deny: ["Write"], host: host, allow: ["Shell(jason)"]);

        Assert.Equal(["Shell(jason)"], host.Allow);
        var launch = Assert.IsType<CommandOutcome.Exited>(outcome).Launch;
        Assert.Equal(["Shell(jason)"], launch.Allow);
        Assert.Equal(["Write"], launch.Deny);
    }

    [Fact]
    public async Task A_launch_that_allows_nothing_through_the_work_directory_records_no_allow()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("crash"), host: new ClaudeCodeHost());

        Assert.Null(Assert.IsType<CommandOutcome.Exited>(outcome).Launch.Allow);
    }

    [Fact]
    public async Task A_host_that_says_nothing_of_its_end_leaves_the_end_as_it_was()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("crash"), host: new ClaudeCodeHost());

        Assert.Null(Assert.IsType<CommandOutcome.Exited>(outcome).Unavailable);
    }

    [Fact]
    public async Task The_kill_signal_ends_the_child_and_the_outcome_says_so()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        using var kill = new CancellationTokenSource();
        kill.CancelAfter(TimeSpan.FromMilliseconds(500));

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("mute"), kill);

        var killed = Assert.IsType<CommandOutcome.Killed>(outcome);
        Assert.NotNull(killed.Launch);
        await AssertGoneAsync(killed.Launch!.Pid!.Value);
    }

    /// <summary>
    /// A role's own entry command is started by its full path: a full path as it is, and a bare name as the runtime's search
    /// path's full entries give it. A relative path, or a name found only in an entry that is not a full path, is not
    /// started, and the attempt ends as one whose program is not there.
    /// </summary>
    [Fact]
    public async Task A_role_s_entry_command_is_started_by_its_full_path()
    {
        using var programs = new TestPrograms();
        var name = "agent-" + Guid.NewGuid().ToString("N");
        var real = programs.AddProgram(name);
        var relative = "jason-role-" + Guid.NewGuid().ToString("N");
        var decoys = Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), relative)).FullName;
        try
        {
            File.Copy(real, Path.Combine(decoys, Path.GetFileName(real)));

            Assert.Equal(real, AiRoleCommand.StartedBy(name, new TestSearchPath { Path = string.Join(Path.PathSeparator, ".", relative, programs.Root) }));
            Assert.Null(AiRoleCommand.StartedBy(name, new TestSearchPath { Path = string.Join(Path.PathSeparator, string.Empty, ".", relative) }));
            Assert.Equal(real, AiRoleCommand.StartedBy(real, new TestSearchPath()));
            Assert.Null(AiRoleCommand.StartedBy(Path.Combine(relative, Path.GetFileName(real)), new TestSearchPath { Path = programs.Root }));
        }
        finally
        {
            Directory.Delete(decoys, recursive: true);
        }

        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        var failed = Assert.IsType<CommandOutcome.LaunchFailed>(await RunAsync(directory.Paths, workDir, ["./agent", "--print"]));
        Assert.Null(failed.Launch.Pid);
        Assert.Equal(["./agent", "--print"], failed.Launch.EntryCommand);
    }

    [Fact]
    public async Task An_entry_command_that_names_nothing_startable_is_a_launch_failure()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, ["definitely-not-a-program-7f3a"]);

        var failed = Assert.IsType<CommandOutcome.LaunchFailed>(outcome);
        Assert.NotEmpty(failed.Message);
        Assert.Null(failed.Launch.Pid);
        Assert.Equal(["definitely-not-a-program-7f3a"], failed.Launch.EntryCommand);
    }

    [Fact]
    public async Task A_role_with_no_entry_command_is_a_launch_failure_before_any_process_exists()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, []);

        var failed = Assert.IsType<CommandOutcome.LaunchFailed>(outcome);
        Assert.Equal("The role has no entry command.", failed.Message);
        Assert.Null(failed.Launch.Pid);
    }

    [Fact]
    [Critical(Family.S3, "the token never reaches a child's environment")]
    public async Task The_capability_token_is_nowhere_in_the_child_environment()
    {
        using var directory = new TempDataDir();
        WriteDescriptor(directory.Paths);
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"));

        var stderr = await File.ReadAllTextAsync(Path.Combine(workDir, "stderr.log"), Ct);
        Assert.Contains("token-in-env=false", stderr, StringComparison.Ordinal);
    }

    /// <summary>
    /// The constants a host's row declares reach its child, after the runtime's own, and the token is still nowhere in
    /// the environment: the same child that is told a host's constant is told nothing a person typed.
    /// </summary>
    [Fact]
    [Critical(Family.S3, "the token never reaches a child's environment")]
    public async Task A_hosts_constants_reach_the_child_and_the_token_still_does_not()
    {
        using var directory = new TempDataDir();
        WriteDescriptor(directory.Paths);
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"), host: new ConstantHost());

        var stderr = await File.ReadAllTextAsync(Path.Combine(workDir, "stderr.log"), Ct);
        Assert.Contains("host-constant-in-env=yes", stderr, StringComparison.Ordinal);
        Assert.Contains("token-in-env=false", stderr, StringComparison.Ordinal);
        Assert.Contains("attempt-in-env=" + AttemptId, stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_with_no_constants_leaves_the_childs_environment_as_it_was()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"), host: new ClaudeCodeHost());

        var stderr = await File.ReadAllTextAsync(Path.Combine(workDir, "stderr.log"), Ct);
        Assert.Contains("host-constant-in-env=unset", stderr, StringComparison.Ordinal);
    }

    [Fact]
    [Critical(Family.S3, "a leaked token is redacted everywhere")]
    public async Task A_host_that_spills_the_token_leaves_none_of_it_on_disk_or_in_the_outcome()
    {
        using var directory = new TempDataDir();
        WriteDescriptor(directory.Paths);
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("leak"));

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        var stdout = await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct);
        var stderr = await File.ReadAllTextAsync(Path.Combine(workDir, "stderr.log"), Ct);

        Assert.Contains($"token={TokenRedactor.Mask}", stdout, StringComparison.Ordinal);
        Assert.Contains($"token={TokenRedactor.Mask}", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, stderr, StringComparison.Ordinal);
        Assert.Contains(TokenRedactor.Mask, exited.Trace!, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, exited.Trace!, StringComparison.Ordinal);
    }

    [Fact]
    [Critical(Family.W7, "the launch envelope on stdin")]
    public async Task The_envelope_the_child_reads_is_the_one_the_contract_describes()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), projectId: "prj_one");

        var echoed = await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct);
        Assert.Contains("\"envelope_version\":7", echoed, StringComparison.Ordinal);
        Assert.Contains("\"work_dir\":", echoed, StringComparison.Ordinal);

        var envelope = JsonSerializer.Deserialize<LaunchEnvelope>(echoed, JasonJson.Options)!;
        Assert.Equal(LaunchEnvelope.CurrentVersion, envelope.EnvelopeVersion);
        Assert.Equal(AttemptId, envelope.AttemptId);
        Assert.Equal(2, envelope.AttemptNumber);
        Assert.Equal(WorkItemId, envelope.WorkItemId);
        Assert.Equal("cmp_one", envelope.CampaignId);
        Assert.Equal("cnt_one", envelope.ContactId);
        Assert.Equal(WorkItemKind.AiRole, envelope.Kind);
        Assert.Equal("researcher", envelope.Role);
        Assert.Equal("find the decision maker", (string?)envelope.Context["goal"]);
        Assert.Equal(1800, envelope.TimeoutSeconds);
        Assert.Equal(120, envelope.HeartbeatSeconds);
        Assert.Equal(workDir, envelope.WorkDir);
        Assert.Equal(directory.Paths.DescriptorFile, envelope.Runtime.DescriptorFile);
        Assert.Equal(ApiVersion.Current, envelope.Runtime.ApiVersion);

        // The word the child calls home with, so it never has to guess one.
        Assert.Equal(ProgramResolver.DefaultCliCommand, envelope.Runtime.CliCommand);

        // Where the role's notes are at its three levels: the campaign's, its project's, and the client's, which names neither.
        Assert.Equal(new RoleMemoryLocation("cmp_one", "researcher", "prj_one"), envelope.RoleMemory);

        // A run that follows no wait is told of none.
        Assert.Null(envelope.Resumption);

        // And an item that carries no entry is told of none, by name.
        Assert.Contains("\"entry\":null", echoed, StringComparison.Ordinal);
        Assert.Null(envelope.Entry);

        // Nor is one told of earlier work the claim composed none of.
        Assert.Contains("\"earlier_work\":null", echoed, StringComparison.Ordinal);
    }

    /// <summary>What the claim read of the earlier runs' creates reaches the child whole, in the one document it reads.</summary>
    [Fact]
    [Critical(Family.W7, "the earlier work in the launch envelope")]
    public async Task The_envelope_carries_the_earlier_work_the_claim_composed()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        var letter = new EarlierWorkItem(
            "wi_01J0000000000000000000000S", WorkItemKind.ProviderOp, null, "message.send", "cnt_one", WorkItemStatus.Failed, "approval_rejected",
            $"{WorkItemId}-message.send-cnt_one-email-1", new DateTimeOffset(2026, 9, 14, 9, 0, 0, TimeSpan.Zero));

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), earlierWork: new EarlierWork([letter], 4));

        var told = Envelope(workDir).EarlierWork!;
        Assert.Equal([letter], told.Items);
        Assert.Equal(4, told.Omitted);
    }

    /// <summary>
    /// The resumption the claim composed reaches the child in the envelope it already reads, as it was handed over: the
    /// role learns why it was woken from the same object that tells it everything else, and no other way.
    /// </summary>
    [Fact]
    public async Task The_envelope_carries_the_resumption_the_claim_composed()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        var resumption = new Resumption(
            "att_01J0000000000000000000000P",
            1,
            new DateTimeOffset(2026, 9, 11, 10, 0, 0, TimeSpan.Zero),
            WaitReleaseReason.ChildrenEnded,
            [new ResumedItem("wi_01J0000000000000000000000R", WorkItemKind.AiRole, "researcher", null, WorkItemStatus.Succeeded, null, null, new JsonObject { ["found"] = 3 }, false)]);

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), resumption: resumption);

        var told = Envelope(workDir).Resumption!;
        Assert.Equal((resumption.PreviousAttemptId, resumption.ResumptionNumber, resumption.WaitedSince, resumption.WokeBecause), (told.PreviousAttemptId, told.ResumptionNumber, told.WaitedSince, told.WokeBecause));
        Assert.Equal(3, (int?)Assert.Single(told.Items).Result!["found"]);
    }

    /// <summary>
    /// The envelope names the memory files the claim decided, exactly as they were handed over: the launcher never looks
    /// them up again, so what the role is told is what the attempt's provenance recorded beside the rules that let it
    /// read them. Where nothing was handed over the object is there all the same, every level null.
    /// </summary>
    [Theory]
    // Critical: the envelope names the memory files the claim handed over, never none in their place.
    [InlineData(true, Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.W7)])]
    [InlineData(false)]
    public async Task The_envelope_names_the_memory_files_the_claim_decided_and_the_object_is_always_there(bool decided)
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        var claimed = new MemoryFileLocations(
            Path.Combine(directory.Home, "Jason", "AGENTS.md"),
            null,
            Path.Combine(directory.Home, "Jason", "projects", "acme-corp", "campaigns", "q3-marketing-leads", "AGENTS.md"));

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), memoryFiles: decided ? claimed : null);

        var echoed = await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct);
        Assert.Equal(decided ? claimed : new MemoryFileLocations(null, null, null), Envelope(workDir).MemoryFiles);
        if (!decided)
        {
            Assert.Contains("\"memory_files\":{\"client\":null,\"project\":null,\"campaign\":null}", echoed, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The envelope is ASCII on the wire whatever its context holds: every character outside ASCII crosses as an escape.
    /// That is a second defence beside the encoding the door chooses, the one an agent that read its input in another
    /// page would still survive. The child reads the bytes itself and answers with their code points.
    /// </summary>
    [Fact]
    public async Task The_envelope_is_ascii_on_the_wire_whatever_its_context_holds()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        await RunAsync(directory.Paths, workDir, [Plugins.FakeProviderCli.ExecutablePath, "stdin-codepoints"], brief: new JsonObject { ["note"] = "José 😀" });

        var wire = Plugins.FakeProviderCli.FromCodepoints(await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct));
        Assert.True(wire.Length > 0 && wire.All(char.IsAscii), $"The envelope crossed as '{wire}'.");
        Assert.Equal("José 😀", (string?)JsonNode.Parse(wire)!["context"]!["note"]);
    }

    [Fact]
    public async Task The_child_is_told_which_attempt_it_is_and_finds_the_cli_first_on_its_path()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"));

        var stderr = await File.ReadAllTextAsync(Path.Combine(workDir, "stderr.log"), Ct);
        Assert.Contains($"attempt-in-env={AttemptId}", stderr, StringComparison.Ordinal);
        Assert.Contains($"work-item-in-env={WorkItemId}", stderr, StringComparison.Ordinal);

        // Named first, so that the bare command word an agent is allowed to run reaches this build of Jason.
        var directoryOfThisBuild = ProgramResolver.ExecutableDirectory;
        Assert.NotNull(directoryOfThisBuild);
        Assert.Contains($"path-head={directoryOfThisBuild}", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_child_starts_in_a_directory_that_already_says_what_it_may_not_do()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"), deny: ["Bash(rm *)"]);

        var settings = await File.ReadAllTextAsync(Path.Combine(workDir, ".claude", "settings.json"), Ct);
        Assert.Contains("Bash(rm *)", settings, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_role_whose_skill_names_another_role_ends_the_attempt_before_any_process_exists()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        await SkillAsync(directory.Paths, "---\nname: someone-else\ndescription: not this role\n---\n");

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"));

        var failed = Assert.IsType<CommandOutcome.LaunchFailed>(outcome);
        Assert.Equal(AttemptErrors.RoleSkillInvalid, failed.Code);
        Assert.Null(failed.Launch.Pid);
        Assert.Contains("someone-else", failed.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(workDir, "stderr.log")), "a process was started for an attempt that was refused");
    }

    [Fact]
    public async Task A_role_is_taught_its_job_where_its_host_will_look_for_it()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        await SkillAsync(directory.Paths, "---\nname: researcher\ndescription: finds the decision maker\n---\n\nthe job\n");

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("silent"));

        Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.True(File.Exists(Path.Combine(workDir, ".claude", "skills", "researcher", "SKILL.md")));
    }

    [Fact]
    public async Task A_host_that_says_more_than_the_maximum_has_its_transcript_cut_and_the_attempt_says_so()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        // The envelope is far longer than this, and echo-envelope writes the whole of it to standard output.
        var outcome = await RunAsync(
            directory.Paths,
            workDir,
            FakeAgentHost.EntryCommand("echo-envelope"),
            roles: new RolesOptions { MaxStdoutBytes = 64 });

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.True(exited.Launch.StdoutTruncated);
        var transcript = await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct);
        Assert.Contains("Roles:MaxStdoutBytes", transcript, StringComparison.Ordinal);

        // The exit code is the child's own and owes nothing to what was kept of its output.
        Assert.Equal(0, exited.ExitCode);
    }

    [Fact]
    public async Task A_host_inside_the_maximum_leaves_a_whole_transcript_and_the_attempt_says_nothing()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"));

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.False(exited.Launch.StdoutTruncated);
        Assert.DoesNotContain(
            "Roles:MaxStdoutBytes",
            await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A host that exits 0 without a report leaves what it said: the agent's own words where its host's output says which
    /// they are, and otherwise the end of everything it printed, standard output first. The words are read off the pipe, so
    /// they are there although the transcript on disk, which keeps its beginning, was cut before them.
    /// </summary>
    [Theory]
    [InlineData(AgentHostKind.ClaudeCode, """{"type":"result","result":"the+runtime+refused+me"}""", "the runtime refused me")]
    [InlineData(AgentHostKind.Codex, """{"type":"item.completed","item":{"id":"item_1","type":"agent_message","text":"the+runtime+refused+me"}}""", "the runtime refused me")]
    [InlineData(null, "the+runtime+refused+me", "the runtime refused me")]
    public async Task A_host_that_exits_without_a_report_leaves_what_it_said(AgentHostKind? kind, string stdout, string words)
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(
            directory.Paths,
            workDir,
            FakeAgentHost.EntryCommand("say", "--stdout", stdout, "--stderr", "a+last+warning", "--exit", "0"),
            roles: new RolesOptions { MaxStdoutBytes = 8 },
            host: kind is { } known ? RegisteredHosts().Single(host => host.Kind == known) : null);

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        Assert.True(exited.Launch.StdoutTruncated);
        Assert.StartsWith(AttemptTrace.Notice + Environment.NewLine + Environment.NewLine + words + Environment.NewLine, exited.Trace!, StringComparison.Ordinal);
        Assert.EndsWith("a last warning", exited.Trace!, StringComparison.Ordinal);
    }

    /// <summary>
    /// A host with a reader of its final message that ended with no line saying it leaves the end of its standard error
    /// alone: its standard output is a stream of events that holds what the agent last read, a page or an email. Any other
    /// host keeps the raw end of its output, which is all there is.
    /// </summary>
    [Theory]
    [InlineData(AgentHostKind.ClaudeCode, false)]
    [InlineData(AgentHostKind.Codex, false)]
    [InlineData(null, true)]
    public async Task A_host_with_a_reader_that_ends_with_no_final_message_leaves_standard_error_alone(AgentHostKind? kind, bool keepsStdout)
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        const string Event = """{"type":"user","message":{"content":"the+body+of+a+fetched+page"}}""";

        var outcome = await RunAsync(
            directory.Paths,
            workDir,
            FakeAgentHost.EntryCommand("say", "--stdout", Event, "--stderr", "a+last+warning", "--exit", "0"),
            host: kind is { } known ? RegisteredHosts().Single(host => host.Kind == known) : null);

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.EndsWith("a last warning", exited.Trace!, StringComparison.Ordinal);
        Assert.Equal(keepsStdout, exited.Trace!.Contains("the body of a fetched page", StringComparison.Ordinal));
        if (!keepsStdout)
        {
            Assert.StartsWith(AttemptTrace.Notice + Environment.NewLine + Environment.NewLine + "fake-agent-host:", exited.Trace, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A host that speaks more than once ends with what it said last: Codex prints an agent message for each remark along
    /// the way and a failed turn after them, and the first remark must not stand in place of the error.
    /// </summary>
    [Theory]
    [InlineData("""{"type":"item.completed","item":{"id":"item_2","type":"agent_message","text":"the+second+remark"}}""", "the second remark")]
    [InlineData("""{"type":"turn.failed","error":{"message":"the+turn+failed"}}""", "the turn failed")]
    public async Task A_host_that_speaks_more_than_once_leaves_what_it_said_last(string later, string words)
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(
            directory.Paths,
            workDir,
            FakeAgentHost.EntryCommand(
                "say",
                "--stdout",
                """{"type":"item.completed","item":{"id":"item_1","type":"agent_message","text":"the+first+remark"}}""",
                "--then",
                later,
                "--exit",
                "0"),
            host: RegisteredHosts().Single(host => host.Kind == AgentHostKind.Codex));

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.StartsWith(AttemptTrace.Notice + Environment.NewLine + Environment.NewLine + words + Environment.NewLine, exited.Trace!, StringComparison.Ordinal);
        Assert.DoesNotContain("first remark", exited.Trace!, StringComparison.Ordinal);
    }

    /// <summary>
    /// A retry notice of Codex's stream is a top-level <c>error</c> event and says nothing of an end: where the agent has
    /// spoken and the run goes on after the notice, what the agent said stays.
    /// </summary>
    [Fact]
    public async Task A_retry_notice_after_what_the_agent_said_does_not_take_its_place()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(
            directory.Paths,
            workDir,
            FakeAgentHost.EntryCommand(
                "say",
                "--stdout",
                """{"type":"item.completed","item":{"id":"item_1","type":"agent_message","text":"the+agent+said+this"}}""",
                "--then",
                """{"type":"error","message":"Reconnecting...+2/5"}""",
                "--exit",
                "0"),
            host: RegisteredHosts().Single(host => host.Kind == AgentHostKind.Codex));

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.StartsWith(AttemptTrace.Notice + Environment.NewLine + Environment.NewLine + "the agent said this", exited.Trace!, StringComparison.Ordinal);
        Assert.DoesNotContain("Reconnecting", exited.Trace!, StringComparison.Ordinal);
    }

    /// <summary>
    /// A host that reads a stream of lines is handed the envelope as one user event and then end of file: what the child
    /// reads is exactly one line, the envelope is its content, nothing of it is on the command line, the stream is
    /// closed behind it (a child that reads to the end would otherwise wait out the whole attempt), and a token placed
    /// in the brief reaches the kept transcript only as the mask, since the child echoes everything it was given.
    /// </summary>
    [Fact]
    [Critical(Family.W7, "the launch envelope on stdin, framed for a host that reads a stream")]
    public async Task A_host_that_reads_a_stream_is_given_the_envelope_as_one_closed_user_line_and_none_of_it_on_the_command_line()
    {
        using var directory = new TempDataDir();
        WriteDescriptor(directory.Paths);
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        using var kill = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var entry = FakeAgentHost.EntryCommand("echo-stdin");
        var brief = new JsonObject { ["goal"] = "say \"hi\" at C:\\work\nthen " + Token };

        var outcome = await RunAsync(directory.Paths, workDir, entry, kill: kill, brief: brief, host: new AntigravityCliHost());

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        Assert.Equal(entry, exited.Launch.EntryCommand);
        Assert.DoesNotContain(exited.Launch.EntryCommand, word => word.Contains("envelope_version", StringComparison.Ordinal) || word.Contains(Token, StringComparison.Ordinal));

        var stdout = await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct);
        Assert.DoesNotContain(Token, stdout, StringComparison.Ordinal);
        Assert.Contains(TokenRedactor.Mask, stdout, StringComparison.Ordinal);
        var lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var line = Assert.Single(lines);
        using var document = JsonDocument.Parse(line);
        Assert.Equal("user", document.RootElement.GetProperty("event").GetString());
        var content = document.RootElement.GetProperty("message").GetProperty("content").GetString()!;
        Assert.Contains("\"envelope_version\":7", content, StringComparison.Ordinal);
    }

    /// <summary>
    /// The host whose permissions are carried by a workspace hook finds that hook in the work directory before it reads a
    /// byte of the brief: the file is written by the launch, ahead of the child, and it holds the hook command and no
    /// token.
    /// </summary>
    [Fact]
    [Critical(Family.W7, "the workspace hook is in the work directory before the host starts")]
    public async Task A_host_finds_the_workspace_hook_in_its_work_directory_before_it_reads_standard_input()
    {
        using var directory = new TempDataDir();
        WriteDescriptor(directory.Paths);
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        using var kill = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-hooks"), kill: kill, host: new AntigravityCliHost());

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        var stdout = await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct);
        Assert.DoesNotContain("no hooks file", stdout, StringComparison.Ordinal);
        Assert.Contains("host-hook antigravity-cli ", stdout, StringComparison.Ordinal);
        Assert.Contains("PreToolUse", stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, stdout, StringComparison.Ordinal);
    }

    /// <summary>
    /// An item that carries an entry hands its file's text to the host inside the envelope, whole and as UTF-8 — line ends,
    /// a heading, characters outside ASCII — read from the copy the launch made, and the launch record names it with the
    /// size of that text. The folder here is a person's own, with no record of a deployment: it is the copy that is read.
    /// </summary>
    [Fact]
    [Critical(Family.W7, "an entry's text in the launch envelope")]
    public async Task An_item_with_an_entry_hands_its_text_to_the_host_in_the_envelope_and_records_its_name_and_bytes()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        await ManagerFolderAsync(directory.Paths, ("start", StartText));

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), role: "manager", entry: "start");

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        Assert.Equal(new LaunchEntry("start", StartText), Envelope(workDir).Entry);
        Assert.Equal(StartText, await File.ReadAllTextAsync(Path.Combine(workDir, ".claude", "skills", "manager", "entries", "start.md"), Ct));
        Assert.Equal(new LaunchEntryRecordDto("start", System.Text.Encoding.UTF8.GetByteCount(StartText)), exited.Launch.Entry);
        Assert.Equal(new RoleSkillDto(true, "manager", exited.Launch.RoleSkill!.Bytes), exited.Launch.RoleSkill);
    }

    /// <summary>
    /// An entry whose file the role's folder does not have is named with no text, the attempt runs all the same, and the
    /// launch record says no bytes: never some other text in its place, and never a refusal.
    /// </summary>
    [Fact]
    public async Task An_entry_whose_file_is_absent_is_named_with_no_text_and_the_attempt_runs()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        await ManagerFolderAsync(directory.Paths, ("start", StartText));

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), role: "manager", entry: "quick_look");

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        Assert.Equal(new LaunchEntry("quick_look", null), Envelope(workDir).Entry);
        Assert.Contains("\"entry\":{\"name\":\"quick_look\",\"text\":null}", await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct), StringComparison.Ordinal);
        Assert.Equal(new LaunchEntryRecordDto("quick_look", 0), exited.Launch.Entry);
    }

    /// <summary>And a role with no folder at all: the entry is named, with no text, and the attempt runs untaught as it always did.</summary>
    [Fact]
    public async Task An_entry_of_a_role_with_no_folder_is_named_with_no_text_and_the_attempt_runs()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), role: "manager", entry: "resume");

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        Assert.Equal(new LaunchEntry("resume", null), Envelope(workDir).Entry);
        Assert.Equal(new LaunchEntryRecordDto("resume", 0), exited.Launch.Entry);
        Assert.Equal(new RoleSkillDto(false, "manager", 0), exited.Launch.RoleSkill);
    }

    /// <summary>
    /// An item that carries no entry is told of none, by name, and its launch record names none — even where the role's
    /// folder holds entry files: nothing is chosen for it.
    /// </summary>
    [Fact]
    public async Task An_item_without_an_entry_carries_entry_null_and_its_launch_record_names_none()
    {
        using var directory = new TempDataDir();
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        await ManagerFolderAsync(directory.Paths, ("start", StartText));

        var outcome = await RunAsync(directory.Paths, workDir, FakeAgentHost.EntryCommand("echo-envelope"), role: "manager");

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Contains("\"entry\":null", await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct), StringComparison.Ordinal);
        Assert.Null(Envelope(workDir).Entry);
        Assert.Null(exited.Launch.Entry);
    }

    /// <summary>
    /// Every host the runtime registers is handed the same entry text, after its own framing of the standard input: the
    /// stand-in echoes what it read, and the envelope inside it — the one line's content for a host that reads a stream,
    /// the whole stream for every other — carries the text whole. Nothing of it is on the command line.
    /// </summary>
    [Theory]
    [MemberData(nameof(HostKinds))]
    public async Task Every_host_receives_the_same_entry_text_after_its_own_framing(AgentHostKind kind)
    {
        using var directory = new TempDataDir();
        WriteDescriptor(directory.Paths);
        var workDir = directory.Paths.AttemptWorkDirectory(WorkItemId, AttemptId);
        await ManagerFolderAsync(directory.Paths, ("deep_review", StartText));
        var registered = RegisteredHosts();
        var host = registered.Single(candidate => candidate.Kind == kind);
        using var kill = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var command = FakeAgentHost.EntryCommand("echo-stdin");

        var outcome = await RunAsync(directory.Paths, workDir, command, kill: kill, host: host, hosts: registered, role: "manager", entry: "deep_review");

        var exited = Assert.IsType<CommandOutcome.Exited>(outcome);
        Assert.Equal(0, exited.ExitCode);
        Assert.Equal(command, exited.Launch.EntryCommand);
        var stdout = await File.ReadAllTextAsync(Path.Combine(workDir, "stdout.log"), Ct);
        var json = kind == AgentHostKind.AntigravityCli
            ? JsonDocument.Parse(Assert.Single(stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))).RootElement.GetProperty("message").GetProperty("content").GetString()!
            : stdout;
        var envelope = JsonSerializer.Deserialize<LaunchEnvelope>(json, JasonJson.Options)!;
        Assert.Equal(new LaunchEntry("deep_review", StartText), envelope.Entry);
        Assert.Equal(new LaunchEntryRecordDto("deep_review", System.Text.Encoding.UTF8.GetByteCount(StartText)), exited.Launch.Entry);
    }

    public static TheoryData<AgentHostKind> HostKinds() => [.. AgentHosts.All.Select(facts => facts.Kind)];

    /// <summary>An entry's text with what a file of one holds: a heading, line ends of both kinds, and characters outside ASCII.</summary>
    private const string StartText = "# Start\n\nRead the brief first — then the campaign's état.\r\nAnd 日本.\n";

    /// <summary>Every registration the runtime's composition makes, one instance each.</summary>
    private static IReadOnlyList<IAgentHost> RegisteredHosts()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Jason.Runtime.Hosting.Modules.DispatcherModule.AddDispatcherModule(services);
        using var provider = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
        return [.. Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices<IAgentHost>(provider)];
    }

    /// <summary>The manager's own folder where the runtime keeps role skills, with the entry files given, and no record of a deployment.</summary>
    private static async Task ManagerFolderAsync(JasonPaths paths, params (string Name, string Text)[] entries)
    {
        var folder = Directory.CreateDirectory(Path.Combine(paths.RoleSkillsDirectory, "manager")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "SKILL.md"), "---\nname: manager\ndescription: one line\n---\n\nReview the campaign.\n", Ct);
        var entriesFolder = Directory.CreateDirectory(Path.Combine(folder, "entries")).FullName;
        foreach (var (name, text) in entries)
        {
            await File.WriteAllBytesAsync(Path.Combine(entriesFolder, name + ".md"), System.Text.Encoding.UTF8.GetBytes(text), Ct);
        }
    }

    /// <summary>The kill signal is handed over as its source, not as a token: it is the attempt's, not the test's.</summary>
    internal static Task<CommandOutcome> RunAsync(
        JasonPaths paths,
        string workDir,
        IReadOnlyList<string> entryCommand,
        CancellationTokenSource? kill = null,
        IReadOnlyList<string>? deny = null,
        RolesOptions? roles = null,
        JsonObject? brief = null,
        string? projectId = null,
        MemoryFileLocations? memoryFiles = null,
        Resumption? resumption = null,
        EarlierWork? earlierWork = null,
        IAgentHost? host = null,
        IReadOnlyList<string>? allow = null,
        PluginRegistry? plugins = null,
        string role = "researcher",
        string? entry = null,
        IReadOnlyList<IAgentHost>? hosts = null)
    {
        var command = new AiRoleCommand(
            paths,
            new TokenRedactor(new RuntimeSecrets(Token)),
            TestOptions.RoleSettings(roles),
            hosts ?? (host is null ? [] : [host]),
            plugins ?? new PluginRegistry(TimeProvider.System),
            NullLogger<AiRoleCommand>.Instance);
        var context = new CommandContext(
            WorkItemId,
            AttemptId,
            2,
            "cmp_one",
            "cnt_one",
            WorkItemKind.AiRole,
            role,
            null,
            brief ?? new JsonObject { ["goal"] = "find the decision maker" },
            null,
            new EffectiveLimits(1800, 120, 3),
            new DateTimeOffset(2026, 9, 14, 10, 0, 0, TimeSpan.Zero),
            entryCommand,
            workDir,
            kill?.Token ?? CancellationToken.None,
            Deny: deny,
            ProjectId: projectId,
            MemoryFiles: memoryFiles,
            Resumption: resumption,
            Host: host?.Kind,
            Allow: allow,
            Entry: entry,
            EarlierWork: earlierWork);

        return command.RunAsync(context, Ct);
    }

    /// <summary>The envelope the host echoed to its standard output.</summary>
    private static LaunchEnvelope Envelope(string workDir) =>
        JsonSerializer.Deserialize<LaunchEnvelope>(File.ReadAllText(Path.Combine(workDir, "stdout.log")), JasonJson.Options)!;

    /// <summary>The role's own skill, where the runtime keeps them.</summary>
    private static Task SkillAsync(JasonPaths paths, string text) =>
        File.WriteAllTextAsync(
            Path.Combine(Directory.CreateDirectory(Path.Combine(paths.RoleSkillsDirectory, "researcher")).FullName, "SKILL.md"),
            text,
            Ct);

    /// <summary>The <c>cwd=</c> value of the host's diagnostic line, which runs up to the next field.</summary>
    private static string CurrentDirectoryReportedIn(string stderr)
    {
        const string field = "cwd=";
        const string next = " token-in-env=";
        var start = stderr.IndexOf(field, StringComparison.Ordinal);
        Assert.True(start >= 0, "The host's diagnostic line does not report its working directory.");
        start += field.Length;
        var end = stderr.IndexOf(next, start, StringComparison.Ordinal);
        return (end < 0 ? stderr[start..] : stderr[start..end]).Trim();
    }

    private static void WriteDescriptor(JasonPaths paths)
    {
        Directory.CreateDirectory(paths.RunDirectory);
        // Port 9 is the discard port and nothing listens on it here: the host can read the token but never call.
        var descriptor = new RuntimeDescriptor(ApiVersion.Current, "0.1.0-dev", "ins_one", 1, "http://127.0.0.1:9", Token, DateTimeOffset.UtcNow);
        File.WriteAllText(paths.DescriptorFile, JsonSerializer.Serialize(descriptor, JasonJson.Options));
    }

    private static async Task AssertGoneAsync(int pid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited)
                {
                    return;
                }
            }
            catch (ArgumentException)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }

        Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"process {pid} was still running five seconds after the kill"));
    }
}

/// <summary>A host that reads every end with exit code 3 as "cannot run here", and is otherwise the one that ships.</summary>
file sealed class SentenceHost : IAgentHost
{
    public const string Sentence = "The agent host cannot run on this machine.";

    private readonly ClaudeCodeHost _inner = new();

    public AgentHostKind Kind => _inner.Kind;

    public IReadOnlySet<string> ReservedFlags => _inner.ReservedFlags;

    /// <summary>The allow list the work directory was last written with.</summary>
    public IReadOnlyList<string>? Allow { get; private set; }

    public string? ToolRule(AgentTool tool) => _inner.ToolRule(tool);

    public HostLaunch Compose(ExecutionProfileRevision revision, IReadOnlyList<string> launch, MemoryFileLocations memoryFiles) =>
        _inner.Compose(revision, launch, memoryFiles);

    public void WriteWorkDirectory(string workDir, IReadOnlyList<string> allow, IReadOnlyList<string> deny)
    {
        Allow = allow;
        _inner.WriteWorkDirectory(workDir, allow, deny);
    }

    public string? Unavailable(int exitCode, string? stderrTail) => exitCode == 3 ? Sentence : null;
}

/// <summary>The host that ships, with one constant of its own for the child's environment.</summary>
file sealed class ConstantHost : IAgentHost
{
    private readonly ClaudeCodeHost _inner = new();

    public AgentHostKind Kind => _inner.Kind;

    public IReadOnlySet<string> ReservedFlags => _inner.ReservedFlags;

    public IReadOnlyDictionary<string, string> Environment { get; } = new Dictionary<string, string> { ["HOST_CONSTANT_FOR_TESTS"] = "yes" };

    public string? ToolRule(AgentTool tool) => _inner.ToolRule(tool);

    public HostLaunch Compose(ExecutionProfileRevision revision, IReadOnlyList<string> launch, MemoryFileLocations memoryFiles) =>
        _inner.Compose(revision, launch, memoryFiles);

    public void WriteWorkDirectory(string workDir, IReadOnlyList<string> allow, IReadOnlyList<string> deny) =>
        _inner.WriteWorkDirectory(workDir, allow, deny);

    public string? Unavailable(int exitCode, string? stderrTail) => null;
}
