using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Discovery;
using Jason.Contracts.Notifications;
using Jason.Contracts.Plugins;
using Jason.Runtime.Notifications;
using Jason.Runtime.Notifications.Plugins;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Documentation;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Plugins.Invocation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Tests.Notifications;

/// <summary>
/// The Discord plugin, through the real plugin host, against a stand-in for Discord's Execute Webhook on the loopback
/// interface. The package is copied and the manifest's one host and the one base-URL constant of <c>main.js</c> are
/// replaced by the stand-in's, which is an edit of the package and so a package of a different identity; the digest test
/// reads the shipped directory. Every answer the stand-in gives is shaped from Discord's published reference, and each
/// names its page; no exchange was recorded from the real service. The webhook ids and tokens here are made up.
/// </summary>
public sealed class DiscordPackageTests
{
    private const string Id = "discord";
    private const string TokenVariable = "DISCORD_WEBHOOK_TOKEN";
    private const string IdVariable = "DISCORD_WEBHOOK_ID";

    // Sixty-eight characters of the webhook token's alphabet, long enough to be found if they leaked anywhere.
    private const string ConfigToken = "made-up-config-token_0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJ";
    private const string EnvToken = "made-up-env-token_0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLM";
    private const string Webhook = "1301234567890123456";
    private const string OtherWebhook = "1309999999999999999";
    private const string OtherToken = "made-up-sales-token_0123456789abcdefghijklmnopqrstuvwxyzABCDEFGH";

    // The pages every exchange below is shaped from.
    private const string ExecuteWebhook = "https://docs.discord.com/developers/resources/webhook#execute-webhook";
    private const string MessageObject = "https://docs.discord.com/developers/resources/message#message-object";
    private const string HttpCodes = "https://docs.discord.com/developers/topics/opcodes-and-status-codes#http-http-response-codes";
    private const string JsonCodes = "https://docs.discord.com/developers/topics/opcodes-and-status-codes#json-json-error-codes";
    private const string ErrorBody = "https://docs.discord.com/developers/topics/opcodes-and-status-codes#json-example-json-error-response";
    private const string RateLimited = "https://docs.discord.com/developers/topics/rate-limits#exceeding-a-rate-limit";

    /// <summary>
    /// What Execute Webhook answers with <c>wait=true</c>: "the created message body", a message object, whose <c>id</c> is
    /// a snowflake in a string (<see cref="ExecuteWebhook"/>, <see cref="MessageObject"/>).
    /// </summary>
    private const string Answered = """
        {"id":"1312345678901234567","type":0,"content":"3 approvals and 1 question are waiting in Jason.","channel_id":"1309876543210987654",
         "author":{"bot":true,"id":"1301234567890123456","username":"Jason","avatar":null,"discriminator":"0000"},
         "attachments":[],"embeds":[],"mentions":[],"mention_roles":[],"pinned":false,"mention_everyone":false,"tts":false,
         "timestamp":"2026-12-20T10:00:00.000000+00:00","edited_timestamp":null,"flags":0,"components":[],"webhook_id":"1301234567890123456"}
        """;

    /// <summary>The user rate limit's answer, verbatim from the example on <see cref="RateLimited"/>.</summary>
    private const string UserLimited = """{"message":"You are being rate limited.","retry_after":64.57,"global":false}""";

    /// <summary>The shared resource limit's answer, from the same page.</summary>
    private const string ResourceLimited = """{"message":"The resource is being rate limited.","retry_after":1336.57,"global":false}""";

    /// <summary>The global limit's answer, from the same page.</summary>
    private const string GlobalLimited = """{"message":"You are being rate limited.","retry_after":64.57,"global":true}""";

