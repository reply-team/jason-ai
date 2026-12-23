using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Plugins;
using Jason.Runtime.Notifications;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// What the console's Plugins page reads and does, recorded as one story: an installation with a notification plugin
/// that is named as a channel and granted nothing yet, and a subscriber granted what it asks for, beside a release that
/// publishes one of them newer and a third it has not installed. The page reads the plugins, the runtime's report and
/// the subscribed kinds and the channels' tests (none yet), each kind's runs, and sends a kind's earlier lines again; then a
/// person allows the notification
/// plugin its host and takes it back, reloads, and switches its channel off and on; last, a package whose manifest the
/// runtime refuses is placed beside them, a reload is refused, and the plugins are read again. Both packages are stand-ins whose
/// manifests take the shape of the shipped channel and CRM packages, so the files never move with those packages.
/// </summary>
public class PluginsScreenExchangesTests
{
    private const string Chat = "team-chat";
    private const string Crm = "crm-notes";
    private const string Pager = "pager-push";
    private const string Broken = "half-written";

    /// <summary>A manifest with a field no manifest has, which the runtime refuses as a package problem.</summary>
    private const string BrokenManifest =
        """
        manifest_version: 1
        id: half-written
        version: 0.1.0
        kind: notification
        contracts:
          protocol: [1]
          operations: [1]
        colour: blue

        """;

    /// <summary>The paired person the console puts on every write, as the UI's fake client does.</summary>
    private static readonly object Ada = new { type = "human", id = "ada" };

    private static readonly DateTimeOffset Nine = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A digest no installed package has: the release's package when the installed one is not its bytes.</summary>
    private const string OtherBytes = "sha256:7e1a5c0ffee0d15ea5e0ddba11ab1e5ca1ab1e0b5e55ed0ff1ce0fdecade5eed";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string ChatManifest =
        """
        manifest_version: 1
        id: team-chat
        version: 1.0.1
        kind: notification
        name: Team chat
        description: Posts Jason's notifications to one channel of a team chat through a webhook.
        homepage: https://example.org/team-chat
        contracts:
          protocol: [1]
          operations: [1]
        capabilities:
          http:
            hosts: [chat.example.org]
          env:
            variables: [TEAM_CHAT_WEBHOOK_ID, TEAM_CHAT_WEBHOOK_TOKEN]
        binding:
          type: object
          properties:
            destination:
              type: string
          additionalProperties: false

        """;

    private const string CrmManifest =
        """
        manifest_version: 1
        id: crm-notes
        version: 1.0.2
        kind: subscriber
        name: CRM notes
        description: Writes what Jason did and saw as notes on the matching contact of a CRM.
        homepage: https://example.org/crm-notes
        contracts:
          protocol: [1]
        capabilities:
          http:
            hosts: [api.crm.example.org]
          env:
            variables: [CRM_TOKEN]
          api: [read]
        subscriptions:
          - message_sent_observed
          - inbound_reply_observed
          - suppression_added

        """;

    private const string Settings =
        """
        {
          "Dispatcher": { "Enabled": false },
          "Notifications": { "Plugins": { "team-chat": { "Enabled": true } } },
          "Plugins": {
            "Grants": {
              "crm-notes": {
                "Http": [ "api.crm.example.org" ],
                "Api": [ "read" ],
                "Subscriptions": [ "message_sent_observed", "inbound_reply_observed", "suppression_added" ]
              }
            }
          }
        }
        """;

    [Fact]
    public async Task The_plugins_page_reads_the_plugins_their_channel_and_their_kinds_and_a_person_allows_reloads_and_switches()
    {
        string? chatDigest = null;
        await using var api = await RuntimeApiFixture.StartAsync(
            Ct,
            clock: new FixedClock(Nine),
            prepare: paths =>
            {
                File.WriteAllText(paths.UserSettingsFile, Settings, new UTF8Encoding(false));
                var root = TestPlugins.Write(paths, Chat, ChatManifest, "export function invoke() { return { result: { receipt: 'seen' } }; }");
                chatDigest = PackageDigest.Compute(root).Digest;
                TestPlugins.Write(paths, Crm, CrmManifest, "export function invoke() { return { result: {} }; }");
            },
            configureServices: services =>
            {
                services.PostConfigure<NotificationsOptions>(notifications => notifications.Enabled = true);
                services.AddSingleton(_ => ReleasedPlugins.Of(
                    new ReleasedPlugin(Chat, "1.0.1", chatDigest!),
                    new ReleasedPlugin(Crm, "1.0.3", OtherBytes),
                    new ReleasedPlugin(Pager, "1.0.0", OtherBytes)));
            });

        var listed = await api.RecordAsync<JsonObject>(Operations.PluginList, "plugins-page", new { }, Ct);
        Assert.Equal([Crm, Chat], listed["plugins"]!.AsArray().Select(each => (string?)each!["id"]));
        var chat = listed["plugins"]!.AsArray().Single(each => (string?)each!["id"] == Chat)!;
        Assert.Empty(chat["capabilities"]!["http"]!["granted"]!.AsArray());

        var info = await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "plugins-page", new { }, Ct);
        var channel = Assert.Single(info.Notifications!.Channels, each => each.Channel == Chat);
        Assert.True(channel.On);
        Assert.Equal(
            [(Crm, ReleasedPluginState.Behind), (Pager, ReleasedPluginState.NotInstalled), (Chat, ReleasedPluginState.Current)],
            info.ReleasedPlugins!.Select(each => (each.Id, each.State)).OrderBy(each => each.Id, StringComparer.Ordinal));

