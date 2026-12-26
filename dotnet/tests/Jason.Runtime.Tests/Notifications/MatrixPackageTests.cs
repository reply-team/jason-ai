using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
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
/// The Matrix plugin, through the real plugin host, against a stand-in homeserver on the loopback interface. The shipped
/// package is copied whole, the stand-in's host granted and its address set, as the README tells a person to do for a
/// homeserver of their own, so what runs here is the package a release publishes. No exchange was recorded from a real
/// homeserver: each is shaped from Matrix's client-server specification
/// (https://spec.matrix.org/latest/client-server-api/), and the one the specification does not list, a message sent with
/// <c>POST</c>, from the source of the two servers that take it: Synapse's <c>register_txn_path</c>
/// (https://github.com/element-hq/synapse/blob/develop/synapse/rest/client/room.py) and Dendrite's
/// <c>/rooms/{roomID}/send/{eventType}</c>
/// (https://github.com/element-hq/dendrite/blob/main/clientapi/routing/routing.go).
/// </summary>
public sealed class MatrixPackageTests
{
    private const string Id = "matrix";
    private const string TokenVariable = "MATRIX_ACCESS_TOKEN";

    // Made up, and long enough to be found if they leaked anywhere.
    private const string Token = "mct_MadeUpAccessToken0123456789_abcdef";
    private const string EnvToken = "mct_MadeUpEnvToken9876543210_fedcba";
    private const string Room = "!MadeUpRoomOpaque:example.com";

    private const string RoomPath = "/_matrix/client/v3/rooms/" + Room;
    private const string EncryptionPath = RoomPath + "/state/m.room.encryption";
    private const string SendPath = RoomPath + "/send/m.room.message";

