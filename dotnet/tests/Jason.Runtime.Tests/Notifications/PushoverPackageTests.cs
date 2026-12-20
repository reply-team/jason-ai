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
/// The Pushover plugin, through the real plugin host, against a stand-in for Pushover's messages endpoint on the loopback
/// interface. The package is copied and the manifest's one host and the one URL constant of <c>main.js</c> are replaced by
/// the stand-in's, which is an edit of the package and so a package of a different identity; the digest test reads the
/// shipped directory. Every answer the stand-in gives is shaped from Pushover's published reference, and each names the
/// part of the page it comes from; no exchange was recorded from the real service. The application tokens and user keys
/// here are made up.
/// </summary>
public sealed class PushoverPackageTests
{
    private const string Id = "pushover";
    private const string TokenVariable = "PUSHOVER_TOKEN";
    private const string UserVariable = "PUSHOVER_USER";

    // Thirty characters of [A-Za-z0-9], the format the page documents for an application token and for a user key, and
    // long enough to be found if they leaked anywhere.
    private const string ConfigToken = "mAdEuPcOnFiGtOkEn0123456789abc";
    private const string ConfigUser = "mAdEuPcOnFiGuSeRkEy0123456789a";
    private const string EnvToken = "mAdEuPeNvTokEn0123456789abcdef";
    private const string EnvUser = "mAdEuPeNvUsErKeY0123456789abcd";

    // The page every exchange below is shaped from, by the part of it that says what the stand-in answers.
    private const string Api = "https://pushover.net/api";

    /// <summary>
    /// A valid request's answer, verbatim from the page's "Response Format": an HTTP 200 whose JSON has a <c>status</c> of 1
    /// and the <c>request</c> token the API gives every call (<see cref="Api"/>).
    /// </summary>
    private const string Answered = """{"status":1,"request":"647d2300-702c-4b38-8b2f-d56326ae460b"}""";

    /// <summary>
    /// The page's one printed error, verbatim: "If any input was invalid, you will receive an HTTP 4xx status, with a JSON
    /// object ... containing a status code of something other than 1, and an errors array detailing which parameters were
    /// invalid" (<see cref="Api"/>, "Response Format").
    /// </summary>
    private const string UserInvalid = """{"user":"invalid","errors":["user identifier is invalid"],"status":0,"request":"5042853c-402d-4a18-abcb-168734a801de"}""";

    /// <summary>The same shape for the other two parameters: the page does not print these bodies, it says the array names the parameters that were invalid.</summary>
    private const string TokenInvalid = """{"token":"invalid","errors":["application token is invalid"],"status":0,"request":"5042853c-402d-4a18-abcb-168734a801de"}""";

    private const string MessageBlank = """{"message":"cannot be blank","errors":["message cannot be blank"],"status":0,"request":"5042853c-402d-4a18-abcb-168734a801de"}""";

    /// <summary>The page's example values of the rate-limit headers (<see cref="Api"/>, "Limitations"), with the account at its limit.</summary>
    private static readonly Dictionary<string, string> AtTheLimit = new()
    {
        ["X-Limit-App-Limit"] = "10000",
        ["X-Limit-App-Remaining"] = "0",
        ["X-Limit-App-Reset"] = "1393653600",
    };

    private static readonly NotificationMessage Message = NotificationComposer.Compose(3, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    /// <summary>
    /// The package copied into a data directory with its host and URL replaced, granted that host and the two variables, and
    /// given the token and the user key under <c>Plugins:Config</c> where the test passes them.
    /// </summary>
    private static void Install(JasonPaths paths, string? host, string? configToken = null, string? configUser = null)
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

        Edit(Path.Combine(root, "plugin.yaml"), "hosts: [api.pushover.net]", $"hosts: [{host}]");
        Edit(Path.Combine(root, "main.js"), "const API = \"https://api.pushover.net/1/messages.json\";", $"const API = \"http://{host}/1/messages.json\";");
        TestPlugins.Grant(paths, Id, http: [host], env: [TokenVariable, UserVariable]);

        var config = new JsonObject();
        if (configToken is not null)
        {
            config["token"] = configToken;
        }

        if (configUser is not null)
        {
            config["user"] = configUser;
        }

        if (config.Count > 0)
        {
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Plugins"]!["Config"] = new JsonObject { [Id] = config };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString());
        }
    }