        var kinds = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "plugins-page", new { }, Ct);
        Assert.Equal(["inbound_reply_observed", "message_sent_observed", "suppression_added"], kinds.Items.Select(each => each.Kind));
        Assert.All(kinds.Items, each => Assert.Equal([Crm], each.Chain));

        // A runtime that says a plugin's settings sends a channel's test too, so the page reads the tests beside the plugins.
        var tested = await api.RecordAsync<Page<JsonObject>>(
            Operations.JournalList, "plugins-page-tested", new { kind = "notification_tested", limit = 50 }, Ct);
        Assert.Empty(tested.Items);

        // The page and the list read the newest run of each kind, for the last run of each and whether it failed.
        Assert.Empty((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "plugins-page-sent-latest", new { kind = "message_sent_observed", limit = 1 }, Ct)).Items);
        Assert.Empty((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "plugins-page-reply", new { kind = "inbound_reply_observed", limit = 1 }, Ct)).Items);
        Assert.Empty((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "plugins-page-suppression", new { kind = "suppression_added", limit = 1 }, Ct)).Items);
        // A kind's History reads its runs whole.
        var runs = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "plugins-page-sent", new { kind = "message_sent_observed" }, Ct);
        Assert.Empty(runs.Items);

        var rewound = await api.RecordAsync<SubscriptionKindDto>(
            Operations.SubscriptionRewind,
            "plugins-page-sent",
            new { kind = "message_sent_observed", since = "2026-10-01T00:00:00Z", actor = Ada },
            Ct);
        Assert.Equal("message_sent_observed", rewound.Kind);

        var granted = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginGrant, "plugins-page-chat-host", new { plugin_id = Chat, capability = "http", entry = "chat.example.org", actor = Ada }, Ct);
        Assert.Equal(["chat.example.org"], granted.Plugins.Single(each => each.Id == Chat).Capabilities.Http!.Granted);

        var revoked = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginRevoke, "plugins-page-chat-host", new { plugin_id = Chat, capability = "http", entry = "chat.example.org", actor = Ada }, Ct);
        Assert.Empty(revoked.Plugins.Single(each => each.Id == Chat).Capabilities.Http!.Granted);

        var reloaded = await api.RecordAsync<PluginRegistryDto>(Operations.PluginReload, "plugins-page", new { actor = Ada }, Ct);
        Assert.True(reloaded.LastReload!.Activated);

        var off = await api.RecordAsync<NotificationsInfo>(Operations.NotificationDisable, "plugins-page-chat", new { channel = Chat, actor = Ada }, Ct);
        Assert.False(off.Channels.Single(each => each.Channel == Chat).On);
        var on = await api.RecordAsync<NotificationsInfo>(Operations.NotificationEnable, "plugins-page-chat", new { channel = Chat, actor = Ada }, Ct);
        Assert.True(on.Channels.Single(each => each.Channel == Chat).On);

        // A package with a field no manifest has: the reload is refused, and the two plugins loaded before it stay.
        TestPlugins.Write(api.Paths, Broken, BrokenManifest, "export function invoke() { return { result: {} }; }");
        var refused = await api.RecordErrorAsync(Operations.PluginReload, "plugins-page-refused", new { actor = Ada }, HttpStatusCode.Conflict, Ct);
        Assert.Equal("plugin_reload_rejected", refused.Code);
        var after = await api.RecordAsync<JsonObject>(Operations.PluginList, "plugins-page-refused", new { }, Ct);
        Assert.Equal([Crm, Chat], after["plugins"]!.AsArray().Select(each => (string?)each!["id"]));
        Assert.False((bool)after["last_reload"]!["activated"]!);
        Assert.Contains(
            after["last_reload"]!["candidates"]!.AsArray(),
            each => (string?)each!["directory"] == Broken && each!["problems"]!.AsArray().Count > 0);
    }
}
