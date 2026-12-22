using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Routing;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// <c>plugin.set_config</c> and <c>plugin.unset_config</c>: one setting a plugin's manifest declares, written under
/// <c>Plugins:Config:&lt;id&gt;</c> by the runtime's one writer of the settings file, which keeps every byte it does not
/// own, and frozen by the reload in the same act, as a grant is. The verb is stricter than the file: a key the manifest
/// does not declare is refused, where one written by hand still reaches the plugin. The value is a secret of the
/// invocation, and the line the act writes names the declared setting, never the key a destination shaped.
/// </summary>
public sealed class PluginConfigWriteTests
{
    internal const string Provider = "conf-provider";
    internal const string Channel = "conf-channel";
    internal const string Room = "conf-room";

    /// <summary>A provider that declares a secret token, a region and a switch.</summary>
    internal static readonly string ProviderManifest = TestPlugins.Manifest(Provider, extra: """
        capabilities:
          env:
            variables: [CONF_PROVIDER_TOKEN]
        config:
          - key: token
            label: API token
            secret: true
            required: true
            variable: CONF_PROVIDER_TOKEN
          - key: region
            label: Region
            required: true
          - key: create_contacts
            label: Create missing contacts
            values: ["true", "false"]
        """);

    /// <summary>A notification channel whose two settings are read, for a named destination, by keys their templates make.</summary>
    internal static readonly string ChannelManifest = Notifier(Channel, """
          - key: webhook_id
            label: Webhook id
            required: true
            destination_key: "{destination}_webhook_id"
          - key: token
            label: Webhook token
            secret: true
            required: true
            destination_key: "{destination}_token"
        """);

    /// <summary>A notification channel whose one setting is read, for a named destination, by the destination's name itself.</summary>
    internal static readonly string RoomManifest = Notifier(Room, """
          - key: url
            label: Webhook address
            secret: true
            required: true
            destination_key: "{destination}"
        """);

    internal const string NoCode = "export function invoke() { return { result: {} }; }";

