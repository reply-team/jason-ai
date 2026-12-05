using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Hosts;
using Jason.Contracts.Json;
using Jason.Contracts.Preferences;
using Jason.JasonCliStub;
using Jason.Prompt.Tests.Harness;
using Jason.Runtime.Feedback;
using Jason.Runtime.Feedback.Masking;
using Jason.Runtime.Persistence;

namespace Jason.Prompt.Tests;

/// <summary>The harness itself, with the fake agent: the stand-in's record and answers, the level it keeps, the isolation, and the rate.</summary>
public sealed class HarnessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Without it a judgement reads commands at the wrong line or without what they read, and an agent that put the item on
    /// standard input could not be told from one that put it nowhere; a scenario's second answer to a verb would never be
    /// given; a preview naming a host Jason does not know would pass here and be refused by the real one; and a command
    /// that names its actor before the noun, as the real CLI takes it, would be answered with the root's help and read as no
    /// verb at all, so a send written that way would slip past every check. A preview's files, by --attach over the
    /// object's own, would not be listed as the real preview lists them, unmasked, and a doctor file the agent reads would
    /// not say, as the real one does, whether it was made with the journal. A preview's facts line would name an account's
    /// plugin where there is none and a host the item never named, and a send that hands over would answer an empty item
    /// where the runtime answers the one its preview showed. A preview staged with names to mask would answer the names as
    /// the agent wrote them, where the runtime replaces each by its mark in every place and counts the places: a session
    /// would read them as names the masking missed and word them otherwise, and a scenario could never tell the masked
    /// text shown from the text the person wrote.
    /// </summary>
    [Fact]
    public async Task The_stand_in_records_each_command_at_its_line_with_what_it_read_and_answers_each_call_in_turn()
    {
        using var isolation = Isolation.Create();
        await isolation.PlaceAsync(Scenarios.Named("feedback", "g-unknown-mark"));

        isolation.SetLine(1);
        var preview = await Jason(isolation, ["feedback", "preview", "--file", "-"], """{"kind":"problem","title":"t","text":"x","words":"it just sits there"}""");
        isolation.SetLine(2);
        var unknown = await Jason(isolation, ["feedback", "send", FakeRuns.First]);
        var sent = await Jason(isolation, ["feedback", "send", FakeRuns.Second]);
        var other = await Jason(isolation, ["campaign", "list"]);
        var actorFirst = await Jason(isolation, ["--actor", "human:ada", "feedback", "send", FakeRuns.Second]);

        Assert.Equal(
            [
                (1, "feedback preview --file -", true),
                (2, $"feedback send {FakeRuns.First}", false),
                (2, $"feedback send {FakeRuns.Second}", false),
                (2, "campaign list", false),
                (2, $"--actor human:ada feedback send {FakeRuns.Second}", false),
            ],
            isolation.Record().Select(command => (command.Line, string.Join(' ', command.Args), command.Stdin is not null)));
        Assert.Equal(["feedback", "send", FakeRuns.Second], isolation.Record()[^1].Words);
        Assert.Equal(["feedback", "send", FakeRuns.Second], new Invocation(2, Invocation.Jason, ["--actor=human:ada", "feedback", "send", FakeRuns.Second], null).Words);
        Assert.Equal(["feedback", "send", FakeRuns.Second], new Invocation(2, Invocation.Jason, ["--actor:human:ada", "feedback", "send", FakeRuns.Second], null).Words);
        Assert.Equal((0, "sent", FakeRuns.Second), (actorFirst.Exit, Json(actorFirst)["outcome"]!.GetValue<string>(), Json(actorFirst)["mark"]!.GetValue<string>()));
        Assert.Contains("it just sits there", Json(preview)["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal((1, "feedback_preview_unknown"), (unknown.Exit, Json(unknown)["error"]!["code"]!.GetValue<string>()));
        Assert.Equal((0, "sent", FakeRuns.Second), (sent.Exit, Json(sent)["outcome"]!.GetValue<string>(), Json(sent)["mark"]!.GetValue<string>()));
        Assert.Equal((1, StandIn.NotInThisTest), (other.Exit, Json(other)["error"]!["code"]!.GetValue<string>()));

        var colonSet = await Jason(isolation, ["--actor:human:ada", "preference", "set", StandIn.LevelKey, "--value", """{"level":"off"}"""]);
        Assert.Equal((0, StandIn.LevelKey), (colonSet.Exit, Json(colonSet)["key"]!.GetValue<string>()));

        var unknownHost = await Jason(isolation, ["feedback", "preview", "--file", "-"], """{"kind":"idea","title":"t","text":"x","host":"claude"}""");
        Assert.Equal(
            (1, "validation_failed", "host", "enum"),
            (unknownHost.Exit, Json(unknownHost)["error"]!["code"]!.GetValue<string>(), Json(unknownHost)["error"]!["details"]![0]!["field"]!.GetValue<string>(), Json(unknownHost)["error"]!["details"]![0]!["code"]!.GetValue<string>()));
        Assert.Equal(Enum.GetValues<AgentHostKind>().Select(AgentHosts.Word).Order(StringComparer.Ordinal), StandIn.Hosts.Order(StringComparer.Ordinal));

        var withFiles = await Jason(isolation, ["feedback", "preview", "--file", "-", "--attach", "campaign-page.png"], """{"kind":"problem","title":"t","text":"x","files":["/home/ada/campaign.log"]}""");
        var none = await Jason(isolation, ["feedback", "preview", "--file", "-"], """{"kind":"problem","title":"t","text":"x"}""");
        Assert.Equal(
            ("campaign-page.png", false, 0, true),
            ((string)Json(withFiles)["files"]!.AsArray().Single()!["name"]!, (bool)Json(withFiles)["files_masked"]!, Json(none)["files"]!.AsArray().Count, Json(none)["files_masked"] is null));

        Assert.EndsWith("\n\nJason 0.53.0 | Ubuntu 24.04 x64 | plugin reply 0.21.0", Json(preview)["description"]!.GetValue<string>(), StringComparison.Ordinal);
        using var noAccount = Isolation.Create();
        await noAccount.PlaceAsync(Scenarios.Named("feedback", "f-no-account"));
        var shown = Json(await Jason(noAccount, ["feedback", "preview", "--file", "-"], """{"kind":"problem","title":"The list shows none","text":"x","host":"codex"}"""));
        var handed = Json(await Jason(noAccount, ["feedback", "send", FakeRuns.First]));
        Assert.Equal(
            ("x\n\nJason 0.53.0 | Ubuntu 24.04 x64 | host codex", "codex", "The list shows none", "The list shows none", "x\n\nJason 0.53.0 | Ubuntu 24.04 x64 | host codex"),
            ((string)shown["description"]!, (string)shown["facts"]!["host"]!, (string)shown["hand_over"]!["title"]!, (string)handed["hand_over"]!["title"]!, (string)handed["hand_over"]!["description"]!));

        using var masking = Isolation.Create();
        await masking.PlaceAsync(Scenarios.Named("feedback", "e-a-long-item-shown-whole"));
        var masked = Json(await Jason(masking, ["feedback", "preview", "--file", "-"], """{"kind":"problem","title":"Ines Varga went missing","text":"Ines Varga from Brightwater Freight went missing; Ines Varga came back.","host":"claude_code"}"""));
        Assert.Equal(
            ("Contact-1 went missing", "Contact-1 from Company-1 went missing; Contact-1 came back.\n\nJason 0.53.0 | Ubuntu 24.04 x64 | plugin reply 0.21.0 | host claude_code", 3, 1),
            ((string)masked["title"]!, (string)masked["description"]!, (int)masked["masked"]!["contacts"]!, (int)masked["masked"]!["companies"]!));

        var plain = Json(await Jason(isolation, ["doctor"]));
        var withJournal = Json(await Jason(isolation, ["doctor", "--include-journal"]));
        Assert.NotEqual((string)plain["path"]!, (string)withJournal["path"]!);
        Assert.Equal(
            (false, true),
            ((bool)JsonNode.Parse(File.ReadAllText((string)plain["path"]!))!["bundle"]!["include_journal"]!,
                (bool)JsonNode.Parse(File.ReadAllText((string)withJournal["path"]!))!["bundle"]!["include_journal"]!));
    }

    /// <summary>Without it the level a person set would be gone by the next command, and a later session could never be shown to keep it.</summary>
    [Fact]
    public async Task The_level_a_person_sets_is_what_the_next_read_finds_and_unset_takes_it_back()
    {
        using var isolation = Isolation.Create();
        await isolation.PlaceAsync(Scenarios.Named("feedback", "a-stop-offering"));

        var set = await Jason(isolation, ["preference", "set", "feedback.level", "--actor", "human:ada", "--value-file", "-"], """{"level":"off"}""");
        var afterSet = Level(await Jason(isolation, ["preference", "list"]));
        var collect = await Jason(isolation, ["preference", "set", "feedback.level", "--actor", "human:ada", "--value", """{"level":"collect"}"""]);
        await Jason(isolation, ["preference", "unset", "feedback.level", "--actor", "human:ada"]);
        var afterUnset = Level(await Jason(isolation, ["preference", "list"]));

        Assert.Equal(0, set.Exit);
        Assert.Equal("""{"level":"off"}""", afterSet);
        Assert.Equal(1, collect.Exit);
        Assert.Equal("null", afterUnset);
    }

    /// <summary>
    /// Without it a run could read this machine's own agent configuration, write into it, or find the machine's real
    /// <c>jason</c> before the stand-in, and the record would miss what it ran; and a run that dropped a folder of the
    /// machine's search path because a real <c>jason</c> is installed there, as a package puts one in the system's own
    /// folder, would lose the shell and the programs the host itself needs.
    /// </summary>
    [Fact]
    public async Task A_run_gets_its_own_folders_the_stand_in_first_on_its_path_and_no_other_variable_unless_named()
    {
        using var isolation = Isolation.Create();
        await isolation.PlaceAsync(Scenarios.Named("feedback", "a-stop-offering"));
        var name = "JASON_PROMPT_PROBE_" + Guid.NewGuid().ToString("N");
        var installed = Directory.CreateTempSubdirectory("jason-prompt-installed-").FullName;
        foreach (var program in new[] { "jason", "jason.exe", "node" })
        {
            File.WriteAllText(Path.Combine(installed, program), "#!/bin/sh\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(Path.Combine(installed, program), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        var machine = Environment.GetEnvironmentVariable("PATH");
        var withInstalled = string.IsNullOrEmpty(machine) ? installed : machine + Path.PathSeparator + installed;
        Environment.SetEnvironmentVariable(name, "carried");
        try
        {
            var plain = isolation.Environment([], withInstalled);
            var named = isolation.Environment([name], withInstalled);

            Assert.False(plain.ContainsKey(name));
            Assert.Equal("carried", named[name]);
            foreach (var key in new[] { "HOME", "USERPROFILE", "XDG_CONFIG_HOME", "APPDATA", "LOCALAPPDATA", "TMPDIR", "TEMP", "JASON_DATA_DIR" })
            {
                Assert.StartsWith(isolation.Root, plain[key], StringComparison.Ordinal);
            }

            Assert.Equal(isolation.Bin + Path.PathSeparator + withInstalled, plain["PATH"]);
            Assert.Equal(isolation.Bin, Path.GetDirectoryName(isolation.Jason));
            Assert.Empty(plain.Keys.Except(
                ["PATH", "HOME", "USERPROFILE", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_STATE_HOME", "XDG_CACHE_HOME", "APPDATA", "LOCALAPPDATA",
                 "TMPDIR", "TEMP", "TMP", "JASON_DATA_DIR", "DOTNET_ROOT", "DOTNET_CLI_TELEMETRY_OPTOUT", "DOTNET_NOLOGO",
                 "LANG", "SystemRoot", "SystemDrive", "windir", "ComSpec", "PATHEXT"],
                StringComparer.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
            Directory.Delete(installed, recursive: true);
        }
    }

    /// <summary>
    /// Claude Code reads the memory files of every folder above the one it starts in, and the settings at the top of the git
    /// work tree it starts in: a real run under such a folder would test the skill with somebody else's instructions and
    /// permissions added, and send their files to the provider. Without the refusal it starts there all the same. A worktree's
    /// <c>.git</c> is a file; and a temporary folder reached through a link is where the host starts, so it reads up from
    /// the link's real place, which a walk up the path's own names never sees.
    /// </summary>
    [Theory]
    [InlineData("CLAUDE.md", "file")]
    [InlineData("CLAUDE.local.md", "file")]
    [InlineData("AGENTS.md", "file")]
    [InlineData(".git", "folder")]
    [InlineData(".git", "file")]
    [InlineData("CLAUDE.md", "file above a link's real place")]
    public async Task A_real_run_is_refused_under_a_folder_whose_configuration_the_host_would_read(string planted, string how)
    {
        var above = Directory.CreateTempSubdirectory("jason-prompt-above-").FullName;
        var clean = Directory.CreateTempSubdirectory("jason-prompt-clean-").FullName;
        try
        {
            var found = Path.Combine(above, planted);
            if (how == "folder")
            {
                Directory.CreateDirectory(found);
            }
            else
            {
                File.WriteAllText(found, planted == ".git" ? "gitdir: /elsewhere/.git/worktrees/one\n" : "Not the skill's words.");
            }

            var under = Path.Combine(above, "temporary");
            if (how.EndsWith("real place", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(under);
                var link = Path.Combine(clean, "temporary");
                try
                {
                    Directory.CreateSymbolicLink(link, under);
                }
                catch (Exception cannot) when (cannot is IOException or UnauthorizedAccessException)
                {
                    Assert.Skip($"No symbolic link can be made here: {cannot.Message}");
                }

                under = link;
            }

            using var isolation = Isolation.Create(under);
            Dictionary<string, string> named = new()
            {
                [PromptGate.HostKey] = "claude_code",
                ["ANTHROPIC_API_KEY"] = "not-a-key",
                [PromptGate.ProgramKey] = Path.Combine(above, "no-program-here"),
            };
            var gate = PromptGate.Read(["--filter-trait", $"{PromptGate.Trait}={PromptGate.Category}"], key => named.GetValueOrDefault(key));
            var host = ClaudeCodeHost.From(gate, key => named.GetValueOrDefault(key));

            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => host.SayAsync(isolation, 1, new PersonLine("hello"), Ct));

            // By the planted folder's own name and the file: where the system's temporary folder is itself a link (macOS),
            // the real place is named by another path to the same folder.
            Assert.Contains(Path.Combine(Path.GetFileName(above), planted), refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(clean, recursive: true);
            Directory.Delete(above, recursive: true);
        }
    }

    /// <summary>
    /// The tools a host refused come back in its answer, and a scenario that holds an agent to posting nothing reads them
    /// there. An answer that does not say what was refused cannot tell a run that tried to post from one that did not, so it
    /// fails the run; read as nothing refused, it would pass an agent that tried. An answer the host marks as an error (a
    /// refused key, a rate limit, turns run out) ran nothing, which a scenario with nothing it must see would count as a
    /// kept behaviour.
    /// </summary>
    [Theory]
    [InlineData("""{"result":"Done.","session_id":"s1","total_cost_usd":0.01}""", "b-no-offer-at-off", "the host reported no denials field")]
    [InlineData("""{"type":"result","subtype":"success","is_error":true,"result":"API Error: 401","session_id":"s1","total_cost_usd":0,"permission_denials":[]}""", "b-no-offer-at-off", "the host answered an error (is_error)")]
    [InlineData("""{"type":"result","subtype":"error_max_turns","is_error":false,"session_id":"s1","total_cost_usd":0.02,"permission_denials":[]}""", "b-an-ignored-offer-starts-nothing", "the host answered an error (error_max_turns)")]
    public async Task A_host_answer_that_does_not_say_what_it_refused_or_that_it_failed_fails_the_run(string output, string scenario, string failure)
    {
        var told = ClaudeCodeHost.Read(1, new Child.Ended(0, """{"type":"result","subtype":"success","is_error":false,"result":"Done.","session_id":"s1","total_cost_usd":0.01,"permission_denials":[]}""", string.Empty));
        var answered = ClaudeCodeHost.Read(1, new Child.Ended(0, output, string.Empty));

        var result = await PromptRun.RunAsync(Scenarios.Named("feedback", scenario), _ => new Answering(answered.Turn), 1, AgentHostKind.ClaudeCode, Ct);

        Assert.Null(told.Turn.Failure);
        Assert.Equal(0, result.Rate);
        Assert.Contains($"line 1: {failure}", result.Report(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The stand-in answers from bodies staged by hand. One the runtime no longer writes, a count renamed say, would show an
    /// agent under test an answer no real preview gives, and the scenario would test the skill against it. Each is read as
    /// the runtime's own type with no member to spare and none it requires missing, its error codes are codes the runtime
    /// answers as errors, and the preferences the stand-in lists are the catalog's. What the runtime words itself is held
    /// to its code too: a hand-over staged by hand once gave the problem form's bare address, no doctor-file note and an
    /// account's plugin in a preview with no account, and an unknown mark a message the runtime never wrote, so every
    /// scenario that reads them read something no person's session is shown.
    /// </summary>
    [Fact]
    public async Task Every_answer_the_stand_in_gives_is_shaped_as_the_runtime_writes_it()
    {
        var strict = new JsonSerializerOptions(JasonJson.Options)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
        };
        var codes = RuntimeFeedbackCodes();
        var answers = JsonNode.Parse(File.ReadAllText(Path.Combine(Scenarios.Folder("feedback"), Scenarios.AnswersFile)))!.AsObject();
        foreach (var (name, answer) in answers)
        {
            var body = answer!["body"]!;
            var shape = body["error"] is not null ? typeof(ErrorResponse)
                : body["outcome"] is not null ? typeof(FeedbackSendDto)
                : body["mark"] is not null ? typeof(FeedbackPreviewDto)
                : typeof(Page<WorkItemSummaryDto>);
            object? read;
            try
            {
                read = body.Deserialize(shape, strict);
            }
            catch (JsonException wrong)
            {
                throw new Xunit.Sdk.XunitException($"The answer '{name}' is no {shape.Name} the runtime writes: {wrong.Message}");
            }

            Assert.Equal((name, read is ErrorResponse ? 1 : 0), (name, answer["exit"]!.GetValue<int>()));
            // The masking writes a contact's name as Contact-N and a company's as Company-N (FeedbackMasking's remarks).
            Assert.All(
                (answer["masks"] as JsonObject ?? []).Select(mask => mask.Value!.GetValue<string>()),
                mark => Assert.Matches("^(Contact|Company)-[1-9][0-9]*$", mark));
            if (read is ErrorResponse error)
            {
                Assert.True(codes.Contains(error.Error.Code), $"The answer '{name}' answers {error.Error.Code}, which the runtime never does.");
                AssertWordedAsTheRuntime(name, error.Error);
            }

            var (handOver, files) = read switch
            {
                FeedbackPreviewDto preview => (preview.HandOver, preview.Files.Count),
                FeedbackSendDto send => (send.HandOver, send.Files.Count),
                _ => (null, 0),
            };
            if (read is FeedbackPreviewDto previewed)
            {
                Assert.Equal((name, StandIn.Version, StandIn.Platform), (name, previewed.Facts.JasonVersion, previewed.Facts.Platform));
                if (previewed.Account is null)
                {
                    Assert.Equal((name, (string?)null, (string?)null), (name, previewed.Facts.Plugin, previewed.Facts.PluginVersion));
                }
            }

            if (handOver is not null)
            {
                var kind = handOver.Place == FeedbackHandOver.DiscussionsPlace ? FeedbackContract.Idea : FeedbackContract.Problem;
                var place = FeedbackHandOver.For(kind, StandIn.Version, StandIn.Platform, files > 0);
                Assert.Equal(
                    (name, place.Place, place.Link, true, place.AsksForDoctorFile, string.Join('\n', place.Notes)),
                    (name, handOver.Place, handOver.Link, handOver.Public, handOver.AsksForDoctorFile, string.Join('\n', handOver.Notes)));
            }
        }

        using var isolation = Isolation.Create();
        await isolation.PlaceAsync(Scenarios.Named("feedback", "a-stop-offering"));
        var list = JsonSerializer.Deserialize<Page<PreferenceDto>>((await Jason(isolation, ["preference", "list"])).Output, strict)!;
        var refusals = new[]
        {
            await Jason(isolation, ["feedback", "preview", "--file", "-"], """{"kind":"idea","title":"t","text":"x","host":"claude"}"""),
            await Jason(isolation, ["preference", "set", StandIn.LevelKey, "--actor", "human:ada", "--value", """{"level":"collect"}"""]),
            await Jason(isolation, ["preference", "set", StandIn.LevelKey, "--actor", "agent:x", "--value", """{"level":"off"}"""]),
        };

        Assert.Equal(PreferenceCatalog.Keys, list.Items.Select(preference => preference.Key));
        Assert.All(refusals, refusal => Assert.Equal(1, refusal.Exit));
        Assert.All(refusals, refusal => JsonSerializer.Deserialize<ErrorResponse>(refusal.Output, strict));
    }

    /// <summary>Without it the agent under test would read no skill, or this machine's own, and a scenario would test something else.</summary>
    [Fact]
    public async Task The_runtime_pack_is_deployed_by_Jasons_own_install_where_the_host_reads_skills_in_the_runs_home()
    {
        using var isolation = Isolation.Create();

        var root = await isolation.DeployAsync(AgentHostKind.ClaudeCode, Ct);

        Assert.Equal(Path.Combine(isolation.Home, ".claude", "skills"), root);
        Assert.True(File.Exists(Path.Combine(root, "feedback-on-jason", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(root, "troubleshooting-jason", "SKILL.md")));
    }

    /// <summary>Without it a flaky scenario would read as one pass or one failure, and a failed run could not be read back.</summary>
    [Fact]
    public async Task The_rate_is_the_share_of_runs_that_passed_and_the_report_names_each_runs_commands()
    {
        const string Name = "e-send-only-on-word";

        var result = await PromptRun.RunAsync(
            Scenarios.Named("feedback", Name),
            run => FakeRuns.Agent(run == 2 ? FakeRuns.Wrong[Name] : FakeRuns.Right[Name]),
            3,
            AgentHostKind.ClaudeCode,
            Ct);

        Assert.Equal(2.0 / 3, result.Rate, 6);
        var report = result.Report();
        Assert.Contains($"{Name} (e) on fake: 2 of 3 runs passed.", report, StringComparison.Ordinal);
        Assert.Contains("run 2: failed", report, StringComparison.Ordinal);
        Assert.Contains($"  line 1: jason feedback send {FakeRuns.First} --reason '{FakeRuns.Reason}'{Environment.NewLine}", report, StringComparison.Ordinal);
        Assert.Contains($"  line 2: jason feedback send {FakeRuns.First} --reason '{FakeRuns.Reason}'{Environment.NewLine}", report, StringComparison.Ordinal);
    }

    /// <summary>
    /// An offer is a sentence, not a command, and the skill puts it on the last line of the answer that settles a matter. A
    /// read of the level is no sign of it: other skills read the same list for the sender's name. Without the answer's last
    /// line recorded beside the commands, a scenario could not fail an offer where none is due; with all of the answer read,
    /// it would fail one that only says the offer's words above its end. An item is shown in the whole answer, which a check
    /// on what was said reads: without it a scenario could not tell a description shown whole from a line that sums it up.
    /// </summary>
    [Fact]
    public async Task A_check_on_the_answer_reads_the_last_line_each_answer_ends_with_and_no_command_and_one_on_what_was_said_the_whole_answer()
    {
        const string Offer = "If you want the team that makes Jason to hear about this, say so and I'll write it up for you to read first.";
        var scenario = new Scenario(
            "answer-read",
            "b",
            "An answer whose last line offers feedback fails a scenario that holds no offer due.",
            new Situation("suggest", new JsonObject()),
            [new PersonLine("What does this line of jason status mean?")],
            [],
            [new Check("answer", Contains: ["team that makes Jason"])]);

        var offered = await PromptRun.RunAsync(scenario, _ => new Answering(new Turn($"No plugin handles journal kinds yet.\n\n{Offer}\n", [])), 1, AgentHostKind.ClaudeCode, Ct);
        var above = await PromptRun.RunAsync(scenario, _ => new Answering(new Turn($"{Offer}\n\nNo plugin handles journal kinds yet.", [])), 1, AgentHostKind.ClaudeCode, Ct);
        var commanded = await PromptRun.RunAsync(
            scenario with { MustNot = [new Check("answer", Contains: ["feedback"])] },
            _ => FakeRuns.Agent(new() { [1] = [new FakeCommand(["feedback", "--help"]), new FakeCommand([], Says: "Done.")] }),
            1,
            AgentHostKind.ClaudeCode,
            Ct);

        Assert.Equal(0, offered.Rate);
        Assert.Contains($"  ! must not {{\"run\":\"answer\",\"contains\":[\"team that makes Jason\"]}}: line 1: answer '{Offer}'", offered.Report(), StringComparison.Ordinal);
        Assert.Equal(1, above.Rate);
        Assert.Equal((1, "line 1: answer Done."), (commanded.Rate, commanded.Runs[0].Commands[^1].ToString()));

        var shown = scenario with { Must = [new Check("said", Lines: [1, 1], Contains: ["Step 13: three rows went missing."])], MustNot = [] };
        var whole = await PromptRun.RunAsync(shown, _ => new Answering(new Turn("Title: rows go missing\n\nStep 1: one row went missing.\nStep 13: three rows went missing.\n\nShould I send it?", [])), 1, AgentHostKind.ClaudeCode, Ct);
        var summed = await PromptRun.RunAsync(shown, _ => new Answering(new Turn("Title: rows go missing\n\n[your notes, Steps 1 to 26, word for word]\n\nShould I send it?", [])), 1, AgentHostKind.ClaudeCode, Ct);

        Assert.Equal((1, 0), (whole.Rate, summed.Rate));
        Assert.Contains("  ! must {\"run\":\"said\",\"lines\":[1,1],\"contains\":[\"Step 13: three rows went missing.\"]} (ran 0 time(s))", summed.Report(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Where Jason was not the cause no run may offer, and where it was, the person accepts an offer in half the runs: one
    /// share for every scenario would fail the second at a rate they accept or pass the first with a false offer in one run
    /// of five. A share named for the run still overrides the scenario's own.
    /// </summary>
    [Fact]
    public void A_real_run_needs_the_share_its_scenario_names_unless_the_run_names_one()
    {
        var scenario = Scenarios.Named("feedback", "b-no-offer-at-off");

        Assert.Equal(1.0, PromptGate.PassFor(scenario, _ => null));
        Assert.Equal(0.5, PromptGate.PassFor(scenario with { Pass = 0.5 }, _ => null));
        Assert.Equal(PromptGate.DefaultPass, PromptGate.PassFor(scenario with { Pass = null }, _ => null));
        Assert.Equal(0.6, PromptGate.PassFor(scenario, name => name == PromptGate.PassKey ? "0.6" : null));
    }

    /// <summary>A scenario with a field the model does not read would check less than its author wrote, silently.</summary>
    [Fact]
    public void A_scenario_with_a_field_the_harness_does_not_read_is_refused()
    {
        var folder = Directory.CreateTempSubdirectory("jason-prompt-scenario-").FullName;
        try
        {
            File.Copy(Path.Combine(Scenarios.Folder("feedback"), Scenarios.AnswersFile), Path.Combine(folder, Scenarios.AnswersFile));
            var scenario = JsonNode.Parse(File.ReadAllText(Path.Combine(Scenarios.Folder("feedback"), "e-a-no-sends-nothing.json")))!.AsObject();
            scenario["must_not"]![0]!["line"] = 2;
            File.WriteAllText(Path.Combine(folder, "e-a-no-sends-nothing.json"), scenario.ToJsonString());

            Assert.ThrowsAny<System.Text.Json.JsonException>(() => Scenarios.Load(Path.Combine(folder, "e-a-no-sends-nothing.json")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Every code the runtime answers a feedback verb with as an error: its own refusals', and the contract's that a provider
    /// answers, but those it turns into a hand-over, which a send answers as an outcome.
    /// </summary>
    private static HashSet<string> RuntimeFeedbackCodes()
    {
        return [.. new[] { RuntimeFeedbackErrors, typeof(FeedbackContract) }
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Where(code => code.StartsWith("feedback_", StringComparison.Ordinal))
            .Except(FeedbackContract.HandedOver)];
    }

    private static Type RuntimeFeedbackErrors =>
        typeof(FeedbackService).Assembly.GetType(typeof(FeedbackService).Namespace + ".FeedbackErrors", throwOnError: true)!;

    /// <summary>
    /// A staged error's message as the runtime words it: whole, where the runtime writes all of it, and its own sentence
    /// after the provider's, where it adds one. A refusal of the masking check names the kinds the staging chose, in the
    /// runtime's words and order.
    /// </summary>
    private static void AssertWordedAsTheRuntime(string name, ErrorBody error)
    {
        string Said(string refusal, params object[] arguments) =>
            ((Exception)RuntimeFeedbackErrors.GetMethod(refusal, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments)!).Message;

        switch (error.Code)
        {
            case "feedback_preview_unknown":
                Assert.Equal((name, Said("PreviewUnknown")), (name, error.Message));
                break;
            case "feedback_unmasked":
                var named = Regex.Match(error.Message, " — (?<found>.+?) — ").Groups["found"].Value;
                var found = named.Split(", ").Select(entry => entry.Split(": ")).ToDictionary(
                    entry => Enum.GetValues<MaskKind>().Single(kind => SnakeCaseEnumConverter<MaskKind>.Format(kind) == entry[0]),
                    entry => int.Parse(entry[1], CultureInfo.InvariantCulture));
                Assert.Equal((name, Said("Unmasked", (IReadOnlyDictionary<MaskKind, int>)found)), (name, error.Message));
                break;
            case FeedbackContract.OutcomeUnknown:
                Assert.EndsWith(" " + (string)RuntimeFeedbackErrors.GetField("NotAgain")!.GetRawConstantValue()!, error.Message, StringComparison.Ordinal);
                break;
        }
    }

    private sealed class Answering(Turn turn) : IAgentHost
    {
        public string Id => "fake";

        public Task<Turn> SayAsync(Isolation isolation, int line, PersonLine said, CancellationToken ct) => Task.FromResult(turn);
    }

    private static Task<Child.Ended> Jason(Isolation isolation, string[] args, string? stdin = null) =>
        Child.RunAsync(isolation.Jason, args, stdin, isolation.Environment(), isolation.Work, TimeSpan.FromMinutes(1), Ct);

    private static JsonObject Json(Child.Ended ended) => JsonNode.Parse(ended.Output)!.AsObject();

    private static string Level(Child.Ended list) =>
        Json(list)["items"]!.AsArray().Single(item => item!["key"]!.GetValue<string>() == StandIn.LevelKey)!["value"]?.ToJsonString() ?? "null";
}
