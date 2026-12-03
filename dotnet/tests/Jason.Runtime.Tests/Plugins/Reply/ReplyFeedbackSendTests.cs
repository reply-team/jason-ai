using System.Globalization;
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

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Catches a send that reaches Reply any other way than the one raw call — another route or method, the item or its key
    /// on the command line, a field added or left out —, whose answer is not read back as the request Reply made, a preview
    /// that calls Reply, or a repeat of the mark that calls it again.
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
        var call = Assert.Single(account.Calls);
        Assert.Equal(["--json", "-q", "--profile", account.Profile, "api", Route, "--method", "POST", "--body", "-"], call.Args);
        Assert.True(
            JsonNode.DeepEquals(new JsonObject { ["kind"] = "idea", ["title"] = preview.Title, ["description"] = preview.Description }, JsonNode.Parse(call.Body!)),
            $"The item went as {call.Body}.");
        Assert.Equal("jason-harness/" + JasonVersion.Current.Split('+')[0], call.Environment["REPLY_CLIENT"]);
        Assert.Equal(preview.Description, (string?)Assert.Single(account.Feedback)!["description"]);
    }

    /// <summary>
    /// Catches an answer of Reply's read otherwise than the route publishes it — a refusal of the person read as one to
    /// try again, a limit read without its wait, a request Reply could not confirm read as one it never made, a call still
    /// running under the item's key read as a failure, a key Reply holds as unconfirmed read as one free to send again — and
    /// a wait Reply named that does not reach the runtime.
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
        Assert.Single(account.Calls);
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
    /// number of digits of a second, or none —, and a package that writes the item where its invocation's log keeps what it
    /// ran.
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

    private static JsonObject Input(string title = Title) => new()
    {
        ["kind"] = "idea",
        ["title"] = title,
        ["description"] = Description,
        ["idempotency_key"] = Mark,
    };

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
