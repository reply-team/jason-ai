using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Notifications;
using Jason.Runtime.Configuration;
using Jason.Runtime.Journal;
using Jason.Runtime.Notifications;
using Jason.Runtime.Tests.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Notifications;

/// <summary>
/// <c>notification.name</c>: one notification plugin named as a channel, with the binding that says where it delivers,
/// through the runtime rather than by a hand edit of the settings file. The binding is written whole to
/// <c>Notifications:Plugins:&lt;id&gt;:Binding</c> through the runtime's one writer of the file, which keeps every byte it
/// does not own, and is in force when the request answers. It is checked first by the checks a notification meets before
/// anything is launched, as the settings file will hand it to the plugin, so a binding this takes is one a notification
/// will try. Its values never travel: the journal line names the binding's properties, and the report names none of it.
/// </summary>
public class NotificationNameTests
{
    /// <summary>A plugin that speaks the delivery contract and takes any binding.</summary>
    private const string Ready = "pager";

    /// <summary>A plugin that speaks the delivery contract and needs a binding naming a chat, as text.</summary>
    private const string Chat = "chat-room";

    /// <summary>A plugin that needs a chat too, and takes it as a number or as text, as an id the settings file reads back is.</summary>
    private const string Phone = "phone";

    /// <summary>A plugin whose binding declares a topic and leaves its other properties open, as the schema dialect allows.</summary>
    private const string Open = "open-room";

    /// <summary>A plugin whose binding takes no property at all: its account is all secrets.</summary>
    private const string Quiet = "quiet-box";

    /// <summary>A provider plugin installed whose executable is missing here, so it is not loaded as valid.</summary>
    private const string Provider = "fake-provider";

    /// <summary>A provider plugin installed and loaded: never a channel, since it declares no delivery contract.</summary>
    private const string Other = "crm";

    /// <summary>A notification plugin that leaves the delivery contract out: never a channel either.</summary>
    private const string Mute = "mute";

    /// <summary>A plugin whose binding names a destination, held to the pattern the shipped ones use, and that reads a token of its own for each.</summary>
    private const string Relay = "relay";

    /// <summary>A settings file that names <see cref="Relay"/> by hand with a destination its pattern admits and no setting can be read for.</summary>
    private const string WithUnreadDestination =
        "{\n" +
        "    \"Dispatcher\": { \"Enabled\": false },\n" +
        "    \"Notifications\": { \"Plugins\": { \"relay\": { \"Binding\": { \"destination\": \"sales__eu\" } } } }\n" +
        "}\n";

    /// <summary>The settings file the runtime starts from: layout, a comment and a setting of the same section the writer must keep.</summary>
    private const string Original =
        "{\n" +
        "    // The machine's own settings.\n" +
        "    \"Dispatcher\": { \"Enabled\": false },\n" +
        "    \"Notifications\": { \"QuietSeconds\": 30 }\n" +
        "}\n";

    private const string WithPager =
        "{\n" +
        "    \"Dispatcher\": { \"Enabled\": false },\n" +
        "    \"Notifications\": { \"Plugins\": { \"pager\": { \"Enabled\": false, \"Binding\": { \"topic\": \"jason\", \"server\": \"https://push.example.com\" } } } }\n" +
        "}\n";

    private const string AllOffAlone = "{\n    \"Dispatcher\": { \"Enabled\": false },\n    \"Notifications\": { \"Enabled\": false }\n}\n";

