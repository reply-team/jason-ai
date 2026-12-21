using System.Net;
using System.Text;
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
/// The Resend email plugin, through the real plugin host, against a stand-in for Resend's Send Email on the loopback
/// interface. The package is copied and the manifest's one host and the one base-URL constant of <c>main.js</c> are
/// replaced by the stand-in's, which is an edit of the package and so a package of a different identity; the digest test
/// reads the shipped directory. Every answer the stand-in gives is shaped from Resend's published reference, and each
/// names its page; no exchange was recorded from the real service. The one thing the reference does not give is the JSON
/// of an error's body: its errors page has a table of a status, a name and a message and no example body. The field
/// names the stand-in writes, <c>statusCode</c>, <c>name</c> and <c>message</c>, are the official Node SDK's, which types
/// an error that way and returns the parsed body of a failed request as it came
/// (<see href="https://github.com/resend/resend-node/blob/6cb3ea00e80075530769a32c0ca1f9cc20a21628/src/interfaces.ts#L42-L48">interfaces.ts, lines 42 to 48</see>, <see href="https://github.com/resend/resend-node/blob/6cb3ea00e80075530769a32c0ca1f9cc20a21628/src/resend.ts#L146-L153">resend.ts, lines 146 to 153</see>, both at one
/// pinned commit): they are the SDK's reading of the service, not the reference's and not an exchange seen. The keys and
/// the addresses here are made up, on a domain reserved for tests.
/// </summary>
public sealed class ResendEmailPackageTests
{
    private const string Id = "resend-email";
    private const string KeyVariable = "RESEND_API_KEY";
    private const string FromVariable = "RESEND_FROM";
    private const string ToVariable = "RESEND_TO";

    // Long enough to be found if they leaked anywhere.
    private const string ConfigKey = "re_made-up-config-key_0123456789abcdefghijklmnopqrstuvwxyz";
    private const string EnvKey = "re_made-up-env-key_0123456789abcdefghijklmnopqrstuvwxyzABCDE";
    private const string From = "Jason <made-up-sender@example.test>";
    private const string FromAddress = "made-up-sender@example.test";
    private const string To = "made-up-person@example.test";
    private const string EnvTo = "made-up-env-person@example.test";
    private const string SalesTo = "made-up-sales@example.test";

    // The pages every exchange below is shaped from.
    private const string SendEmail = "https://resend.com/docs/api-reference/emails/send-email";
    private const string Errors = "https://resend.com/docs/api-reference/errors";
    private const string RateLimit = "https://resend.com/docs/api-reference/rate-limit";
    private const string Introduction = "https://resend.com/docs/api-reference/introduction";
    private const string DevDomain = "https://resend.com/docs/knowledge-base/403-error-resend-dev-domain";
    private const string Idempotency = "https://resend.com/docs/dashboard/emails/idempotency-keys";

    /// <summary>What Send Email answers: <c>{ "id": "49a3999c-..." }</c>, the example response on <see cref="SendEmail"/>.</summary>
    private const string Answered = """{"id":"49a3999c-0ce1-4ea6-ab68-afcd6dc2e794"}""";

    private const string AnsweredId = "49a3999c-0ce1-4ea6-ab68-afcd6dc2e794";

