using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using Jason.Cli;
using Jason.Cli.Autostart;
using Jason.Cli.Process;
using Jason.Cli.Skills;
using Jason.Contracts.Skills;
using Jason.Cli.Status;
using Jason.Cli.Tests.Autostart;
using Jason.Cli.Tests.Commands;
using Jason.Cli.Tests.Process;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Cli.Tests.Uninstall;
using Jason.Cli.Uninstall;
using Jason.Runtime.Tests;
using Jason.Runtime.Tests.Plugins;

namespace Jason.Cli.Tests.Status;

/// <summary>
/// <c>jason status</c>: can this installation start work? The one command here that is not one-to-one with an
/// API operation, and the one that never exits 3.
/// </summary>
public class StatusCommandTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A runtime that is not answering, and that is the answer rather than the reason there is none. Exit 3
    /// means "I could not ask", and this is the verb whose whole job is to answer when the runtime cannot be
    /// asked — so a person whose runtime is down gets a report, not an error envelope.
    /// </summary>
    [Fact]
    [Critical(Family.R2, "status never exits 3")]
    public async Task A_runtime_that_does_not_answer_is_a_failed_check_and_never_exit_three()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.NotEqual(ExitCodes.RuntimeUnavailable, exit);

        var report = Read(output);
        Assert.False(report.Ready);
        var runtime = Assert.Single(report.Checks, check => check.Name == "runtime");
        Assert.Equal(CheckState.Failed, runtime.State);
        Assert.Equal("jason runtime start", runtime.Fix);
    }

    /// <summary>
    /// <c>jason install</c> stopped this data directory's runtime and none has started since: the note it left is named by
    /// the runtime check with the one command that pays it, and the verb still answers 1, never 3. With no note it says
    /// nothing of one, and a runtime that answers has paid it, so a note left beside one is not named.
    /// </summary>
    [Fact]
    public async Task A_start_owed_by_jason_install_is_named_with_the_command_that_pays_it()
    {
        using var dir = new TempPaths();
        Directory.CreateDirectory(dir.Paths.RunDirectory);
        File.WriteAllText(dir.Paths.StartOwedFile, "{\"stopped_at\":\"2026-11-17T15:05:35Z\"}");
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        var runtime = Assert.Single(Read(output).Checks, check => check.Name == "runtime");
        Assert.Equal(CheckState.Failed, runtime.State);
        Assert.Contains("`jason install` stopped the runtime on this data directory at 2026-11-17T15:05:35Z and none has started since, so a start is owed: `jason runtime start` starts one.", runtime.Fact, StringComparison.Ordinal);
        Assert.Equal("jason runtime start", runtime.Fix);

        // A note whose moment cannot be read still stands.
        File.WriteAllText(dir.Paths.StartOwedFile, "not json");
        output.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.ApiError, await CliApp.RunAsync(["status"], Machine(dir, output), Ct));
        Assert.Contains("`jason install` stopped the runtime on this data directory and none has started since", Assert.Single(Read(output).Checks, check => check.Name == "runtime").Fact, StringComparison.Ordinal);

        File.Delete(dir.Paths.StartOwedFile);
        output.GetStringBuilder().Clear();
        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);
        Assert.DoesNotContain("owed", Assert.Single(Read(output).Checks, check => check.Name == "runtime").Fact, StringComparison.Ordinal);

        File.WriteAllText(dir.Paths.StartOwedFile, "{\"stopped_at\":\"2026-11-17T15:05:35Z\"}");
        Running(dir);
        output.GetStringBuilder().Clear();
        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);
        var answering = Assert.Single(Read(output).Checks, check => check.Name == "runtime");
        Assert.Equal(CheckState.Ok, answering.State);
        Assert.DoesNotContain("owed", answering.Fact, StringComparison.Ordinal);
    }

    // The autostart check says what a logon registration does at the next sign-in, and nothing of whether the runtime runs now.

    private static async Task<StatusCheck> AutostartCheckAsync(bool registered, bool turnedOff = false)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        if (turnedOff)
        {
            Jason.Cli.Autostart.AutostartOff.Write(dir.Paths, DateTimeOffset.UtcNow, "0.49.4");
        }

        var registrar = new RecordingRegistrar { State = new AutostartState(registered, registered ? ["jason", "runtime", "run"] : [], null) };
        var environment = Machine(dir, output) with { Autostart = registrar };

        await CliApp.RunAsync(["status"], environment, Ct);

        return Assert.Single(Read(output).Checks, check => check.Name == "autostart");
    }

    /// <summary>
    /// Nothing routed is told with the two commands that route it, every campaign's and one campaign's, and no repair:
    /// the plugin a route names is the person's to choose, so no command fits as printed.
    /// </summary>
    [Fact]
    public async Task Nothing_routed_names_the_two_commands_that_route_work()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);

        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "route");
        Assert.Equal(CheckState.Absent, check.State);
        Assert.Equal(
            "Nothing is routed anywhere yet: route every campaign with jason route set --global --plugin <id> --actor human:<Name>, or one campaign with jason route set --campaign <id> --plugin <id> --actor human:<Name>.",
            check.Fact);
        Assert.Null(check.Fix);
    }

    /// <summary>No registration is told as what happens at the next sign-in, and the repair stays the same.</summary>
    [Fact]
    public async Task No_registration_says_the_runtime_stays_off_at_the_next_sign_in()
    {
        var check = await AutostartCheckAsync(registered: false);

        Assert.Equal(CheckState.Absent, check.State);
        Assert.Equal("No logon registration: the next time you sign in, the runtime stays off until it is started by hand.", check.Fact);
        Assert.Equal("jason runtime autostart enable", check.Fix);
    }

    /// <summary>
    /// A turn-off the person made is said as theirs, with what a restart then means; the check stays optional and absent,
    /// and the repair is the verb that takes it back.
    /// </summary>
    [Fact]
    public async Task A_turn_off_is_said_as_the_persons_own()
    {
        var check = await AutostartCheckAsync(registered: false, turnedOff: true);

        Assert.Equal(CheckState.Absent, check.State);
        Assert.False(check.Required);
        Assert.Equal("No logon registration: you turned it off with `jason runtime autostart disable`, so after a restart of this computer nothing of Jason runs until `jason runtime start`, or until you open Jason Desktop.", check.Fact);
        Assert.Equal("jason runtime autostart enable", check.Fix);
    }

    /// <summary>A registration is told as what it does at each sign-in, not as a claim about the runtime now.</summary>
    [Fact]
    public async Task A_registration_says_the_runtime_starts_by_itself_at_each_sign_in()
    {
        var check = await AutostartCheckAsync(registered: true);

        Assert.Equal(CheckState.Ok, check.State);
        Assert.Equal("Registered at logon: the runtime starts by itself each time you sign in.", check.Fact);
        Assert.Null(check.Fix);
    }

    /// <summary>
    /// A macOS registration carries the search path it was made from, and only <c>jason runtime autostart</c> says it: a
    /// PATH names the account's tool folders, so the status body, which a diagnostic bundle carries as it is, never does.
    /// </summary>
    [Fact]
    public async Task Status_at_a_registration_carrying_a_search_path_says_no_search_path()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var registrar = new RecordingRegistrar(AutostartPlatform.MacOs)
        {
            State = new AutostartState(true, ["jason", "runtime", "run"], null, "/SENTINEL_TOOL_FOLDER/bin:/usr/bin"),
        };

        await CliApp.RunAsync(["status"], Machine(dir, output) with { Autostart = registrar }, Ct);

        Assert.Equal(CheckState.Ok, Assert.Single(Read(output).Checks, check => check.Name == "autostart").State);
        Assert.DoesNotContain("SENTINEL_TOOL_FOLDER", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A ready installation exits 0, and says so in the body as well as in the code.</summary>
    [Fact]
    [Critical(Family.R2, "ready in the body")]
    public async Task An_installation_with_every_required_check_passing_is_ready()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var report = Read(output);
        Assert.True(report.Ready, string.Join(Environment.NewLine, report.Checks.Where(check => check.Required && check.State != CheckState.Ok).Select(check => check.Fact)));
        Assert.Equal(ExitCodes.Success, exit);
    }

    /// <summary>
    /// Nothing optional can fail the run. That is what optional means, and a person whose provider is not
    /// configured yet has a working installation rather than a broken one.
    /// </summary>
    [Fact]
    [Critical(Family.R2, "optional checks never fail readiness")]
    public async Task Nothing_optional_can_fail_the_run()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var report = Read(output);
        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains(report.Checks, check => !check.Required && check.State == CheckState.Absent);
        Assert.DoesNotContain(report.Checks, check => !check.Required && check.State == CheckState.Failed);
    }

    /// <summary>
    /// The hole the role-skills check exists to close. A role whose skill the launcher would refuse is worse than one with
    /// no skill at all — it refuses every launch of that role rather than running it untaught — and the check
    /// re-reads the cap from the runtime rather than trusting the number an installer validated against.
    /// </summary>
    [Fact]
    public async Task Role_skills_the_launcher_would_refuse_are_a_required_failure_naming_the_cap()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, skills: new SkillsInfo(
            "/data/skills/roles",
            4096,
            [new DeployedRoleSkill("researcher", 5000, "The skill in '/data/skills/roles/researcher' is 5000 bytes and Roles:MaxSkillBytes allows 4096.", SkillProblemCodes.SkillTooLarge)]));

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var skills = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.True(skills.Required);
        Assert.Equal(CheckState.Failed, skills.State);
        Assert.Contains("Roles:MaxSkillBytes", skills.Fact, StringComparison.Ordinal);

        // The code after the sentence, in the fact both the JSON and the human rendering carry.
        Assert.EndsWith(" [skill_too_large]", skills.Fact, StringComparison.Ordinal);
    }

    /// <summary>The skills directory itself unreadable: the one sentence, and its code after it.</summary>
    [Fact]
    public async Task A_skills_directory_that_cannot_be_listed_is_said_with_its_code()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, skills: new SkillsInfo(
            "/data/skills/roles",
            4096,
            [],
            "The role skills directory could not be read: denied",
            SkillProblemCodes.SkillsDirectoryUnreadable,
            "UnauthorizedAccessException"));

        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var skills = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal("The role skills directory could not be read: denied [skills_directory_unreadable]", skills.Fact);
    }

    /// <summary>A runtime from before the codes reports a problem without one, and the fact is the sentence alone, as it was.</summary>
    [Fact]
    public async Task A_problem_from_a_runtime_that_gives_no_code_is_the_sentence_alone()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, skills: new SkillsInfo("/data/skills/roles", 4096, [new DeployedRoleSkill("researcher", 5000, "Too large.")]));

        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var skills = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal("Too large.", skills.Fact);
    }

    /// <summary>And a seeded role nothing has taught is the same failure by omission.</summary>
    [Fact]
    public async Task A_seeded_role_with_no_skill_at_all_is_a_required_failure()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, roles: ["researcher", "planner"], skills: new SkillsInfo("/data/skills/roles", 1048576, [Taught("researcher")]));

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var skills = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(CheckState.Failed, skills.State);
        Assert.Contains("1 of 2 seeded roles have no skill", skills.Fact, StringComparison.Ordinal);
        Assert.Contains("planner", skills.Fact, StringComparison.Ordinal);

        // The role half alone. A required check whose one repair also wrote the interactive and business packs
        // into the agent's own configuration could not be repaired by somebody who would not allow that — an
        // agent told to change nothing outside the install and data directories stopped here, twice.
        Assert.Equal("jason skills install --roles-only", skills.Fix);
    }

    /// <summary>
    /// A deployed role with no skill file. The launcher does not refuse it — it copies what is there and the
    /// host loads nothing — so this is the only place it is ever reported: M3's hole wearing a different coat,
    /// the role running untaught while a deployment on disk says it was taught.
    /// </summary>
    [Fact]
    public async Task A_deployed_role_with_no_skill_file_is_a_required_failure()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, skills: new SkillsInfo(
            "/data/skills/roles",
            1048576,
            [new DeployedRoleSkill("researcher", 12, "'/data/skills/roles/researcher' holds no SKILL.md, so a launch copies what is there and the host loads no skill from it.", SkillProblemCodes.SkillFileMissing)]));

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var skills = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(CheckState.Failed, skills.State);
        Assert.Contains("holds no SKILL.md", skills.Fact, StringComparison.Ordinal);
        Assert.EndsWith(" [skill_file_missing]", skills.Fact, StringComparison.Ordinal);

        // A plain install, not --force. Overwriting is not what repairs a directory missing its SKILL.md,
        // and --force overwrites every edited file in every root of the plan — so printing it here would
        // cost an operator unrelated work for a problem that never needed it. And the role half alone, for
        // the reason the check above gives.
        Assert.Equal("jason skills install --roles-only", skills.Fix);
    }

    /// <summary>
    /// The other half of the same comparison: a directory that is not a seeded role. It is inert — the
    /// launcher looks a skill up by role name, so nothing will ever read it — and saying so is worth a line
    /// and is not worth failing over.
    /// </summary>
    [Fact]
    public async Task A_deployed_directory_that_is_not_a_seeded_role_is_reported_and_does_not_fail_the_run()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, roles: ["researcher"], skills: new SkillsInfo("/data/skills/roles", 1048576, [Taught("researcher"), Taught("leftovers")]));

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var report = Read(output);
        var skills = Assert.Single(report.Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.Success, exit);
        Assert.True(report.Ready);
        Assert.NotEqual(CheckState.Failed, skills.State);
        Assert.Contains("'leftovers' is deployed and is no role on this runtime's roster", skills.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// The provider check names the command it runs, bounds it, and prints nothing that is a secret — not the
    /// key, not a prefix of it, not its length.
    /// </summary>
    [Fact]
    [Critical(Family.S3, "no credential in status")]
    public async Task The_provider_check_names_its_command_bounds_it_and_prints_no_credential()
    {
        const string Secret = "rk_live_do_not_print_me";
        using var dir = new TempPaths();
        using var programs = new TestPrograms();
        programs.AddProgram("acme-sdr");
        var output = new StringWriter();
        Running(dir);
        var runner = new FakeProgramRunner(_ => new ProgramResult(-1, Secret, Secret, TimedOut: true));
        var machine = Machine(dir, output, runner);

        // On the search path, because a name nothing answers for is not run at all.
        var exit = await CliApp.RunAsync(
            ["status", "--provider-cli", "acme-sdr"], machine with { SearchPath = string.Join(Path.PathSeparator, programs.Root, machine.SearchPath) }, Ct);

        var provider = Assert.Single(Read(output).Checks, check => check.Name == "provider_cli");
        Assert.Equal(ExitCodes.Success, exit);
        Assert.False(provider.Required);
        Assert.Equal(CheckState.Absent, provider.State);
        Assert.Contains("acme-sdr --version", provider.Fact, StringComparison.Ordinal);
        Assert.Contains("did not answer in 10 seconds", provider.Fact, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, output.ToString(), StringComparison.OrdinalIgnoreCase);

        var asked = Assert.Single(runner.Requested);
        Assert.Equal(TimeSpan.FromSeconds(10), asked.Timeout);
    }

    /// <summary>
    /// A harness root whose record cannot be read is unknown, never absent. Absent would say "nothing is
    /// installed here", and an uninstall reading that would remove nothing and report success.
    /// </summary>
    [Fact]
    public async Task A_harness_root_with_an_unreadable_record_is_unknown_rather_than_absent()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;
        await File.WriteAllTextAsync(Path.Combine(harness, SkillsRecord.FileName), "{ not json", Ct);

        await CliApp.RunAsync(["status"], Machine(dir, output, harnesses: HarnessLocators.At(harness)), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "harness_skills");
        Assert.Equal(CheckState.Unknown, check.State);
    }

    /// <summary>
    /// And one whose record is whole JSON but names a path holding a NUL. Reading it threw an argument error that the
    /// check does not catch, so the verb whose job is to answer said nothing on stdout and exited 1.
    /// </summary>
    [Fact]
    public async Task A_harness_root_whose_record_names_a_path_with_a_nul_is_unknown_and_status_still_answers()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;
        await File.WriteAllTextAsync(
            Path.Combine(harness, SkillsRecord.FileName),
            "{\"version\":1,\"packs\":[{\"pack\":\"jason-business-skills\",\"source\":\"s\",\"ref\":\"v1.2.3\",\"ref_overridden\":false,\"installed_at\":\"2026-09-24T00:00:00Z\",\"files\":[{\"path\":\"x/SKILL\\u0000.md\",\"sha256\":\"aa\"}]}]}",
            Ct);

        await CliApp.RunAsync(["status"], Machine(dir, output, harnesses: HarnessLocators.At(harness)), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "harness_skills");
        Assert.True(check.State == CheckState.Unknown, $"The harness check answered {check.State}: {check.Fact}");
    }

    /// <summary>
    /// One check, one subject. With the packs deployed into the runtime's own role root and a detected
    /// harness holding nothing, the harness check is <c>absent</c> — because nothing is deployed into a
    /// harness.
    /// </summary>
    /// <remarks>
    /// It used to answer <c>ok</c> here, on the strength of the role root's record, naming a directory that
    /// is not a harness while the harness it had detected went unmentioned. The README prompt tells an agent
    /// to branch on this body, and that is a body it would read wrongly.
    /// </remarks>
    [Fact]
    public async Task The_harness_check_is_about_harnesses_and_not_about_the_role_root()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        Deploy(dir.Paths.RoleSkillsDirectory);
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;

        await CliApp.RunAsync(["status"], Machine(dir, output, harnesses: HarnessLocators.At(harness)), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "harness_skills");
        Assert.Equal(CheckState.Absent, check.State);
        Assert.DoesNotContain("skills", check.Fact.Replace(harness, string.Empty, StringComparison.Ordinal).Replace("skill packs", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A role Jason ships whose skill in the role skills directory is a folder the record there does not name is the
    /// person's: every deployment leaves it alone and a launch teaches it, so the check says so, by name, in the class of a
    /// role of their own, and never counts it silently as Jason's. A role the record names is not said.
    /// </summary>
    [Fact]
    public async Task A_shipped_role_whose_skill_is_a_folder_of_your_own_is_said_and_never_counted_silently()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        var roles = dir.Paths.RoleSkillsDirectory;
        Running(dir, roles: ["researcher", "planner"], skills: new SkillsInfo(roles, 1048576, [Taught("researcher"), Taught("planner")]));
        Deploy(roles);
        Skills.SkillsLeftAloneTests.Plant(roles, "planner");

        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Contains($" 'planner' is a role Jason ships, and its skill in {roles} is a folder Jason did not deploy: the runtime teaches 'planner' from that folder, and no deployment writes over it. To have the one Jason ships, move or remove that folder, then run `jason skills install --roles-only`.", check.Fact, StringComparison.Ordinal);
        Assert.DoesNotContain("'researcher' is a role Jason ships", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// The harness check names each skill a deployment left alone as the person's: one still there as theirs, which a host
    /// reading the root runs under the shipped name, and one since taken away as a root without that skill, which an
    /// update writes.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_harness_check_names_a_skill_left_alone_as_yours_and_one_taken_away_as_missing(bool stillThere)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;
        DeployPacks(harness, ("jason-runtime-skills", "operating", "v0.1.0", false));
        var record = SkillsRecord.Read(harness)!;
        SkillsRecord.Write(harness, record with { Packs = [record.Packs[0] with { LeftAlone = ["quick-start"] }] });
        if (stillThere)
        {
            Skills.SkillsLeftAloneTests.Plant(harness, "quick-start");
        }

        await CliApp.RunAsync(["status"], Machine(dir, output, harnesses: HarnessLocators.At(harness)), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "harness_skills");
        var folder = Path.Combine(harness, "quick-start");
        if (stillThere)
        {
            // Said, and never a failure: the check stays ok, so `ready` does not move.
            Assert.Equal(CheckState.Ok, check.State);
            Assert.Contains($"{folder} is a folder Jason did not deploy, under a name Jason ships, left as it is: Jason's 'quick-start' is not installed for ", check.Fact, StringComparison.Ordinal);
            Assert.Contains(", and an agent there asked to use 'quick-start' reads that folder. To have the one Jason ships, move or remove that folder, then run `jason skills update`.", check.Fact, StringComparison.Ordinal);
        }
        else
        {
            // The state and repair a recorded skill missing from the disk is given, since it is the same fact.
            Assert.Equal(CheckState.Failed, check.State);
            Assert.Equal("jason skills update", check.Fix);
            Assert.False(check.Required, "harness_skills moves `ready`");
            Assert.Contains($"{folder}, a folder Jason left as it was, no longer holds a skill, so {harness} has no 'quick-start': `jason skills update` writes the one Jason ships.", check.Fact, StringComparison.Ordinal);
        }
    }

    /// <summary>And what the record in the role root says is reported by the check whose subject it is.</summary>
    [Fact]
    public async Task The_role_check_names_the_pack_and_ref_its_own_record_carries()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        // The root the *runtime* reports, not the one this CLI would compose. They are the same on an
        // ordinary machine and the runtime's is the truth where they differ: it is the directory it reads at
        // every launch, whatever data directory this client thinks it is talking about.
        Running(dir, skills: new SkillsInfo(dir.Paths.RoleSkillsDirectory, 1048576, [Taught("researcher")]));
        Deploy(dir.Paths.RoleSkillsDirectory);

        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Contains("jason-runtime-skills at v0.1.0", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// The deployment the role check reads, as fields a program reads rather than a sentence it parses: the record's ref,
    /// source and commit, and how many roles the runtime reports it teaches. On the role check in every state a recorded
    /// deployment can leave it in, and on no other check at all, where the member is absent rather than null.
    /// </summary>
    [Theory]
    [InlineData("v1.2.3", true, "1.2.4", CheckState.Ok)]
    [InlineData("v1.2.5", false, "1.2.5", CheckState.Ok)]
    [InlineData("v1.2.6", false, "1.2.5", CheckState.Failed)]
    [InlineData("v1.2.4", false, "1.2.4", CheckState.Ok)]
    public async Task The_role_check_carries_its_deployment_as_details_and_no_other_check_carries_any(string reference, bool overridden, string build, CheckState state)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, reference, overridden);

        await CliApp.RunAsync(["status"], Machine(dir, output, build: build), Ct);

        var checks = System.Text.Json.Nodes.JsonNode.Parse(output.ToString())!["checks"]!.AsArray().Select(check => check!.AsObject()).ToList();
        var role = Assert.Single(checks, check => check["name"]!.GetValue<string>() == "role_skills");
        Assert.Equal(JsonNamingPolicy.SnakeCaseLower.ConvertName(state.ToString()), role["state"]!.GetValue<string>());
        var expected = new System.Text.Json.Nodes.JsonObject
        {
            ["ref"] = reference,
            ["source"] = SkillsSource.DefaultSource,
            ["commit"] = Commit,
            ["roles_taught"] = "1",
        };
        Assert.Equal(expected.ToJsonString(), role["details"]!.ToJsonString());
        Assert.All(checks.Where(check => check != role), check => Assert.False(check.ContainsKey("details"), $"{check["name"]} carries details."));
    }

    /// <summary>A record that names no commit — a directory deployed where it stood — gives an empty commit, never a made-up one.</summary>
    [Fact]
    public async Task A_record_that_names_no_commit_gives_an_empty_commit()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, skills: new SkillsInfo(dir.Paths.RoleSkillsDirectory, 1048576, [Taught("researcher")]));
        Deploy(dir.Paths.RoleSkillsDirectory, source: "/somewhere", reference: SkillsSource.DirectoryRef);

        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var details = Assert.Single(Read(output).Checks, check => check.Name == "role_skills").Details;
        Assert.NotNull(details);
        Assert.Equal(string.Empty, details["commit"]);
        Assert.Equal(SkillsSource.DirectoryRef, details["ref"]);
        Assert.Equal("/somewhere", details["source"]);
    }

    /// <summary>
    /// No record, no details. And a runtime that did not answer has not said how many roles it teaches, so the record this
    /// CLI deploys into is reported and the number is absent — never a guessed one.
    /// </summary>
    [Fact]
    public async Task With_no_runtime_answering_the_details_carry_the_record_and_no_number_of_roles()
    {
        using var dir = new TempPaths();
        var before = new StringWriter();
        await CliApp.RunAsync(["status"], Machine(dir, before), Ct);
        Assert.Null(Assert.Single(Read(before).Checks, check => check.Name == "role_skills").Details);

        Deploy(dir.Paths.RoleSkillsDirectory, source: "/somewhere", reference: "v1.2.3", commit: Commit);
        var output = new StringWriter();
        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(CheckState.Unknown, check.State);
        Assert.NotNull(check.Details);
        Assert.Equal(
            ["commit", "ref", "source"],
            check.Details.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("v1.2.3", check.Details["ref"]);
        Assert.Equal(Commit, check.Details["commit"]);
    }

    /// <summary>
    /// And in the states that fail or cannot decide before a deployment is compared: the record is reported all the same,
    /// with the roles the runtime reports it teaches — a refused skill is not taught — and with no number where the runtime
    /// could not read the directory at all.
    /// </summary>
    [Theory]
    [InlineData("refused", "1")]
    [InlineData("untaught", "1")]
    [InlineData("roster_unknown", "2")]
    [InlineData("unreadable", null)]
    public async Task Details_are_carried_in_the_states_before_a_deployment_is_compared(string shape, string? taught)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        var root = dir.Paths.RoleSkillsDirectory;
        var refused = new DeployedRoleSkill("writer", 5000, "The skill is too large.", SkillProblemCodes.SkillTooLarge);
        switch (shape)
        {
            case "refused":
                Running(dir, roles: ["researcher", "writer"], skills: new SkillsInfo(root, 4096, [Taught("researcher"), refused]));
                break;
            case "untaught":
                Running(dir, roles: ["researcher", "writer"], skills: new SkillsInfo(root, 4096, [Taught("researcher")]));
                break;
            case "roster_unknown":
                Running(dir, skills: new SkillsInfo(root, 4096, [Taught("researcher"), Taught("writer")]), rosterFails: true);
                break;
            default:
                Running(dir, skills: new SkillsInfo(root, 4096, [], "The role skills directory could not be read: denied", SkillProblemCodes.SkillsDirectoryUnreadable));
                break;
        }

        Deploy(root, source: "/somewhere", reference: "v1.2.3", commit: Commit);

        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.NotEqual(CheckState.Ok, check.State);
        Assert.NotNull(check.Details);
        Assert.Equal("v1.2.3", check.Details["ref"]);
        Assert.Equal(taught, check.Details.TryGetValue("roles_taught", out var number) ? number : null);
    }

    /// <summary>
    /// A record in the role root that cannot be read gives no details and leaves the check where it stood without one,
    /// whether the runtime answered or not: status reports, and never throws on a file somebody broke. Where the runtime
    /// answered, the fact still says the record could not be read.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_record_that_cannot_be_read_gives_no_details_and_leaves_the_state(bool answering)
    {
        using var dir = new TempPaths();
        var root = dir.Paths.RoleSkillsDirectory;
        if (answering)
        {
            Running(dir, skills: new SkillsInfo(root, 1048576, [Taught("researcher")]));
        }

        var before = new StringWriter();
        await CliApp.RunAsync(["status"], Machine(dir, before), Ct);
        var without = Assert.Single(Read(before).Checks, check => check.Name == "role_skills");

        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, SkillsRecord.FileName), "{ not json");
        var output = new StringWriter();
        await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Null(check.Details);
        Assert.Equal(without.State, check.State);
        if (answering)
        {
            Assert.Contains("The record there could not be read", check.Fact, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The details are for a program. The table a person reads prints the facts, byte for byte as it did before a check
    /// could carry details: what it prints for a report is what it prints for the same report with every details taken out.
    /// </summary>
    [Fact]
    public async Task The_human_table_prints_the_facts_and_never_the_details()
    {
        using var dir = new TempPaths();
        RoleRootAt(dir, "v1.2.3", overridden: true);
        var json = new StringWriter();
        var human = new StringWriter();

        await CliApp.RunAsync(["status"], Machine(dir, json, build: "1.2.4"), Ct);
        await CliApp.RunAsync(["status", "--human"], Machine(dir, human, build: "1.2.4"), Ct);

        var report = Read(json);
        Assert.NotNull(Assert.Single(report.Checks, check => check.Name == "role_skills").Details);
        var without = new StringWriter();
        StatusCommand.Render(without, report with { Checks = [.. report.Checks.Select(check => check with { Details = null })] });
        Assert.Equal(without.ToString(), human.ToString());
        Assert.DoesNotContain(Commit, human.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The verb's own help says the field exists, which check carries it, and what it carries.</summary>
    [Fact]
    public async Task Help_publishes_the_details_the_role_check_carries()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        await CliApp.RunAsync(["status", "--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), Ct);

        var text = string.Join(' ', output.ToString().Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("the role_skills check alone carries details", text, StringComparison.Ordinal);
        Assert.Contains("ref, source, commit", text, StringComparison.Ordinal);
        Assert.Contains("roles_taught", text, StringComparison.Ordinal);
        Assert.Contains(
            "is left out where the runtime did not answer or reported that it could not read its role root",
            text,
            StringComparison.Ordinal);
        Assert.Contains("With no record, or one that cannot be read, there are no details", text, StringComparison.Ordinal);
        Assert.Contains("--human prints the facts alone", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Role skills a default install took from an older release fail the required check, with the repair. An
    /// installation upgraded with <c>jason update apply</c> otherwise went on teaching every role from the release
    /// before, and this check said ok, naming the old tag as though it were current.
    /// </summary>
    [Fact]
    public async Task Role_skills_a_default_install_took_from_an_older_release_are_a_required_failure_with_the_repair()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, "v1.2.3");

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.4"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.False(report.Ready);
        Assert.Equal(CheckState.Failed, check.State);
        Assert.Equal("Role skills are from v1.2.3; this runtime is v1.2.4.", check.Fact);
        Assert.Equal("jason skills install --roles-only", check.Fix);

        // And the person reading it sees the same fact and the line to type.
        var human = new StringWriter();
        await CliApp.RunAsync(["status", "--human"], Machine(dir, human, build: "1.2.4"), Ct);
        var text = human.ToString();
        Assert.Contains("Role skills are from v1.2.3; this runtime is v1.2.4.", text, StringComparison.Ordinal);
        var repairs = text[text.IndexOf("To repair:", StringComparison.Ordinal)..].Split(Environment.NewLine).Select(line => line.Trim());
        Assert.Contains("jason skills install --roles-only", repairs);
    }

    /// <summary>
    /// The repair keeps the source the deployment came from: the bare line for the default — this build's, or the git
    /// clone builds before 0.33.0 took, which the bare line moves to this build's — and the line with <c>--source</c> and
    /// that source for any other. Typed bare, it would move a deployment taught from a mirror, or from a repository on
    /// this machine, to the default — or fail there, where the tag it asks for may not exist yet.
    /// </summary>
    [Theory]
    [InlineData(SkillsSource.DefaultSource)]
    [InlineData(SkillsSource.EarlierDefaultSource)]
    [InlineData(null)]
    public async Task The_repair_for_role_skills_keeps_the_source_the_deployment_came_from(string? defaultSource)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        var fromTheDefault = defaultSource is not null;
        var source = defaultSource ?? new Uri(Path.Combine(dir.Paths.Root, "origin")).AbsoluteUri;
        RoleRootAt(dir, "v1.2.3", source: source);

        await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.4"), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(CheckState.Failed, check.State);
        Assert.Equal(
            fromTheDefault ? "jason skills install --roles-only" : $"jason skills install --roles-only --source {source}",
            check.Fix);
    }

    /// <summary>
    /// A ref chosen with <c>--ref</c> is a deliberate one, and passes — saying both tags and the line that moves it.
    /// A record an earlier <c>jason skills update</c> marked as chosen reads the same way, which is why the line is
    /// in the fact: it is how somebody holding such a record gets back to the runtime's own ref.
    /// </summary>
    [Fact]
    public async Task Role_skills_at_a_ref_chosen_with_ref_pass_and_say_how_to_move_them()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, "v1.2.3", overridden: true);

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.4"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.Success, exit);
        Assert.True(report.Ready);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Null(check.Fix);
        Assert.Contains("Role skills are from v1.2.3; this runtime is v1.2.4.", check.Fact, StringComparison.Ordinal);
        Assert.Contains("`jason skills install --roles-only` moves it to v1.2.4.", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// Role skills at the tag this build installed, under a runtime not yet restarted into this build, pass and say
    /// that the runtime catches up when it is: the restart is demanded where it belongs, and one cause is not made two
    /// failures.
    /// </summary>
    [Fact]
    public async Task Role_skills_at_the_build_s_tag_under_a_runtime_not_yet_restarted_pass_and_say_it_catches_up()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, "v1.2.5");

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.5"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "role_skills");
        NotReadyThroughTheBuildCheckAlone(report, exit);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Null(check.Fix);
        Assert.Contains(
            "Role skills are at v1.2.5, the build installed; this runtime is v1.2.4 and catches up when it is restarted into the new build.",
            check.Fact,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// And role skills at neither tag fail with the repair, on whichever side of them they are: after an update's
    /// rollback a record can be newer than the runtime and this build both, and no restart makes it current. Equality
    /// decides, never a version order, and the repair writes this build's tag, so the next status lands in a case that
    /// passes.
    /// </summary>
    [Fact]
    public async Task Role_skills_at_neither_the_runtime_s_tag_nor_the_build_s_fail_with_the_repair_even_when_newer()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, "v1.2.6");

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.5"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.False(report.Ready);
        Assert.Equal(CheckState.Failed, check.State);
        Assert.Equal("Role skills are from v1.2.6; this runtime is v1.2.4.", check.Fact);
        Assert.Equal("jason skills install --roles-only", check.Fix);
    }

    /// <summary>
    /// Where the packs of a record differ, the one to repair is the one named: a pack from an older release fails the
    /// check beside a pack at this build's tag, which on its own would only wait for the restart.
    /// </summary>
    [Fact]
    public async Task Of_two_packs_the_one_from_an_older_release_is_named_before_one_at_the_build_s_tag()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, skills: new SkillsInfo(dir.Paths.RoleSkillsDirectory, 1048576, [Taught("researcher")]), version: "1.2.4");

        // The pack at this build's tag comes first, so a choice that took the first pack would name it and pass.
        DeployPacks(
            dir.Paths.RoleSkillsDirectory,
            (SkillPacks.Runtime, "researcher", "v1.2.5", false),
            (SkillPacks.Business, "analyst", "v1.2.3", false));

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.5"), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(CheckState.Failed, check.State);
        Assert.Equal("Role skills are from v1.2.3; this runtime is v1.2.4.", check.Fact);
        Assert.Equal("jason skills install --roles-only", check.Fix);

        // The details name the pack the fact names, not the first one the record holds.
        Assert.NotNull(check.Details);
        Assert.Equal("v1.2.3", check.Details["ref"]);
    }

    /// <summary>
    /// And a pack at a ref somebody chose is named before a pack at this build's tag: it passes with the line that moves
    /// it, which the restart alone never would.
    /// </summary>
    [Fact]
    public async Task Of_two_packs_one_at_a_chosen_ref_is_named_before_one_at_the_build_s_tag()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, skills: new SkillsInfo(dir.Paths.RoleSkillsDirectory, 1048576, [Taught("researcher")]), version: "1.2.4");

        // The pack at this build's tag comes first, so a choice that took the first pack would name it and pass.
        DeployPacks(
            dir.Paths.RoleSkillsDirectory,
            (SkillPacks.Runtime, "researcher", "v1.2.5", false),
            (SkillPacks.Business, "analyst", "v1.2.3", true));

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.5"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "role_skills");
        NotReadyThroughTheBuildCheckAlone(report, exit);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Null(check.Fix);
        Assert.Contains(
            "Role skills are from v1.2.3; this runtime is v1.2.4. `jason skills install --roles-only` moves it to v1.2.5.",
            check.Fact,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A development build compares nothing, as <c>skills update</c> and the harness check already do for one: its pin
    /// names a release not published yet, so a repair at it would never clear. The role skills pass, and the line still
    /// names what is deployed, which is what a developer reads.
    /// </summary>
    [Fact]
    public async Task Role_skills_under_a_development_build_compare_nothing()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, "v1.2.3");

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.5-dev"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "role_skills");
        NotReadyThroughTheBuildCheckAlone(report, exit);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Null(check.Fix);
        Assert.Contains("jason-runtime-skills at v1.2.3", check.Fact, StringComparison.Ordinal);
        Assert.DoesNotContain("this runtime is", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// Nothing to compare, and nothing compared: role skills at the runtime's own ref, and a directory read where it stood,
    /// which has no ref at all. The runtime here is the build the CLI is; a development runtime beside a release build is
    /// a fact of its own, below.
    /// </summary>
    [Theory]
    [InlineData("v1.2.4", "1.2.4", true)]
    [InlineData("(a directory, read where it stands)", "1.2.4", false)]
    public async Task Role_skills_with_nothing_to_compare_pass_as_they_did(string reference, string version, bool git)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, reference, version: version, commit: git ? Commit : null);

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: version), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "role_skills");
        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Contains($"jason-runtime-skills at {reference}", check.Fact, StringComparison.Ordinal);
        Assert.DoesNotContain("this runtime is", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// A development runtime compares nothing, whatever the build beside it: its own ref names a release not published
    /// yet, so a deployment held to it would fail at every release and a repair at it would never clear. The role skills
    /// pass and the line still names what is deployed; the runtime is not the build the CLI is, which the build check
    /// alone says.
    /// </summary>
    [Fact]
    public async Task Role_skills_under_a_development_runtime_compare_nothing()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        RoleRootAt(dir, "v1.2.3", version: "1.2.4-dev");

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, build: "1.2.4"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "role_skills");
        NotReadyThroughTheBuildCheckAlone(report, exit);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Null(check.Fix);
        Assert.Contains("jason-runtime-skills at v1.2.3", check.Fact, StringComparison.Ordinal);
        Assert.DoesNotContain("this runtime is", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// Harness skills a default install took from an older release fail the optional check, compared with this build's
    /// own ref, and the repair is <c>jason skills update</c> — printed for the person, never run by an agent, because
    /// the root is the agent's own configuration. Optional, so ready is untouched.
    /// </summary>
    [Fact]
    public async Task Harness_skills_from_an_older_release_fail_the_optional_check_with_the_update_as_the_repair()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, version: "1.2.4");
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;
        Deploy(harness, SkillsSource.DefaultSource, "v1.2.3", overridden: false, Commit);

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, harnesses: HarnessLocators.At(harness), build: "1.2.4"), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "harness_skills");
        Assert.Equal(ExitCodes.Success, exit);
        Assert.True(report.Ready);
        Assert.False(check.Required);
        Assert.Equal(CheckState.Failed, check.State);
        Assert.Equal($"jason-runtime-skills in {harness} is from v1.2.3; this build is v1.2.4.", check.Fact);
        Assert.Equal("jason skills update", check.Fix);

        var human = new StringWriter();
        await CliApp.RunAsync(["status", "--human"], Machine(dir, human, harnesses: HarnessLocators.At(harness), build: "1.2.4"), Ct);
        var text = human.ToString();
        var repairs = text[text.IndexOf("To repair:", StringComparison.Ordinal)..].Split(Environment.NewLine).Select(line => line.Trim());
        Assert.Contains("jason skills update", repairs);
    }

    /// <summary>
    /// And the harness passes as it did where there is nothing to move: at this build's own ref, on a development
    /// build, and from a directory.
    /// </summary>
    [Theory]
    [InlineData("v1.2.4", "1.2.4", true)]
    [InlineData("v1.2.3", "1.2.4-dev", true)]
    [InlineData("(a directory, read where it stands)", "1.2.4", false)]
    public async Task Harness_skills_with_nothing_to_move_pass_as_they_did(string reference, string build, bool git)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;
        Deploy(harness, SkillsSource.DefaultSource, reference, overridden: false, git ? Commit : null);

        await CliApp.RunAsync(["status"], Machine(dir, output, harnesses: HarnessLocators.At(harness), build: build), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "harness_skills");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Equal($"jason-runtime-skills at {reference} in {harness}.", check.Fact);
    }

    /// <summary>
    /// A harness deployment its record pins passes, and its fact names both tags and the line that moves it: an
    /// install of that pack, from the source it came from when that is not the default repository. The record pins
    /// its ref when it was made with <c>--ref</c>, and also when an earlier <c>jason skills update</c> marked it so,
    /// which nobody chose; <c>update</c> keeps a pinned ref, so it is not the line.
    /// </summary>
    [Theory]
    [InlineData(SkillsSource.DefaultSource)]
    [InlineData(SkillsSource.EarlierDefaultSource)]
    [InlineData(null)]
    public async Task Harness_skills_their_record_pins_at_another_tag_pass_and_name_the_line_that_moves_them(string? defaultSource)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, version: "1.2.4");
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;
        var fromTheDefault = defaultSource is not null;
        var source = defaultSource ?? new Uri(Path.Combine(dir.Paths.Root, "origin")).AbsoluteUri;
        Deploy(harness, source, "v1.2.3", overridden: true, Commit);

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, harnesses: HarnessLocators.At(harness), build: "1.2.4"), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "harness_skills");
        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Null(check.Fix);
        var line = fromTheDefault
            ? "jason skills install --pack jason-runtime-skills"
            : $"jason skills install --pack jason-runtime-skills --source {source}";
        Assert.Equal(
            $"jason-runtime-skills at v1.2.3 in {harness}. jason-runtime-skills in {harness} is from v1.2.3; this build is v1.2.4. `{line}` moves it to v1.2.4.",
            check.Fact);
    }

    /// <summary>
    /// And the line does what the fact says. Typed as the check prints it, it writes the pack again at this build's
    /// tag, from the source the deployment came from, and the record no longer pins it — so the next status passes
    /// with nothing to say. Both installs are real, from a <c>file://</c> repository with both tags.
    /// </summary>
    [Fact]
    public async Task The_line_a_pinned_harness_deployment_is_given_moves_it_to_this_build_s_tag()
    {
        using var dir = new TempPaths();
        Running(dir);
        var harness = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "harness")).FullName;
        var source = await Jason.Cli.Tests.Skills.TaggedSource.CreateAsync(dir, Ct, "v1.2.3", "v1.2.4");
        CliEnvironment At(StringWriter output) =>
            Machine(dir, output, ProgramRunners.ForThisMachine(), HarnessLocators.At(harness), build: "1.2.4");

        var pinning = new StringWriter();
        var pinned = await CliApp.RunAsync(["skills", "install", "--pack", SkillPacks.Runtime, "--source", source, "--ref", "v1.2.3"], At(pinning), Ct);
        Assert.True(pinned == ExitCodes.Success, pinning.ToString());

        var before = new StringWriter();
        await CliApp.RunAsync(["status"], At(before), Ct);
        var told = Assert.Single(Read(before).Checks, check => check.Name == "harness_skills");
        Assert.Equal(CheckState.Ok, told.State);
        var line = System.Text.RegularExpressions.Regex.Match(told.Fact, "`(jason skills install [^`]*)` moves it to v1\\.2\\.4\\.").Groups[1].Value;
        Assert.Equal($"jason skills install --pack {SkillPacks.Runtime} --source {source}", line);

        var moving = new StringWriter();
        var moved = await CliApp.RunAsync([.. line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)], At(moving), Ct);

        Assert.True(moved == ExitCodes.Success, moving.ToString());
        var deployment = Assert.Single(SkillsRecord.Read(harness)!.Packs);
        Assert.Equal("v1.2.4", deployment.Ref);
        Assert.False(deployment.RefOverridden);
        Assert.Equal(source, deployment.Source);

        var after = new StringWriter();
        await CliApp.RunAsync(["status"], At(after), Ct);
        var check = Assert.Single(Read(after).Checks, check => check.Name == "harness_skills");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Equal($"{SkillPacks.Runtime} at v1.2.4 in {harness}.", check.Fact);
    }

    /// <summary>
    /// A required check that failed prints the line that repairs it — and that line is the one this
    /// product's own installer writes, so the repair and the installer cannot drift apart.
    /// </summary>
    /// <remarks>
    /// This is the check a from-source installation fails, and it failed with no repair at all: the verdict
    /// was "Not ready." and the whole repair list was an optional check's line. A required failure with
    /// nothing to do about it tells a person the tool is broken at the moment they most need it not to be.
    /// </remarks>
    [Fact]
    public async Task A_failing_path_check_carries_the_line_this_products_own_installer_writes()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);

        // Named, because this suite is not an installation: only a published single file is, and the test host
        // is one file of many.
        var directory = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "install")).FullName;
        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, onPath: false, installPath: Path.Combine(directory, "jason")), Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Failed, check.State);
        Assert.NotNull(check.Fix);

        Assert.Contains(
            OperatingSystem.IsWindows() ? "CreateSubKey('Environment')" : Jason.Cli.Uninstall.PathEntry.ExportLine(directory),
            check.Fix,
            StringComparison.Ordinal);
        Assert.Contains(directory, check.Fix, StringComparison.Ordinal);
    }

    /// <summary>
    /// A shell older than the installation is not a broken installation: when this account's PATH carries the
    /// directory and this shell's does not, the check is ok and says which case it is — and how to reach the
    /// executable from here.
    /// </summary>
    /// <remarks>
    /// The shell an installer ran in is exactly this case, and it is the one an agent is standing in. The check
    /// read only the PATH this process inherited, so it said <c>failed</c> there although every new shell
    /// found <c>jason</c>, and its repair, typed as told, appended the directory to the account's Path a second
    /// time.
    /// </remarks>
    [Fact]
    public async Task A_path_this_account_carries_and_this_shell_does_not_is_ok_and_says_so()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(dir.Paths.Root, "programs", "jason", OperatingSystem.IsWindows() ? "jason.exe" : "jason");
        var carried = new RecordingRemover
        {
            PathEntry = new PathEntryPlan(Path.GetDirectoryName(installed)!, ["/home/a/.profile"], "carried", Ours: true, Persisted: "/home/a/.profile"),
        };

        await CliApp.RunAsync(["status"], Machine(dir, output, onPath: false, machine: carried, installPath: installed), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Null(check.Fix);
        Assert.Contains("started before it was put there", check.Fact, StringComparison.Ordinal);
        Assert.Contains(installed, check.Fact, StringComparison.Ordinal);
        Assert.Equal([Path.GetDirectoryName(installed)!], carried.Reads);
        Assert.Empty(carried.Calls);
    }

    /// <summary>
    /// What a new shell finds is the question, not who put it there: a directory on this account's PATH by
    /// somebody else's hand is found all the same.
    /// </summary>
    [Fact]
    public async Task A_path_somebody_else_put_on_the_account_is_found_all_the_same()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(dir.Paths.Root, "programs", "jason", OperatingSystem.IsWindows() ? "jason.exe" : "jason");
        var carried = new RecordingRemover
        {
            PathEntry = new PathEntryPlan(Path.GetDirectoryName(installed)!, [], "carried", Ours: false, Persisted: "/home/a/.zprofile"),
        };

        await CliApp.RunAsync(["status"], Machine(dir, output, onPath: false, machine: carried, installPath: installed), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Contains("/home/a/.zprofile", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// And a block this installer wrote into a profile no login shell of this account reads answers nothing: bash
    /// does not open <c>~/.profile</c> once <c>~/.bash_profile</c> exists, and the check said <c>ok</c> there.
    /// </summary>
    [Fact]
    public async Task A_block_in_a_profile_no_login_shell_reads_is_not_a_path_a_new_shell_finds()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(dir.Paths.Root, "programs", "jason", OperatingSystem.IsWindows() ? "jason.exe" : "jason");
        var unread = new RecordingRemover
        {
            PathEntry = new PathEntryPlan(Path.GetDirectoryName(installed)!, ["/home/a/.profile"], null, Ours: true, Persisted: null),
        };

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, onPath: false, machine: unread, installPath: installed), Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Failed, check.State);
        Assert.NotNull(check.Fix);
    }

    /// <summary>And where the account does not carry it either, it is the failure it always was, with the repair.</summary>
    [Fact]
    public async Task A_path_neither_this_shell_nor_this_account_carries_still_fails_with_its_repair()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(dir.Paths.Root, "programs", "jason", OperatingSystem.IsWindows() ? "jason.exe" : "jason");

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, onPath: false, machine: new RecordingRemover(), installPath: installed), Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Failed, check.State);
        Assert.Contains(Path.GetDirectoryName(installed)!, check.Fix, StringComparison.Ordinal);
    }

    /// <summary>
    /// A jason in a folder whose name holds this system's separator of PATH can be on no PATH: every reader splits the
    /// entry in two. The check is required and failed whether or not some other <c>jason</c> answers by name, and it offers
    /// no line, since the line that puts a folder on PATH would write the same split entry again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_jason_in_a_folder_path_cannot_carry_is_not_ready_and_offers_no_line(bool anotherJasonOnPath)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var folder = Path.Combine(dir.Paths.Root, "programs", "a" + Path.PathSeparator + "b");
        var installed = Path.Combine(folder, OperatingSystem.IsWindows() ? "jason.exe" : "jason");

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output, onPath: anotherJasonOnPath, machine: new RecordingRemover(), installPath: installed), Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        var report = Read(output);
        Assert.False(report.Ready);
        var check = Assert.Single(report.Checks, check => check.Name == "path");
        Assert.True(check.Required);
        Assert.Equal(CheckState.Failed, check.State);
        Assert.Null(check.Fix);
        Assert.Equal(
            $"This jason's folder {folder} holds '{Path.PathSeparator}', which separates the entries of PATH, so no PATH entry can name it: "
            + $"no shell finds this jason by name, and a role's agent is not given it first on PATH. Install Jason into a folder whose name does not hold '{Path.PathSeparator}'.",
            check.Fact);
    }

    /// <summary>
    /// The check judges the separator alone (what PATH itself cannot carry): a jason answering by name from a folder holding
    /// a character only an installer cannot write, a dollar sign, a quote or a <c>%NAME%</c>, is a working installation.
    /// </summary>
    [Theory]
    [InlineData("a$b")]
    [InlineData("a%JASON_TEST_NAME%b")]
    [InlineData("a\"b")]
    public async Task A_jason_found_by_name_in_a_folder_only_an_installer_cannot_write_is_on_path(string name)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() && name.Contains('"', StringComparison.Ordinal), "Windows names no folder with a quote.");
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(dir.Paths.Root, "programs", name, OperatingSystem.IsWindows() ? "jason.exe" : "jason");
        Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
        File.WriteAllText(installed, string.Empty);

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: installed) with { SearchPath = Path.GetDirectoryName(installed) }, Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.StartsWith("'jason' resolves to ", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// A folder holding the separator that a manager's link reaches, from a folder on PATH, is found by name: it is the same
    /// file, so the check does not say no shell finds it.
    /// </summary>
    [Fact]
    public async Task A_jason_in_a_separator_folder_reached_through_a_link_on_path_is_found_by_name()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var file = OperatingSystem.IsWindows() ? "jason.exe" : "jason";
        var folder = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "programs", "a" + Path.PathSeparator + "b")).FullName;
        var installed = Path.Combine(folder, file);
        File.WriteAllText(installed, string.Empty);
        var bin = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "links")).FullName;
        try
        {
            File.CreateSymbolicLink(Path.Combine(bin, file), installed);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            Assert.Skip("This account may not make a symbolic link.");
        }

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: installed) with { SearchPath = bin }, Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.DoesNotContain("no shell finds", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// The same file reached through a directory junction (no privilege needed on Windows) in a folder on PATH is found by name.
    /// </summary>
    [Fact]
    public async Task A_jason_in_a_separator_folder_reached_through_a_junction_on_path_is_found_by_name()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "A directory junction is Windows's; the link row covers the other systems.");
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var folder = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "programs", "a;b")).FullName;
        var installed = Path.Combine(folder, "jason.exe");
        File.WriteAllText(installed, string.Empty);
        var junction = Path.Combine(dir.Paths.Root, "junction");
        using (var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{folder}\"") { CreateNoWindow = true, RedirectStandardOutput = true }))
        {
            await made!.WaitForExitAsync(Ct);
            Assert.Equal(0, made.ExitCode);
        }

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: installed) with { SearchPath = junction }, Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.DoesNotContain("no shell finds", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// Another file first by name is what a person and every agent typing jason run, so this jason's readiness says nothing
    /// of theirs: the path check fails, naming both files, and the installation is not ready. That is so on a machine where
    /// a build of a checkout answers here and a release answers by name, and the sentence says why in one reading. On macOS
    /// and Windows, where a machine holds one installation; on Linux a jason Jason Desktop does not carry keeps the check it
    /// had (the next row), and Jason Desktop's own is held by the row after it.
    /// </summary>
    [Fact]
    public async Task Another_jason_first_by_name_fails_the_path_check_naming_both()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "On Linux the path check is as it was before one installation per machine: the next row holds it.");
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "programs")).FullName, OperatingSystem.IsWindows() ? "jason.exe" : "jason");
        File.WriteAllText(installed, string.Empty);
        var found = Path.Combine(dir.Paths.Root, "bin", OperatingSystem.IsWindows() ? "jason.exe" : "jason");

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: installed), Ct);

        var report = Read(output);
        var check = Assert.Single(report.Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Failed, check.State);
        Assert.True(check.Required);
        Assert.Equal(
            $"'jason' resolves to {found}, not to this jason ({installed}): typed by name, jason runs that other file, so a person and every agent use it and not this one. "
            + $"Remove that file or take its folder off the PATH, or run this jason by its full path, {installed}.",
            check.Fact,
            ignoreCase: true);
        Assert.False(report.Ready);
    }

    /// <summary>
    /// On Linux, for a jason Jason Desktop does not carry, the path check is exactly what it was before one installation per
    /// machine: another jason by name than the one answering is said, the check passes, and readiness is not touched by it.
    /// </summary>
    [Fact]
    public async Task On_linux_another_jason_first_by_name_is_said_and_the_path_check_passes_as_before()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "On macOS and Windows a machine holds one installation, and the row above holds the failure.");
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "programs")).FullName, "jason");
        File.WriteAllText(installed, string.Empty);
        var found = Path.Combine(dir.Paths.Root, "bin", "jason");

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: installed), Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Equal($"'jason' resolves to {found}, which is not the file answering here ({installed}): two installations are on this machine.", check.Fact);
    }

    /// <summary>
    /// On Linux the jason Jason Desktop carries is the machine's one installation, as on macOS and Windows: another jason first
    /// by name fails the path check, naming both, and the deb's link to the carried jason is this jason by name. Catches the
    /// Linux branch kept for a jason of the person's own swallowing the carried one.
    /// </summary>
    [Fact]
    public async Task On_linux_the_desktop_s_jason_fails_the_path_check_for_another_jason_first_by_name_and_passes_through_its_link()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The deb and its link are Linux's; the rows above hold macOS and Windows.");
        using var dir = new TempPaths();
        Running(dir);
        var carried = Path.Combine(Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "opt", "Jason", "resources", "bundle")).FullName, "jason");
        File.WriteAllText(carried, string.Empty);
        Installation.CarriedRecord.Beside(carried);
        var found = Path.Combine(dir.Paths.Root, "bin", "jason");
        var output = new StringWriter();

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: carried), Ct);

        var other = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Failed, other.State);
        Assert.StartsWith($"'jason' resolves to {found}, not to this jason ({carried})", other.Fact, StringComparison.Ordinal);

        File.Delete(found);
        File.CreateSymbolicLink(found, carried);
        output = new StringWriter();

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: carried), Ct);

        var linked = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, linked.State);
        Assert.Equal($"'jason' resolves to {found}.", linked.Fact);
    }

    /// <summary>
    /// The application's wrapper running this jason is this jason by name: on macOS a new terminal finds
    /// <c>~/.local/bin/jason</c>, which runs the image inside the application.
    /// </summary>
    [Fact]
    public async Task The_application_s_wrapper_running_this_jason_is_this_jason_by_name()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The wrapper is the application's on macOS; a Windows shell never runs a script with no extension by name, and on Linux the deb's link row holds the carried jason.");
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var installed = Path.Combine(Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "Jason.app", "bundle")).FullName, "jason");
        File.WriteAllText(installed, string.Empty);
        var bin = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "local-bin")).FullName;
        File.WriteAllText(Path.Combine(bin, "jason"), Jason.Cli.Installation.CommandFiles.Wrapper(installed, null));

        await CliApp.RunAsync(["status"], Machine(dir, output, machine: new RecordingRemover(), installPath: installed) with { SearchPath = bin }, Ct);

        var check = Assert.Single(Read(output).Checks, check => check.Name == "path");
        Assert.Equal(CheckState.Ok, check.State);
        Assert.Equal($"'jason' resolves to {Path.Combine(bin, "jason")}.", check.Fact);
    }

    /// <summary>
    /// Each repair once, in the order it was first called for.
    /// </summary>
    /// <remarks>
    /// With no runtime, four required checks all want one started, and this printed
    /// <c>jason runtime start</c> four times — the first thing a new installation said to whoever had just
    /// installed it. The old guard asserted only that the heading was there, which is why it never noticed.
    /// </remarks>
    [Fact]
    public async Task Each_repair_is_printed_once_in_the_order_it_was_first_called_for()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        await CliApp.RunAsync(["status", "--human"], Machine(dir, output), Ct);

        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.None);
        var heading = Array.FindIndex(lines, line => line.Trim() == "To repair:");
        Assert.True(heading >= 0, output.ToString());

        var repairs = lines.Skip(heading + 1).Where(line => line.StartsWith("  ", StringComparison.Ordinal)).Select(line => line.Trim()).ToList();

        Assert.NotEmpty(repairs);
        Assert.Equal(repairs.Distinct(StringComparer.Ordinal), repairs);
        Assert.Contains("jason runtime start", repairs);

        // And the checks really did ask for it more than once, so this is not passing because there was
        // nothing to de-duplicate. Asked of the machine shape, since the prose above is not a document.
        var machine = new StringWriter();
        await CliApp.RunAsync(["status"], Machine(dir, machine), Ct);
        var asked = Read(machine).Checks.Count(check => check.Fix == "jason runtime start");
        Assert.True(asked > 1, $"only {asked} check asked for a runtime to be started, so nothing was de-duplicated.");
    }

    /// <summary>
    /// A deployment record in a root, as `jason skills install` leaves one: from a directory read where it stood unless
    /// a commit is named, which is what a git source records.
    /// </summary>
    internal static void Deploy(string root, string source = "/somewhere", string reference = "v0.1.0", bool overridden = false, string? commit = null)
    {
        var skill = Path.Combine(root, "researcher", "SKILL.md");
        Directory.CreateDirectory(Path.GetDirectoryName(skill)!);
        File.WriteAllText(skill, "---" + Environment.NewLine + "name: researcher" + Environment.NewLine + "---" + Environment.NewLine);
        SkillsRecord.Write(root, new SkillsRecord(
            SkillsRecord.CurrentVersion,
            [new SkillsDeployment("jason-runtime-skills", source, reference, overridden, commit, DateTimeOffset.UnixEpoch,
                [new DeployedFile("researcher/SKILL.md", SkillsRecord.Digest(skill))])]));
    }

    /// <summary>
    /// A record of several packs in a root, in the order given, each from the default source at a commit and teaching a
    /// role of its own.
    /// </summary>
    private static void DeployPacks(string root, params (string Pack, string Role, string Reference, bool Overridden)[] packs)
    {
        var deployments = new List<SkillsDeployment>();
        foreach (var (pack, role, reference, overridden) in packs)
        {
            var skill = Path.Combine(root, role, "SKILL.md");
            Directory.CreateDirectory(Path.GetDirectoryName(skill)!);
            File.WriteAllText(skill, "---" + Environment.NewLine + "name: " + role + Environment.NewLine + "---" + Environment.NewLine);
            deployments.Add(new SkillsDeployment(pack, SkillsSource.DefaultSource, reference, overridden, Commit, DateTimeOffset.UnixEpoch,
                [new DeployedFile(role + "/SKILL.md", SkillsRecord.Digest(skill))]));
        }

        SkillsRecord.Write(root, new SkillsRecord(SkillsRecord.CurrentVersion, deployments));
    }

    /// <summary>A commit, as a git source records one.</summary>
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>
    /// Not ready, and through the build check alone. The runtime here is not the build the CLI is, which jason status
    /// requires of every installation, and that one cause is failed once: never a second time by the check a fact is about.
    /// </summary>
    private static void NotReadyThroughTheBuildCheckAlone(StatusReport report, int exit)
    {
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.False(report.Ready);
        Assert.Equal(["runtime_version"], report.Checks.Where(check => check.Required && check.State != CheckState.Ok).Select(check => check.Name));
    }

    /// <summary>A runtime at release 1.2.4 whose own role root holds a deployment from a git source at a ref.</summary>
    private static void RoleRootAt(TempPaths dir, string reference, bool overridden = false, string source = SkillsSource.DefaultSource, string version = "1.2.4", string? commit = Commit)
    {
        Running(dir, skills: new SkillsInfo(dir.Paths.RoleSkillsDirectory, 1048576, [Taught("researcher")]), version: version);
        Deploy(dir.Paths.RoleSkillsDirectory, source, reference, overridden, commit);
    }

    /// <summary>The human shape says the same thing, and prints the repairs under their own heading.</summary>
    [Fact]
    public async Task The_human_shape_says_whether_it_is_ready_and_what_would_repair_it()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["status", "--human"], Machine(dir, output), Ct);

        var text = output.ToString();
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Contains("Not ready.", text, StringComparison.Ordinal);
        Assert.Contains("To repair:", text, StringComparison.Ordinal);
        Assert.Contains("jason runtime start", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A roster that could not be read is unknown, never ok.
    /// </summary>
    /// <remarks>
    /// Turning a failed <c>role.list</c> into "zero seeded roles" made this check answer "0 roles taught, all
    /// within the cap" and <c>ready: true</c> on a machine where every role launches untaught — the hole this
    /// increment exists to close, reported as closed, by the one verb whose whole job is to be trusted about
    /// readiness. Everything else unreadable in this verb answers unknown, and so does this.
    /// </remarks>
    [Fact]
    public async Task A_roster_that_could_not_be_read_is_unknown_and_never_ready()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir, rosterFails: true);

        var exit = await CliApp.RunAsync(["status"], Machine(dir, output), Ct);

        var report = Read(output);
        var skills = Assert.Single(report.Checks, check => check.Name == "role_skills");
        Assert.Equal(CheckState.Unknown, skills.State);
        Assert.False(report.Ready);
        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.DoesNotContain("all within", skills.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// Named by the operator and by nobody else. Which provider somebody uses is theirs, and a build that knew
    /// one vendor's command by heart would be this product naming a vendor in its own sources, which A7(a)
    /// forbids and a guard reads off them.
    /// </summary>
    [Fact]
    public async Task With_no_provider_named_nothing_is_run_and_the_check_says_how_to_name_one()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        Running(dir);
        var runner = new FakeProgramRunner();

        await CliApp.RunAsync(["status"], Machine(dir, output, runner), Ct);

        var provider = Assert.Single(Read(output).Checks, check => check.Name == "provider_cli");
        Assert.Equal(CheckState.Absent, provider.State);
        Assert.Contains("--provider-cli", provider.Fact, StringComparison.Ordinal);
        Assert.Empty(runner.Requested);
    }

    /// <summary>And the partition is published in help, because an exit code means nothing until it is.</summary>
    [Fact]
    public async Task Help_publishes_which_checks_are_required_and_that_this_verb_never_exits_three()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        await CliApp.RunAsync(["status", "--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), Ct);

        var text = output.ToString();
        Assert.Contains("Required", text, StringComparison.Ordinal);
        Assert.Contains("Optional", text, StringComparison.Ordinal);
        Assert.Contains("Never 3", text, StringComparison.Ordinal);
        Assert.Contains("--provider-cli", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the path check's rule as it now is, in the verb's own help: the old-shell <c>ok</c>, which profile a
    /// login shell reads, and — the part a caller has to act on — that an agent host started before the install
    /// keeps failing a bare <c>jason</c> while <c>ready</c> is true.
    /// </summary>
    /// <remarks>
    /// The help still said only "'jason' resolves on PATH" after the check had learned to answer <c>ok</c> for a
    /// shell older than the installation. An agent reading it would take <c>ready: true</c> to mean its own next
    /// <c>jason</c> works.
    /// </remarks>
    [Fact]
    public async Task Help_publishes_the_path_rule_as_it_is()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        await CliApp.RunAsync(["status", "--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), Ct);

        var text = string.Join(' ', output.ToString().Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("in every shell started from now on", text, StringComparison.Ordinal);
        Assert.Contains("~/.bash_profile", text, StringComparison.Ordinal);
        Assert.Contains("an agent host started before the install", text, StringComparison.Ordinal);
        Assert.Contains("while ready is true", text, StringComparison.Ordinal);
        Assert.Contains("PowerShell on Windows", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the skills checks' comparison, in the verb's own help: what each compares with, which deployments pass, and
    /// that the harness repair is the person's to run.
    /// </summary>
    [Fact]
    public async Task Help_publishes_how_the_skills_checks_compare()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        await CliApp.RunAsync(["status", "--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), Ct);

        var text = string.Join(' ', output.ToString().Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("On a release, the role skills check compares the ref their record names with the runtime's own", text, StringComparison.Ordinal);
        Assert.Contains("a deployment made with --ref passes", text, StringComparison.Ordinal);
        Assert.Contains("compares the harness the same way with this build's own ref", text, StringComparison.Ordinal);
    }

    internal static DeployedRoleSkill Taught(string role) => new(role, 4096, null);

    internal static StatusReport Read(StringWriter output) =>
        JsonSerializer.Deserialize<StatusReport>(output.ToString(), JasonJson.Options)!;

    /// <summary>A descriptor on disk and a runtime behind it answering the three operations status asks.</summary>
    /// <summary>A descriptor and a runtime behind it. <paramref name="roles"/> null makes role.list fail.</summary>
    /// <remarks><paramref name="version"/> is the version the runtime says it is, a development one unless a fact names another.</remarks>
    internal static void Running(TempPaths dir, IReadOnlyList<string>? roles = null, SkillsInfo? skills = null, bool rosterFails = false, NotificationsInfo? notifications = null, DateTimeOffset? startedAt = null, string version = Version, UiModuleInfo? ui = null, ListeningInfo? listening = null, HarnessInfo? harness = null, IReadOnlyList<ReleasedPluginInfo>? releasedPlugins = null, PluginRegistryDto? registry = null, SetupInfo? setup = null)
    {
        dir.WriteDescriptor(RuntimeVerbs.Descriptor("rt_01J"));
        Answers[dir.Paths.Root] = (
            rosterFails ? null : roles ?? ["researcher"],
            skills ?? new SkillsInfo("/data/skills/roles", 1048576, [Taught("researcher")]),
            notifications,
            startedAt ?? DateTimeOffset.UnixEpoch,
            version,
            ui,
            listening,
            harness,
            releasedPlugins,
            registry,
            setup);
    }

    /// <summary>The installation's send modes the runtime's <c>system.info</c> answers with; without them it says none, as an older runtime does.</summary>
    internal static void SendModes(TempPaths dir, SendModesInForce modes) => SendModeAnswers[dir.Paths.Root] = modes;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SendModesInForce> SendModeAnswers = [];

    /// <summary>The dispatcher the runtime's <c>system.info</c> answers with; without it, running with nothing in flight.</summary>
    internal static void Dispatcher(TempPaths dir, DispatcherInfo dispatcher) => DispatcherAnswers[dir.Paths.Root] = dispatcher;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DispatcherInfo> DispatcherAnswers = [];

    /// <summary>The chains <c>subscription.list</c> answers with, each a kind and its plugins in order.</summary>
    internal static void Chains(TempPaths dir, params (string Kind, string[] Ids)[] chains) => ChainAnswers[dir.Paths.Root] = chains;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Kind, string[] Ids)[]> ChainAnswers = [];

    /// <summary>What the runtime's <c>system.info</c> says of its plugins; without it, none and the last load accepted.</summary>
    internal static void Plugins(TempPaths dir, PluginsInfo plugins) => PluginAnswers[dir.Paths.Root] = plugins;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, PluginsInfo> PluginAnswers = [];

    /// <summary>
    /// A role of the person's own on the roster beside the seeded ones: not shipped, and with the entry command it was added
    /// with, where it was added with one.
    /// </summary>
    internal static void OwnRole(TempPaths dir, string name, params string[] entryCommand) =>
        OwnRoles.AddOrUpdate(
            dir.Paths.Root,
            _ => [Own(name, entryCommand)],
            (_, roles) => [.. roles, Own(name, entryCommand)]);

    private static RoleDto Own(string name, string[] entryCommand) =>
        new($"rol_{name}", name, false, null, entryCommand, new System.Text.Json.Nodes.JsonObject(), null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<RoleDto>> OwnRoles = [];

    /// <summary>
    /// The enabled profiles <c>profile.list</c> answers with, one to a page so every page is read, each with its host as
    /// the runtime wrote it. Without them the operation goes unanswered, as it fails.
    /// </summary>
    internal static void Profiles(TempPaths dir, params (string Name, string Host)[] profiles) => ProfileAnswers[dir.Paths.Root] = profiles;

    /// <summary>The names among the profiles <c>profile.list</c> answers with that carry a problem the runtime found in the current revision.</summary>
    internal static void RefusedProfiles(TempPaths dir, params string[] names) => RefusedAnswers[dir.Paths.Root] = names;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string[]> RefusedAnswers = [];

    /// <summary>The bodies <c>profile.list</c> was asked with, in order.</summary>
    internal static IReadOnlyList<string> ProfileReads(TempPaths dir) => [.. ProfileRequests.GetValueOrDefault(dir.Paths.Root, [])];

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Name, string Host)[]> ProfileAnswers = [];

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<string>> ProfileRequests = [];

    private static HttpResponseMessage ProfilePage(TempPaths dir, (string Name, string Host)[] profiles, HttpRequestMessage request)
    {
        var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "{}";
        var reads = ProfileRequests.GetOrAdd(dir.Paths.Root, _ => []);
        lock (reads)
        {
            reads.Add(body);
        }

        var at = System.Text.Json.Nodes.JsonNode.Parse(body)?["cursor"] is System.Text.Json.Nodes.JsonValue cursor ? int.Parse(cursor.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) : 0;
        var items = new System.Text.Json.Nodes.JsonArray(
            [.. profiles.Skip(at).Take(1).Select(profile => new System.Text.Json.Nodes.JsonObject
            {
                ["id"] = "epf_" + profile.Name,
                ["name"] = profile.Name,
                ["disabled"] = false,
                ["revision"] = new System.Text.Json.Nodes.JsonObject { ["number"] = 1, ["host"] = profile.Host, ["program"] = "host" },
                ["problems"] = RefusedAnswers.GetValueOrDefault(dir.Paths.Root, []).Contains(profile.Name)
                    ? new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["field"] = "args[2]", ["code"] = "reserved" })
                    : new System.Text.Json.Nodes.JsonArray(),
            })]);
        var page = new System.Text.Json.Nodes.JsonObject
        {
            ["items"] = items,
            ["next_cursor"] = at + 1 < profiles.Length ? (at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        };
        return RuntimeVerbs.Response(HttpStatusCode.OK, page.ToJsonString());
    }

    /// <summary>The version the runtime here says it is, and the build the CLI under test goes by, unless a fact names others.</summary>
    internal const string Version = "0.1.0-dev";

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (IReadOnlyList<string>? Roles, SkillsInfo Skills, NotificationsInfo? Notifications, DateTimeOffset StartedAt, string Version, UiModuleInfo? Ui, ListeningInfo? Listening, HarnessInfo? Harness, IReadOnlyList<ReleasedPluginInfo>? ReleasedPlugins, PluginRegistryDto? Registry, SetupInfo? Setup)> Answers = [];

    /// <summary>
    /// The machine these run against: this test's own data directory, a runtime that exists only in a handler,
    /// a process table that launches nothing, a recording registrar, a harness root inside the test's tree, a
    /// runner that runs nothing -- and a PATH of this test's own, and a CLI that is the build the runtime here says
    /// it is unless <paramref name="build"/> names another.
    /// </summary>
    /// <remarks>
    /// The last one is not a nicety. Whether `jason` resolves by name is a fact about the machine, and reading
    /// the real PATH would make this suite report the developer's machine rather than the installation under
    /// test: green where somebody has Jason installed and red on every CI runner, for the same code.
    /// </remarks>
    internal static CliEnvironment Machine(
        TempPaths dir,
        StringWriter output,
        IProgramRunner? programs = null,
        IHarnessLocator? harnesses = null,
        bool onPath = true,
        IInstallationRemover? machine = null,
        string? installPath = null,
        string? build = null) =>
        new(
            output,
            new StringWriter(),
            dir.Paths,
            new FakeHandler(request => Answer(dir, request)),
            Processes: new FakeProcessControl(),
            InstallPath: installPath,
            Autostart: new RecordingRegistrar(),
            Harnesses: harnesses ?? HarnessLocators.At(Path.Combine(dir.Paths.Root, "no-harness-here")),
            Programs: programs ?? new FakeProgramRunner(_ => new ProgramResult(-1, string.Empty, "not found", false)),
            SearchPath: onPath ? Installed(dir) : Path.Combine(dir.Paths.Root, "nowhere"),
            Removes: machine,
            BuildVersion: build ?? Version);

    /// <summary>A directory on this test's PATH with a file in it that a bare `jason` would resolve to.</summary>
    private static string Installed(TempPaths dir)
    {
        var bin = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "bin")).FullName;
        File.WriteAllText(Path.Combine(bin, OperatingSystem.IsWindows() ? "jason.exe" : "jason"), string.Empty);
        return bin;
    }

    private static HttpResponseMessage Answer(TempPaths dir, HttpRequestMessage request)
    {
        if (!Answers.TryGetValue(dir.Paths.Root, out var answers))
        {
            throw new HttpRequestException("connection refused");
        }

        var route = request.RequestUri!.AbsolutePath;
        if (route.EndsWith(Operations.SystemInfo, StringComparison.Ordinal))
        {
            return RuntimeVerbs.Response(HttpStatusCode.OK, JsonSerializer.Serialize(Info(answers.Skills) with { RuntimeVersion = answers.Version, Notifications = answers.Notifications, StartedAt = answers.StartedAt, Ui = answers.Ui, Listening = answers.Listening, Harness = answers.Harness, ReleasedPlugins = answers.ReleasedPlugins, Setup = answers.Setup, SendModes = SendModeAnswers.GetValueOrDefault(dir.Paths.Root), Dispatcher = DispatcherAnswers.GetValueOrDefault(dir.Paths.Root) ?? Info(answers.Skills).Dispatcher, Plugins = PluginAnswers.GetValueOrDefault(dir.Paths.Root) ?? Info(answers.Skills).Plugins }, JasonJson.Options));
        }

        if (route.EndsWith(Operations.RoleList, StringComparison.Ordinal))
        {
            if (answers.Roles is null)
            {
                return RuntimeVerbs.Response(HttpStatusCode.InternalServerError, "{}");
            }

            var page = new Page<RoleDto>(
                [.. answers.Roles.Select(name => new RoleDto($"rol_{name}", name, true, null, [], new System.Text.Json.Nodes.JsonObject(), null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)), .. OwnRoles.GetValueOrDefault(dir.Paths.Root, [])],
                null);
            return RuntimeVerbs.Response(HttpStatusCode.OK, JsonSerializer.Serialize(page, JasonJson.Options));
        }

        // Only where a fact names a registry: otherwise plugin.list goes unanswered, as it fails.
        if (route.EndsWith(Operations.PluginList, StringComparison.Ordinal) && answers.Registry is { } registry)
        {
            return RuntimeVerbs.Response(HttpStatusCode.OK, JsonSerializer.Serialize(registry, JasonJson.Options));
        }

        // Only where a fact names the chains: otherwise subscription.list goes unanswered, as it fails.
        if (route.EndsWith(Operations.SubscriptionList, StringComparison.Ordinal) && ChainAnswers.TryGetValue(dir.Paths.Root, out var chains))
        {
            var kinds = new Page<SubscriptionKindDto>([.. chains.Select(chain => new SubscriptionKindDto(chain.Kind, chain.Ids, null, null, 0, [], null, null))], null);
            return RuntimeVerbs.Response(HttpStatusCode.OK, JsonSerializer.Serialize(kinds, JasonJson.Options));
        }

        if (route.EndsWith(Operations.RouteList, StringComparison.Ordinal))
        {
            var routes = new RoutesDto("rts_EMPTY", "snp_EMPTY", new RouteSetDto(null, new Dictionary<string, RouteDto>()), []);
            return RuntimeVerbs.Response(HttpStatusCode.OK, JsonSerializer.Serialize(routes, JasonJson.Options));
        }

        if (route.EndsWith(Operations.ProfileList, StringComparison.Ordinal) && ProfileAnswers.TryGetValue(dir.Paths.Root, out var profiles))
        {
            return ProfilePage(dir, profiles, request);
        }

        throw new HttpRequestException($"nothing answers {route} here");
    }

    private static SystemInfoResponse Info(SkillsInfo skills) =>
        new(
            "0.1.0-dev",
            "v1",
            "rt_01J",
            77,
            DateTimeOffset.UnixEpoch,
            "/data",
            new DatabaseInfo(["20260913225419_InitialCreate"], [], null),
            new DispatcherInfo(DispatcherState.Running, 10, 4, 0, null, 0, 0),
            new PluginsInfo(0, "snp_EMPTY", DateTimeOffset.UnixEpoch, true),
            new RoutesInfo("rts_EMPTY", DateTimeOffset.UnixEpoch, null, 0, 0),
            null,
            skills);
}
