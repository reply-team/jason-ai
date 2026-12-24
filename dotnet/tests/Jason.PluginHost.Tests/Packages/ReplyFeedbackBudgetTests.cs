using System.Globalization;
using System.Text.Json.Nodes;
using Jint;
using Jint.Runtime;

namespace Jason.PluginHost.Tests.Packages;

/// <summary>
/// How the Reply package spends the five minutes a feedback send is given, on a clock that moves only by what a call is
/// said to have taken. The plugin host's clock is the machine's and its calls are real processes, so the package's own
/// <c>feedback.send</c> is run here in an engine of its own, with a stand-in for the two host functions it calls:
/// <c>host.exec</c>, which records each call's argument vector and the time it was given, answers what the test scripted
/// and moves the clock by what that call is said to have taken, and <c>host.fail</c>, which hands back what it is given.
/// </summary>
public class ReplyFeedbackBudgetTests
{
    private const int Budget = 300000;

    private const string Now = "2026-12-03T10:00:00.000Z";

    private const string Help = """
        Usage: reply api [options] <path>

        Options:
          --method <verb>    HTTP method (default GET; POST when --body or --form is
                             given)
          --body <json>      JSON body: inline, @file, or - for stdin
          --form <field>     A multipart/form-data part: name=@path sends a file,
                             name=value a text (repeat for more) (default: [])
          --header <header>  Add a request header, 'Name: value' (repeat for more)
                             (default: [])
          -h, --help         display help for command
        """;

    /// <summary>The official Reply package as MSBuild links it next to these tests, the same files the release publishes.</summary>
    private static string PackageSource => Path.Combine(AppContext.BaseDirectory, "Fixtures", "packages", "reply");

    /// <summary>
    /// Catches a request given more than the minute it had before files went with an item, so one that hangs would now
    /// take five minutes to fail, a help call given the whole budget, and a file given less than what the request left: the
    /// help is given ten seconds, the request fifty-five, and each file all that is left but the five seconds kept to answer.
    /// And the help and the request given the host's whole default where the context carries no deadline, rather than their
    /// own caps.
    /// </summary>
    [Fact]
    public void The_request_is_given_a_minute_at_most_and_each_file_what_is_left()
    {
        var run = Send(2, Done(Help, 0), Done(Made, 50000), Done(Taken, 1000), Done(Taken, 0));
        var undated = Send(2, deadline: false, Done(Help, 0), Done(Made, 0), Done(Taken, 0), Done(Taken, 0));

        Assert.Equal([10000, 55000, 245000, 244000], run.Given);
        Assert.Equal(["attached", "attached"], run.Outcomes);
        Assert.Equal(
            ["api --help", "api /v3/support/jason-feedback", "api /v3/support/jason-feedback/FB-1/attachments", "api /v3/support/jason-feedback/FB-1/attachments"],
            run.Lines);
        Assert.Equal([10000, 55000, null, null], undated.Given);
    }

    /// <summary>
    /// Catches a request that hangs and is given the whole budget, and a file tried after the request's answer was lost:
    /// cut off at fifty-five seconds, the send fails as a lost answer of the raw call fails, and no file is tried. And a help
    /// that hangs read as an older CLI's: cut off at ten seconds, an item with files fails as one that may be sent again,
    /// and no request is made.
    /// </summary>
    [Fact]
    public void A_help_or_a_request_that_hangs_ends_in_its_time_and_no_file_is_tried()
    {
        var run = Send(1, Done(Help, 0), CutOff(55000));
        var slow = Send(1, CutOff(10000));

        Assert.Equal([10000, 55000], run.Given);
        Assert.Equal("feedback_outcome_unknown", run.Failed);
        Assert.Equal([10000], slow.Given);
        Assert.Equal("feedback_unavailable", slow.Failed);
    }

    /// <summary>
    /// Catches a file cut off by the deadline read as one that did not go, and a file tried in the five seconds kept to
    /// answer, where it would end unknown though it most likely never left: the file cut off may have been added and is
    /// unknown; the next is tried only where two seconds are left once those five are set aside, and otherwise is not tried
    /// and is not attached.
    /// </summary>
    [Fact]
    public void A_file_cut_off_is_unknown_and_one_left_too_little_time_is_not_tried()
    {
        var run = Send(3, Done(Help, 0), Done(Made, 10000), CutOff(285000));

        Assert.Equal([10000, 55000, 285000], run.Given);
        Assert.Equal(["unknown", "not_attached", "not_attached"], run.Outcomes);
    }