    private static void Edit(string file, string from, string to)
    {
        var text = File.ReadAllText(file);
        var edited = text.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(text, edited);
        File.WriteAllText(file, edited);
    }

    private static PluginNotificationChannel Channel(RuntimeApiFixture api, JsonObject? binding = null) =>
        new(Id, new NotificationPluginEntry { Binding = binding }, api.Resolve<PluginRegistry>(), api.Resolve<IServiceScopeFactory>());

    /// <summary>Everything the invocations wrote in their own directories (their stderr among it) and everything the runtime wrote under its logs.</summary>
    private static string WrittenFiles(RuntimeApiFixture api)
    {
        var paths = api.Resolve<JasonPaths>();
        return string.Concat(new[] { paths.PluginWorkDirectory, paths.LogsDirectory }
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            .Select(Jason.Runtime.Tests.Integration.FakeHostRuntime.ReadShared));
    }

    /// <summary>Delivers once to a stand-in answering as given, with the secrets in the places the test says; the stand-in and the runtime are returned with the outcome.</summary>
    private static async Task<(ChannelOutcome Outcome, LoopbackNtfy Server, RuntimeApiFixture Api)> DeliverAsync(
        int status,
        string body,
        string? configToken = ConfigToken,
        string? configUser = ConfigUser,
        string? envToken = null,
        string? envUser = null,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        var server = new LoopbackNtfy { Status = status, Body = body, ResponseHeaders = new Dictionary<string, string>(headers ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase) };
        var previousToken = Environment.GetEnvironmentVariable(TokenVariable);
        var previousUser = Environment.GetEnvironmentVariable(UserVariable);
        Environment.SetEnvironmentVariable(TokenVariable, envToken);
        Environment.SetEnvironmentVariable(UserVariable, envUser);
        try
        {
            var api = await PluginInvokerTests.StartAsync(paths => Install(paths, server.HostKey, configToken, configUser));
            var outcome = await Channel(api).DeliverAsync(Message, "ntf_01K0test", Ct);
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
            Environment.SetEnvironmentVariable(UserVariable, previousUser);
        }
    }

