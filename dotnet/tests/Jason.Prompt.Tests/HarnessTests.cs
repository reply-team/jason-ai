using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Hosts;
using Jason.JasonCliStub;
using Jason.Prompt.Tests.Harness;

namespace Jason.Prompt.Tests;

/// <summary>The harness itself, with the fake agent: the stand-in's record and answers, the level it keeps, the isolation, and the rate.</summary>
public sealed class HarnessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Without it a judgement reads commands at the wrong line or without what they read, and an agent that put the item on
    /// standard input could not be told from one that put it nowhere; a scenario's second answer to a verb would never be
    /// given; and a preview naming a host Jason does not know would pass here and be refused by the real one.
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

        Assert.Equal(
            [
                (1, "feedback preview --file -", true),
                (2, $"feedback send {FakeRuns.First}", false),
                (2, $"feedback send {FakeRuns.Second}", false),
                (2, "campaign list", false),
            ],
            isolation.Record().Select(command => (command.Line, string.Join(' ', command.Args), command.Stdin is not null)));
        Assert.Contains("it just sits there", Json(preview)["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal((1, "feedback_preview_unknown"), (unknown.Exit, Json(unknown)["error"]!["code"]!.GetValue<string>()));
        Assert.Equal((0, "sent", FakeRuns.Second), (sent.Exit, Json(sent)["outcome"]!.GetValue<string>(), Json(sent)["mark"]!.GetValue<string>()));
        Assert.Equal((1, StandIn.NotInThisTest), (other.Exit, Json(other)["error"]!["code"]!.GetValue<string>()));

        var unknownHost = await Jason(isolation, ["feedback", "preview", "--file", "-"], """{"kind":"idea","title":"t","text":"x","host":"claude"}""");
        Assert.Equal(
            (1, "validation_failed", "host", "enum"),
            (unknownHost.Exit, Json(unknownHost)["error"]!["code"]!.GetValue<string>(), Json(unknownHost)["error"]!["details"]![0]!["field"]!.GetValue<string>(), Json(unknownHost)["error"]!["details"]![0]!["code"]!.GetValue<string>()));
        Assert.Equal(Enum.GetValues<AgentHostKind>().Select(AgentHosts.Word).Order(StringComparer.Ordinal), StandIn.Hosts.Order(StringComparer.Ordinal));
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
    /// <c>jason</c> before the stand-in, and the record would miss what it ran.
    /// </summary>
    [Fact]
    public async Task A_run_gets_its_own_folders_the_stand_in_first_on_its_path_and_no_other_variable_unless_named()
    {
        using var isolation = Isolation.Create();
        await isolation.PlaceAsync(Scenarios.Named("feedback", "a-stop-offering"));
        var name = "JASON_PROMPT_PROBE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(name, "carried");
        try
        {
            var plain = isolation.Environment();
            var named = isolation.Environment([name]);

            Assert.False(plain.ContainsKey(name));
            Assert.Equal("carried", named[name]);
            foreach (var key in new[] { "HOME", "USERPROFILE", "XDG_CONFIG_HOME", "APPDATA", "LOCALAPPDATA", "TMPDIR", "TEMP", "JASON_DATA_DIR" })
            {
                Assert.StartsWith(isolation.Root, plain[key], StringComparison.Ordinal);
            }

            Assert.Equal(isolation.Bin, plain["PATH"].Split(Path.PathSeparator)[0]);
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
        }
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
        Assert.Contains($"  line 1: jason feedback send {FakeRuns.First} --actor human:ada", report, StringComparison.Ordinal);
        Assert.Contains($"  line 2: jason feedback send {FakeRuns.First} --actor human:ada", report, StringComparison.Ordinal);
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

    private static Task<Child.Ended> Jason(Isolation isolation, string[] args, string? stdin = null) =>
        Child.RunAsync(isolation.Jason, args, stdin, isolation.Environment(), isolation.Work, TimeSpan.FromMinutes(1), Ct);

    private static JsonObject Json(Child.Ended ended) => JsonNode.Parse(ended.Output)!.AsObject();

    private static string Level(Child.Ended list) =>
        Json(list)["items"]!.AsArray().Single(item => item!["key"]!.GetValue<string>() == StandIn.LevelKey)!["value"]?.ToJsonString() ?? "null";
}