    private static readonly NotificationMessage Message = NotificationComposer.Compose(3, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    private static Dictionary<string, string> Settings(LoopbackHomeserver server) =>
        new() { ["token"] = Token, ["room"] = Room, ["homeserver"] = server.Address };

    /// <summary>The shipped package copied into a data directory, granted the host and the variable, and given its settings.</summary>
    private static void Install(JasonPaths paths, string? host, IReadOnlyDictionary<string, string>? config)
    {
        var root = paths.PluginPackageDirectory(Id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        TestPlugins.Grant(paths, Id, http: host is null ? null : [host], env: [TokenVariable]);
        if (config is not null)
        {
            Edit(paths, settings =>
            {
                var values = new JsonObject();
                foreach (var (key, value) in config)
                {
                    values[key] = value;
                }

                settings["Plugins"]!["Config"] = new JsonObject { [Id] = values };
            });
        }
    }

    private static void Edit(JasonPaths paths, Action<JsonObject> edit)
    {
        var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
        edit(settings);
        File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
    }

    /// <summary>Everything the invocations wrote in their own directories and every log file the runtime wrote.</summary>
    private static string Written(RuntimeApiFixture api)
    {
        var paths = api.Resolve<JasonPaths>();
        return string.Concat(new[] { paths.PluginWorkDirectory, paths.LogsDirectory }
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            .Select(Jason.Runtime.Tests.Integration.FakeHostRuntime.ReadShared));
    }

    /// <summary>One delivery, the token's variable set (or not) for the length of the call.</summary>
    private static async Task<ChannelOutcome> DeliverAsync(
        IReadOnlyDictionary<string, string>? config,
        string? grant,
        JsonObject? binding = null,
        string? env = null,
        Action<RuntimeApiFixture>? inspect = null)
    {
        Environment.SetEnvironmentVariable(TokenVariable, env);
        try
        {
            await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, grant, config));
            var channel = new PluginNotificationChannel(Id, new NotificationPluginEntry { Binding = binding }, api.Resolve<PluginRegistry>(), api.Resolve<IServiceScopeFactory>());
            var outcome = await channel.DeliverAsync(Message, "ntf_01K0test", Ct);
            inspect?.Invoke(api);
            return outcome;
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, null);
        }
    }

    private static Task<ChannelOutcome> DeliverAsync(LoopbackHomeserver server) => DeliverAsync(Settings(server), server.HostKey);

    private static void AssertFailed(ChannelOutcome outcome, string code, FailureClass @class) =>
        Assert.Equal((ChannelResult.Failed, code, (FailureClass?)@class), (outcome.Result, outcome.Code, outcome.Class));

    /// <summary>
    /// The state read is the specification's (<c>GET /rooms/{roomId}/state/{eventType}/{stateKey}</c>, 404 where "the room has
    /// no state with the given type or key"), the token a bearer header ("Using access tokens"), and the empty
    /// <c>m.mentions</c> its way to say a message mentions nobody ("User and room mentions").
    /// </summary>
    [Fact]
    public async Task It_asks_whether_the_room_is_encrypted_and_then_posts_the_pointer_mentioning_nobody()
    {
        using var server = new LoopbackHomeserver();

        var outcome = await DeliverAsync(server);

        Assert.Equal((ChannelResult.Delivered, LoopbackHomeserver.EventId), (outcome.Result, outcome.Receipt));
        Assert.Equal([("GET", EncryptionPath), ("POST", SendPath)], server.Requests.Select(request => (request.Method, request.Target)));
        Assert.All(server.Requests, request => Assert.Equal($"Bearer {Token}", request.Headers["Authorization"]));
        var body = new JsonObject { ["msgtype"] = "m.text", ["body"] = Message.Text, ["m.mentions"] = new JsonObject() };
        Assert.Equal(body.ToJsonString(), JsonNode.Parse(server.Requests[1].Body)!.ToJsonString());
    }

    /// <summary>An encrypted room answers with the content of its <c>m.room.encryption</c> event, and nothing is posted to it.</summary>
    [Fact]
    public async Task An_encrypted_room_is_refused_and_nothing_is_posted_to_it()
    {
        using var server = new LoopbackHomeserver { Encryption = new(200, """{"algorithm":"m.megolm.v1.aes-sha2"}""") };

        var outcome = await DeliverAsync(server);

        AssertFailed(outcome, "notification_refused", FailureClass.Permanent);
        Assert.Contains("the room is encrypted", outcome.Detail, StringComparison.Ordinal);
        Assert.Equal("GET", Assert.Single(server.Requests).Method);
    }

    /// <summary>
    /// Only Matrix's own <c>M_NOT_FOUND</c> says the room is unencrypted. Any other answer leaves the question open, so nothing
    /// is posted: a page some other server gives, an endpoint it does not know, a failure that may pass.
    /// </summary>
    [Theory]
    [InlineData(404, "<html>not here</html>", "notification_refused", FailureClass.Permanent)]
    [InlineData(404, """{"errcode":"M_UNRECOGNIZED","error":"Unrecognized request"}""", "notification_refused", FailureClass.Permanent)]
    [InlineData(200, "<html>a web app</html>", "notification_refused", FailureClass.Permanent)]
    [InlineData(302, "", "notification_refused", FailureClass.Permanent)]
    [InlineData(400, """{"errcode":"M_INVALID_PARAM","error":"made up"}""", "notification_refused", FailureClass.Permanent)]
    [InlineData(401, """{"errcode":"M_UNKNOWN_TOKEN","error":"made up"}""", "notification_unauthorized", FailureClass.Permanent)]
    [InlineData(403, """{"errcode":"M_FORBIDDEN","error":"made up"}""", "notification_refused", FailureClass.Permanent)]
    [InlineData(429, """{"errcode":"M_LIMIT_EXCEEDED","error":"made up"}""", "notification_unreachable", FailureClass.Transient)]
    [InlineData(502, "", "notification_unreachable", FailureClass.Transient)]
    public async Task Nothing_is_posted_until_the_homeserver_says_the_room_is_unencrypted(int status, string body, string code, FailureClass @class)
    {
        using var server = new LoopbackHomeserver { Encryption = new(status, body) };

        var outcome = await DeliverAsync(server);

        AssertFailed(outcome, code, @class);
        Assert.Equal("GET", Assert.Single(server.Requests).Method);
    }

    /// <summary>
    /// The answers to the message: the specification's "Common error codes" and "Rate limiting", and <c>M_UNRECOGNIZED</c>
    /// under a 404 or a 405 from a homeserver that has no <c>POST</c> there.
    /// </summary>
    [Theory]
    [InlineData(401, """{"errcode":"M_UNKNOWN_TOKEN","error":"made up"}""", "notification_unauthorized", FailureClass.Permanent, "(401 M_UNKNOWN_TOKEN)")]
    [InlineData(403, """{"errcode":"M_FORBIDDEN","error":"made up"}""", "notification_refused", FailureClass.Permanent, "(403 M_FORBIDDEN)")]
    [InlineData(405, """{"errcode":"M_UNRECOGNIZED","error":"made up"}""", "notification_refused", FailureClass.Permanent, "does not take a message sent with POST")]
    [InlineData(404, """{"errcode":"M_UNRECOGNIZED","error":"made up"}""", "notification_refused", FailureClass.Permanent, "does not take a message sent with POST")]
    [InlineData(405, "", "notification_refused", FailureClass.Permanent, "does not take a message sent with POST")]
    [InlineData(404, """{"errcode":"M_NOT_FOUND","error":"made up"}""", "notification_refused", FailureClass.Permanent, "refused the message (404 M_NOT_FOUND)")]
    [InlineData(413, """{"errcode":"M_TOO_LARGE","error":"made up"}""", "notification_refused", FailureClass.Permanent, "(413 M_TOO_LARGE)")]
    [InlineData(400, """{"errcode":"made up","error":"made up"}""", "notification_refused", FailureClass.Permanent, "(400)")]
    [InlineData(500, """{"errcode":"M_UNKNOWN","error":"made up"}""", "notification_unreachable", FailureClass.Transient, "(500 M_UNKNOWN)")]
    [InlineData(200, "<html>made up</html>", "notification_unreachable", FailureClass.Transient, "not the one Matrix documents")]
    [InlineData(200, "{}", "notification_unreachable", FailureClass.Transient, "not the one Matrix documents")]
    public async Task Its_answers_to_the_message_map_to_the_contract_and_its_text_is_never_repeated(int status, string body, string code, FailureClass @class, string words)
    {
        using var server = new LoopbackHomeserver { Send = new(status, body) };

        var outcome = await DeliverAsync(server);

        AssertFailed(outcome, code, @class);
        Assert.Contains(words, outcome.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("made up", outcome.ToString(), StringComparison.Ordinal);
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task A_429_says_the_seconds_its_retry_after_gives()
    {
        using var server = new LoopbackHomeserver { Send = new(429, """{"errcode":"M_LIMIT_EXCEEDED","error":"made up"}""", RetryAfter: "17") };

        var outcome = await DeliverAsync(server);

        AssertFailed(outcome, "notification_unreachable", FailureClass.Transient);
        Assert.Contains("retry after 17 s", outcome.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    /// A message taken whose answer was lost is unreachable, which the runtime tries once more: the README says the pointer may
    /// then be posted twice, since a <c>POST</c> carries no transaction id.
    /// </summary>
    [Fact]
    public async Task A_lost_answer_to_the_message_is_transient()
    {
        using var server = new LoopbackHomeserver { Send = new(0, string.Empty, Lost: true) };

        var outcome = await DeliverAsync(server);

        AssertFailed(outcome, "notification_unreachable", FailureClass.Transient);
        Assert.Contains(server.Requests, request => request.Method == "POST");
        Assert.DoesNotContain(server.HostKey, outcome.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false, EnvToken)]
    [InlineData(false, true, Token)]
    [InlineData(true, true, Token)]
    public async Task The_token_comes_from_the_settings_first_and_the_granted_variable_after(bool env, bool configured, string sent)
    {
        using var server = new LoopbackHomeserver();
        var config = Settings(server);
        if (!configured)
        {
            config.Remove("token");
        }

        var outcome = await DeliverAsync(config, server.HostKey, env: env ? EnvToken : null);

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        Assert.All(server.Requests, request => Assert.Equal($"Bearer {sent}", request.Headers["Authorization"]));
    }

    /// <summary>
    /// What cannot be sent, or could not be masked in the path the plugin host logs, is refused before any request and never
    /// repeated: a room's address, an id with an escape or too short to mask, a homeserver with a path.
    /// </summary>
    [Theory]
    [InlineData("token", null, "notification_unauthorized")]
    [InlineData("token", "mct_Sentinel with a space", "notification_unauthorized")]
    [InlineData("room", null, "notification_refused")]
    [InlineData("room", "#Sentinel:example.com", "notification_refused")]
    [InlineData("room", "!Sentinel/../other", "notification_refused")]
    [InlineData("room", "!Sentinel%3Aexample.com", "notification_refused")]
    [InlineData("room", "!Sentinel?x=1", "notification_refused")]
    [InlineData("room", "!short", "notification_refused")]
    [InlineData("homeserver", "Sentinel.example.com", "notification_refused")]
    [InlineData("homeserver", "https://Sentinel.example.com/_matrix", "notification_refused")]
    [InlineData("homeserver", "https://user@Sentinel.example.com", "notification_refused")]
    public async Task A_setting_that_is_missing_or_wrong_is_refused_before_any_request(string key, string? value, string code)
    {
        using var server = new LoopbackHomeserver();
        var config = Settings(server);
        config.Remove(key);
        if (value is not null)
        {
            config[key] = value;
        }

        var outcome = await DeliverAsync(config, server.HostKey);

        AssertFailed(outcome, code, FailureClass.Permanent);
        Assert.Contains(key, outcome.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("Sentinel", outcome.ToString(), StringComparison.Ordinal);
        Assert.Empty(server.Requests);
    }

    /// <summary>
    /// Without a homeserver the plugin asks matrix.org's own, the host its manifest names: here another is granted, so the
    /// plugin host refuses it before any request. A person's own is refused the same way until it is granted.
    /// </summary>
    [Fact]
    public async Task Without_a_homeserver_it_is_matrix_org_s_and_a_host_not_granted_is_refused()
    {
        using var server = new LoopbackHomeserver();
        var config = Settings(server);
        config.Remove("homeserver");

        var outcome = await DeliverAsync(config, server.HostKey);

        AssertFailed(outcome, "http_host_not_allowed", FailureClass.Permanent);
        Assert.Contains("'matrix-client.matrix.org'", outcome.Detail, StringComparison.Ordinal);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task With_no_host_granted_the_call_is_refused_as_not_granted()
    {
        using var server = new LoopbackHomeserver();

        var outcome = await DeliverAsync(Settings(server), grant: null);

        AssertFailed(outcome, "capability_not_granted", FailureClass.Permanent);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task A_binding_with_any_field_is_refused()
    {
        using var server = new LoopbackHomeserver();

        var outcome = await DeliverAsync(Settings(server), server.HostKey, new JsonObject { ["room"] = Room });

        Assert.Equal((ChannelResult.NotAttempted, NotAttemptedReasons.BindingInvalid), (outcome.Result, outcome.Reason));
        Assert.DoesNotContain(Room, outcome.ToString(), StringComparison.Ordinal);
        Assert.Empty(server.Requests);
    }

    /// <summary>The README's entry, <c>{ "Enabled": true }</c>, and its settings, read from a real settings file by the runtime.</summary>
    [Fact]
    public async Task A_plugin_enabled_alone_in_a_settings_file_as_its_readme_says_delivers()
    {
        using var server = new LoopbackHomeserver();
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, server.HostKey, Settings(server));
            Edit(paths, settings => settings["Notifications"] = new JsonObject
            {
                ["Plugins"] = new JsonObject { [Id] = new JsonObject { ["Enabled"] = true } },
            });
        });
        var options = api.Resolve<IOptionsMonitor<NotificationsOptions>>().CurrentValue;
        var channel = Assert.Single(api.Resolve<INotificationChannels>().Resolve(options), candidate => candidate.Name == Id);

        var outcome = await channel.DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
    }

    /// <summary>
    /// The room's id stands in the path of both requests, and the host logs a path; the token stands in a header. Neither, nor
    /// the pointer's text, nor what a homeserver says of the account, is in any line the host or the runtime wrote or in any
    /// outcome. The host's own lines about both calls are there, the id masked in them.
    /// </summary>
    [Theory]
    [InlineData(200, false)]
    [InlineData(403, false)]
    [InlineData(500, false)]
    [InlineData(0, true)]
    public async Task No_token_room_or_text_is_in_any_line_written_or_any_outcome(int status, bool lost)
    {
        const string Account = "@made-up-account:example.com";
        using var server = new LoopbackHomeserver();
        if (status != 200)
        {
            server.Send = new(status, $$"""{"errcode":"M_FORBIDDEN","error":"User {{Account}} not in room {{Room}}"}""", Lost: lost);
        }

        var written = string.Empty;
        var outcome = await DeliverAsync(Settings(server), server.HostKey, inspect: api => written = Written(api));

        Assert.Contains("\"source\":\"host\"", written, StringComparison.Ordinal);
        Assert.Contains("\"path\":\"/_matrix/client/v3/rooms/[redacted]/state/m.room.encryption\"", written, StringComparison.Ordinal);
        Assert.Contains("\"path\":\"/_matrix/client/v3/rooms/[redacted]/send/m.room.message\"", written, StringComparison.Ordinal);
        foreach (var part in new[] { Token, "MadeUpRoomOpaque", Account, Message.Text })
        {
            Assert.DoesNotContain(part, written, StringComparison.Ordinal);
            Assert.DoesNotContain(part, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Every character an id may hold reaches the homeserver as it was set and is masked in the host's line, the ones JSON
    /// writes as escapes included; so is an id of room version 12, which names no server.
    /// </summary>
    [Theory]
    [InlineData("!aB3._~!$&'()*+,;=:@-z:example.com:8448")]
    [InlineData("!31hneApxJ_1o-63DmFrpeqnkFfWppnzWso1JvH3ogLM")]
    public async Task Every_id_it_takes_is_sent_as_it_is_and_masked(string room)
    {
        using var server = new LoopbackHomeserver();
        var config = Settings(server);
        config["room"] = room;

        var written = string.Empty;
        var outcome = await DeliverAsync(config, server.HostKey, inspect: api => written = Written(api));

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        Assert.Equal($"/_matrix/client/v3/rooms/{room}/send/m.room.message", server.Requests[1].Target);
        Assert.Contains("\"path\":\"/_matrix/client/v3/rooms/[redacted]/send/m.room.message\"", written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_shipped_package_loads_as_a_notification_plugin_asking_for_one_host_and_one_variable()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null, config: null));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(PluginKind.Notification, plugin.Manifest.Kind);
        Assert.Contains(DeliveryContract.CurrentVersion, plugin.Manifest.Contracts.Operations);
        Assert.True(plugin.Manifest.Capabilities.Http!.AnyGrantedHost);
        Assert.Equal(["matrix-client.matrix.org"], plugin.Manifest.Capabilities.Http.Hosts);
        Assert.Equal([TokenVariable], plugin.Manifest.Capabilities.Env!.Variables);
    }

    private const string DigestList = "plugins/matrix.digests";

    /// <summary>
    /// A package's version is its content: the digest of the shipped directory has one line on the list beside it for the
    /// version the manifest names, and that line is the last.
    /// </summary>
    [Fact]
    [Critical(Family.R1, "a package's version is its content")]
    public void The_package_is_the_digest_its_version_has_on_the_list()
    {
        var root = RepositoryTree.Root();
        var package = Path.Combine(root, "plugins", Id);
        var version = YamlToJson.Convert(File.ReadAllText(Path.Combine(package, "plugin.yaml")))!["version"]!.GetValue<string>();
        var line = $"{version} {PackageDigest.Compute(package).Digest}";

        var listed = File.ReadAllLines(Path.Combine(root, DigestList)).Where(entry => entry.Length > 0 && !entry.StartsWith('#')).ToList();
        foreach (var entry in listed)
        {
            Assert.True(IsListLine(entry), $"Not a line of {DigestList}: '{entry}'. A line is a bare X.Y.Z, a space and the package's sha256:digest.");
        }

        Assert.True(listed.Count > 0, $"{DigestList} has no line. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
        var versions = listed.Select(entry => entry.Split(' ')[0]).ToList();
        Assert.True(versions.Distinct(StringComparer.Ordinal).Count() == versions.Count, $"{DigestList} names a version twice; a version has one line and a line is never changed.");
        Assert.True(
            listed[^1] == line,
            $"The last line of {DigestList} is the shipped package's, version {version}. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
    }

    private static bool IsListLine(string entry) =>
        Regex.IsMatch(entry, "^((0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)) (sha256:[0-9a-f]{64})$", RegexOptions.CultureInvariant);
}
