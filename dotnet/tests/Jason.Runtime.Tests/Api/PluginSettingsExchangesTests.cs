using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// A person gives a plugin's settings their values and takes one out, recorded as one story: a subscriber whose manifest
/// declares a secret token, a region, a switch and a choice, with the region already in the settings file, beside a
/// notification plugin whose one setting is read, for a destination, by the key its template makes. The plugins are read,
/// with what the Plugins page reads beside them as it opens; the token is given a value and the switch one of its own
/// texts; the destination's setting is given a value by the key its template makes; a key the manifest does not declare,
/// a text the switch does not list and a value with white space at an end are refused; the token is taken out; last the
/// choice is given the second of its values, as the page saves a pick. Both packages are stand-ins whose manifests are written here, so the files
/// never move with a shipped package.
/// </summary>
public class PluginSettingsExchangesTests
{
    private const string Crm = "crm-sync";
    private const string Chat = "team-room";

    private const string CrmManifest =
        """
        manifest_version: 1
        id: crm-sync
        version: 1.1.0
        kind: subscriber
        name: CRM sync
        description: Copies what Jason did and saw onto the matching contact of a CRM.
        homepage: https://example.org/crm-sync
        contracts:
          protocol: [1]
        capabilities:
          http:
            hosts: [api.crm.example.org]
          env:
            variables: [CRM_SYNC_TOKEN]
        subscriptions:
          - message_sent_observed
        config:
          - key: token
            label: API token
            help: The token the CRM issues under its settings, for an integration.
            secret: true
            required: true
            variable: CRM_SYNC_TOKEN
          - key: region
            label: Region
            help: Where the CRM account is hosted, as eu-west.
            required: true
          - key: create_contacts
            label: Create a contact where none matches
            values: ["true", "false"]
          - key: tier
            label: Plan tier
            help: The CRM plan the account is on, which sets the fields it takes.
            values: [standard, premium]

        """;

    private const string ChatManifest =
        """
        manifest_version: 1
        id: team-room
        version: 1.1.0
        kind: notification
        name: Team room
        description: Posts Jason's notifications to one room of a team chat through its incoming webhook.
        homepage: https://example.org/team-room
        contracts:
          protocol: [1]
          operations: [1]
        capabilities:
          http:
            hosts: [chat.example.org]
        binding:
          type: object
          properties:
            destination:
              type: string
              pattern: "^[a-z][a-z0-9_-]{0,39}$"
          additionalProperties: false
        config:
          - key: webhook_url
            label: Webhook address
            help: The address the chat gives a room's incoming webhook.
            secret: true
            required: true
            destination_key: "{destination}_webhook_url"

        """;

    private const string NoCode = "export function invoke() { return { result: {} }; }";

    private const string Settings =
        """
        {
          "Dispatcher": { "Enabled": false },
          "Plugins": { "Config": { "crm-sync": { "region": "eu-west" } } }
        }
        """;

    /// <summary>The paired person the console puts on every write, as the UI's fake client does.</summary>
    private static readonly object Ada = new { type = "human", id = "ada" };

    private static readonly DateTimeOffset Nine = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_gives_a_plugin_s_settings_their_values_is_refused_three_and_takes_one_out()
    {
        await using var api = await RuntimeApiFixture.StartAsync(
            Ct,
            clock: new FixedClock(Nine),
            configureServices: services => services.AddSingleton(_ => ReleasedPlugins.Of()),
            prepare: paths =>
            {
                File.WriteAllText(paths.UserSettingsFile, Settings, new UTF8Encoding(false));
                TestPlugins.Write(paths, Crm, CrmManifest, NoCode);
                TestPlugins.Write(paths, Chat, ChatManifest, NoCode);
            });

        var listed = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "settings", new { }, Ct);
        Assert.Equal(["region"], Set(listed, Crm));
        Assert.Equal(["token"], Missing(listed, Crm));
        Assert.Null(listed.Plugins.Single(each => each.Id == Crm).Config.Declared!.Single(each => each.Key == "tier").Value);

        // What the Plugins page reads beside the plugins as it opens: the runtime's report, the subscribed kinds and the
        // channels' tests.
        var info = await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "settings", new { }, Ct);
        Assert.Empty(info.ReleasedPlugins!);
        await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "settings", new { }, Ct);
        var tested = await api.RecordAsync<Page<JsonObject>>(
            Operations.JournalList, "settings-tested", new { kind = "notification_tested", limit = 50 }, Ct);
        Assert.Empty(tested.Items);

        var token = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginSetConfig, "settings-token", new { plugin_id = Crm, key = "token", value = "placeholder-value", actor = Ada }, Ct);
        Assert.Equal(["region", "token"], Set(token, Crm));
        Assert.Empty(Missing(token, Crm));

        var switched = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginSetConfig, "settings-switch", new { plugin_id = Crm, key = "create_contacts", value = "false", actor = Ada }, Ct);
        Assert.Equal(["create_contacts", "region", "token"], Set(switched, Crm));
        Assert.Equal("false", switched.Plugins.Single(each => each.Id == Crm).Config.Declared!.Single(each => each.Key == "create_contacts").Value);

        var destination = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginSetConfig, "settings-destination", new { plugin_id = Chat, key = "sales_webhook_url", value = "placeholder-value", actor = Ada }, Ct);
        Assert.Equal(["sales_webhook_url"], Set(destination, Chat));

        var undeclared = await api.RecordErrorAsync(
            Operations.PluginSetConfig, "settings-undeclared", new { plugin_id = Crm, key = "colour", value = "blue", actor = Ada }, HttpStatusCode.Conflict, Ct);
        Assert.Equal("config_key_undeclared", undeclared.Code);

        var notAllowed = await api.RecordErrorAsync(
            Operations.PluginSetConfig, "settings-not-allowed", new { plugin_id = Crm, key = "create_contacts", value = "yes", actor = Ada }, HttpStatusCode.BadRequest, Ct);
        Assert.Equal("not_allowed", Assert.Single(notAllowed.Details!).Code);

        var spaced = await api.RecordErrorAsync(
            Operations.PluginSetConfig, "settings-white-space", new { plugin_id = Crm, key = "region", value = "eu-west ", actor = Ada }, HttpStatusCode.BadRequest, Ct);
        Assert.Equal("value", Assert.Single(spaced.Details!).Field);

        var unset = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginUnsetConfig, "settings-token", new { plugin_id = Crm, key = "token", actor = Ada }, Ct);
        Assert.Equal(["create_contacts", "region"], Set(unset, Crm));
        Assert.Equal(["token"], Missing(unset, Crm));

        var chosen = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginSetConfig, "settings-choice", new { plugin_id = Crm, key = "tier", value = "premium", actor = Ada }, Ct);
        Assert.Equal(["create_contacts", "region", "tier"], Set(chosen, Crm));
        Assert.Equal("premium", chosen.Plugins.Single(each => each.Id == Crm).Config.Declared!.Single(each => each.Key == "tier").Value);
    }

    private static IReadOnlyList<string> Set(PluginRegistryDto registry, string id) => registry.Plugins.Single(each => each.Id == id).Config.Set;

    private static IReadOnlyList<string> Missing(PluginRegistryDto registry, string id) => registry.Plugins.Single(each => each.Id == id).Config.Missing ?? [];
}