    /// <summary>
    /// "Using an HTTPS library ... construct a POST request ... to https://api.pushover.net/1/messages.json" with "the token,
    /// user, device (optional), title (optional), and message parameters in the body of the request", which may be "JSON with a
    /// Content-Type of application/json" (<see cref="Api"/>, "Pushing Messages"). The pointer travels as the message and the
    /// secrets only in the body, never in the URL, where the host would write them in the line about the call.
    /// </summary>
    [Fact]
    public async Task It_posts_the_pointer_as_json_with_both_secrets_in_the_body_and_none_in_the_url()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, headers: new Dictionary<string, string>
        {
            ["X-Limit-App-Limit"] = "10000",
            ["X-Limit-App-Remaining"] = "7496",
            ["X-Limit-App-Reset"] = "1393653600",
        });
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Delivered, "647d2300-702c-4b38-8b2f-d56326ae460b"), (outcome.Result, outcome.Receipt));
            var request = Assert.Single(server.Requests);
            Assert.Equal(("POST", "/1/messages.json", string.Empty), (request.Method, request.Path, request.Query));
            Assert.StartsWith("application/json", request.Headers["Content-Type"], StringComparison.Ordinal);
            Assert.False(request.Headers.ContainsKey("Authorization"));
            Assert.StartsWith("jason-plugin-host/", request.Headers["User-Agent"], StringComparison.Ordinal);
            var body = JsonNode.Parse(request.Body)!.AsObject();
            Assert.Equal(["token", "user", "title", "message"], body.Select(pair => pair.Key));
            Assert.Equal((ConfigToken, ConfigUser, Message.Title, Message.Text), (body["token"]!.GetValue<string>(), body["user"]!.GetValue<string>(), body["title"]!.GetValue<string>(), body["message"]!.GetValue<string>()));
            Assert.DoesNotContain(ConfigToken, outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigUser, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Each answer as the page documents it: a 200 with a status of 1 is queued; a 4xx, or a status other than 1, "your input
    /// was invalid" and "repeating your same request will not work"; a 429 is the monthly limit, which "repeating your same request will not work" past; "a 500 or any other HTTP
    /// response ... means we are having temporary problems" (<see cref="Api"/>, "Response Format", "Limitations", "Being
    /// Friendly to our API"). A parameter the errors name invalid as its token or its user key is unauthorized; any other
    /// refusal is a refusal.
    /// </summary>
    public static TheoryData<int, string, ChannelResult, string?, FailureClass?> DocumentedAnswers() => new()
    {
        { 200, Answered, ChannelResult.Delivered, null, null },
        // A 400 naming the user key, the page's own example.
        { 400, UserInvalid, ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // A 400 naming the application token, in the same shape.
        { 400, TokenInvalid, ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // A 400 naming a blank message: an input Pushover refuses and no credential.
        { 400, MessageBlank, ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // A 4xx whose body is not the JSON the page describes is still "your input was invalid".
        { 400, "", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        { 404, "<html>not found</html>", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // The statuses that mean a credential, with or without a body.
        { 401, "", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        { 403, "", ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        // 429: "further message creation requests ... will be rejected with a 429", and "repeating your same request will not
        // work, no matter how many times you retry it", so it is refused, never tried again.
        { 429, """{"errors":["monthly message limit reached"],"status":0,"request":"5042853c-402d-4a18-abcb-168734a801de"}""", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // "If we issue a 500 or any other HTTP response ... temporary problems".
        { 500, "", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 502, "<html>bad gateway</html>", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 503, "", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        // A redirect is not an answer the page documents and the host never follows it.
        { 302, "", ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
        // A 200 that is not the documented JSON (a proxy's or a gateway's page) is not a delivery, as with Slack and Telegram:
        // nothing may have been queued, so it is unreachable and tried once more.
        { 200, "<html>not json</html>", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, "", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, "{}", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, """{"status":1}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, """{"status":"1","request":"647d2300-702c-4b38-8b2f-d56326ae460b"}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, """{"status":1,"request":""}""", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        { 200, "[1]", ChannelResult.Failed, "notification_unreachable", FailureClass.Transient },
        // A status other than 1 is "your input was invalid" even under a 200, and the errors say which input.
        { 200, UserInvalid, ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent },
        { 200, MessageBlank, ChannelResult.Failed, "notification_refused", FailureClass.Permanent },
    };

    [Theory]
    [MemberData(nameof(DocumentedAnswers))]
    public async Task Its_answers_map_to_the_contract(int status, string body, ChannelResult result, string? code, FailureClass? @class)
    {
        var (outcome, server, api) = await DeliverAsync(status, body);
        using (server)
        await using (api)
        {
            Assert.Equal((result, code, @class), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Single(server.Requests);
            Assert.DoesNotContain(ConfigToken, outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigUser, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Pushover's own words, the errors array of <see cref="Api"/>'s "Response Format", are the detail of a failure after the
    /// package's words, joined and cut at two hundred characters. The status decides what a failure is; the words only say why.
    /// </summary>
    [Theory]
    [InlineData(400, UserInvalid, "Pushover did not accept the credential (400): user identifier is invalid")]
    [InlineData(400, TokenInvalid, "Pushover did not accept the credential (400): application token is invalid")]
    [InlineData(401, "", "Pushover did not accept the credential (401)")]
    [InlineData(403, "", "Pushover did not accept the credential (403)")]
    [InlineData(400, MessageBlank, "Pushover refused the message (400): message cannot be blank")]
    [InlineData(400, """{"errors":["first problem","second problem"],"status":0}""", "Pushover refused the message (400): first problem; second problem")]
    [InlineData(400, """{"errors":"not an array","status":0}""", "Pushover refused the message (400)")]
    [InlineData(400, """{"errors":[1,null,{"a":1}],"status":0}""", "Pushover refused the message (400)")]
    [InlineData(400, "", "Pushover refused the message (400)")]
    [InlineData(500, "", "Pushover cannot take messages for now (500)")]
    [InlineData(302, "", "Pushover refused the message (302)")]
    public async Task Pushover_s_errors_are_the_detail_of_a_failure(int status, string body, string detail)
    {
        var (outcome, server, api) = await DeliverAsync(status, body);
        using (server)
        await using (api)
        {
            Assert.Equal(detail, outcome.Detail);
        }
    }

    [Fact]
    public async Task The_errors_are_cut_to_two_hundred_characters_whatever_pushover_sent()
    {
        var said = string.Concat(Enumerable.Range(0, 4000).Select(index => (char)('a' + (index % 26))));
        var body = new JsonObject { ["errors"] = new JsonArray(said), ["status"] = 0 }.ToJsonString();

        var (outcome, server, api) = await DeliverAsync(400, body);
        using (server)
        await using (api)
        {
            Assert.Equal("Pushover refused the message (400): " + said[..200], outcome.Detail);
        }
    }

    /// <summary>
    /// A 429 says the account's month is spent, and the headers the page documents say how much and until when
    /// (<see cref="Api"/>, "Limitations": the limit, what remains and the Unix time the count resets), so the detail does.
    /// </summary>
    [Fact]
    public async Task A_429_says_what_the_limit_headers_say()
    {
        var (outcome, server, api) = await DeliverAsync(429, """{"errors":["monthly message limit reached"],"status":0}""", headers: AtTheLimit);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_refused", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Equal(
                "Pushover refused the message (429): monthly message limit reached; 0 of 10000 messages left, the count resets at 2014-03-01T06:00:00Z",
                outcome.Detail);
        }
    }

    /// <summary>Headers that are not the numbers the page documents add nothing to the detail, and a 429 without them is only the status and the errors.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("99999999999999999999")]
    public async Task A_limit_header_that_is_not_a_number_is_left_out(string value)
    {
        var (outcome, server, api) = await DeliverAsync(
            429,
            """{"errors":["monthly message limit reached"],"status":0}""",
            headers: new Dictionary<string, string> { ["X-Limit-App-Limit"] = "10000", ["X-Limit-App-Remaining"] = "0", ["X-Limit-App-Reset"] = value });
        using (server)
        await using (api)
        {
            Assert.Equal("Pushover refused the message (429): monthly message limit reached; 0 of 10000 messages left", outcome.Detail);
        }
    }

    /// <summary>The headers are Pushover's on each call to the messages endpoint, so a 5xx that carries them says them too, and one that says only the reset still says that.</summary>
    [Fact]
    public async Task A_5xx_says_the_limit_headers_it_carries()
    {
        var (outcome, server, api) = await DeliverAsync(
            503,
            "",
            headers: new Dictionary<string, string> { ["X-Limit-App-Reset"] = "1393653600" });
        using (server)
        await using (api)
        {
            Assert.Equal("Pushover cannot take messages for now (503): the count resets at 2014-03-01T06:00:00Z", outcome.Detail);
        }
    }

    [Fact]
    public async Task A_429_with_no_headers_has_only_the_status_and_the_errors()
    {
        var (outcome, server, api) = await DeliverAsync(429, """{"errors":["monthly message limit reached"],"status":0}""");
        using (server)
        await using (api)
        {
            Assert.Equal("Pushover refused the message (429): monthly message limit reached", outcome.Detail);
        }
    }

    [Fact]
    public async Task A_receipt_is_the_request_token_cut_at_256_characters()
    {
        var id = new string('7', 300);
        var (outcome, server, api) = await DeliverAsync(200, $$"""{"status":1,"request":"{{id}}"}""");
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Delivered, id[..256]), (outcome.Result, outcome.Receipt));
        }
    }

    [Fact]
    public async Task A_server_that_does_not_answer_is_unreachable_and_the_secrets_are_not_in_the_outcome()
    {
        var host = $"127.0.0.1:{LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host, ConfigToken, ConfigUser));

        var outcome = await Channel(api).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Failed, "notification_unreachable", (FailureClass?)FailureClass.Transient), (outcome.Result, outcome.Code, outcome.Class));
        Assert.DoesNotContain(ConfigToken, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(ConfigUser, outcome.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Both secrets are only ever in the request's body. The whole of every file the invocation and the runtime wrote is read,
    /// and the host's own line about the call is first found in it, so a file that is empty or unread cannot pass for clean.
    /// </summary>
    [Theory]
    [InlineData(200, Answered)]
    [InlineData(400, UserInvalid)]
    [InlineData(429, """{"errors":["monthly message limit reached"],"status":0}""")]
    [InlineData(503, "")]
    public async Task Neither_secret_is_in_any_file_the_run_wrote(int status, string body)
    {
        var (outcome, server, api) = await DeliverAsync(status, body, headers: AtTheLimit);
        using (server)
        await using (api)
        {
            var written = WrittenFiles(api);
            Assert.Contains("\"path\":\"/1/messages.json\"", written, StringComparison.Ordinal);
            Assert.Contains($"\"status\":{status}", written, StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigToken, written, StringComparison.Ordinal);
            Assert.DoesNotContain(ConfigUser, written, StringComparison.Ordinal);
            Assert.DoesNotContain("mAdEuP", written, StringComparison.Ordinal);
            Assert.DoesNotContain("mAdEuP", outcome.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Neither_secret_is_in_any_file_the_run_wrote_when_the_server_does_not_answer()
    {
        var host = $"127.0.0.1:{LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host, ConfigToken, ConfigUser));

        await Channel(api).DeliverAsync(Message, "ntf_01K0test", Ct);

        var written = WrittenFiles(api);
        Assert.Contains("\"path\":\"/1/messages.json\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("mAdEuP", written, StringComparison.Ordinal);
    }

    /// <summary>No secret from either source is a refusal before a request is made: nothing is sent, and the outcome names the setting, never a value.</summary>
    [Theory]
    [InlineData("token")]
    [InlineData("user")]
    [InlineData("both")]
    public async Task A_missing_secret_is_unauthorized_and_nothing_is_sent(string missing)
    {
        var (outcome, server, api) = await DeliverAsync(
            200,
            Answered,
            configToken: missing is "token" or "both" ? null : ConfigToken,
            configUser: missing is "user" or "both" ? null : ConfigUser);
        using (server)
        await using (api)
        {
            Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
            Assert.Empty(server.Requests);
            if (missing is "token" or "both")
            {
                Assert.Contains("Plugins:Config:pushover:token", outcome.Detail, StringComparison.Ordinal);
                Assert.Contains(TokenVariable, outcome.Detail, StringComparison.Ordinal);
            }
            else
            {
                Assert.Contains("Plugins:Config:pushover:user", outcome.Detail, StringComparison.Ordinal);
                Assert.Contains(UserVariable, outcome.Detail, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// A value that is clearly not one — a token is "30 characters long, and may contain the character set [A-Za-z0-9]", and
    /// so is a user key (<see cref="Api"/>, "Application Registration") — is refused before anything is sent, and no value is
    /// repeated: a URL pasted where a key belongs, a value with a space, one of 29 characters or 31, one with a symbol.
    /// </summary>
    [Theory]
    [InlineData("https://pushover.net/api/made-up-pasted-value-0123456789")]
    [InlineData("made up value with spaces 0123456")]
    [InlineData("mAdEuPtooShort0123456789abcde")]
    [InlineData("mAdEuPtooLong0123456789abcdefgh")]
    [InlineData("mAdEuP-hyphen-0123456789abcdef")]
    [InlineData("mAdEuPnewline0123456789abcdefg\n")]
    [InlineData("mAdEuPquote\"0123456789abcdefgh")]
    public async Task A_malformed_secret_is_unauthorized_before_anything_is_sent(string value)
    {
        foreach (var place in new[] { "token", "user" })
        {
            var (outcome, server, api) = await DeliverAsync(
                200,
                Answered,
                configToken: place == "token" ? value : ConfigToken,
                configUser: place == "user" ? value : ConfigUser);
            using (server)
            await using (api)
            {
                Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
                Assert.Empty(server.Requests);
                Assert.Contains(place == "token" ? "application token" : "user key", outcome.Detail, StringComparison.Ordinal);
                Assert.DoesNotContain("mAdEuP", outcome.ToString(), StringComparison.Ordinal);
                Assert.DoesNotContain("made", outcome.ToString(), StringComparison.Ordinal);
                Assert.DoesNotContain("://", outcome.ToString(), StringComparison.Ordinal);
                Assert.DoesNotContain("mAdEuP", WrittenFiles(api), StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task Secrets_in_the_environment_alone_are_used()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, configToken: null, configUser: null, envToken: EnvToken, envUser: EnvUser);
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            var body = JsonNode.Parse(Assert.Single(server.Requests).Body)!.AsObject();
            Assert.Equal((EnvToken, EnvUser), (body["token"]!.GetValue<string>(), body["user"]!.GetValue<string>()));
            var written = WrittenFiles(api);
            Assert.Contains("\"path\":\"/1/messages.json\"", written, StringComparison.Ordinal);
            Assert.DoesNotContain("mAdEuP", written, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_secret_written_in_the_settings_is_read_before_the_environment_and_each_secret_is_read_on_its_own()
    {
        var (outcome, server, api) = await DeliverAsync(200, Answered, configToken: ConfigToken, configUser: null, envToken: EnvToken, envUser: EnvUser);
        using (server)
        await using (api)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            var body = JsonNode.Parse(Assert.Single(server.Requests).Body)!.AsObject();
            Assert.Equal((ConfigToken, EnvUser), (body["token"]!.GetValue<string>(), body["user"]!.GetValue<string>()));
        }
    }

    /// <summary>
    /// A secret of digits alone is a valid one (the format is [A-Za-z0-9]), and a settings file written by hand holds it as
    /// text between quotes. It is read by the runtime from that file, as every setting is, and the plugin gets text: sent as
    /// the digits it was written with, not refused as a value that is not one.
    /// </summary>
    [Fact]
    public async Task A_secret_of_digits_alone_in_the_settings_file_is_read_as_text_and_sent()
    {
        const string Digits = "123456789012345678901234567890";
        const string MoreDigits = "098765432109876543210987654321";
        var (outcome, server, api) = await DeliverAsync(200, Answered, configToken: Digits, configUser: MoreDigits);
        using (server)
        await using (api)
        {
            Assert.Contains($"\"token\":\"{Digits}\"", File.ReadAllText(api.Resolve<JasonPaths>().UserSettingsFile), StringComparison.Ordinal);
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            var body = JsonNode.Parse(Assert.Single(server.Requests).Body)!.AsObject();
            Assert.Equal((Digits, MoreDigits), (body["token"]!.GetValue<string>(), body["user"]!.GetValue<string>()));
        }
    }

    /// <summary>
    /// The README's own entry, written to a real settings file and read back as the runtime reads one: <c>{ "Enabled": true }</c>,
    /// the binding-less form <c>docs/notifications.md</c> names because the settings file drops an empty object, and
    /// <c>{ "Binding": {} }</c>. The channel is resolved from the options the runtime binds, and a notification then reaches
    /// the stand-in. The package tests above build the entry by hand and so never saw an entry as a person writes it.
    /// </summary>
    [Theory]
    [InlineData("""{ "Enabled": true }""")]
    [InlineData("""{ "Binding": {} }""")]
    public async Task A_plugin_set_up_in_a_settings_file_as_its_readme_says_delivers(string entry)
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
                  "Notifications": { "Plugins": { "pushover": {{entry}} } },
                  "Plugins": {
                    "Grants": { "pushover": { "Http": [ "{{server.HostKey}}" ] } },
                    "Config": { "pushover": { "token": "{{ConfigToken}}", "user": "{{ConfigUser}}" } }
                  }
                }
                """);
        });

        var options = api.Resolve<IOptionsMonitor<NotificationsOptions>>().CurrentValue;
        var channel = Assert.Single(api.Resolve<INotificationChannels>().Resolve(options), candidate => candidate.Name == Id);
        var outcome = await channel.DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Delivered, "647d2300-702c-4b38-8b2f-d56326ae460b"), (outcome.Result, outcome.Receipt));
        var body = JsonNode.Parse(Assert.Single(server.Requests).Body)!.AsObject();
        Assert.Equal((ConfigToken, ConfigUser), (body["token"]!.GetValue<string>(), body["user"]!.GetValue<string>()));
    }

    /// <summary>The binding names an account and never a credential, and Pushover's account is the two secrets: the binding takes no field at all, so a secret put in it is refused and never sent.</summary>
    [Theory]
    [InlineData("""{"token":"mAdEuPbindingToken0123456789ab"}""")]
    [InlineData("""{"user":"mAdEuPbindingUser0123456789abc"}""")]
    [InlineData("""{"device":"droid4"}""")]
    public async Task A_binding_takes_no_field(string binding)
    {
        using var server = new LoopbackNtfy { Body = Answered };
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, server.HostKey, ConfigToken, ConfigUser));

        var outcome = await Channel(api, JsonNode.Parse(binding)!.AsObject()).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.NotAttempted, "binding_invalid"), (outcome.Result, outcome.Reason));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task An_empty_binding_is_the_binding()
    {
        using var server = new LoopbackNtfy { Body = Answered };
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, server.HostKey, ConfigToken, ConfigUser));

        var outcome = await Channel(api, []).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
    }

    /// <summary>
    /// With no host granted, which is how the package stands right after it is installed, there is no http capability to call
    /// with, and Jason records <c>capability_not_granted</c>; with a host granted that is not the one the plugin calls, the
    /// host refuses that call and Jason records <c>http_host_not_allowed</c>. Neither sends anything.
    /// </summary>
    [Theory]
    [InlineData("no grant", "capability_not_granted")]
    [InlineData("another host", "http_host_not_allowed")]
    public async Task A_host_that_is_not_granted_is_a_recorded_failure(string grant, string code)
    {
        using var server = new LoopbackNtfy { Body = Answered };
        var other = $"127.0.0.1:{LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, server.HostKey, ConfigToken, ConfigUser);
            if (grant == "another host")
            {
                // The manifest declares both hosts, so the grant of the other one is honoured, and the call to the first is refused.
                Edit(Path.Combine(paths.PluginPackageDirectory(Id), "plugin.yaml"), $"hosts: [{server.HostKey}]", $"hosts: [{server.HostKey}, {other}]");
                TestPlugins.Grant(paths, Id, http: [other], env: [TokenVariable, UserVariable]);
            }
            else
            {
                TestPlugins.Grant(paths, Id, http: null, env: [TokenVariable, UserVariable]);
            }
        });

        var outcome = await Channel(api).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Failed, code, (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task The_shipped_package_loads_as_a_notification_plugin_asking_for_the_one_host_and_the_two_variables()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(PluginKind.Notification, plugin.Manifest.Kind);
        Assert.Equal("1.0.2", plugin.Manifest.Version);
        Assert.Contains(DeliveryContract.CurrentVersion, plugin.Manifest.Contracts.Operations);
        Assert.Equal(["api.pushover.net"], plugin.Manifest.Capabilities.Http!.Hosts);
        Assert.False(plugin.Manifest.Capabilities.Http!.AnyGrantedHost);
        Assert.Equal([TokenVariable, UserVariable], plugin.Manifest.Capabilities.Env!.Variables);
    }

    [Fact]
    public void The_url_is_one_constant_on_a_line_of_its_own()
    {
        var lines = File.ReadAllLines(Path.Combine(Shipped, "main.js"));

        Assert.Single(lines, line => line == "const API = \"https://api.pushover.net/1/messages.json\";");
        Assert.Single(lines, line => line.Contains("pushover.net", StringComparison.Ordinal) && !line.TrimStart().StartsWith("//", StringComparison.Ordinal));
    }

    private const string DigestList = "plugins/pushover.digests";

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