    private static readonly object Ada = new { type = "human", id = "ada" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Naming_a_plugin_writes_its_binding_keeps_every_other_byte_and_is_in_force_at_once()
    {
        await using var api = await StartAsync();

        var answer = await api.PostOkAsync<NotificationsInfo>(
            Operations.NotificationName, new { channel = Chat, binding = new { chat = "team" }, actor = Ada, reason = "the team's room" }, Ct);

        Assert.True(Channel(answer, Chat).On);
        Assert.Equal(ChannelReadiness.Ready, Channel(answer, Chat).Readiness);
        var text = File.ReadAllText(api.Paths.UserSettingsFile);
        Assert.Contains("    // The machine's own settings.\n    \"Dispatcher\": { \"Enabled\": false },\n", text, StringComparison.Ordinal);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"Dispatcher":{"Enabled":false},"Notifications":{"QuietSeconds":30,"Plugins":{"chat-room":{"Binding":{"chat":"team"}}}}}"""),
            Parsed(text)));
        var entry = InForce(api).Plugins[Chat];
        Assert.True(entry.Enabled);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"chat":"team"}"""), entry.Binding));
        Assert.Equal(30, InForce(api).QuietSeconds);

        var line = Assert.Single((await LinesAsync(api)).Items);
        Assert.Equal($"Notifications:Plugins:{Chat}:Binding", line.Key);
        Assert.Null(line.Old);
        Assert.Equal("""{"properties":["chat"],"undeclared":0}""", line.New!.ToJsonString());
        Assert.Equal("the team's room", line.Reason);
        Assert.Equal(("human", "ada"), (line.Actor.Type.ToString().ToLowerInvariant(), line.Actor.Id));
        Assert.Null(line.CampaignId);
    }

    /// <summary>
    /// A channel named again has its binding replaced whole, never merged, and its switch left as it stands: a channel a
    /// person turned off stays off. The line says the properties before and after; this plugin's binding has no schema, so
    /// it declares none of them and the line counts them.
    /// </summary>
    [Fact]
    public async Task Naming_again_replaces_the_binding_whole_and_leaves_the_switch_as_it_stands()
    {
        await using var api = await StartAsync(WithPager);

        var answer = await api.PostOkAsync<NotificationsInfo>(Operations.NotificationName, new { channel = Ready, binding = new { topic = "alerts" }, actor = Ada }, Ct);

        Assert.False(Channel(answer, Ready).On);
        var written = Parsed(File.ReadAllText(api.Paths.UserSettingsFile))!["Notifications"]!["Plugins"]![Ready]!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"Enabled":false,"Binding":{"topic":"alerts"}}"""), written));
        Assert.False(InForce(api).Plugins[Ready].Enabled);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"topic":"alerts"}"""), InForce(api).Plugins[Ready].Binding));
        var line = Assert.Single((await LinesAsync(api)).Items);
        Assert.Equal("""{"properties":[],"undeclared":2}""", line.Old!.ToJsonString());
        Assert.Equal("""{"properties":[],"undeclared":1}""", line.New!.ToJsonString());
    }

    /// <summary>The binding already in force is the binding asked for: nothing is written and the chronicle says nothing.</summary>
    [Fact]
    public async Task The_binding_in_force_named_again_writes_nothing_and_journals_nothing()
    {
        await using var api = await StartAsync(WithPager);
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        await api.PostOkAsync<NotificationsInfo>(
            Operations.NotificationName, new { channel = Ready, binding = new { server = "https://push.example.com", topic = "jason" }, actor = Ada }, Ct);

        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>
    /// A plugin whose binding takes nothing is named with none: the binding left out is the empty object, written as such,
    /// so the settings name the plugin and a notification would try it.
    /// </summary>
    [Fact]
    public async Task A_plugin_that_needs_no_binding_is_named_with_none()
    {
        await using var api = await StartAsync();

        var answer = await api.PostOkAsync<NotificationsInfo>(Operations.NotificationName, new { channel = Quiet, actor = Ada }, Ct);

        Assert.True(Channel(answer, Quiet).On);
        Assert.Equal(ChannelReadiness.Ready, Channel(answer, Quiet).Readiness);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"Binding":{}}"""),
            Parsed(File.ReadAllText(api.Paths.UserSettingsFile))!["Notifications"]!["Plugins"]![Quiet]));
        Assert.True(InForce(api).Plugins[Quiet].Enabled);
        var line = Assert.Single((await LinesAsync(api)).Items);
        Assert.Null(line.Old);
        Assert.Equal("""{"properties":[],"undeclared":0}""", line.New!.ToJsonString());
    }

    /// <summary>
    /// The settings file reads a string of digits back as a number, so a binding is checked as the file will hand it to the
    /// plugin: an id the plugin takes as a number or as text is named, and the plugin is handed the number; a name its
    /// plugin takes only as text is refused before anything is written, since no notification would be tried with it.
    /// </summary>
    [Fact]
    public async Task A_binding_is_checked_as_the_settings_file_will_hand_it_to_the_plugin()
    {
        await using var api = await StartAsync();

        await api.PostOkAsync<NotificationsInfo>(Operations.NotificationName, new { channel = Phone, binding = new { chat = "-1001234567" }, actor = Ada }, Ct);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"chat":-1001234567}"""), InForce(api).Plugins[Phone].Binding));
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = Chat, binding = new { chat = "12345" }, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("notification_channel_not_configured", error.Code);
        Assert.Equal(("channel", NotAttemptedReasons.BindingInvalid), (error.Details![0].Field, error.Details[0].Code));
        Assert.Contains("/chat", error.Message, StringComparison.Ordinal);
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
        Assert.False(InForce(api).Plugins.ContainsKey(Chat));
    }

    /// <summary>
    /// A binding a notification would not be tried with is refused, saying where it is wrong, and nothing is written: one
    /// its plugin's own schema refuses, and one that holds a property named like a credential, which a binding never does.
    /// </summary>
    [Theory]
    [InlineData(Chat, """{"room":"team"}""", "/chat")]
    [InlineData(Ready, """{"topic":"jason","api_token":"shh"}""", "/api_token is named like a credential")]
    public async Task A_binding_a_notification_would_not_be_tried_with_is_refused_and_nothing_is_written(string channel, string binding, string said)
    {
        await using var api = await StartAsync();
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel, binding = JsonNode.Parse(binding), actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("notification_channel_not_configured", error.Code);
        Assert.False(error.Retryable);
        Assert.StartsWith($"{channel} is not named with this binding: a notification would not be tried with it, as the settings file would hand it to the plugin (", error.Message, StringComparison.Ordinal);
        Assert.Contains(said, error.Message, StringComparison.Ordinal);
        Assert.EndsWith("Nothing is written; give a binding the plugin takes, then try again.", error.Message, StringComparison.Ordinal);
        var detail = Assert.Single(error.Details!);
        Assert.Equal(("channel", NotAttemptedReasons.BindingInvalid), (detail.Field, detail.Code));
        Assert.Contains(said, detail.Message, StringComparison.Ordinal);
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>
    /// An installed plugin that could not deliver is told why, as the switches tell it, before its binding is read: one that
    /// does not declare the delivery contract is no channel whatever it is named with, and one that is not loaded cannot be
    /// told apart until it is.
    /// </summary>
    [Theory]
    [InlineData(Other, NotAttemptedReasons.NotDeclared, "The plugin crm does not declare the delivery contract (a provider plugin declaring no version 1 of the delivery contract), so it is no notification channel, and naming it in the settings file would not make it one.")]
    [InlineData(Mute, NotAttemptedReasons.NotDeclared, "The plugin mute does not declare the delivery contract (a notification plugin declaring no version 1 of the delivery contract), so it is no notification channel, and naming it in the settings file would not make it one.")]
    [InlineData(Provider, NotAttemptedReasons.Unavailable, "The plugin fake-provider is installed but is not loaded, or cannot run on this machine (executable_missing), so it cannot be named a notification channel yet; the list of plugins says why. Once it is loaded, try again.")]
    public async Task An_installed_plugin_that_could_not_deliver_is_told_why_and_nothing_is_written(string channel, string reason, string message)
    {
        await using var api = await StartAsync();
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel, binding = new { chat = "team" }, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("notification_channel_not_configured", error.Code);
        Assert.Equal(message, error.Message);
        var detail = Assert.Single(error.Details!);
        Assert.Equal(("channel", reason), (detail.Field, detail.Code));
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
    }

    [Fact]
    public async Task A_name_that_is_no_plugin_installed_here_is_not_found()
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = "nobody-installed-this", actor = Ada }, HttpStatusCode.NotFound, Ct);

        Assert.Equal("notification_channel_not_found", error.Code);
    }

    /// <summary>The toast takes no binding: it is refused on the field, and the refusal says how it is turned on.</summary>
    [Fact]
    public async Task The_toast_is_refused_on_the_field()
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = "toast", actor = Ada }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal("validation_failed", error.Code);
        var detail = Assert.Single(error.Details!);
        Assert.Equal(("channel", "invalid"), (detail.Field, detail.Code));
        Assert.Equal("channel is a notification plugin's id: the toast takes no binding, and jason notification enable toast turns it on.", detail.Message);
    }

    [Theory]
    [InlineData(null, "required")]
    [InlineData("  ", "required")]
    [InlineData("Not A Channel", "invalid")]
    public async Task A_missing_or_misshapen_channel_is_refused_on_the_field(string? channel, string code)
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal("validation_failed", error.Code);
        Assert.Equal(("channel", code), (error.Details![0].Field, error.Details[0].Code));
    }

    [Fact]
    public async Task A_reason_too_long_is_refused_on_the_field()
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = Ready, reason = new string('x', 2001) }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal(("reason", "too_long"), (error.Details![0].Field, error.Details[0].Code));
    }

    /// <summary>A binding is a JSON object; anything else is not a body this operation reads.</summary>
    [Fact]
    public async Task A_binding_that_is_no_object_is_refused()
    {
        await using var api = await StartAsync();
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = Ready, binding = "topic=jason" }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal("invalid_request", error.Code);
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
    }

    /// <summary>
    /// Keys that differ only in case are one key to the settings file, which could not read the file again: refused on the
    /// field before anything is written, so the file stays one the runtime starts from.
    /// </summary>
    [Fact]
    public async Task A_binding_the_settings_file_could_not_read_back_is_refused_on_the_field()
    {
        await using var api = await StartAsync();
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var error = await api.PostErrorAsync(
            Operations.NotificationName, new { channel = Ready, binding = JsonNode.Parse("""{"topic":"jason","Topic":"other"}"""), actor = Ada }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal("validation_failed", error.Code);
        var detail = Assert.Single(error.Details!);
        Assert.Equal(("binding", "not_representable"), (detail.Field, detail.Code));
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
    }

    /// <summary>Naming changes where a notification goes, not whether one goes: it is written while every notification is off, and the answer says they are.</summary>
    [Fact]
    public async Task While_notifications_are_off_as_a_whole_a_channel_is_still_named()
    {
        await using var api = await StartAsync(AllOffAlone, allOn: false);

        var answer = await api.PostOkAsync<NotificationsInfo>(Operations.NotificationName, new { channel = Chat, binding = new { chat = "team" }, actor = Ada }, Ct);

        Assert.False(answer.Enabled);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"chat":"team"}"""), InForce(api).Plugins[Chat].Binding));
    }

    /// <summary>Which channels tell the person is Jason's own setting: from inside a run it is refused by the header, before the body is read.</summary>
    [Fact]
    public async Task From_inside_a_run_it_is_refused_and_writes_nothing()
    {
        await using var api = await StartAsync();
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);
        var inside = new Dictionary<string, string> { ["Jason-Attempt"] = "att_01K7QN0000000000000000000R" };

        var (status, text) = await api.PostAsync(Operations.NotificationName, new { channel = Chat, binding = new { chat = "team" }, actor = Ada }, inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"answered {(int)status}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error;
        Assert.Equal("decided_inside_a_run", error.Code);
        Assert.Equal(
            "This request comes from inside attempt `att_01K7QN0000000000000000000R`. Nothing inside a run changes Jason itself, and which channels tell the person that something waits for them is part of it: leave it to the person, or raise it as a decision.",
            error.Message);
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
    }

    [Fact]
    public async Task A_binding_an_environment_variable_sets_is_refused_as_shadowed()
    {
        await using var api = await StartAsync(
            configurationBuilt: configuration => configuration.Providers.OfType<EnvironmentVariablesConfigurationProvider>().Single()
                .Set($"Notifications:Plugins:{Chat}:Binding:chat", "ops"));
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = Chat, binding = new { chat = "team" }, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("setting_shadowed", error.Code);
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>
    /// A Notifications section a person broke by hand keeps the runtime on the last settings that validated, so a binding
    /// written beside it would not be in force: the act is refused, the file is put back as the person left it, and the
    /// answer says so.
    /// </summary>
    [Fact]
    public async Task A_name_the_runtime_would_not_put_in_force_is_refused_and_the_file_is_put_back()
    {
        await using var api = await StartAsync();
        const string Broken = "{\n    \"Dispatcher\": { \"Enabled\": false },\n    \"Notifications\": { \"QuietSeconds\": 0 }\n}\n";
        File.WriteAllText(api.Paths.UserSettingsFile, Broken, new UTF8Encoding(false));
        Assert.Null(api.Resolve<SettingsFile>().Read());

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = Chat, binding = new { chat = "team" }, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("setting_not_in_force", error.Code);
        Assert.StartsWith($"Notifications:Plugins:{Chat}:Binding cannot be put in force:", error.Message, StringComparison.Ordinal);
        var last = error.Details![^1];
        Assert.Equal(("settings.json", "settings_file_put_back"), (last.Field, last.Code));
        Assert.Equal("The settings file was put back as it was; the channel in force is unchanged.", last.Message);
        Assert.Equal(Broken, File.ReadAllText(api.Paths.UserSettingsFile));
        Assert.False(InForce(api).Plugins.ContainsKey(Chat));
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>
    /// A binding's values are where a notification goes — a topic on a public server is as good as a password — so they
    /// reach neither the runtime's report nor the chronicle: the report says the channel is named and ready, and the line
    /// names the binding's properties.
    /// </summary>
    [Fact]
    public async Task A_binding_s_values_reach_neither_the_report_nor_the_chronicle()
    {
        await using var api = await StartAsync();
        const string Sentinel = "room-7f3a91c2";

        await api.PostOkAsync<NotificationsInfo>(Operations.NotificationName, new { channel = Chat, binding = new { chat = Sentinel }, actor = Ada }, Ct);

        var (_, report) = await api.PostAsync(Operations.SystemInfo, new { }, Ct);
        var (_, chronicle) = await api.PostAsync(Operations.JournalList, new { }, Ct);
        Assert.Contains(Chat, report, StringComparison.Ordinal);
        Assert.DoesNotContain(Sentinel, report, StringComparison.Ordinal);
        Assert.Contains(JournalKinds.NotificationChannelNamed, chronicle, StringComparison.Ordinal);
        Assert.DoesNotContain(Sentinel, chronicle, StringComparison.Ordinal);
    }

    /// <summary>
    /// A binding's schema may leave its properties open, and a name it does not declare can be a person's own text, an
    /// address say: the line names only the properties the schema declares and counts the rest, so such a name never
    /// travels. Breaks if the line names whatever a binding holds.
    /// </summary>
    [Fact]
    public async Task The_line_names_the_properties_the_schema_declares_and_counts_the_rest()
    {
        await using var api = await StartAsync();
        const string Address = "someone@example.com";

        await api.PostOkAsync<NotificationsInfo>(
            Operations.NotificationName, new { channel = Open, binding = new JsonObject { ["topic"] = "alerts", [Address] = true }, actor = Ada }, Ct);

        var line = Assert.Single((await LinesAsync(api)).Items);
        Assert.Equal("""{"properties":["topic"],"undeclared":1}""", line.New!.ToJsonString());
        var (_, chronicle) = await api.PostAsync(Operations.JournalList, new { }, Ct);
        Assert.DoesNotContain(Address, chronicle, StringComparison.Ordinal);
    }

    /// <summary>
    /// A destination the binding's pattern admits whose key no setting can be read by — <c>{destination}_token</c> makes
    /// <c>sales__eu_token</c> and <c>sales__token</c> of these, and a key holding <c>__</c> is no setting's — is refused
    /// as a binding a notification would not be tried with, and nothing is written: named, the plugin would read that key,
    /// find nothing and fail every notification, and no verb could set it. The refusal names the property, never the name.
    /// Breaks if such a name is taken on its pattern alone.
    /// </summary>
    [Theory]
    [InlineData("sales__eu")]
    [InlineData("sales_")]
    public async Task A_destination_no_setting_can_be_read_for_is_refused_and_nothing_is_written(string destination)
    {
        await using var api = await StartAsync();
        var bytes = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var error = await api.PostErrorAsync(Operations.NotificationName, new { channel = Relay, binding = new { destination }, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("notification_channel_not_configured", error.Code);
        var detail = Assert.Single(error.Details!);
        Assert.Equal(("channel", NotAttemptedReasons.BindingInvalid), (detail.Field, detail.Code));
        Assert.StartsWith("/destination ", detail.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(destination, error.Message, StringComparison.Ordinal);
        Assert.Equal(bytes, File.ReadAllBytes(api.Paths.UserSettingsFile));
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>A destination every setting is read for is named, and the channel is ready: the refusal above is of the name, not of destinations.</summary>
    [Fact]
    public async Task A_destination_every_setting_is_read_for_is_named()
    {
        await using var api = await StartAsync();

        var answer = await api.PostOkAsync<NotificationsInfo>(Operations.NotificationName, new { channel = Relay, binding = new { destination = "sales-eu" }, actor = Ada }, Ct);

        Assert.Equal(ChannelReadiness.Ready, Channel(answer, Relay).Readiness);
    }

    /// <summary>
    /// A binding written by hand with such a destination is said not ready by the runtime's report, with the reason a
    /// notification's line would carry, and the report never names the destination.
    /// </summary>
    [Fact]
    public async Task A_destination_no_setting_can_be_read_for_written_by_hand_is_said_not_ready()
    {
        await using var api = await StartAsync(WithUnreadDestination);

        var (_, report) = await api.PostAsync(Operations.SystemInfo, new { }, Ct);
        var info = await api.PostOkAsync<SystemInfoResponse>(Operations.SystemInfo, new { }, Ct);

        var channel = Channel(info.Notifications!, Relay);
        Assert.Equal(NotAttemptedReasons.BindingInvalid, channel.Readiness);
        Assert.StartsWith("/destination ", channel.ReadinessDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("sales__eu", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_exchanges_are_recorded()
    {
        await using var api = await StartAsync();

        await api.RecordAsync<NotificationsInfo>(Operations.NotificationName, "plugin", new { channel = Chat, binding = new { chat = "team" }, reason = "the team's room" }, Ct);
        await api.RecordAsync<NotificationsInfo>(Operations.NotificationName, "no-binding", new { channel = Quiet }, Ct);
        await api.RecordErrorAsync(Operations.NotificationName, "binding-invalid", new { channel = Chat, binding = new { room = "team" } }, HttpStatusCode.Conflict, Ct);
        await api.RecordErrorAsync(Operations.NotificationName, "not-declared", new { channel = Other }, HttpStatusCode.Conflict, Ct);
        await api.RecordErrorAsync(Operations.NotificationName, "toast", new { channel = "toast" }, HttpStatusCode.BadRequest, Ct);
    }

    private static NotificationChannelInfo Channel(NotificationsInfo info, string name) => info.Channels.Single(channel => channel.Channel == name);

    private static NotificationsOptions InForce(RuntimeApiFixture api) => api.Resolve<LiveSettings<NotificationsOptions>>().Current;

    private static JsonNode? Parsed(string text) => JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });

    private static Task<Page<JournalEntryDto>> LinesAsync(RuntimeApiFixture api) =>
        api.PostOkAsync<Page<JournalEntryDto>>(Operations.JournalList, new { Kind = JournalKinds.NotificationChannelNamed }, Ct);

    /// <summary>
    /// A runtime with notification plugins of every shape and a provider installed, and <paramref name="settings"/> as its
    /// file. A test runtime holds every notification off whatever its file says; this one holds them as
    /// <paramref name="allOn"/> says. Nothing is sent: the dispatcher is off, so no scan runs.
    /// </summary>
    private static Task<RuntimeApiFixture> StartAsync(string settings = Original, Action<IConfigurationRoot>? configurationBuilt = null, bool allOn = true) =>
        RuntimeApiFixture.StartAsync(
            Ct,
            prepare: paths =>
            {
                File.WriteAllText(paths.UserSettingsFile, settings, new UTF8Encoding(false));
                TestPlugins.InstallFakeProvider(paths);
                TestPlugins.Write(paths, Other, TestPlugins.Manifest(Other), Delivers);
                TestPlugins.Write(paths, Mute, $"manifest_version: 1\nid: {Mute}\nversion: 1.0.0\nkind: notification\ncontracts:\n  protocol: [1]\n", Delivers);
                TestPlugins.Write(paths, Ready, Notifier(Ready, string.Empty), Delivers);
                TestPlugins.Write(
                    paths,
                    Chat,
                    Notifier(Chat, "binding:\n  type: object\n  properties:\n    chat:\n      type: string\n  required: [chat]\n  additionalProperties: false\n"),
                    Delivers);
                TestPlugins.Write(
                    paths,
                    Phone,
                    Notifier(Phone, "binding:\n  type: object\n  properties:\n    chat:\n      type: [integer, string]\n  required: [chat]\n  additionalProperties: false\n"),
                    Delivers);
                TestPlugins.Write(paths, Quiet, Notifier(Quiet, "binding:\n  type: object\n  properties: {}\n  additionalProperties: false\n"), Delivers);
                TestPlugins.Write(
                    paths,
                    Relay,
                    Notifier(
                        Relay,
                        "binding:\n  type: object\n  properties:\n    destination:\n      type: string\n      pattern: \"^[a-z][a-z0-9_-]{0,39}$\"\n  additionalProperties: false\n"
                        + "config:\n  - key: token\n    label: Token\n    secret: true\n    required: true\n    destination_key: \"{destination}_token\"\n"),
                    Delivers);
                TestPlugins.Write(paths, Open, Notifier(Open, "binding:\n  type: object\n  properties:\n    topic:\n      type: string\n"), Delivers);
            },
            configureServices: services => services.PostConfigure<NotificationsOptions>(notifications => notifications.Enabled = allOn),
            configurationBuilt: configurationBuilt);

    private const string Delivers = "export function invoke(operation, input, context) { return { result: { receipt: 'seen' } }; }";

    private static string Notifier(string id, string extra) =>
        $"""
        manifest_version: 1
        id: {id}
        version: 1.0.0
        kind: notification
        contracts:
          protocol: [1]
          operations: [1]
        {extra}
        """;
}