    private const string Made = """{"code":201,"data":{"id":"FB-1","status":"new","createdAt":"2026-12-03T10:00:01Z"}}""";

    private const string Taken = """{"code":201,"data":{"id":"att-1"}}""";

    private static JsonObject Done(string stdout, int takes) =>
        new() { ["answer"] = new JsonObject { ["exit_code"] = 0, ["stdout"] = stdout, ["stderr"] = string.Empty, ["timed_out"] = false }, ["takes"] = takes };

    private static JsonObject CutOff(int takes) =>
        new() { ["answer"] = new JsonObject { ["exit_code"] = -1, ["stdout"] = string.Empty, ["stderr"] = string.Empty, ["timed_out"] = true }, ["takes"] = takes };

    private static Run Send(int files, params JsonObject[] script) => Send(files, deadline: true, script);

    /// <summary>
    /// <c>feedback.send</c> of an item with <paramref name="files"/> files, through a CLI whose help lists both options, at
    /// <see cref="Now"/> with the whole budget left, each call answered and timed by the next of <paramref name="script"/>;
    /// without <paramref name="deadline"/>, by a context that carries none.
    /// </summary>
    private static Run Send(int files, bool deadline, params JsonObject[] script)
    {
        var clock = new MovingClock(DateTimeOffset.Parse(Now, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
        using var engine = new Engine(options =>
        {
            options.Strict(true);
            options.EnableModules(PackageSource);
            options.TimeSystem = clock;
        });
        engine.SetValue("advance", new Action<double>(clock.Advance));
        engine.Execute(
            $$"""
            var script = {{new JsonArray([.. script]).ToJsonString()}};
            var calls = [];
            var host = {
              exec: function (request) {
                var next = script.shift();
                calls.push({ args: request.args, timeout_ms: request.timeout_ms });
                advance(next.takes);
                return next.answer;
              },
              fail: function (failure) { return failure; }
            };
            """);
        engine.SetValue("feedback", engine.Modules.Import("./modules/feedback.js"));

        var input = new JsonObject
        {
            ["kind"] = "idea",
            ["title"] = "A dark theme",
            ["description"] = "A dark theme for the desktop.",
            ["idempotency_key"] = new string('a', 64),
            ["files"] = new JsonArray([.. Enumerable.Range(1, files).Select(n => (JsonNode)new JsonObject { ["path"] = $"/home/someone/file-{n}.log", ["name"] = $"file-{n}.log", ["size"] = 5 })]),
        };
        var context = new JsonObject
        {
            ["timeout_ms"] = Budget,
            ["binding"] = new JsonObject { ["profile"] = "work" },
            ["runtime_version"] = "0.53.0+abc",
        };
        if (deadline)
        {
            context["deadline"] = clock.GetUtcNow().AddMilliseconds(Budget).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        }
        var written = engine.Evaluate(
            $$"""
            (function () {
              var answered;
              try {
                answered = { result: feedback.feedbackSend({{input.ToJsonString()}}, {{context.ToJsonString()}}).result };
              } catch (failure) {
                answered = { failed: failure.code };
              }
              answered.calls = calls;
              return JSON.stringify(answered);
            })()
            """).AsString();

        var run = JsonNode.Parse(written)!.AsObject();
        var calls = run["calls"]!.AsArray();
        return new Run(
            [.. calls.Select(call => (int?)call!["timeout_ms"])],
            [.. calls.Select(call => string.Join(' ', call!["args"]!.AsArray().Select(word => (string)word!).SkipWhile(word => word != "api").Take(2)))],
            [.. run["result"]?["files"]?.AsArray().Select(file => (string)file!["outcome"]!) ?? []],
            (string?)run["failed"]);
    }

    private sealed record Run(int?[] Given, string[] Lines, string[] Outcomes, string? Failed);

    /// <summary>A clock that stands still but for what a call is said to have taken.</summary>
    private sealed class MovingClock(DateTimeOffset at) : DefaultTimeSystem(TimeZoneInfo.Utc, CultureInfo.InvariantCulture)
    {
        private DateTimeOffset _at = at;

        public override DateTimeOffset GetUtcNow() => _at;

        public void Advance(double milliseconds) => _at = _at.AddMilliseconds(milliseconds);
    }
}
