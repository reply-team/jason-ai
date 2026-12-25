using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Tests.Plugins.Invocation;

namespace Jason.Runtime.Tests.Plugins.Reply;

/// <summary>
/// <c>feedback.send</c> as the official package performs it: the CLI's raw call to Reply's route for a person's feedback,
/// the item on stdin, Reply's answers as the route publishes them, and every ending of the CLI's own, each in the feedback
/// contract's codes. Reply's refusals are staged as reply-cli prints them, <c>{code, data}</c>, from the route's published
/// shape, each for the one call line that names the route; the stand-in itself answers only the request Reply makes and a
/// field Reply refuses.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class ReplyFeedbackSendTests
{
    private const string Route = "/v3/support/jason-feedback";
    private const string Mark = "fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD";
    private const string Title = "A dark theme";
    private const string Description = "A dark theme for the desktop.\n\nJason 0.53.0 | linux-x64 | plugin reply 0.21.0";

    private static readonly FeedbackContract Contract = FeedbackCatalog.Find("feedback.send")!;

    /// <summary>The options of a <c>reply api --help</c> that sends a file by a <c>--file</c> of its own, which no release printed.</summary>
    private const string UnreleasedHelp = """
        Options:
          --method <verb>    HTTP method (default GET; POST when --body or --file is given)
          --body <json>      JSON body: inline, @file, or - for stdin
          --file <path>      Send a file as multipart/form-data, in one part named "file"
          --header <header>  Add a request header, 'Name: value' (repeat for more)
          -h, --help         display help for command
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Catches a send that reaches Reply any other way than the one raw call — another route or method, the item on the
    /// command line, a field added or left out —, whose answer is not read back as the request Reply made, a preview that
    /// calls Reply, or a repeat of the mark that calls it again; a send that does not first ask the CLI, once, what its raw
    /// call carries; and one that sends a key to a CLI whose help lists no <c>--header</c>, which would refuse the call.
    /// </summary>
    [Fact]
    public async Task A_person_s_send_is_one_raw_call_with_the_item_on_stdin_and_answers_the_request_reply_made()
    {
        using var account = new ReplyAccount();
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);
        await api.PostOkAsync<RoutesDto>(Operations.RouteSet, new { scope = "global", plugin = ReplyPlugins.PluginId, binding = new { profile = account.Profile } }, Ct);

        var preview = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "idea", title = Title, text = "A dark theme for the desktop." }, Ct);
        Assert.Empty(account.Calls);
        var sent = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = new { type = "human", id = "quillon" } }, Ct);
        var again = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = new { type = "human", id = "quillon" } }, Ct);

        Assert.Equal(FeedbackOutcome.Sent, sent.Outcome);
        Assert.Equal(("FB-1", "new"), (sent.Request!.Id, sent.Request.Status));
        Assert.Equal(sent.Request, again.Request);
        Assert.Equal(2, account.Calls.Count);
        Assert.Equal(["--json", "-q", "--profile", account.Profile, "api", "--help"], account.Calls[0].Args);
        var call = account.Calls[1];
        Assert.Equal(["--json", "-q", "--profile", account.Profile, "api", Route, "--method", "POST", "--body", "-"], call.Args);
        Assert.True(
            JsonNode.DeepEquals(new JsonObject { ["kind"] = "idea", ["title"] = preview.Title, ["description"] = preview.Description }, JsonNode.Parse(call.Body!)),
            $"The item went as {call.Body}.");
        Assert.Equal("jason-harness/" + JasonVersion.Current.Split('+')[0], call.Environment["REPLY_CLIENT"]);
        Assert.Equal(preview.Description, (string?)Assert.Single(account.Feedback)!["description"]);
    }

    /// <summary>
    /// Catches a key that is not the digest of what goes — the mark, which differs for every preview, so a repeat of the
    /// same item would make a second request — or that does not go where the CLI sends a header: two previews of one item
    /// go under one key, and Reply answers the second with the first's request; another item goes under another.
    /// </summary>
    [Fact]
    public async Task Where_the_cli_sends_a_header_the_same_item_goes_under_one_key_and_reply_makes_one_request()
    {
        using var account = new ReplyAccount().WithFormAndHeader();
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);
        await api.PostOkAsync<RoutesDto>(Operations.RouteSet, new { scope = "global", plugin = ReplyPlugins.PluginId, binding = new { profile = account.Profile } }, Ct);
        var actor = new { type = "human", id = "quillon" };

        var first = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "idea", title = Title, text = "A dark theme for the desktop." }, Ct);
        var second = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "idea", title = Title, text = "A dark theme for the desktop." }, Ct);
        var other = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "idea", title = "A light theme", text = "A light theme too." }, Ct);
        var sent = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = first.Mark, actor }, Ct);
        var repeated = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = second.Mark, actor }, Ct);
        var another = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = other.Mark, actor }, Ct);

        Assert.NotEqual(first.Mark, second.Mark);
        Assert.Equal(("FB-1", "FB-1", "FB-2"), (sent.Request!.Id, repeated.Request!.Id, another.Request!.Id));
        Assert.Equal(2, account.Feedback.Count);
        var keys = account.Calls.Where(call => call.Args.Contains(Route)).Select(call => call.Option("--header")).ToList();
        Assert.Equal([Key(first), Key(first), Key(other)], keys);
        Assert.Equal(3, account.Calls.Count(call => call.Args.Contains("--help")));

        static string Key(FeedbackPreviewDto preview) =>
            "Idempotency-Key: " + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(preview.Kind + "\n" + preview.Title + "\n" + preview.Description)));
    }

    /// <summary>
    /// Catches files sent otherwise than after the request, one call a file, in order, by the path given: a file before the
    /// request, two in one call, a file's call that stops the files after it, a file tried again, a request made again for a
    /// file that did not go, or an end of a file's call read otherwise than the table says. And a file's call that is not
    /// the CLI's form option as Reply's route reads it, <c>--form file=@&lt;path&gt;</c> in one argument with the path as
    /// given: another option, a part of another name, two arguments, or a path quoted, escaped or cut at a space, a
    /// <c>;</c> or an <c>=</c>, which curl's own form syntax would read as a part's attributes.
    /// </summary>
    [Fact]
    public async Task Each_file_goes_after_the_request_in_order_one_call_a_file_and_none_twice()
    {
        using var account = new ReplyAccount().WithFormAndHeader();
        var log = account.FileOf("campaign log;type=text.log", 5);
        var shot = account.FileOf("screen.png", 7);
        var trace = account.FileOf("trace.zip", 3);
        account.Prints("api", 1, Printed(413, "null"), match: "file=@" + shot).LosesTheOutcome("api", match: "file=@" + trace);
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);

        var made = Made(await SendAsync(api, Input(files: [log, shot, trace]), Ct));

        Assert.Equal(
            [(log, "attached"), (shot, "not_attached"), (trace, "unknown")],
            made["files"]!.AsArray().Select(file => ((string)file!["path"]!, (string)file["outcome"]!)));
        Assert.Equal(
            ["api --help", "api " + Route, $"api {Route}/FB-1/attachments", $"api {Route}/FB-1/attachments", $"api {Route}/FB-1/attachments"],
            account.Calls.Select(call => call.Line));
        Assert.Equal(
            new[] { log, shot, trace }.Select(path => new[] { "--json", "-q", "api", $"{Route}/FB-1/attachments", "--method", "POST", "--form", "file=@" + path }),
            account.Calls.Skip(2).Select(call => call.Args.ToArray()));
        Assert.Equal(["campaign log;type=text.log", "trace.zip"], Assert.Single(account.Feedback)!["files"]!.AsArray().Select(file => (string?)file!["name"]));
    }

    /// <summary>
    /// Catches an answer of Reply's attachments route, or an ending of the CLI's own on a file's call, read otherwise than
    /// the route's shape and the CLI's exits give it: a file Reply refused or never took read as one that may have gone, or
    /// one that may have gone read as one that did not, and either failing the send whose request was made.
    /// </summary>
    [Theory]
    [InlineData("201", """{"id":"att-1"}""", "attached")]
    [InlineData("400", """{"title":"Bad Request","status":400,"errors":[{"pointer":"/file","detail":"The file is empty."}]}""", "not_attached")]
    [InlineData("401", """{"status":401,"code":"USER_NOT_FOUND"}""", "not_attached")]
    [InlineData("403", """{"status":403,"code":"SUBSCRIPTION_INACTIVE"}""", "not_attached")]
    [InlineData("404", """{"status":404,"code":"jasonFeedback.notFound"}""", "not_attached")]
    [InlineData("409", """{"status":409,"code":"jasonFeedback.alreadyDone"}""", "not_attached")]
    [InlineData("409", """{"status":409,"code":"jasonFeedback.fileLimitReached"}""", "not_attached")]
    [InlineData("413", "null", "not_attached")]
    [InlineData("429", """{"status":429,"code":"jasonFeedback.throttled","retryAfterSeconds":30}""", "not_attached")]
    [InlineData("500", """{"status":500,"code":"jasonFeedback.unknown"}""", "not_attached")]
    [InlineData("503", """{"status":503,"code":"jasonFeedback.unavailable"}""", "unknown")]
    [InlineData("502", "null", "unknown")]
    [InlineData("lost", "", "unknown")]
    [InlineData("usage", "", "not_attached")]
    [InlineData("network", "", "not_attached")]
    [InlineData("unread", "", "unknown")]
    public async Task Each_end_of_a_file_s_call_is_what_became_of_the_file(string ending, string body, string outcome)
    {
        using var account = new ReplyAccount().WithFormAndHeader();
        var file = account.FileOf("screen.png", 7);
        var part = "file=@" + file;
        _ = ending switch
        {
            "lost" => account.LosesTheOutcome("api", match: part),
            "usage" => account.Refuses("api", "usage.api", exitCode: 2, match: part),
            "network" => account.Refuses("api", "network", match: part),
            "unread" => account.Prints("api", 0, "half an answer", match: part),
            _ => account.Prints("api", ending.StartsWith('2') ? 0 : 1, Printed(int.Parse(ending, CultureInfo.InvariantCulture), body), match: part),
        };
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);

        var made = Made(await SendAsync(api, Input(files: [file]), Ct));

        Assert.Equal(outcome, (string?)Assert.Single(made["files"]!.AsArray())!["outcome"]);
        Assert.Equal("FB-1", (string?)made["id"]);
        Assert.Single(account.Feedback);
    }

    /// <summary>
    /// Catches an item with files sent through a CLI whose raw call sends no file, or whose help did not say what it sends:
    /// the request made and its files lost without a word, or the send refused only after the request was made. It is
    /// refused before anything goes: a CLI whose help lists no file in its own code, saying how the CLI is updated; one whose
    /// help exited otherwise than with 0, or printed nothing, as a provider that did not answer, to be tried again, and
    /// never sending the person to update a CLI that may be current. And a CLI whose help lists a <c>--file</c> option, which
    /// no released CLI ever had, read as one that sends a file: the CLI sends a file by <c>--form</c> alone, and no second
    /// way is kept.
    /// </summary>
    [Theory]
    [InlineData("older", "feedback_files_unsupported", "`npm install -g reply-cli`")]
    [InlineData("unreleased", "feedback_files_unsupported", "`npm install -g reply-cli`")]
    [InlineData("failed", "feedback_unavailable", "did not answer")]
    [InlineData("silent", "feedback_unavailable", "did not answer")]
    public async Task An_item_with_files_is_refused_before_anything_goes_by_a_cli_that_sends_none_or_does_not_say(string help, string code, string said)
    {
        using var account = help switch
        {
            "older" => new ReplyAccount(),
            "unreleased" => new ReplyAccount().WithFormAndHeader().Prints("api", 0, UnreleasedHelp, match: "--help"),
            "failed" => new ReplyAccount().WithFormAndHeader().Prints("api", 1, string.Empty, "error: something went wrong", match: "--help"),
            _ => new ReplyAccount().WithFormAndHeader().Prints("api", 0, string.Empty, match: "--help"),
        };
        var file = account.FileOf("screen.png", 7);
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);

        var failed = Failure(await SendAsync(api, Input(files: [file]), Ct));

        Assert.Equal(code, failed.Code);
        Assert.Contains(said, failed.Message, StringComparison.Ordinal);
        Assert.Equal(help is "older" or "unreleased", failed.Message.Contains("npm install", StringComparison.Ordinal));
        Assert.Equal(["api --help"], account.Calls.Select(call => call.Line));
        Assert.Empty(account.Feedback);
    }

    /// <summary>
    /// Catches an answer of Reply's read otherwise than the route publishes it — a refusal of the person read as one to
    /// try again, a limit read without its wait, a request Reply could not confirm read as one it never made, Reply's code
    /// for a request it never made read so at a status other than the 500 it comes with, a call still
    /// running under the item's key read as a failure, a key Reply holds as unconfirmed read as one free to send again —, a
    /// wait Reply named that does not reach the runtime, and a sentence that says the item is not sent again, which the
    /// runtime does not keep: it keeps only the mark from going again, and says what a new preview may do. And catches a
    /// sentence the runtime adds of its own said here too, so that a person reads it twice — when the next may go, from the
    /// wait Reply named, and that the provider's email says whether a request arrived —, and a sign-in remedy that explains
    /// Windows PowerShell's execution policy to every reader, though the package cannot tell the platform it runs on.
    /// </summary>
    [Theory]
    [InlineData(400, """{"title":"Bad Request","status":400,"errors":[{"pointer":"/description","detail":"Description is too long."}]}""", "feedback_invalid", null)]
    [InlineData(403, """{"status":403,"code":"SUBSCRIPTION_INACTIVE","detail":"Your Reply subscription is not active."}""", "feedback_refused", null)]
    [InlineData(403, """{"status":403,"code":"ACCOUNT_INACTIVE"}""", "feedback_refused", null)]
    [InlineData(403, """{"status":403,"code":"TEAM_REQUIRED","teams":[]}""", "feedback_unauthorized", null)]
    [InlineData(401, """{"status":401,"code":"USER_NOT_FOUND"}""", "feedback_unauthorized", null)]
    [InlineData(404, "null", "feedback_failed", null)]
    [InlineData(409, """{"status":409,"code":"jasonFeedback.accountUnresolved"}""", "feedback_requester_unresolved", null)]
    [InlineData(409, """{"status":409,"code":"idempotency.idempotencyKeyInUse"}""", "feedback_busy", null)]
    [InlineData(409, """{"status":409,"code":"idempotency.idempotencyKeyOutcomeUnknown"}""", "feedback_outcome_unknown", null)]
    [InlineData(409, """{"status":409,"code":"idempotency.idempotencyKeyReused"}""", "feedback_failed", null)]
    [InlineData(429, """{"status":429,"code":"jasonFeedback.dailyLimitReached","retryAfterSeconds":3600}""", "feedback_limit_reached", 3600)]
    [InlineData(429, """{"status":429,"code":"jasonFeedback.throttled","retryAfterSeconds":30}""", "feedback_busy", 30)]
    [InlineData(429, "null", "feedback_busy", null)]
    [InlineData(500, """{"status":500,"code":"jasonFeedback.unknown"}""", "feedback_failed", null)]
    [InlineData(503, """{"status":503,"code":"jasonFeedback.unknown"}""", "feedback_outcome_unknown", null)]
    [InlineData(400, """{"status":400,"code":"jasonFeedback.unknown"}""", "feedback_invalid", null)]
    [InlineData(503, """{"status":503,"code":"jasonFeedback.unavailable"}""", "feedback_outcome_unknown", null)]
    [InlineData(502, "null", "feedback_outcome_unknown", null)]
    public async Task Each_answer_of_reply_s_ends_in_the_code_the_route_s_shape_gives_it(int status, string body, string code, int? wait)
    {
        using var account = new ReplyAccount().Prints("api", 1, Printed(status, body), match: Route);
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);

        var failed = Failure(await SendAsync(api, Input(), Ct));

        Assert.Equal(code, failed.Code);
        Assert.Equal(wait, failed.Details?[FeedbackContract.RetryAfterSeconds]?.GetValue<int>());
        foreach (var word in new[] { "is not sent again", "The next may go", "email", "execution policy" })
        {
            Assert.DoesNotContain(word, failed.Message, StringComparison.Ordinal);
        }

        Assert.Single(account.Calls, call => call.Args.Contains(Route));
    }

    /// <summary>
    /// Catches a refusal of a field that does not say which, or says it in Reply's own sentence, which may quote what the
    /// person wrote: the field is named, and nothing of Reply's sentence or of the item travels with it.
    /// </summary>
    [Fact]
    public async Task A_field_reply_refuses_is_said_by_its_name_alone()
    {
        using var account = new ReplyAccount();
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);

        var failed = Failure(await SendAsync(api, Input(title: "Two\nlines"), Ct));

        Assert.Equal("feedback_invalid", failed.Code);
        Assert.StartsWith("Reply refused the item's title. ", failed.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Two", failed.Message + failed.Details?.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("one line", failed.Message, StringComparison.Ordinal);
        Assert.Empty(account.Feedback);
    }

    /// <summary>
    /// Catches an ending of the CLI's own read as if Reply had answered: a request that may have been made read as one to
    /// make again, a Reply never reached read as a refusal, and a profile nobody signed in read as anything but that.
    /// </summary>
    [Theory]
    [InlineData("lost", "feedback_outcome_unknown", 1)]
    [InlineData("network", "feedback_unavailable", 0)]
    [InlineData("signed_out", "feedback_unauthorized", 0)]
    [InlineData("usage", "feedback_failed", 0)]
    public async Task Each_ending_of_the_cli_s_own_ends_in_the_code_that_says_whether_a_request_was_made(string ending, string code, int made)
    {
        using var account = new ReplyAccount();
        _ = ending switch
        {
            "lost" => account.LosesTheOutcome("api", match: Route),
            "network" => account.Refuses("api", "network", match: Route),
            "usage" => account.Prints("api", 2, string.Empty, "error: unknown option '--header'", match: Route),
            _ => account,
        };
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);

        var binding = ending == "signed_out" ? new JsonObject { ["profile"] = "nobody-signed-in" } : null;
        var failed = Failure(await SendAsync(api, Input(), Ct, binding));

        Assert.Equal(code, failed.Code);
        Assert.Equal(made, account.Feedback.Count);
    }

    /// <summary>
    /// Catches an answer that Reply made the request read in Reply's words rather than the contract's, a word of Reply's
    /// this version does not know refused rather than said as <c>unknown</c>, a body that names no request read as one, a
    /// request's id or moment read for a shape of its own rather than handed on as Reply gave them — the moment with any
    /// number of digits of a second, or none —, a package that writes the item where its invocation's log keeps what it
    /// ran, and a body that names no request said as an item that is not sent again, which the runtime does not keep, or
    /// with the provider's email, which the runtime says.
    /// </summary>
    [Theory]
    [InlineData("""{"id":"FB-7","kind":"idea","title":"A dark theme","status":"needsResponse","createdAt":"2026-12-02T10:00:00Z"}""", "needs_response")]
    [InlineData("""{"id":"FB-7","kind":"idea","title":"A dark theme","status":"inProgress","createdAt":"2026-12-02T10:00:00.123+00:00"}""", "in_progress")]
    [InlineData("""{"id":"HELPDESK2-41807","kind":"idea","title":"A dark theme","status":"done","createdAt":"2026-12-02T10:00:00.1234567Z"}""", "done")]
    [InlineData("""{"id":"FB-7","kind":"idea","title":"A dark theme","status":"waitingForSupport","createdAt":"2026-12-02T10:00:00Z"}""", "unknown")]
    [InlineData("""{"kind":"idea","title":"A dark theme","status":"new"}""", null)]
    public async Task Reply_s_answer_that_it_made_the_request_is_read_in_the_contract_s_words_or_not_at_all(string body, string? status)
    {
        using var account = new ReplyAccount().Prints("api", 0, Printed(201, body), match: Route);
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct);

        var result = await SendAsync(api, Input(), Ct);

        if (status is null)
        {
            Assert.Equal("feedback_outcome_unknown", Failure(result).Code);
            Assert.DoesNotContain("is not sent again", Failure(result).Message, StringComparison.Ordinal);
            Assert.DoesNotContain("email", Failure(result).Message, StringComparison.Ordinal);
            return;
        }

        var made = Made(result);
        var answered = JsonNode.Parse(body)!;
        Assert.Equal(((string?)answered["id"], status, (string?)answered["createdAt"]), ((string?)made["id"], (string?)made["status"], (string?)made["created_at"]));
        var log = Stderr(result);
        Assert.Contains(Route, log, StringComparison.Ordinal);
        Assert.DoesNotContain(Title, log, StringComparison.Ordinal);
        Assert.DoesNotContain("A dark theme for the desktop", log, StringComparison.Ordinal);
    }

    private static JsonObject Input(string title = Title, string[]? files = null)
    {
        var input = new JsonObject
        {
            ["kind"] = "idea",
            ["title"] = title,
            ["description"] = Description,
            ["idempotency_key"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("idea\n" + title + "\n" + Description))),
        };
        if (files is not null)
        {
            input["files"] = new JsonArray([.. files.Select(path => (JsonNode)new JsonObject { ["path"] = path, ["name"] = Path.GetFileName(path), ["size"] = new FileInfo(path).Length })]);
        }

        return input;
    }

    /// <summary>What reply-cli prints for an answer of Reply's to the raw call: its status and its body.</summary>
    private static string Printed(int status, string body) =>
        new JsonObject { ["code"] = status, ["data"] = JsonNode.Parse(body) }.ToJsonString();

    private static async Task<PluginInvocationResult> SendAsync(RuntimeApiFixture api, JsonObject input, CancellationToken kill, JsonObject? binding = null)
    {
        // The input is what the contract says it is before anything runs.
        Assert.Empty(Contract.CheckInput(input));
        return await PluginInvokerTests.InvokeAsync(
            api,
            new PluginInvocationRequest(
                ReplyPlugins.PluginId,
                Contract.Id,
                input,
                binding,
                Mark,
                Timeout: TimeSpan.FromMilliseconds(Contract.TimeoutMs),
                Purpose: InvocationPurpose.Feedback),
            kill);
    }

    /// <summary>The request the package answered, held to the contract's output and carrying no pins.</summary>
    private static JsonObject Made(PluginInvocationResult result)
    {
        var succeeded = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome);
        Assert.Empty(Contract.CheckResult(succeeded.Result));
        Assert.Null(succeeded.ExternalIds);
        return succeeded.Result!.AsObject();
    }

    /// <summary>The failure the package declared, in a code the contract publishes, in its class, and pinning nothing.</summary>
    private static OutcomeError Failure(PluginInvocationResult result)
    {
        var failed = Assert.IsType<InvocationOutcome.Failed>(result.Outcome).Error;
        var declared = Assert.Single(Contract.FailureCodes, declared => declared.Code == failed.Code);
        Assert.Equal(declared.Class, failed.Class);
        Assert.Null(failed.ExternalIds);
        return failed;
    }

    /// <summary>The invocation's whole stderr: the host's lines, every command line it ran among them, and the package's.</summary>
    private static string Stderr(PluginInvocationResult result)
    {
        var log = Path.Combine(result.Launch!.WorkDir, "stderr.log");
        return File.Exists(log) ? File.ReadAllText(log) : string.Empty;
    }
}