    private static readonly NotificationMessage Message = NotificationComposer.Compose(3, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    private static string ShippedVersion => YamlToJson.Convert(File.ReadAllText(Path.Combine(Shipped, "plugin.yaml")))!["version"]!.GetValue<string>();

    /// <summary>
    /// The package copied into a data directory with its host and base URL replaced, granted that host and the three
    /// variables, and given what <paramref name="config"/> holds under <c>Plugins:Config:resend-email</c>, as a settings
    /// file holds it.
    /// </summary>
    private static void Install(JasonPaths paths, string? host, JsonObject? config = null, string id = Id)
    {
        var root = paths.PluginPackageDirectory(id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        if (host is null)
        {
            return;
        }

        // A second package is a copy of this one under another id, as the README says a second channel is made.
        if (id != Id)
        {
            Edit(Path.Combine(root, "plugin.yaml"), $"\nid: {Id}\n", $"\nid: {id}\n");
        }

        Edit(Path.Combine(root, "plugin.yaml"), "hosts: [api.resend.com]", $"hosts: [{host}]");
        Edit(Path.Combine(root, "main.js"), "const API = \"https://api.resend.com/emails\";", $"const API = \"http://{host}/emails\";");
        TestPlugins.Grant(paths, id, http: [host], env: [KeyVariable, FromVariable, ToVariable]);

        if (config is not null)
        {
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            var configs = settings["Plugins"]!["Config"] as JsonObject ?? new JsonObject();
            configs[id] = config;
            settings["Plugins"]!["Config"] = configs;
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString());
        }
    }

    /// <summary>What a person writes under <c>Plugins:Config:resend-email</c> for the default destination: the key, the sender and the recipient.</summary>
    private static JsonObject Config(string? key = ConfigKey, string? from = From, string? to = To)
    {
        var config = new JsonObject();
        if (key is not null)
        {
            config["api_key"] = key;
        }

        if (from is not null)
        {
            config["from"] = from;
        }

        if (to is not null)
        {
            config["to"] = to;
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

    private static PluginNotificationChannel Channel(RuntimeApiFixture api, JsonObject binding, string id = Id) =>
        new(id, new NotificationPluginEntry { Binding = binding }, api.Resolve<PluginRegistry>(), api.Resolve<IServiceScopeFactory>());

    /// <summary>The binding a person writes for the default destination: none.</summary>
    private static JsonObject NoBinding() => [];

    /// <summary>
    /// Everything the invocations and the runtime wrote: each invocation's own directory (its stderr, its diagnostics) and
    /// the runtime's logs.
    /// </summary>
    private static string Written(RuntimeApiFixture api)
    {
        var paths = api.Resolve<JasonPaths>();
        var text = string.Empty;
        foreach (var directory in new[] { paths.PluginWorkDirectory, paths.LogsDirectory })
        {
            if (Directory.Exists(directory))
            {
                text += string.Concat(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(Jason.Runtime.Tests.Integration.FakeHostRuntime.ReadShared));
            }
        }

        return text;
    }

    /// <summary>
    /// Delivers once to a stand-in answering as given, with the key, the sender and the recipient in the places the test
    /// says; the stand-in and the runtime are returned with the outcome.
    /// </summary>
    private static async Task<(ChannelOutcome Outcome, LoopbackNtfy Server, RuntimeApiFixture Api)> DeliverAsync(
        int status,
        string body,
        JsonObject? config = null,
        JsonObject? binding = null,
        string? envKey = null,
        string? envFrom = null,
        string? envTo = null,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        var server = new LoopbackNtfy { Status = status, Body = body };
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            server.ResponseHeaders[name] = value;
        }

        var previous = new[] { KeyVariable, FromVariable, ToVariable }.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        Environment.SetEnvironmentVariable(KeyVariable, envKey);
        Environment.SetEnvironmentVariable(FromVariable, envFrom);
        Environment.SetEnvironmentVariable(ToVariable, envTo);
        try
        {
            var api = await PluginInvokerTests.StartAsync(paths => Install(paths, server.HostKey, config ?? Config()));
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
            foreach (var (name, value) in previous)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    /// <summary>
    /// Send Email is <c>POST /emails</c> with an <c>Authorization: Bearer</c> key and a JSON body of <c>from</c>, <c>to</c>,
    /// <c>subject</c> and <c>text</c> (<see cref="SendEmail"/>, <see cref="Introduction"/>). The pointer's title is the
    /// subject and its text the body; the key is in the one header and nowhere else, and neither address is in the URL.
    /// </summary>
    [Fact]
    public async Task It_sends_the_pointer_as_one_email_with_the_key_in_the_bearer_header_only()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Delivered, AnsweredId), (outcome.Result, outcome.Receipt));
            var request = Assert.Single(server.Requests);
            Assert.Equal(("POST", "/emails", string.Empty), (request.Method, request.Path, request.Query));
            Assert.StartsWith("application/json", request.Headers["Content-Type"], StringComparison.Ordinal);
            Assert.Equal("Bearer " + ConfigKey, request.Headers["Authorization"]);
            // "All API requests must include a User-Agent header" (the introduction); a missing one is a 403. Its version is the
            // manifest's, which the host hands the package.
            Assert.Equal("jason-resend-email/" + ShippedVersion, request.Headers["User-Agent"]);
            // The key is the package's id, the destination and the notification's id: the runtime's one repeat of a pointer
            // carries the same, so it cannot send the email twice, and no other package or destination shares it.
            Assert.Equal("resend-email/default/ntf_01K0test", request.Headers["Idempotency-Key"]);
            var body = JsonNode.Parse(request.Body)!.AsObject();
            Assert.Equal(["from", "to", "subject", "text"], body.Select(pair => pair.Key));
            Assert.Equal(From, body["from"]!.GetValue<string>());
            Assert.Equal(To, body["to"]!.GetValue<string>());
            Assert.Equal(Message.Title, body["subject"]!.GetValue<string>());
            Assert.Equal(Message.Text, body["text"]!.GetValue<string>());
            Assert.DoesNotContain(ConfigKey, request.Body, StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigKey, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Each answer as the reference documents it: the error table of <see cref="Errors"/> (a status, a name and a message),
    /// the rate limit of <see cref="RateLimit"/> and the one 200 of <see cref="SendEmail"/>. The status and the name
    /// decide: a 403 is a key that does not work except under <c>validation_error</c>, which is the message Resend will not
    /// send as it stands (an unverified domain, or the test sender writing to another address).
    /// </summary>
    public static TheoryData<int, string, ChannelResult, string?, FailureClass?> DocumentedAnswers() => new()
    {
        // 200: the id of the email (send-email).
        { 200, Answered, ChannelResult.Delivered, null, null },
        // 401 missing_api_key, restricted_api_key and validation_error "API key is invalid" (errors).
        { 401, """{"statusCode":401,"name":"missing_api_key","message":"Missing API Key"}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        { 401, """{"statusCode":401,"name":"restricted_api_key","message":"This API key is restricted to only send emails."}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        { 401, """{"statusCode":401,"name":"validation_error","message":"API key is invalid"}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 400 validation_error "API key is invalid": the errors page lists it beside the 401 form, and says every endpoint returns
        // it when the Authorization header is not a valid key. It is the key that is refused, whatever the status.
        { 400, """{"statusCode":400,"name":"validation_error","message":"API key is invalid"}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 403 restricted_api_key "API key is not active", suspended_api_key and invalid_permission (errors).
        { 403, """{"statusCode":403,"name":"restricted_api_key","message":"API key is not active"}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        { 403, """{"statusCode":403,"name":"suspended_api_key","message":"This API key is suspended"}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        { 403, """{"statusCode":403,"name":"invalid_permission","message":"Access token is missing required scopes."}""", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 403 with no JSON at all (a gateway's page, or a missing User-Agent's 1010): the key, the sender or the recipient, or
        // something in front of Resend; the code stays the key's, and the detail says the rest.
        { 403, "error code: 1010", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 403 validation_error: the test sender writing to another address (DevDomain), and a domain not verified (errors).
        { 403, """{"statusCode":403,"name":"validation_error","message":"You can only send testing emails to your own email address (made-up-account@example.test). To send emails to other recipients, please verify a domain at resend.com/domains, and change the `from` address to an email using this domain."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        { 403, """{"statusCode":403,"name":"validation_error","message":"The example.test domain is not verified. Please, add and verify your domain."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // 400 validation_error: "An error was found with one or more fields in the request." (errors).
        { 400, """{"statusCode":400,"name":"validation_error","message":"Invalid `to` field. The email address needs to follow the `email@example.com` or `Name <email@example.com>` format."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // Only the documented message is the key's: a 400 validation_error that says anything else is the message's fields.
        { 400, """{"statusCode":400,"name":"validation_error","message":"The API key is invalid for this field."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // 422 missing_required_field and invalid_parameter (errors).
        { 422, """{"statusCode":422,"name":"missing_required_field","message":"Missing `subject` field."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        { 422, """{"statusCode":422,"name":"invalid_parameter","message":"The `parameter` must be a valid UUID."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // 404 not_found, 405 method_not_allowed (errors), a redirect the host never follows, and a 409 whose request body changed.
        { 404, """{"statusCode":404,"name":"not_found","message":"The requested endpoint does not exist."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        { 405, """{"statusCode":405,"name":"method_not_allowed","message":"Method is not allowed for the requested path."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        { 302, "", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        { 409, """{"statusCode":409,"name":"invalid_idempotent_request","message":"This idempotency key has been used with this HTTP method and endpoint within the last 24 hours, but the request body was modified and doesn't match the original request."}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // 409 concurrent_idempotent_requests: "Try the request again later." (errors).
        { 409, """{"statusCode":409,"name":"concurrent_idempotent_requests","message":"There is another request in progress with the same idempotency key."}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        // 429: rate_limit_exceeded, and the two quotas of the rate-limit page (RateLimit, errors).
        { 429, """{"statusCode":429,"name":"rate_limit_exceeded","message":"Too many requests. Please limit the number of requests per second. Or contact support to increase rate limit."}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 429, """{"statusCode":429,"name":"daily_quota_exceeded","message":"You have exceeded your daily email sending quota."}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 429, """{"statusCode":429,"name":"monthly_quota_exceeded","message":"You have exceeded your monthly email sending quota."}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        // 500 application_error, 503 service_unavailable (errors), and a gateway's page.
        { 500, """{"statusCode":500,"name":"application_error","message":"An unexpected error occurred."}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 503, """{"statusCode":503,"name":"service_unavailable","message":"API is temporarily unavailable"}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 502, "<html>bad gateway</html>", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        // A 200 whose body is not the answer Resend documents (a proxy's or a gateway's page) is not a delivery, as with
        // Slack, Telegram and Discord: the person is told, and the pointer is tried once more.
        { 200, "<html>not json</html>", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, "{}", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, "", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, """{"id":49}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, """{"id":""}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, """["49a3999c-0ce1-4ea6-ab68-afcd6dc2e794"]""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
    };

    [Theory]
    [MemberData(nameof(DocumentedAnswers))]
    public async Task Its_answers_map_to_the_contract_by_the_status_and_the_name(int status, string body, ChannelResult result, string? code, FailureClass? @class)
    {
        var (outcome, server, api) = await DeliverAsync(status, body);
        using (server)
        await using (api)
        {
            Assert.Equal((result, code, @class), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Single(server.Requests);
            Assert.DoesNotContain(ConfigKey, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A failure's detail says the package's words, then Resend's own error name from the error table: a name and never
    /// the message, since the message of the test sender's 403 carries the account's own address. A 429 adds the seconds of
    /// its <c>retry-after</c> header (<see cref="RateLimit"/>).
    /// </summary>
    [Theory]
    [InlineData(401, """{"statusCode":401,"name":"missing_api_key","message":"Missing API Key"}""", null, "Resend did not accept the API key (401): missing_api_key")]
    [InlineData(403, """{"statusCode":403,"name":"suspended_api_key","message":"This API key is suspended"}""", null, "Resend did not accept the API key (403): suspended_api_key")]
    [InlineData(400, """{"statusCode":400,"name":"validation_error","message":"API key is invalid"}""", null, "Resend did not accept the API key (400): validation_error")]
    [InlineData(401, """{"statusCode":401,"name":"validation_error","message":"API key is invalid"}""", null, "Resend did not accept the API key (401): validation_error")]
    // A 403 whose type cannot be read is not said to be the key alone: it may be the key, the sender or the recipient, or
    // something in front of Resend.
    [InlineData(403, "error code: 1010", null, "Resend, or something in front of it, refused the request (403): the key, or the sender or recipient the account may use")]
    [InlineData(403, """{"message":"Forbidden"}""", null, "Resend, or something in front of it, refused the request (403): the key, or the sender or recipient the account may use")]
    [InlineData(403, """{"statusCode":403,"name":"validation_error","message":"You can only send testing emails to your own email address (made-up-account@example.test)."}""", null, "Resend refused the message (403): validation_error; usually a sender whose domain is not verified, or the test sender writing to an address that is not the account's own")]
    [InlineData(400, """{"statusCode":400,"name":"validation_error","message":"Invalid `to` field."}""", null, "Resend refused the message (400): validation_error")]
    [InlineData(422, """{"statusCode":422,"name":"missing_required_field","message":"Missing `subject` field."}""", null, "Resend refused the message (422): missing_required_field")]
    [InlineData(302, "", null, "Resend refused the message (302)")]
    [InlineData(429, """{"statusCode":429,"name":"rate_limit_exceeded","message":"Too many requests."}""", "2", "Resend cannot take messages for now (429): rate_limit_exceeded; retry after 2 s")]
    [InlineData(429, """{"statusCode":429,"name":"daily_quota_exceeded","message":"You have exceeded your daily email sending quota."}""", null, "Resend cannot take messages for now (429): daily_quota_exceeded")]
    [InlineData(500, """{"statusCode":500,"name":"application_error","message":"An unexpected error occurred."}""", null, "Resend cannot take messages for now (500): application_error")]
    [InlineData(503, "<html>upstream</html>", null, "Resend cannot take messages for now (503)")]
    // Anything that is not a plain error name, or a hint that is not a number of seconds, is not said.
    [InlineData(400, """{"name":"made-up-person@example.test"}""", null, "Resend refused the message (400)")]
    [InlineData(400, """{"name":"Validation Error"}""", null, "Resend refused the message (400)")]
    [InlineData(429, """{"name":"rate_limit_exceeded"}""", "Wed, 21 Oct 2026 07:28:00 GMT", "Resend cannot take messages for now (429): rate_limit_exceeded")]
    [InlineData(429, """{"name":"rate_limit_exceeded"}""", "99999999999", "Resend cannot take messages for now (429): rate_limit_exceeded")]
    public async Task Resend_s_error_name_is_the_detail_of_a_failure_and_never_its_message(int status, string body, string? retryAfter, string detail)
    {
        var headers = retryAfter is null ? null : new Dictionary<string, string> { ["retry-after"] = retryAfter };
        var (outcome, server, api) = await DeliverAsync(status, body, headers: headers);
        using (server)
        await using (api)
        {
            Assert.Equal(detail, outcome.Detail);
            Assert.DoesNotContain("example.test", outcome.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_receipt_is_the_email_id_cut_at_256_characters()
    {
        var id = new string('7', 300);
        var (outcome, server, api) = await DeliverAsync(200, $$"""{"id":"{{id}}"}""");
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Delivered, id[..256]), (outcome.Result, outcome.Receipt));
        }
    }

    [Fact]
    public async Task A_server_that_does_not_answer_is_unreachable_and_neither_key_nor_address_is_in_the_outcome()
    {
        var host = $"127.0.0.1:{LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host, Config()));

        var outcome = await Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Failed, "notification_unreachable", (FailureClass?)FailureClass.Transient), (outcome.Result, outcome.Code, outcome.Class));
        Assert.DoesNotContain(ConfigKey, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("example.test", outcome.ToString(), StringComparison.Ordinal);
    }

    /// <summary>No key from either source is a refusal before any request is built: nothing is sent.</summary>
    [Fact]
    public async Task Without_a_key_nothing_is_sent_and_the_channel_is_unauthorized()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(key: null));
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
        }
    }

    /// <summary>
    /// A key that is not one — a space, a line break or a slash in it, a whole header pasted, or a value too short for the
    /// host to mask — is refused before anything is sent, and the value is never repeated.
    /// </summary>
    [Theory]
    [InlineData("Bearer re_made-up-pasted-header_0123456789abcdefghij")]
    [InlineData("re_made-up key with spaces 0123456789abcdefghij")]
    [InlineData("re_made-up-key_0123456789\r\nX-Injected: yes")]
    [InlineData("re_made-up/key_0123456789")]
    [InlineData("short-1")]
    public async Task A_malformed_key_is_unauthorized_before_anything_is_sent(string key)
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(key: key));
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
            Assert.DoesNotContain("made-up", outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("short-1", outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A sender or a recipient that is missing, or is not one address, is refused before anything is sent as a message
    /// Resend would not take, and the value is never repeated: more than one recipient, a name with no address, a line
    /// break, an address with no domain.
    /// </summary>
    [Theory]
    [InlineData(null, To)]
    [InlineData(From, null)]
    [InlineData("not-an-address", To)]
    [InlineData("Jason <made-up-sender@example.test", To)]
    [InlineData("Jason <made-up-sender@example.test>\r\nBcc: made-up-other@example.test", To)]
    [InlineData(From, "made-up-person@example.test, made-up-other@example.test")]
    [InlineData(From, "made-up-person@example.test;made-up-other@example.test")]
    [InlineData(From, "Person <made-up-person@example.test>")]
    [InlineData(From, "made-up-person")]
    [InlineData(From, "made-up-person@")]
    [InlineData(From, "made-up person@example.test")]
    public async Task A_missing_or_malformed_address_is_refused_before_anything_is_sent(string? from, string? to)
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(from: from, to: to));
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_refused", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
            Assert.DoesNotContain("made-up", outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("example.test", outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>The sender may be a bare address, and the test sender Resend documents (<see cref="DevDomain"/>) is one.</summary>
    [Theory]
    [InlineData("onboarding@resend.dev")]
    [InlineData("Jason Alerts <alerts@made-up-mail.example.test>")]
    [InlineData("made-up-sender@example.test")]
    public async Task A_sender_is_a_bare_address_or_a_name_and_an_address(string from)
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(from: from));
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            Assert.Equal(from, JsonNode.Parse(Assert.Single(server.Requests).Body)!["from"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task The_key_the_sender_and_the_recipient_may_all_come_from_the_environment()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, new JsonObject(), envKey: EnvKey, envFrom: From, envTo: EnvTo);
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            var request = Assert.Single(server.Requests);
            Assert.Equal("Bearer " + EnvKey, request.Headers["Authorization"]);
            var body = JsonNode.Parse(request.Body)!.AsObject();
            Assert.Equal((From, EnvTo), (body["from"]!.GetValue<string>(), body["to"]!.GetValue<string>()));
            Assert.DoesNotContain(EnvKey, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task What_the_settings_say_is_read_before_the_environment()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(), envKey: EnvKey, envFrom: "made-up-env-sender@example.test", envTo: EnvTo);
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            var request = Assert.Single(server.Requests);
            Assert.Equal("Bearer " + ConfigKey, request.Headers["Authorization"]);
            var body = JsonNode.Parse(request.Body)!.AsObject();
            Assert.Equal((From, To), (body["from"]!.GetValue<string>(), body["to"]!.GetValue<string>()));
        }
    }

    /// <summary>
    /// A binding may name a second recipient, whose address is <c>&lt;name&gt;_to</c> under <c>Plugins:Config:resend-email</c>;
    /// the key and the sender are the account's and stay the same. The default recipient is not sent to as well.
    /// </summary>
    [Fact]
    public async Task A_named_destination_sends_to_its_own_address_with_the_same_key_and_sender()
    {
        var config = Config();
        config["sales_to"] = SalesTo;
        var (outcome, server, api) = await DeliverAsync(200, Answered, config, new JsonObject { ["destination"] = "sales" });
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            var request = Assert.Single(server.Requests);
            Assert.Equal("Bearer " + ConfigKey, request.Headers["Authorization"]);
            var body = JsonNode.Parse(request.Body)!.AsObject();
            Assert.Equal((From, SalesTo), (body["from"]!.GetValue<string>(), body["to"]!.GetValue<string>()));
        }
    }

    /// <summary>A named destination with no address of its own sends nothing: it never falls back to the default recipient or to the variable.</summary>
    [Fact]
    public async Task A_named_destination_never_falls_back_to_the_default_recipient_or_the_variable()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(), new JsonObject { ["destination"] = "sales" }, envTo: EnvTo);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_refused", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
            Assert.Contains("the to setting of the destination this channel is named with", outcome.Detail, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A failure's message names no value of the binding and no key built from one, since the line that records it reaches
    /// every subscriber of its kind and a bundle made with <c>--include-journal</c>: a destination whose recipient is not
    /// set is "the destination this channel is named with", its setting is named by the key the manifest declares, and
    /// <c>jason plugin list</c> is where the key with the destination in place is read.
    /// </summary>
    [Fact]
    public async Task A_destination_s_name_never_reaches_the_failure_text()
    {
        const string Sentinel = "zq-sentinel-destination";
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(), new JsonObject { ["destination"] = Sentinel }, envTo: EnvTo);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_refused", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.DoesNotContain("sentinel", outcome.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("the to setting of the destination this channel is named with is missing", outcome.Detail, StringComparison.Ordinal);
            Assert.Contains("jason plugin list", outcome.Detail, StringComparison.Ordinal);
            Assert.Empty(server.Requests);
        }
    }

    /// <summary>
    /// The binding holds a destination's name and nothing else. The name starts with a letter: a settings file is read as
    /// text and a string of digits comes back from it as a number, which the binding's schema would refuse.
    /// </summary>
    [Theory]
    [InlineData("""{"to":"made-up-person@example.test"}""")]
    [InlineData("""{"destination":"sales","api_key":"re_made-up-key-in-a-binding_0123456789"}""")]
    [InlineData("""{"destination":"sales","from":"made-up-sender@example.test"}""")]
    [InlineData("""{"destination":"1234"}""")]
    [InlineData("""{"destination":1234}""")]
    [InlineData("""{"destination":"Sales"}""")]
    [InlineData("""{"destination":"_sales"}""")]
    [InlineData("""{"destination":"a/b"}""")]
    [InlineData("""{"destination":""}""")]
    public async Task A_binding_takes_a_destination_name_and_no_other_field(string binding)
    {
        using var server = new LoopbackNtfy { Body = Answered };
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, server.HostKey, Config()));

        var outcome = await Channel(api, JsonNode.Parse(binding)!.AsObject()).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.NotAttempted, "binding_invalid"), (outcome.Result, outcome.Reason));
        Assert.Empty(server.Requests);
    }

    /// <summary>
    /// The one that the package tests above cannot be: the plugin is set up the way its README says, in a real
    /// <c>settings.json</c>, which the runtime reads through .NET configuration as it does for a person — a string store
    /// that hands a string of digits back as a number — and a notification then reaches the stand-in. The binding and the
    /// configuration are both read from the file. The README names the default recipient with <c>"Enabled": true</c>, as
    /// <c>docs/notifications.md</c> does for a plugin that needs no binding; an empty <c>"Binding": {}</c>, which the README
    /// said before, is read as no binding and delivers the same.
    /// </summary>
    [Theory]
    [InlineData("""{"Enabled":true}""", "to")]
    [InlineData("""{"Binding":{}}""", "to")]
    [InlineData("""{"Binding":{"destination":"sales"}}""", "sales_to")]
    public async Task A_plugin_set_up_in_a_settings_file_as_its_readme_says_delivers(string entry, string toKey)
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
                  "Notifications": { "Plugins": { "resend-email": {{entry}} } },
                  "Plugins": {
                    "Grants": { "resend-email": { "Http": [ "{{server.HostKey}}" ] } },
                    "Config": { "resend-email": { "api_key": "{{ConfigKey}}", "from": "{{From}}", "{{toKey}}": "{{SalesTo}}" } }
                  }
                }
                """);
        });

        var options = api.Resolve<IOptionsMonitor<NotificationsOptions>>().CurrentValue;
        var channel = Assert.Single(api.Resolve<INotificationChannels>().Resolve(options), candidate => candidate.Name == Id);
        var outcome = await channel.DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Delivered, AnsweredId), (outcome.Result, outcome.Receipt));
        var request = Assert.Single(server.Requests);
        Assert.Equal("Bearer " + ConfigKey, request.Headers["Authorization"]);
        Assert.Equal(SalesTo, JsonNode.Parse(request.Body)!["to"]!.GetValue<string>());
    }

    /// <summary>
    /// What the host and the runtime write about a call — each invocation's stderr and diagnostics, and the runtime's logs —
    /// holds neither the key nor an address, on a delivery and on every kind of failure, including the 403 whose message
    /// carries the account's own address. The positive control comes first: the host's own line about the call is in what
    /// was read, so the files were read.
    /// </summary>
    [Theory]
    [InlineData(200, Answered)]
    [InlineData(403, """{"statusCode":403,"name":"validation_error","message":"You can only send testing emails to your own email address (made-up-person@example.test). To send emails to other recipients, please verify a domain at resend.com/domains, and change the `from` address to an email using this domain."}""")]
    [InlineData(401, """{"statusCode":401,"name":"missing_api_key","message":"Missing API Key"}""")]
    [InlineData(429, """{"statusCode":429,"name":"rate_limit_exceeded","message":"Too many requests."}""")]
    [InlineData(500, """{"statusCode":500,"name":"application_error","message":"An unexpected error occurred."}""")]
    public async Task The_whole_of_what_is_written_holds_neither_the_key_nor_an_address(int status, string body)
    {
        var (outcome, server, api) = await DeliverAsync(status, body);
        using (server)
        await using (api)
        {
            _ = outcome;
            var written = Written(api);
            Assert.Contains("\"path\":\"/emails\"", written, StringComparison.Ordinal);
            Assert.Contains($"\"status\":{status}", written, StringComparison.Ordinal);
            Assert.DoesNotContain("made-up", written, StringComparison.Ordinal);
            Assert.DoesNotContain("example.test", written, StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigKey, written, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_whole_of_what_is_written_holds_neither_the_key_nor_an_address_when_the_server_is_not_there()
    {
        var host = $"127.0.0.1:{LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host, Config()));

        await Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct);

        var written = Written(api);
        Assert.Contains("\"http_failed\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("made-up", written, StringComparison.Ordinal);
        Assert.DoesNotContain("example.test", written, StringComparison.Ordinal);
    }

    /// <summary>The same, for a key and addresses that come from the environment and a refusal made before any request.</summary>
    [Fact]
    public async Task What_is_written_about_a_refusal_before_a_request_holds_neither_the_key_nor_an_address()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, Config(key: "re_made-up-key with a space_0123456789", to: "made-up-person@example.test, made-up-other@example.test"));
        using (server)
        await using (api)
        {
            _ = outcome;
            var written = Written(api);
            Assert.DoesNotContain("made-up", written, StringComparison.Ordinal);
            Assert.DoesNotContain("example.test", written, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_shipped_package_loads_as_a_notification_plugin_asking_for_the_one_host_and_the_three_variables()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(PluginKind.Notification, plugin.Manifest.Kind);
        Assert.Equal("1.1.1", plugin.Manifest.Version);
        Assert.Contains(DeliveryContract.CurrentVersion, plugin.Manifest.Contracts.Operations);
        Assert.Equal(["api.resend.com"], plugin.Manifest.Capabilities.Http!.Hosts);
        Assert.False(plugin.Manifest.Capabilities.Http!.AnyGrantedHost);
        Assert.Equal([KeyVariable, FromVariable, ToVariable], plugin.Manifest.Capabilities.Env!.Variables);
    }

    [Fact]
    public void The_endpoint_is_one_constant_on_a_line_of_its_own()
    {
        var lines = File.ReadAllLines(Path.Combine(Shipped, "main.js"));

        Assert.Single(lines, line => line == "const API = \"https://api.resend.com/emails\";");
        Assert.Single(lines, line => line.Contains("resend.com", StringComparison.Ordinal) && !line.TrimStart().StartsWith("//", StringComparison.Ordinal));
    }

    /// <summary>
    /// A stand-in for Resend's idempotency, as <see cref="Idempotency"/> and <see cref="Errors"/> document it: a key seen
    /// with the same body is answered with the first response and sends nothing again; a key seen with another body is
    /// answered 409 <c>invalid_idempotent_request</c>, and neither sends. It counts the emails it sent, by key.
    /// </summary>
    private sealed class IdempotentResend : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly object _gate = new();
        private readonly Dictionary<string, (string Body, string Id)> _keys = new(StringComparer.Ordinal);
        private readonly List<(string Key, string Body)> _requests = [];
        private readonly Task _serving;

        public IdempotentResend()
        {
            var port = LoopbackNtfy.FreePort();
            HostKey = $"127.0.0.1:{port}";
            _listener.Prefixes.Add($"http://{HostKey}/");
            _listener.Start();
            _serving = Task.Run(ServeAsync);
        }

        public string HostKey { get; }

        /// <summary>Every request, in the order it came: its key and its body.</summary>
        public IReadOnlyList<(string Key, string Body)> Requests
        {
            get
            {
                lock (_gate)
                {
                    return [.. _requests];
                }
            }
        }

        /// <summary>The emails sent: one for each key, however many times it came.</summary>
        public int EmailsSent
        {
            get
            {
                lock (_gate)
                {
                    return _keys.Count;
                }
            }
        }

        public void Dispose()
        {
            _listener.Close();
            try
            {
                _serving.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
                // The listener was closed under it; that is how this stand-in stops.
            }
        }

        private async Task ServeAsync()
        {
            while (true)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                try
                {
                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    var body = await reader.ReadToEndAsync().ConfigureAwait(false);
                    var key = context.Request.Headers["Idempotency-Key"] ?? string.Empty;
                    int status;
                    string answer;
                    lock (_gate)
                    {
                        _requests.Add((key, body));
                        if (!_keys.TryGetValue(key, out var seen))
                        {
                            seen = (body, $"49a3999c-0ce1-4ea6-ab68-{_keys.Count + 1:D12}");
                            _keys[key] = seen;
                        }

                        (status, answer) = seen.Body == body
                            ? (200, $$"""{"id":"{{seen.Id}}"}""")
                            : (409, """{"statusCode":409,"name":"invalid_idempotent_request","message":"This idempotency key has been used with this HTTP method and endpoint within the last 24 hours, but the request body was modified and doesn't match the original request."}""");
                    }

                    var bytes = Encoding.UTF8.GetBytes(answer);
                    context.Response.StatusCode = status;
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = bytes.Length;
                    await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                    context.Response.Close();
                }
                catch (Exception ex) when (ex is HttpListenerException or IOException)
                {
                    // The client went away mid-answer; the test it belongs to has what it needed.
                }
            }
        }
    }

    private const string SecondId = "resend-email-second";

    /// <summary>
    /// The README's way to a second recipient at once is a second package under another id. Every channel is handed the same
    /// notification id for one pointer, and the two packages send to one Resend account, so the key cannot be the id alone:
    /// Resend answers a key it has seen with another body 409 <c>invalid_idempotent_request</c> (<see cref="Idempotency"/>,
    /// <see cref="Errors"/>), which would leave the second recipient with no email at all, on every pointer. The key names
    /// the package, so each package's email is its own.
    /// </summary>
    [Fact]
    public async Task Two_packages_given_one_notification_id_each_deliver_their_own_email()
    {
        using var resend = new IdempotentResend();
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, resend.HostKey, Config());
            Install(paths, resend.HostKey, Config(to: SalesTo), SecondId);
        });

        var outcomes = await Task.WhenAll(
            Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct),
            Channel(api, NoBinding(), SecondId).DeliverAsync(Message, "ntf_01K0test", Ct));

        Assert.All(outcomes, outcome => Assert.Equal(ChannelResult.Delivered, outcome.Result));
        Assert.Equal(2, resend.EmailsSent);
        var sentTo = resend.Requests.ToDictionary(request => request.Key, request => JsonNode.Parse(request.Body)!["to"]!.GetValue<string>());
        Assert.Equal(To, sentTo["resend-email/default/ntf_01K0test"]);
        Assert.Equal(SalesTo, sentTo["resend-email-second/default/ntf_01K0test"]);
    }

    /// <summary>The same for the two destinations of one package: the channel names the destination, and so does its key.</summary>
    [Fact]
    public async Task Two_destinations_of_one_package_given_one_notification_id_each_deliver_their_own_email()
    {
        using var resend = new IdempotentResend();
        var config = Config();
        config["sales_to"] = SalesTo;
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, resend.HostKey, config));

        var outcomes = await Task.WhenAll(
            Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct),
            Channel(api, new JsonObject { ["destination"] = "sales" }).DeliverAsync(Message, "ntf_01K0test", Ct));

        Assert.All(outcomes, outcome => Assert.Equal(ChannelResult.Delivered, outcome.Result));
        Assert.Equal(2, resend.EmailsSent);
        Assert.Equal(
            ["resend-email/default/ntf_01K0test", "resend-email/sales/ntf_01K0test"],
            resend.Requests.Select(request => request.Key).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// What the key is for: the runtime tries a pointer once more after a transient failure, and the repeat carries the same
    /// key and the same message, so Resend answers it with the first response and sends nothing again. The key holds no
    /// address and no secret, only the package's id, the destination's name and the notification's id.
    /// </summary>
    [Fact]
    public async Task A_repeat_of_one_pointer_carries_the_same_key_and_sends_one_email()
    {
        using var resend = new IdempotentResend();
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, resend.HostKey, Config()));

        var first = await Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct);
        var repeat = await Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct);
        var another = await Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0other", Ct);

        Assert.Equal((ChannelResult.Delivered, first.Receipt), (repeat.Result, repeat.Receipt));
        Assert.Equal(ChannelResult.Delivered, another.Result);
        Assert.Equal(2, resend.EmailsSent);
        Assert.Equal(3, resend.Requests.Count);
        Assert.Equal(resend.Requests[0].Key, resend.Requests[1].Key);
        Assert.NotEqual(resend.Requests[0].Key, resend.Requests[2].Key);
        Assert.All(resend.Requests, request =>
        {
            Assert.DoesNotContain("example.test", request.Key, StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigKey, request.Key, StringComparison.Ordinal);
            Assert.InRange(request.Key.Length, 1, 256);
        });
    }

    /// <summary>
    /// The User-Agent Resend asks of every client names this package's version, which is the manifest's: the host hands it
    /// to the package, so a bump of the manifest is the whole bump. The copy here says 1.2.3, and so does the request.
    /// </summary>
    [Fact]
    public async Task The_user_agent_carries_the_version_the_manifest_names()
    {
        using var server = new LoopbackNtfy { Body = Answered };
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, server.HostKey, Config());
            Edit(Path.Combine(paths.PluginPackageDirectory(Id), "plugin.yaml"), "\nversion: " + ShippedVersion + "\n", "\nversion: 1.2.3\n");
        });

        await Channel(api, NoBinding()).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal("jason-resend-email/1.2.3", Assert.Single(server.Requests).Headers["User-Agent"]);
    }

    /// <summary>
    /// A settings file is read as text, and the runtime hands a string that spells <c>true</c> or <c>false</c> back as a
    /// boolean, as it does a string of digits as a number; the binding's schema, which asks for a string, then refuses it. The
    /// dialect of a pattern has no look-ahead to leave the two words out, so the README names them.
    /// </summary>
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task A_destination_named_true_or_false_is_read_back_from_a_settings_file_as_a_boolean_and_refused(string name)
    {
        using var server = new LoopbackNtfy { Body = Answered };
        var config = Config();
        config[name + "_to"] = SalesTo;
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, server.HostKey, config);
            SettingsBindings.Name(paths, Id, $$"""{"destination":"{{name}}"}""");
        });

        var outcome = await SettingsBindings.Channel(api, Id).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.NotAttempted, "binding_invalid"), (outcome.Result, outcome.Reason));
        Assert.Empty(server.Requests);
    }

    private const string DigestList = "plugins/resend-email.digests";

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