    /// <summary>The settings file the runtime starts from: layout, a comment and a setting the writer must keep as they are.</summary>
    internal static readonly string Original =
        "{\n" +
        "    // The machine's own settings.\n" +
        "    \"Dispatcher\": { \"Enabled\": false },\n" +
        $"    \"Plugins\": {{ \"Config\": {{ \"{Provider}\": {{ \"region\": \"eu\" }} }} }}\n" +
        "}\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_declared_setting_set_is_written_in_force_at_once_and_every_other_byte_is_kept()
    {
        await using var api = await StartAsync();
        var reloads = (await LinesAsync(api, JournalKinds.PluginsReloaded)).Items.Count;

        var answer = await SetAsync(api, Provider, "token", "made-up-token-1");

        var settings = File.ReadAllText(api.Paths.UserSettingsFile);
        Assert.StartsWith("{\n    // The machine's own settings.\n    \"Dispatcher\": { \"Enabled\": false },\n", settings, StringComparison.Ordinal);
        Assert.Equal("made-up-token-1", Held(api, Provider, "token"));
        Assert.Equal("eu", Held(api, Provider, "region"));
        Assert.Equal("made-up-token-1", api.Resolve<PluginRegistry>().Snapshot.Find(Provider)!.Config["token"]);
        Assert.True(answer.Activated);
        Assert.Equal(["region", "token"], Plugin(answer, Provider).Config.Set);
        Assert.Equal(reloads + 1, (await LinesAsync(api, JournalKinds.PluginsReloaded)).Items.Count);

        var line = Assert.Single((await LinesAsync(api)).Items);
        Assert.Equal($"{Provider}/token", line.Key);
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["set"] = false }, line.Old));
        Assert.True(JsonNode.DeepEquals(Recorded(Provider, "token", destination: false, set: true), line.New));
        Assert.Equal("set for the test", line.Reason);
    }

    /// <summary>
    /// Taking the setting out takes its key out, and the objects it leaves empty go with it, giving back the bytes the file
    /// held before; the line says the setting held a value and holds none.
    /// </summary>
    [Fact]
    public async Task Unsetting_takes_the_key_out_and_the_objects_it_leaves_empty_go_with_it()
    {
        await using var api = await StartAsync();
        await SetAsync(api, Provider, "token", "made-up-token-1");

        await UnsetAsync(api, Provider, "token");
        Assert.Equal(Original, File.ReadAllText(api.Paths.UserSettingsFile));
        var answer = await UnsetAsync(api, Provider, "region");

        Assert.Empty(Plugin(answer, Provider).Config.Set);
        Assert.Equal(["token", "region"], Plugin(answer, Provider).Config.Missing);
        var left = File.ReadAllText(api.Paths.UserSettingsFile);
        Assert.StartsWith("{\n    // The machine's own settings.\n    \"Dispatcher\": { \"Enabled\": false }", left, StringComparison.Ordinal);
        using (var file = JsonDocument.Parse(left, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }))
        {
            Assert.Equal(["Dispatcher"], file.RootElement.EnumerateObject().Select(member => member.Name));
        }

        var lines = (await LinesAsync(api)).Items;
        Assert.Equal([$"{Provider}/region", $"{Provider}/token", $"{Provider}/token"], lines.Select(line => line.Key));
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["set"] = true }, lines[0].Old));
        Assert.True(JsonNode.DeepEquals(Recorded(Provider, "region", destination: false, set: false), lines[0].New));
    }

    /// <summary>
    /// A key is read for its setting as a configuration key is, without regard to case. A member the file already holds for
    /// it keeps the file's spelling and takes the value in place, and a key the file does not hold is written as the
    /// manifest spells it, so the file never holds the key twice.
    /// </summary>
    [Fact]
    public async Task A_key_is_read_without_regard_to_case_and_a_member_the_file_holds_keeps_the_files_spelling()
    {
        await using var api = await StartAsync(Original.Replace("\"region\"", "\"Region\"", StringComparison.Ordinal));

        await SetAsync(api, Provider, "REGION", "us");
        var answer = await SetAsync(api, Provider, "Token", "made-up-token-1");

        using var file = JsonDocument.Parse(File.ReadAllText(api.Paths.UserSettingsFile), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        var members = file.RootElement.GetProperty("Plugins").GetProperty("Config").GetProperty(Provider).EnumerateObject().ToList();
        Assert.Equal([("Region", "us"), ("token", "made-up-token-1")], members.Select(member => (member.Name, member.Value.GetString())));
        Assert.Equal("us", api.Resolve<PluginRegistry>().Snapshot.Find(Provider)!.Config["region"]);
        Assert.Equal(["Region", "token"], Plugin(answer, Provider).Config.Set);
        Assert.Equal([$"{Provider}/token", $"{Provider}/region"], (await LinesAsync(api)).Items.Select(line => line.Key));
    }

    /// <summary>
    /// A key a setting's template makes for a destination the plugin's binding admits is written as the template makes it,
    /// and its line names the declared setting and says a destination shaped the key, never the key itself: a destination's
    /// name is a person's text, and for a template that is the name alone it is the key.
    /// </summary>
    [Theory]
    [InlineData(Channel, "sales_token", "token", "sales_token")]
    [InlineData(Channel, "Sales-eu_WEBHOOK_ID", null, null)]
    [InlineData(Channel, "sales-eu_WEBHOOK_ID", "webhook_id", "sales-eu_webhook_id")]
    [InlineData(Room, "sales-eu", "url", "sales-eu")]
    [InlineData(Room, "url", "url", "url")]
    public async Task A_key_a_template_makes_is_written_as_the_template_makes_it_and_its_line_names_the_setting(string id, string key, string? entry, string? written)
    {
        await using var api = await StartAsync();

        if (entry is null)
        {
            var refused = await api.PostErrorAsync(Operations.PluginSetConfig, Set(id, key, "made-up-value"), HttpStatusCode.Conflict, Ct);
            Assert.Equal("config_key_undeclared", refused.Code);
            return;
        }

        var answer = await SetAsync(api, id, key, "made-up-value");

        Assert.Equal("made-up-value", Held(api, id, written!));
        Assert.Contains(written!, Plugin(answer, id).Config.Set);
        var line = Assert.Single((await LinesAsync(api)).Items);
        Assert.Equal($"{id}/{entry}", line.Key);
        Assert.True(JsonNode.DeepEquals(Recorded(id, entry, destination: written != entry, set: true), line.New));
        if (written != entry)
        {
            Assert.DoesNotContain(written!, JsonSerializer.Serialize(line), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// A key the manifest does not declare is refused for a set and an unset alike, and nothing is written: one written by
    /// hand still reaches the plugin, and a verb that wrote what no setting reads would mislead whoever ran it. The refusal
    /// never quotes the key: a value typed in its place by habit would be printed back where a transcript keeps it.
    /// </summary>
    [Theory]
    [InlineData(Provider, "colour", true, "conf-provider's manifest declares no such setting, so nothing was written; it declares: token, region, create_contacts.")]
    [InlineData(Provider, "colour", false, "conf-provider's manifest declares no such setting, so nothing was written; it declares: token, region, create_contacts.")]
    [InlineData(Provider, "xoxb-made-up-value-7c41", true, "conf-provider's manifest declares no such setting, so nothing was written; it declares: token, region, create_contacts.")]
    [InlineData(Channel, "Sales Team_token", true, "conf-channel's manifest declares no such setting, so nothing was written; it declares: webhook_id, token; and for a destination its binding admits: {destination}_webhook_id, {destination}_token.")]
    [InlineData(Room, "sales__eu", false, "conf-room's manifest declares no such setting, so nothing was written; it declares: url; and for a destination its binding admits: {destination}.")]
    [InlineData(TestPlugins.FakeProviderId, "token", true, "fake-provider's manifest declares no settings, so nothing was written; a key a plugin reads without declaring it is written into the settings file by hand.")]
    public async Task A_key_the_manifest_does_not_declare_is_refused_and_nothing_is_written(string id, string key, bool set, string message)
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(
            set ? Operations.PluginSetConfig : Operations.PluginUnsetConfig,
            set ? Set(id, key, "made-up-value") : Unset(id, key),
            HttpStatusCode.Conflict,
            Ct);

        Assert.DoesNotContain(key, error.Message, StringComparison.Ordinal);
        Assert.True(error.Details is null or { Count: 0 }, "the refusal carries details, which could quote the key");
        Assert.Equal("config_key_undeclared", error.Code);
        Assert.False(error.Retryable);
        Assert.Equal(message, error.Message);
        Assert.Equal(Original, File.ReadAllText(api.Paths.UserSettingsFile));
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>A value is one line of text a person pasted: each rule it breaks is said by the field and the rule, never the text.</summary>
    [Theory]
    [InlineData(null, "value", "required", "value is required: the text the setting holds, on standard input to jason plugin set-config.")]
    [InlineData("", "value", "required", "value is required: the text the setting holds, on standard input to jason plugin set-config.")]
    [InlineData("made-up\u0001value", "value", "invalid", "value must hold no control character: a line break, a tab or another control character is no part of a setting's text.")]
    [InlineData("made-up\nvalue", "value", "invalid", "value must hold no control character: a line break, a tab or another control character is no part of a setting's text.")]
    [InlineData("made-up-value\u007f", "value", "invalid", "value must hold no control character: a line break, a tab or another control character is no part of a setting's text.")]
    [InlineData("made-up\u0085value", "value", "invalid", "value must hold no control character: a line break, a tab or another control character is no part of a setting's text.")]
    [InlineData("made-up-value\u009f", "value", "invalid", "value must hold no control character: a line break, a tab or another control character is no part of a setting's text.")]
    [InlineData(" made-up-value", "value", "invalid", "value must not begin or end with white space, which a paste often carries and no setting's text holds.")]
    [InlineData("made-up-value ", "value", "invalid", "value must not begin or end with white space, which a paste often carries and no setting's text holds.")]
    public async Task A_value_that_breaks_a_rule_is_refused_by_the_field_and_the_rule(string? value, string field, string code, string message)
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(Operations.PluginSetConfig, Set(Provider, "token", value), HttpStatusCode.BadRequest, Ct);

        var detail = Assert.Single(error.Details!);
        Assert.Equal((field, code, message), (detail.Field, detail.Code, detail.Message));
        Assert.Equal(Original, File.ReadAllText(api.Paths.UserSettingsFile));
    }

    [Fact]
    public async Task A_value_past_four_thousand_characters_and_a_reason_past_two_thousand_are_refused()
    {
        await using var api = await StartAsync();

        await SetAsync(api, Provider, "token", new string('t', PluginConfigService.MaxValueLength));
        var error = await api.PostErrorAsync(
            Operations.PluginSetConfig,
            new { plugin_id = Provider, key = "token", value = new string('t', PluginConfigService.MaxValueLength + 1), reason = new string('r', PluginService.MaxReasonLength + 1) },
            HttpStatusCode.BadRequest,
            Ct);

        Assert.Equal(
            [("reason", "too_long", "reason must be at most 2000 characters."), ("value", "too_long", "value must be at most 4000 characters.")],
            error.Details!.Select(detail => (detail.Field, detail.Code, detail.Message)).Order());
    }

    [Theory]
    [InlineData(null, "token", "plugin_id", "plugin_id is required: the plugin whose setting this is.")]
    [InlineData(Provider, null, "key", "key is required: the key of a setting the plugin's manifest declares, or the key its template makes for a destination.")]
    [InlineData(Provider, " ", "key", "key is required: the key of a setting the plugin's manifest declares, or the key its template makes for a destination.")]
    public async Task The_plugin_and_the_key_are_required(string? id, string? key, string field, string message)
    {
        await using var api = await StartAsync();

        var set = await api.PostErrorAsync(Operations.PluginSetConfig, new { plugin_id = id, key, value = "made-up-value" }, HttpStatusCode.BadRequest, Ct);
        var unset = await api.PostErrorAsync(Operations.PluginUnsetConfig, new { plugin_id = id, key }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal((field, "required", message), (set.Details![0].Field, set.Details[0].Code, set.Details[0].Message));
        Assert.Equal((field, "required", message), (unset.Details![0].Field, unset.Details[0].Code, unset.Details[0].Message));
    }

    /// <summary>
    /// A setting that lists the texts it accepts takes one of them, exactly, and the refusal names the manifest's texts,
    /// never the one sent.
    /// </summary>
    [Fact]
    public async Task A_value_outside_the_texts_a_setting_lists_is_refused_naming_the_manifest_s_texts()
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(Operations.PluginSetConfig, Set(Provider, "create_contacts", "yes-please"), HttpStatusCode.BadRequest, Ct);
        var spelled = await api.PostErrorAsync(Operations.PluginSetConfig, Set(Provider, "create_contacts", "TRUE"), HttpStatusCode.BadRequest, Ct);
        var answer = await SetAsync(api, Provider, "create_contacts", "true");

        var detail = Assert.Single(error.Details!);
        Assert.Equal(("value", "not_allowed", "value must be one of the texts the setting lists: true, false."), (detail.Field, detail.Code, detail.Message));
        Assert.DoesNotContain("yes-please", JsonSerializer.Serialize(error), StringComparison.Ordinal);
        Assert.Equal("not_allowed", Assert.Single(spelled.Details!).Code);
        Assert.Equal("true", Plugin(answer, Provider).Config.Declared![2].Value);
    }

    /// <summary>The state asked for is the state there is: a set the file holds and the load froze, and an unset of a key the file does not hold, write, load and journal nothing.</summary>
    [Fact]
    public async Task A_set_the_file_already_holds_and_an_unset_of_a_key_it_does_not_hold_write_nothing()
    {
        await using var api = await StartAsync();
        var snapshot = api.Resolve<PluginRegistry>().Snapshot.Id;

        var held = await SetAsync(api, Provider, "region", "eu");
        var absent = await UnsetAsync(api, Provider, "token");

        Assert.False(held.Activated);
        Assert.False(absent.Activated);
        Assert.Equal(snapshot, api.Resolve<PluginRegistry>().Snapshot.Id);
        Assert.Equal(Original, File.ReadAllText(api.Paths.UserSettingsFile));
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>
    /// A value written into the file by hand and never reloaded is not in force; setting it writes nothing, since the file
    /// says it already, and puts it in force by the same request, with its line.
    /// </summary>
    [Fact]
    public async Task A_value_written_by_hand_and_not_reloaded_is_put_in_force_without_a_write()
    {
        await using var api = await StartAsync();
        var monitor = api.Resolve<IOptionsMonitor<PluginsOptions>>();
        var byHand = Original.Replace("\"region\": \"eu\"", "\"region\": \"us\"", StringComparison.Ordinal);
        File.WriteAllText(api.Paths.UserSettingsFile, byHand);
        await UntilAsync(() => monitor.CurrentValue.Config[Provider]["region"] == "us");
        Assert.Equal("eu", api.Resolve<PluginRegistry>().Snapshot.Find(Provider)!.Config["region"]);

        var answer = await SetAsync(api, Provider, "region", "us");

        Assert.True(answer.Activated);
        Assert.Equal(byHand, File.ReadAllText(api.Paths.UserSettingsFile));
        Assert.Equal("us", api.Resolve<PluginRegistry>().Snapshot.Find(Provider)!.Config["region"]);
        var line = Assert.Single((await LinesAsync(api)).Items);
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["set"] = true }, line.Old));
    }

    /// <summary>
    /// The set was written; the reload refused it, because the file also holds a route that names no plugin. The file is
    /// put back byte for byte, the setting in force stays, and the answer says so in a setting's words.
    /// </summary>
    [Fact]
    public async Task A_reload_the_set_makes_refuse_puts_the_file_back_and_says_so()
    {
        await using var api = await StartAsync();
        var monitor = api.Resolve<IOptionsMonitor<PluginsOptions>>();
        var broken = Original
            .Replace(
                "\"Dispatcher\": { \"Enabled\": false },",
                "\"Dispatcher\": { \"Enabled\": false },\n    \"Routes\": { \"Operations\": { \"contact.find\": { \"Plugin\": \"no-such-plugin\" } } },",
                StringComparison.Ordinal)
            .Replace("\"region\": \"eu\"", "\"region\": \"eu\", \"legacy\": \"kept\"", StringComparison.Ordinal);
        File.WriteAllText(api.Paths.UserSettingsFile, broken);
        await UntilAsync(() => monitor.CurrentValue.Config[Provider].ContainsKey("legacy"));
        var snapshot = api.Resolve<PluginRegistry>().Snapshot.Id;

        var error = await api.PostErrorAsync(Operations.PluginSetConfig, Set(Provider, "token", "made-up-token-1"), HttpStatusCode.Conflict, Ct);

        Assert.Equal("plugin_reload_rejected", error.Code);
        Assert.Matches(@"^The plugins were not loaded again: \d+ problem\(s\), so the setting was not changed: the settings file was put back as it was\.$", error.Message);
        Assert.Equal(("settings.json", "settings_file_put_back", "The settings file was put back as it was; the settings in force are unchanged."), (error.Details![^1].Field, error.Details[^1].Code, error.Details[^1].Message));
        Assert.Equal(broken, File.ReadAllText(api.Paths.UserSettingsFile));
        Assert.Equal(snapshot, api.Resolve<PluginRegistry>().Snapshot.Id);
        Assert.Empty((await LinesAsync(api)).Items);
    }

    /// <summary>A setting's reload refused after the write says what became of the file in a setting's words.</summary>
    [Theory]
    [InlineData(SettingsPutBack.Held, GlobalRouteWrite.Added, "Another program held the settings file open, so it was not put back: it holds the setting this wrote, which is not in force; the settings in force are unchanged. Take the setting out of the file by hand, or fix what the load refused and run jason plugin reload.")]
    [InlineData(SettingsPutBack.NotWritable, GlobalRouteWrite.TakenAway, "The settings file could not be written again, so it was not put back: the setting this took back is gone from the file and still in force; the settings in force are unchanged. Put the setting back into the file by hand, or fix what the load refused and run jason plugin reload.")]
    public void A_refused_reload_after_a_setting_says_what_became_of_the_file(SettingsPutBack putBack, GlobalRouteWrite write, string detail)
    {
        var rejected = new DomainException(409, "plugin_reload_rejected", "The plugins were not loaded again.", false, [new ErrorDetail("plugins/x", "manifest_invalid", "A package problem.")]);

        var said = RouteService.PutBackSaid(rejected, putBack, write, PluginConfigService.SettingNouns);

        Assert.StartsWith("The plugins were not loaded again: 1 problem(s), so the setting was not changed: ", said.Message, StringComparison.Ordinal);
        Assert.Equal(detail, said.Details![^1].Message);
    }

    /// <summary>
    /// A setting a <c>JASON_</c> variable gives is the variable's, so the file's is not the one in force: both verbs refuse
    /// it as shadowed whatever the file holds, naming the variable and never its value, and nothing is written.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_setting_an_environment_variable_gives_is_refused_as_shadowed(bool set)
    {
        await using var api = await StartAsync(Original, new Dictionary<string, string> { [$"Plugins:Config:{Provider}:region"] = "made-up-from-a-variable" });
        var reloads = (await LinesAsync(api, JournalKinds.PluginsReloaded)).Items.Count;

        var error = await api.PostErrorAsync(
            set ? Operations.PluginSetConfig : Operations.PluginUnsetConfig,
            set ? Set(Provider, "Region", "us") : Unset(Provider, "region"),
            HttpStatusCode.Conflict,
            Ct);

        Assert.Equal("setting_shadowed", error.Code);
        Assert.Equal(
            $"Plugins:Config:{Provider}:<key> is set by the environment variable JASON_Plugins__Config__{Provider}__region, which overrides the settings file, so nothing was written; remove the variable or change it, then restart the runtime.",
            error.Message);
        Assert.DoesNotContain("made-up-from-a-variable", JsonSerializer.Serialize(error), StringComparison.Ordinal);
        Assert.Equal(Original, File.ReadAllText(api.Paths.UserSettingsFile));
        Assert.Equal(reloads, (await LinesAsync(api, JournalKinds.PluginsReloaded)).Items.Count);
        Assert.Empty((await LinesAsync(api)).Items);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_setting_of_a_plugin_that_is_not_loaded_is_refused(bool set)
    {
        await using var api = await StartAsync();

        var error = await api.PostErrorAsync(
            set ? Operations.PluginSetConfig : Operations.PluginUnsetConfig,
            set ? Set("gone", "token", "made-up-value") : Unset("gone", "token"),
            HttpStatusCode.NotFound,
            Ct);

        Assert.Equal("plugin_not_found", error.Code);
        Assert.Equal("No plugin 'gone' is loaded, so no setting was written; jason plugin list names the ones that are, and a package copied in loads at jason plugin reload.", error.Message);
        Assert.Equal(Original, File.ReadAllText(api.Paths.UserSettingsFile));
    }

    /// <summary>
    /// A destination whose match never finished is a question the request could not answer, never a refusal of the key:
    /// it is answered as one to send again, and nothing is written. A setting's own key needs no match.
    /// </summary>
    [Fact]
    public async Task A_destination_whose_match_never_finishes_is_answered_as_one_to_send_again()
    {
        await using var api = await StartAsync(timing: TimingOut.Always(value => value == "sales"));

        var error = await api.PostErrorAsync(Operations.PluginSetConfig, Set(Channel, "sales_token", "made-up-value"), HttpStatusCode.ServiceUnavailable, Ct);
        await SetAsync(api, Channel, "token", "made-up-value");

        Assert.Equal("validation_timed_out", error.Code);
        Assert.True(error.Retryable);
        Assert.Equal(("key", SchemaValidator.PatternTimedOut), (error.Details![0].Field, error.Details[0].Code));
        Assert.Null(TryHeld(api, Channel, "sales_token"));
    }

    private static object Set(string id, string key, string? value) =>
        new { plugin_id = id, key, value, reason = "set for the test" };

    private static object Unset(string id, string key) =>
        new { plugin_id = id, key, reason = "unset for the test" };

    private static Task<PluginRegistryDto> SetAsync(RuntimeApiFixture api, string id, string key, string value) =>
        api.PostOkAsync<PluginRegistryDto>(Operations.PluginSetConfig, Set(id, key, value), Ct);

    private static Task<PluginRegistryDto> UnsetAsync(RuntimeApiFixture api, string id, string key) =>
        api.PostOkAsync<PluginRegistryDto>(Operations.PluginUnsetConfig, Unset(id, key), Ct);

    private static PluginDto Plugin(PluginRegistryDto registry, string id) => registry.Plugins.Single(plugin => plugin.Id == id);

    internal static JsonObject Recorded(string id, string entry, bool destination, bool set) => new()
    {
        ["plugin"] = id,
        ["entry"] = entry,
        ["destination"] = destination,
        ["set"] = set,
    };

    /// <summary>The text the settings file holds for a plugin's key, read as JSON with its comments skipped.</summary>
    private static string Held(RuntimeApiFixture api, string id, string key) =>
        TryHeld(api, id, key) ?? throw new Xunit.Sdk.XunitException($"The settings file holds no {id}/{key}.");

    private static string? TryHeld(RuntimeApiFixture api, string id, string key)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(api.Paths.UserSettingsFile), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        return file.RootElement.TryGetProperty("Plugins", out var plugins)
            && plugins.TryGetProperty("Config", out var config)
            && config.TryGetProperty(id, out var plugin)
            && plugin.TryGetProperty(key, out var value)
                ? value.GetString()
                : null;
    }

    internal static Task<Page<JournalEntryDto>> LinesAsync(RuntimeApiFixture api, string kind = JournalKinds.PluginConfigUpdated) =>
        api.PostOkAsync<Page<JournalEntryDto>>(Operations.JournalList, new { Kind = kind }, Ct);

    private static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!SafeCondition(condition) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25, Ct);
        }

        static bool SafeCondition(Func<bool> condition)
        {
            try
            {
                return condition();
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// The runtime these tests ask, with the three packages installed and the settings file written; with settings its
    /// environment provider holds, as <c>JASON_</c> variables would set them, put into the provider once the configuration
    /// is built and never into this process's environment, which every runtime the suite starts reads.
    /// </summary>
    internal static Task<RuntimeApiFixture> StartAsync(string? settings = null, IReadOnlyDictionary<string, string>? environment = null, PatternTiming? timing = null) =>
        RuntimeApiFixture.StartAsync(
            Ct,
            prepare: paths =>
            {
                TestPlugins.InstallFakeProvider(paths);
                TestPlugins.Write(paths, Provider, ProviderManifest, NoCode);
                TestPlugins.Write(paths, Channel, ChannelManifest, NoCode);
                TestPlugins.Write(paths, Room, RoomManifest, NoCode);
                File.WriteAllText(paths.UserSettingsFile, settings ?? Original, new UTF8Encoding(false));
            },
            configureServices: services =>
            {
                services.AddSingleton(TestPlugins.SearchPath);
                if (timing is not null)
                {
                    services.AddSingleton<PatternTiming>(timing);
                }
            },
            configurationBuilt: environment is null
                ? null
                : configuration =>
                {
                    var variables = configuration.Providers.OfType<EnvironmentVariablesConfigurationProvider>().Single();
                    foreach (var (key, value) in environment)
                    {
                        variables.Set(key, value);
                    }
                });

    private static string Notifier(string id, string config) => $$"""
        manifest_version: 1
        id: {{id}}
        version: 1.0.0
        kind: notification
        contracts:
          protocol: [1]
          operations: [1]
        binding:
          type: object
          properties:
            destination:
              type: string
              pattern: "^[a-z][a-z0-9_-]{0,39}$"
          additionalProperties: false
        config:
        {{config}}
        """;
}
