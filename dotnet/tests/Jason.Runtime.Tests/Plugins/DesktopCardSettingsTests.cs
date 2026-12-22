using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Notifications;
using Jason.Contracts.Plugins;
using Jason.Runtime.Notifications;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Documentation;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// An installation that Jason Desktop's old Connect cards set up keeps what they wrote once those cards are gone. Up to 0.52
/// the desktop configured Slack, Telegram, ntfy and the journal forwarder itself, by writing the settings file: each
/// plugin's token and the forwarder's receiver under <c>Plugins:Config:&lt;id&gt;</c>, a notification plugin's target (and
/// ntfy's own server) as its binding under <c>Notifications:Plugins:&lt;id&gt;:Binding</c>, and the hosts it reaches under
/// <c>Plugins:Grants:&lt;id&gt;:Http</c>. The page that replaces the cards reads only what the runtime answers, so the
/// runtime has to answer that file as set up; the journal forwarder's journal kinds, which no card granted, are the one
/// thing the page still asks for. What the page reads of the file is recorded here (the "desktop-cards" exchanges), and
/// the page's own screen test reads it.
/// </summary>
/// <remarks>
/// <c>dotnet/tests/fixtures/settings/desktop-0.52-cards.json</c> is that file, frozen before the cards' code was removed: the
/// desktop's own edit (<c>withPluginConfigured</c> in <c>desktop/src/setup-model.ts</c>, as Jason Desktop 0.52 carried it)
/// was run over an empty settings file, one card after another, with the values the desktop's own tests gave each card,
/// and what it wrote is the fixture, byte for byte. It is never edited by hand: it is what an installation out there holds.
/// </remarks>
public sealed class DesktopCardSettingsTests
{
    private static readonly string[] Cards = ["slack", "telegram", "ntfy", "journal-forwarder"];