    private static readonly NotificationMessage Message = NotificationComposer.Compose(3, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    /// <summary>
    /// The package copied into a data directory with its host and base URL replaced, granted that host and both
    /// variables, and given what <paramref name="config"/> holds under <c>Plugins:Config:discord</c>, as a settings file
    /// holds it.
    /// </summary>
    private static void Install(JasonPaths paths, string? host, JsonObject? config = null)
    {
        var root = paths.PluginPackageDirectory(Id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        if (host is null)
        {
            return;
        }

        Edit(Path.Combine(root, "plugin.yaml"), "hosts: [discord.com]", $"hosts: [{host}]");
        Edit(Path.Combine(root, "main.js"), "const BASE = \"https://discord.com/api/v10/webhooks/\";", $"const BASE = \"http://{host}/api/v10/webhooks/\";");
        TestPlugins.Grant(paths, Id, http: [host], env: [IdVariable, TokenVariable]);

        if (config is not null)
        {
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Plugins"]!["Config"] = new JsonObject { [Id] = config };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString());
        }
    }

    /// <summary>What a person writes under <c>Plugins:Config:discord</c> for the default destination: the webhook's id and its token.</summary>
    private static JsonObject Config(string? token, string? webhook = Webhook)
    {
        var config = new JsonObject();
        if (webhook is not null)
        {
            config["webhook_id"] = webhook;
        }

        if (token is not null)
        {
            config["token"] = token;
        }

        return config;
    }

    private static void Edit(string file, string from, string to)
    {
        var text = File.ReadAllText(file);
        var edited = text.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(text, edited);
        File.WriteAllText(file, edited);
    }

    private static PluginNotificationChannel Channel(RuntimeApiFixture api, JsonObject binding) =>
        new(Id, new NotificationPluginEntry { Binding = binding }, api.Resolve<PluginRegistry>(), api.Resolve<IServiceScopeFactory>());

    /// <summary>The binding a person writes for the default destination: none.</summary>
    private static JsonObject NoBinding() => [];

    /// <summary>Everything the invocations wrote in their own directories.</summary>
    private static string InvocationFiles(RuntimeApiFixture api)
    {
        var work = api.Resolve<JasonPaths>().PluginWorkDirectory;
        return Directory.Exists(work)
            ? string.Concat(Directory.EnumerateFiles(work, "*", SearchOption.AllDirectories).Select(Jason.Runtime.Tests.Integration.FakeHostRuntime.ReadShared))
            : string.Empty;
    }

    /// <summary>
    /// Delivers once to a stand-in answering as given, with the id and the token in the places the test says; the
    /// stand-in and the runtime are returned with the outcome.
    /// </summary>
    private static async Task<(ChannelOutcome Outcome, LoopbackNtfy Server, RuntimeApiFixture Api)> DeliverAsync(
        int status,
        string body,
        string? configToken,
        string? envToken,
        string? webhook = Webhook,
        string? envWebhook = null,
        JsonObject? config = null,
        JsonObject? binding = null)
    {
        var server = new LoopbackNtfy { Status = status, Body = body };
        var previousToken = Environment.GetEnvironmentVariable(TokenVariable);
        var previousId = Environment.GetEnvironmentVariable(IdVariable);
        Environment.SetEnvironmentVariable(TokenVariable, envToken);
        Environment.SetEnvironmentVariable(IdVariable, envWebhook);
        try
        {
            var api = await PluginInvokerTests.StartAsync(paths => Install(paths, server.HostKey, config ?? Config(configToken, webhook)));
            var outcome = await Channel(api, binding ?? NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct);
            return (outcome, server, api);
        }
        catch
        {
            server.Dispose();
            throw;
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, previousToken);
            Environment.SetEnvironmentVariable(IdVariable, previousId);
        }
    }

    /// <summary>
    /// Execute Webhook is <c>POST /webhooks/{webhook.id}/{webhook.token}</c>, and <c>wait=true</c> asks for "the created
    /// message body" (<see cref="ExecuteWebhook"/>). The pointer travels as <c>content</c>, with no mention parsed from it,
    /// and the token only in the path, where the host masks it.
    /// </summary>
    [Fact]
    public async Task It_executes_the_webhook_with_the_pointer_as_its_content_and_the_token_in_the_path_only()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, ConfigToken, null);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Delivered, "1312345678901234567"), (outcome.Result, outcome.Receipt));
            var request = Assert.Single(server.Requests);
            Assert.Equal(("POST", $"/api/v10/webhooks/{Webhook}/{ConfigToken}", "?wait=true"), (request.Method, request.Path, request.Query));
            Assert.StartsWith("application/json", request.Headers["Content-Type"], StringComparison.Ordinal);
            Assert.False(request.Headers.ContainsKey("Authorization"));
            // "HTTP clients must provide a valid User Agent": DiscordBot ($url, $versionNumber) (docs.discord.com, "HTTP API").
            Assert.Equal("DiscordBot (https://github.com/reply-team/jason-ai, 1.1.0)", request.Headers["User-Agent"]);
            var body = JsonNode.Parse(request.Body)!.AsObject();
            Assert.Equal(["content", "allowed_mentions"], body.Select(pair => pair.Key));
            Assert.Equal(Message.Text, body["content"]!.GetValue<string>());
            Assert.Equal("""{"parse":[]}""", body["allowed_mentions"]!.ToJsonString());
            Assert.DoesNotContain(ConfigToken, request.Body, StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigToken, outcome.ToString(), StringComparison.Ordinal);
            // The positive control: the host's own line about the call is in the files, with the id and the token both masked in the path, being values of Plugins:Config.
            var written = InvocationFiles(api);
            Assert.Contains("\"path\":\"/api/v10/webhooks/[redacted]/[redacted]\"", written, StringComparison.Ordinal);
            Assert.DoesNotContain(Webhook, written, StringComparison.Ordinal);
            Assert.DoesNotContain("made-up-config-token", written, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Each answer as the reference documents it: the HTTP response codes (<see cref="HttpCodes"/>), the error body of a
    /// message and a code (<see cref="ErrorBody"/>, <see cref="JsonCodes"/>), and a 429 by its three examples
    /// (<see cref="RateLimited"/>). The status decides; Discord's code is only said in the detail.
    /// </summary>
    public static TheoryData<int, string, ChannelResult, string?, FailureClass?> DocumentedAnswers() => new()
    {
        // 200 (OK), with wait=true the created message (execute-webhook).
        { 200, Answered, ChannelResult.Delivered, null, null },
        // 204 (NO CONTENT): "Returns a message or 204 No Content depending on the wait query parameter" (execute-webhook).
        { 204, "", ChannelResult.Delivered, null, null },
        // 401 (UNAUTHORIZED) with 50027 "Invalid webhook token provided" (json-json-error-codes).
        { 401, """{"message":"Invalid Webhook Token","code":50027}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 403 (FORBIDDEN): the token "did not have permission to the resource" (http-http-response-codes).
        { 403, """{"message":"Missing Permissions","code":50013}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 404 (NOT FOUND) with 10015 "Unknown webhook": a deleted webhook, or an id and token that name none.
        { 404, """{"message":"Unknown Webhook","code":10015}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 400 (BAD REQUEST) with 50006 "Cannot send an empty message".
        { 400, """{"message":"Cannot send an empty message","code":50006}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // 400 with 50035 "Invalid form body", as a forum channel's webhook answers a message with no thread.
        { 400, """{"message":"Invalid Form Body","code":50035,"errors":{"thread_name":{"_errors":[{"code":"BASE_TYPE_REQUIRED","message":"This field is required"}]}}}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // 405 (METHOD NOT ALLOWED), and a redirect, which the host never follows.
        { 405, """{"message":"405: Method Not Allowed","code":0}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        { 302, "", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // 429 (TOO MANY REQUESTS), the three examples of rate-limits#exceeding-a-rate-limit.
        { 429, UserLimited, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 429, ResourceLimited, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 429, GlobalLimited, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        // 502 (GATEWAY UNAVAILABLE) "Wait a bit and retry", and 5xx (SERVER ERROR).
        { 502, "", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 500, "", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 503, "<html>upstream</html>", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        // A 200 whose body is not the message Discord documents (a proxy's or a gateway's page) is not a delivery, as with
        // Slack and Telegram: the person is told, and the pointer is tried once more.
        { 200, "<html>not json</html>", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, "{}", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, """{"id":1312345678901234567}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
    };

    [Theory]
    [MemberData(nameof(DocumentedAnswers))]
    public async Task Its_answers_map_to_the_contract_by_the_status(int status, string body, ChannelResult result, string? code, FailureClass? @class)
    {
        var (outcome, server, api) = await DeliverAsync(status, body, ConfigToken, null);
        using (server)
        await using (api)
        {
            Assert.Equal((result, code, @class), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Single(server.Requests);
            Assert.DoesNotContain(ConfigToken, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>Discord's own message and code, from the error body of <see cref="ErrorBody"/>, are the detail of a failure after the package's words; a 429 adds its <c>retry_after</c>.</summary>
    [Theory]
    [InlineData(401, """{"message":"Invalid Webhook Token","code":50027}""", "Discord did not accept the webhook (401): Invalid Webhook Token (50027)")]
    [InlineData(404, """{"message":"Unknown Webhook","code":10015}""", "Discord did not accept the webhook (404): Unknown Webhook (10015)")]
    [InlineData(400, """{"message":"Cannot send an empty message","code":50006}""", "Discord refused the message (400): Cannot send an empty message (50006)")]
    [InlineData(429, UserLimited, "Discord cannot take messages for now (429): You are being rate limited; retry after 64.57 s")]
    [InlineData(429, GlobalLimited, "Discord cannot take messages for now (429): You are being rate limited; retry after 64.57 s")]
    [InlineData(503, "", "Discord cannot take messages for now (503)")]
    [InlineData(302, "", "Discord refused the message (302)")]
    public async Task Discord_s_message_is_the_detail_of_a_failure(int status, string body, string detail)
    {
        var (outcome, server, api) = await DeliverAsync(status, body, ConfigToken, null);
        using (server)
        await using (api)
        {
            Assert.Equal(detail, outcome.Detail);
        }
    }

    /// <summary>A message is one line of the detail: at most its first two hundred units, whatever Discord sent.</summary>
    [Theory]
    [InlineData(200)]
    [InlineData(201)]
    [InlineData(4000)]
    public async Task A_message_past_two_hundred_is_cut_to_its_first_two_hundred(int length)
    {
        var said = string.Concat(Enumerable.Range(0, length).Select(index => (char)('a' + (index % 26))));
        var body = new JsonObject { ["message"] = said, ["code"] = 50035 }.ToJsonString();

        var (outcome, server, api) = await DeliverAsync(400, body, ConfigToken, null);
        using (server)
        await using (api)
        {
            Assert.Equal("Discord refused the message (400): " + said[..200] + " (50035)", outcome.Detail);
        }
    }

    [Fact]
    public async Task A_receipt_is_the_message_id_cut_at_256_characters()
    {
        var id = new string('7', 300);
        var (outcome, server, api) = await DeliverAsync(200, $$"""{"id":"{{id}}","type":0}""", ConfigToken, null);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Delivered, id[..256]), (outcome.Result, outcome.Receipt));
        }
    }

    [Fact]
    public async Task A_server_that_does_not_answer_is_unreachable_and_the_token_is_not_in_the_outcome()
    {
        var host = $"127.0.0.1:{LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host, Config(ConfigToken)));

        var outcome = await Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Failed, "notification_unreachable", (FailureClass?)FailureClass.Transient), (outcome.Result, outcome.Code, outcome.Class));
        Assert.DoesNotContain(ConfigToken, outcome.ToString(), StringComparison.Ordinal);
        var written = InvocationFiles(api);
        Assert.Contains("\"path\":\"/api/v10/webhooks/[redacted]/[redacted]\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain(Webhook, written, StringComparison.Ordinal);
        Assert.DoesNotContain("made-up-config-token", written, StringComparison.Ordinal);
    }

    /// <summary>No token from either source is a refusal before any URL is built: nothing is sent.</summary>
    [Fact]
    public async Task Without_a_token_nothing_is_sent_and_the_channel_is_unauthorized()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, configToken: null, envToken: null);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
        }
    }

    /// <summary>
    /// A token that is not one — the whole webhook URL pasted where its last part belongs, a value with a slash, a space
    /// or a query in it, or one too short for the host to mask in the path — is refused before anything is sent, and the
    /// value is never repeated.
    /// </summary>
    [Theory]
    [InlineData("https://discord.com/api/webhooks/1301234567890123456/made-up-pasted-url-token_0123456789abcdefghijklmnop")]
    [InlineData("1301234567890123456/made-up-token-after-the-id_0123456789abcdefghijklmnop")]
    [InlineData("made-up token with spaces 0123456789abcdefghijklmnop")]
    [InlineData("made-up-token_0123456789?wait=false")]
    [InlineData("short-1")]
    public async Task A_malformed_token_is_unauthorized_before_anything_is_sent(string token)
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, token, null);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
            Assert.DoesNotContain("made-up", outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("short-1", outcome.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_token_in_the_environment_alone_is_used()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, configToken: null, envToken: EnvToken);
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            Assert.Equal($"/api/v10/webhooks/{Webhook}/{EnvToken}", Assert.Single(server.Requests).Path);
            Assert.DoesNotContain(EnvToken, outcome.ToString(), StringComparison.Ordinal);
            var written = InvocationFiles(api);
            Assert.Contains("\"path\":\"/api/v10/webhooks/[redacted]/[redacted]\"", written, StringComparison.Ordinal);
            Assert.DoesNotContain(Webhook, written, StringComparison.Ordinal);
            Assert.DoesNotContain("made-up-env-token", written, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_token_written_in_the_settings_is_read_before_the_environment()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, ConfigToken, EnvToken);
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            Assert.Equal($"/api/v10/webhooks/{Webhook}/{ConfigToken}", Assert.Single(server.Requests).Path);
        }
    }

    /// <summary>
    /// The webhook's id is a snowflake (<see cref="ExecuteWebhook"/>, the webhook object's <c>id</c>): digits, seventeen to
    /// twenty of them, held as text. One that is not is refused before any request, and what was written is never repeated.
    /// </summary>
    [Theory]
    [InlineData("1301234567890123456", true)]
    [InlineData("81384788765712384", true)]
    [InlineData("18446744073709551615", true)]
    [InlineData("8138478876571238", false)]
    [InlineData("184467440737095516150", false)]
    [InlineData("", false)]
    [InlineData("13012345678901234a6", false)]
    [InlineData("1301234567890123456/made-up-token-after-the-id_0123456789", false)]
    [InlineData("https://discord.com/api/webhooks/1301234567890123456/token", false)]
    [InlineData("1301234567890123456\n", false)]
    public async Task The_webhook_s_id_is_seventeen_to_twenty_digits_or_nothing_is_sent(string webhook, bool accepted)
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, ConfigToken, null, webhook);
        using (server)
        await using (api)
        {
            if (accepted)
            {
                Assert.Equal(ChannelResult.Delivered, outcome.Result);
                Assert.Equal($"/api/v10/webhooks/{webhook}/{ConfigToken}", Assert.Single(server.Requests).Path);
                return;
            }

            Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
            Assert.DoesNotContain("made-up", outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("13012345678901234", outcome.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Without_an_id_from_either_source_nothing_is_sent_and_the_channel_is_unauthorized()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, ConfigToken, null, webhook: null);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Contains("webhook_id", outcome.Detail, StringComparison.Ordinal);
            Assert.Empty(server.Requests);
        }
    }

    /// <summary>Both values may come from the granted variables, the id as well as the token; the settings are read first.</summary>
    [Fact]
    public async Task The_id_and_the_token_in_the_environment_alone_are_used()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, configToken: null, envToken: EnvToken, webhook: null, envWebhook: OtherWebhook);
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            Assert.Equal($"/api/v10/webhooks/{OtherWebhook}/{EnvToken}", Assert.Single(server.Requests).Path);
        }
    }

    [Fact]
    public async Task The_id_written_in_the_settings_is_read_before_the_environment()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, ConfigToken, EnvToken, Webhook, envWebhook: OtherWebhook);
        using (server)
        await using (api)
        {
            Assert.Equal($"/api/v10/webhooks/{Webhook}/{ConfigToken}", Assert.Single(server.Requests).Path);
        }
    }

    /// <summary>
    /// A binding may name a second destination, whose id and token are <c>&lt;name&gt;_webhook_id</c> and
    /// <c>&lt;name&gt;_token</c>: the default pair is not used for it, and neither are the variables, which stand in for
    /// the default destination alone.
    /// </summary>
    [Fact]
    public async Task A_named_destination_reads_its_own_pair_of_keys()
    {
        var config = Config(ConfigToken);
        config["sales_webhook_id"] = OtherWebhook;
        config["sales_token"] = OtherToken;

        var (outcome, server, api) = await DeliverAsync(200, Answered, null, EnvToken, config: config, envWebhook: Webhook, binding: new JsonObject { ["destination"] = "sales" });
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            Assert.Equal($"/api/v10/webhooks/{OtherWebhook}/{OtherToken}", Assert.Single(server.Requests).Path);
        }
    }

    [Theory]
    [InlineData("sales_token", "token")]
    [InlineData("sales_webhook_id", "webhook_id")]
    public async Task A_named_destination_never_falls_back_to_the_default_pair_or_the_variables(string missing, string entry)
    {
        var config = Config(ConfigToken);
        config["sales_webhook_id"] = OtherWebhook;
        config["sales_token"] = OtherToken;
        config.Remove(missing);

        var (outcome, server, api) = await DeliverAsync(200, Answered, null, EnvToken, config: config, envWebhook: Webhook, binding: new JsonObject { ["destination"] = "sales" });
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized"), (outcome.Result, outcome.Code));
            Assert.Contains($"the {entry} setting of the destination this channel is named with", outcome.Detail, StringComparison.Ordinal);
            Assert.Empty(server.Requests);
        }
    }

    /// <summary>
    /// A failure's message names no value of the binding and no key built from one, since the line that records it reaches
    /// every subscriber of its kind and a bundle made with <c>--include-journal</c>: a destination whose settings are not
    /// set is "the destination this channel is named with", its setting is named by the key the manifest declares, and
    /// <c>jason plugin list</c> is where the key with the destination in place is read.
    /// </summary>
    [Theory]
    [InlineData("webhook_id")]
    [InlineData("token")]
    public async Task A_destination_s_name_never_reaches_the_failure_text(string unset)
    {
        const string Sentinel = "zq-sentinel-destination";
        var config = Config(ConfigToken);
        config[$"{Sentinel}_webhook_id"] = OtherWebhook;
        config[$"{Sentinel}_token"] = OtherToken;
        config.Remove($"{Sentinel}_{unset}");

        var (outcome, server, api) = await DeliverAsync(200, Answered, null, EnvToken, config: config, envWebhook: Webhook, binding: new JsonObject { ["destination"] = Sentinel });
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized"), (outcome.Result, outcome.Code));
            Assert.DoesNotContain("sentinel", outcome.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"the {unset} setting of the destination this channel is named with is missing", outcome.Detail, StringComparison.Ordinal);
            Assert.Contains("jason plugin list", outcome.Detail, StringComparison.Ordinal);
            Assert.Empty(server.Requests);
        }
    }

    /// <summary>
    /// The binding holds a destination's name and nothing else. The name starts with a letter: a settings file is read as
    /// text and a string of digits is read back as a number, so a name of digits would never be the string the schema asks for.
    /// </summary>
    [Theory]
    [InlineData("""{"webhook":"1301234567890123456"}""")]
    [InlineData("""{"destination":"sales","token":"made-up-token-in-a-binding_0123456789"}""")]
    [InlineData("""{"destination":"sales","webhook_id":"1301234567890123456"}""")]
    [InlineData("""{"destination":"1301234567890123456"}""")]
    [InlineData("""{"destination":1301234567890123456}""")]
    [InlineData("""{"destination":"Sales"}""")]
    [InlineData("""{"destination":"_sales"}""")]
    [InlineData("""{"destination":"a/b"}""")]
    [InlineData("""{"destination":""}""")]
    public async Task A_binding_takes_a_destination_name_and_no_other_field(string binding)
    {
        using var server = new LoopbackNtfy { Body = Answered };
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, server.HostKey, Config(ConfigToken)));

        var outcome = await Channel(api, JsonNode.Parse(binding)!.AsObject()).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.NotAttempted, "binding_invalid"), (outcome.Result, outcome.Reason));
        Assert.Empty(server.Requests);
    }

    /// <summary>
    /// The one that was missing: the plugin is set up the way its README says, in a real <c>settings.json</c>, which the
    /// runtime reads through .NET configuration as it does for a person — a string store that hands a string of digits back
    /// as a number — and a notification then reaches the stand-in. The package tests above hand the binding over as an
    /// object and so never saw an id turned into a number. The README names the default destination with
    /// <c>"Enabled": true</c>, as <c>docs/notifications.md</c> does for a plugin that needs no binding; an empty
    /// <c>"Binding": {}</c>, which the README said before, is read as no binding and delivers the same.
    /// </summary>
    [Theory]
    [InlineData("""{"Enabled":true}""", "webhook_id", "token")]
    [InlineData("""{"Binding":{}}""", "webhook_id", "token")]
    [InlineData("""{"Binding":{"destination":"sales"}}""", "sales_webhook_id", "sales_token")]
    public async Task A_plugin_set_up_in_a_settings_file_as_its_readme_says_delivers(string entry, string idKey, string tokenKey)
    {
        using var server = new LoopbackNtfy { Body = Answered };
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, server.HostKey);
            File.WriteAllText(
                paths.UserSettingsFile,
                $$"""
                {
                  "Dispatcher": { "Enabled": false },
                  "Notifications": { "Plugins": { "discord": {{entry}} } },
                  "Plugins": {
                    "Grants": { "discord": { "Http": [ "{{server.HostKey}}" ] } },
                    "Config": { "discord": { "{{idKey}}": "{{Webhook}}", "{{tokenKey}}": "{{ConfigToken}}" } }
                  }
                }
                """);
        });

        var options = api.Resolve<IOptionsMonitor<NotificationsOptions>>().CurrentValue;
        var channel = Assert.Single(api.Resolve<INotificationChannels>().Resolve(options), candidate => candidate.Name == Id);
        var outcome = await channel.DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Delivered, "1312345678901234567"), (outcome.Result, outcome.Receipt));
        Assert.Equal($"/api/v10/webhooks/{Webhook}/{ConfigToken}", Assert.Single(server.Requests).Path);
    }

    [Fact]
    public async Task The_shipped_package_loads_as_a_notification_plugin_asking_for_the_one_host_and_the_two_variables()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(PluginKind.Notification, plugin.Manifest.Kind);
        Assert.Equal("1.1.0", plugin.Manifest.Version);
        Assert.Contains(DeliveryContract.CurrentVersion, plugin.Manifest.Contracts.Operations);
        Assert.Equal(["discord.com"], plugin.Manifest.Capabilities.Http!.Hosts);
        Assert.False(plugin.Manifest.Capabilities.Http!.AnyGrantedHost);
        Assert.Equal([IdVariable, TokenVariable], plugin.Manifest.Capabilities.Env!.Variables);
    }

    [Fact]
    public void The_base_url_is_one_constant_on_a_line_of_its_own()
    {
        var lines = File.ReadAllLines(Path.Combine(Shipped, "main.js"));

        Assert.Single(lines, line => line == "const BASE = \"https://discord.com/api/v10/webhooks/\";");
        Assert.Single(lines, line => line.Contains("discord.com", StringComparison.Ordinal) && !line.TrimStart().StartsWith("//", StringComparison.Ordinal));
    }

    private const string DigestList = "plugins/discord.digests";

    /// <summary>
    /// A package's version is its content: the digest of the shipped package has one line on the list beside it, for the
    /// version its manifest names, and that line is the last. The list starts at 1.0.0, the package's first version.
    /// </summary>
    [Fact]
    [Critical(Family.R1, "a package's version is its content")]
    public void The_package_is_the_digest_its_version_has_on_the_list()
    {
        var root = RepositoryTree.Root();
        var package = Path.Combine(root, "plugins", Id);
        var version = YamlToJson.Convert(File.ReadAllText(Path.Combine(package, "plugin.yaml")))!["version"]!.GetValue<string>();
        var line = $"{version} {PackageDigest.Compute(package).Digest}";

        var path = Path.Combine(root, DigestList);
        Assert.True(File.Exists(path), $"{DigestList} is missing. Create it with a header comment and this line:{Environment.NewLine}{line}");

        var listed = File.ReadAllLines(path).Where(entry => entry.Length > 0 && !entry.StartsWith('#')).ToList();
        foreach (var entry in listed)
        {
            Assert.Matches(new Regex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*) sha256:[0-9a-f]{64}$"), entry);
        }

        Assert.True(listed.Count > 0, $"{DigestList} has no line. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
        Assert.StartsWith("1.0.0 sha256:", listed[0], StringComparison.Ordinal);
        Assert.Equal(listed.Count, listed.Select(entry => entry.Split(' ')[0]).Distinct(StringComparer.Ordinal).Count());
        Assert.True(
            listed[^1] == line,
            $"The last line of {DigestList} is the shipped package's, version {version}. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
    }
}
