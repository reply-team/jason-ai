using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Notifications;
using Jason.Contracts.Plugins;
using Jason.Runtime.Tests.Documentation;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// An installation that Jason Desktop's old Connect cards set up reads as set up once those cards are gone. Up to 0.52 the
/// desktop configured Slack, Telegram, ntfy and the journal forwarder itself, by writing the settings file: each plugin's
/// token and the forwarder's receiver under <c>Plugins:Config:&lt;id&gt;</c>, a notification plugin's target (and ntfy's own
/// server) as its binding under <c>Notifications:Plugins:&lt;id&gt;:Binding</c>, and the hosts it reaches under
/// <c>Plugins:Grants:&lt;id&gt;:Http</c>. The page that replaces the cards reads only what the runtime answers, so the
/// runtime has to answer that file as set up.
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
    /// A runtime whose plugins are the four packages the release ships, copied as they are, and whose settings file is the
    /// one given, with only the dispatcher turned off, which no card wrote and every test runtime turns off.
    /// </summary>
    private static Task<RuntimeApiFixture> StartAsync(JsonObject settings) =>
        RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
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