    /// <summary>The three cards that named a notification channel; the journal forwarder is a subscriber and names none.</summary>
    private static readonly string[] Channels = ["slack", "telegram", "ntfy"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Nine = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static string Fixture => Path.Combine(RepositoryTree.Root(), "dotnet", "tests", "fixtures", "settings", "desktop-0.52-cards.json");

    private static JsonObject Written() => JsonNode.Parse(File.ReadAllText(Fixture))!.AsObject();

    [Fact]
    public async Task Every_plugin_the_cards_set_up_has_its_settings_declared_and_set_its_grants_given_and_its_channel_ready()
    {
        var written = Written();
        await using var api = await StartAsync(written);

        var plugins = (await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins.ToDictionary(plugin => plugin.Id, StringComparer.Ordinal);

        Assert.Equal(Cards.Order(StringComparer.Ordinal), plugins.Keys.Order(StringComparer.Ordinal));
        foreach (var id in Cards)
        {
            var plugin = plugins[id];
            Assert.True(plugin.Status == PluginStatus.Valid, $"{id}: {string.Join("; ", plugin.Problems.Select(problem => problem.Code))}");

            // Every key the card wrote for the plugin is one its manifest declares and one the runtime reads as set.
            var config = (written["Plugins"]!["Config"] as JsonObject)?[id] as JsonObject;
            var keys = config?.Select(pair => pair.Key).ToArray() ?? [];
            var declared = plugin.Config.Declared;
            Assert.NotNull(declared);
            Assert.All(keys, key => Assert.Contains(key, declared.Select(entry => entry.Key)));
            Assert.Equal(keys.Order(StringComparer.OrdinalIgnoreCase), plugin.Config.Set);
            Assert.Empty(plugin.Config.Missing!);

            // Every host the card granted is granted, so the page asks for no access the card already gave.
            var hosts = written["Plugins"]!["Grants"]![id]!["Http"]!.AsArray().Select(host => host!.GetValue<string>()).ToArray();
            Assert.NotEmpty(hosts);
            Assert.Equal(hosts, plugin.Capabilities.Http!.Granted);
        }

        // Each channel the cards named is ready: a notification given to it now would be launched. Whether it is on is not
        // asked, since every test runtime turns notifications off as a whole so that no test sends anything.
        var info = await api.PostOkAsync<SystemInfoResponse>(Operations.SystemInfo, new { }, Ct);
        foreach (var id in Channels)
        {
            var channel = info.Notifications!.Channels.Single(each => each.Channel == id);
            Assert.Equal((id, ChannelReadiness.Ready, (string?)null), (id, channel.Readiness, channel.ReadinessDetail));
        }
    }

    /// <summary>The same file with Slack's token taken out: the proof above can fail, and says which key it misses.</summary>
    [Fact]
    public async Task The_same_file_without_slack_s_token_says_slack_misses_its_token()
    {
        var written = Written();
        Assert.True(written["Plugins"]!["Config"]!["slack"]!.AsObject().Remove("token"));
        await using var api = await StartAsync(written);

        var slack = (await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins.Single(plugin => plugin.Id == "slack");

        Assert.Equal(PluginStatus.Valid, slack.Status);
        Assert.Empty(slack.Config.Set);
        Assert.Equal(["token"], slack.Config.Missing);
    }

    /// <summary>
    /// ntfy set up on its card with the public server, the card's default: the binding holds the topic alone and the grant
    /// is the manifest's own host, <c>ntfy.sh</c>, as the card wrote it. ntfy reads as set up and its channel as ready.
    /// </summary>
    [Fact]
    public async Task The_file_the_card_wrote_for_ntfy_s_public_server_reads_ntfy_as_set_up()
    {
        var written = Written();
        Assert.True(written["Notifications"]!["Plugins"]!["ntfy"]!["Binding"]!.AsObject().Remove("server"));
        written["Plugins"]!["Grants"]!["ntfy"]!["Http"] = new JsonArray("ntfy.sh");
        await using var api = await StartAsync(written);

        var ntfy = (await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins.Single(plugin => plugin.Id == "ntfy");
        Assert.Equal(PluginStatus.Valid, ntfy.Status);
        Assert.Empty(ntfy.Config.Missing!);
        Assert.Equal(["ntfy.sh"], ntfy.Capabilities.Http!.Granted);

        var info = await api.PostOkAsync<SystemInfoResponse>(Operations.SystemInfo, new { }, Ct);
        var channel = info.Notifications!.Channels.Single(each => each.Channel == "ntfy");
        Assert.Equal((ChannelReadiness.Ready, (string?)null), (channel.Readiness, channel.ReadinessDetail));
    }

    /// <summary>
    /// What the console's Plugins page reads of that file, recorded for its screen test: the plugins, the runtime's report,
    /// the subscribed kinds and the channels' tests. Notifications are on, as they are on an installation the cards set up,
    /// where no card turned them off; the dispatcher is off, so nothing is sent. The release publishes no package here, so
    /// the page's catalog offers none. The forwarder asks for journal kinds and is granted none of them.
    /// </summary>
    [Fact]
    public async Task What_the_plugins_page_reads_of_that_file_is_recorded()
    {
        await using var api = await StartAsync(
            Written(),
            clock: new FixedClock(Nine),
            configureServices: services =>
            {
                services.PostConfigure<NotificationsOptions>(notifications => notifications.Enabled = true);
                services.AddSingleton(_ => ReleasedPlugins.Of());
            });

        var listed = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "desktop-cards", new { }, Ct);
        Assert.Equal(Cards.Order(StringComparer.Ordinal), listed.Plugins.Select(plugin => plugin.Id).Order(StringComparer.Ordinal));
        var forwarder = listed.Plugins.Single(plugin => plugin.Id == "journal-forwarder");
        Assert.NotEmpty(forwarder.Capabilities.Subscriptions!.Requested);
        Assert.Empty(forwarder.Capabilities.Subscriptions.Granted);

        var info = await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "desktop-cards", new { }, Ct);
        Assert.True(info.Notifications!.Enabled);
        Assert.All(Channels, id => Assert.True(info.Notifications.Channels.Single(each => each.Channel == id) is { On: true, Readiness: ChannelReadiness.Ready }));
        Assert.Empty(info.ReleasedPlugins!);

        var kinds = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "desktop-cards", new { }, Ct);
        Assert.DoesNotContain(kinds.Items, each => each.Chain.Contains("journal-forwarder"));

        var tested = await api.RecordAsync<Page<JsonObject>>(
            Operations.JournalList, "desktop-cards-tested", new { kind = "notification_tested", limit = 50 }, Ct);
        Assert.Empty(tested.Items);
    }

    /// <summary>
    /// The same file with Slack's channel taken out, as an installation stands where Slack was placed and given its token
    /// but never named as a channel: what the Plugins page reads of it, and the two acts it makes there, recorded for its
    /// screen test. Slack is named from the page with the channel typed in its form, a target its manifest types
    /// <c>[integer, string]</c>; the journal forwarder's receiver is saved again from its row.
    /// </summary>
    [Fact]
    public async Task What_the_plugins_page_reads_and_writes_where_slack_is_named_as_no_channel_is_recorded()
    {
        var written = Written();
        Assert.True(written["Notifications"]!["Plugins"]!.AsObject().Remove("slack"));
        await using var api = await StartAsync(
            written,
            clock: new FixedClock(Nine),
            configureServices: services =>
            {
                services.PostConfigure<NotificationsOptions>(notifications => notifications.Enabled = true);
                services.AddSingleton(_ => ReleasedPlugins.Of());
            });
        var ada = new { type = "human", id = "ada" };

        var listed = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "desktop-cards-unnamed", new { }, Ct);
        Assert.Equal(Cards.Order(StringComparer.Ordinal), listed.Plugins.Select(plugin => plugin.Id).Order(StringComparer.Ordinal));
        var info = await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "desktop-cards-unnamed", new { }, Ct);
        Assert.DoesNotContain(info.Notifications!.Channels, each => each.Channel == "slack");
        await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "desktop-cards-unnamed", new { }, Ct);
        await api.RecordAsync<Page<JsonObject>>(
            Operations.JournalList, "desktop-cards-unnamed-tested", new { kind = "notification_tested", limit = 50 }, Ct);

        var saved = await api.RecordAsync<PluginRegistryDto>(
            Operations.PluginSetConfig,
            "desktop-cards-unnamed-forwarder-url",
            new { plugin_id = "journal-forwarder", key = "url", value = "https://hooks.example.com:8443/jason", actor = ada },
            Ct);
        Assert.Contains("url", saved.Plugins.Single(plugin => plugin.Id == "journal-forwarder").Config.Set);

        var named = await api.RecordAsync<NotificationsInfo>(
            Operations.NotificationName,
            "desktop-cards-unnamed-slack",
            new { channel = "slack", binding = new { channel = "#sales" }, actor = ada },
            Ct);
        Assert.True(named.Channels.Single(each => each.Channel == "slack") is { Readiness: ChannelReadiness.Ready });
    }

    /// <summary>
    /// A runtime whose plugins are the four packages the release ships, copied as they are, and whose settings file is the
    /// one given, with only the dispatcher turned off, which no card wrote and every test runtime turns off.
    /// </summary>
    private static Task<RuntimeApiFixture> StartAsync(JsonObject settings, TimeProvider? clock = null, Action<IServiceCollection>? configureServices = null) =>
        RuntimeApiFixture.StartAsync(Ct, clock: clock, configureServices: configureServices, prepare: paths =>
        {
            foreach (var id in Cards)
            {
                var root = paths.PluginPackageDirectory(id);
                Directory.CreateDirectory(root);
                foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", id)))
                {
                    File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
                }
            }

            var edited = settings.DeepClone().AsObject();
            edited["Dispatcher"] = new JsonObject { ["Enabled"] = false };
            File.WriteAllText(paths.UserSettingsFile, edited.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
        });
}
