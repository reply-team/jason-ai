using System.Text.RegularExpressions;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Tests.Documentation;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// Every package the release publishes declares the settings its code reads, under <c>config</c>: the keys
/// <c>host.config</c> reads, which are secrets, which the plugin cannot work without, the variable that stands in for one,
/// the key read for a destination a notification channel's binding names, and the texts a switch accepts. A package that
/// reads no setting says so with <c>config: []</c>, so <c>jason plugin list</c> can say which settings are set and which
/// are missing for every one of them.
/// </summary>
public sealed partial class ShippedPluginConfigTests
{
    private static readonly ManifestBounds Bounds = new(3_600_000, 512);

    /// <summary>One declared setting, as this test compares it: the values a switch accepts joined by a comma.</summary>
    private sealed record Setting(string Key, bool Secret, bool Required, string? Variable, string? DestinationKey, string? Values = null);

    /// <summary>
    /// What each package declares, in the order its manifest lists the settings. The keys the desktop's old setup cards
    /// wrote, <c>token</c> for Slack, Telegram and the journal forwarder and the forwarder's <c>url</c>, are among them, so the
    /// settings of an installation those cards set up read as set.
    /// </summary>
    private static readonly Dictionary<string, Setting[]> Declared = new(StringComparer.Ordinal)
    {
        ["slack"] = [new("token", true, true, "SLACK_BOT_TOKEN", null)],
        ["telegram"] = [new("token", true, true, "TELEGRAM_BOT_TOKEN", null)],
        ["ntfy"] = [],
        ["pushover"] = [new("token", true, true, "PUSHOVER_TOKEN", null), new("user", true, true, "PUSHOVER_USER", null)],
        ["discord"] =
        [
            new("webhook_id", false, true, "DISCORD_WEBHOOK_ID", "{destination}_webhook_id"),
            new("token", true, true, "DISCORD_WEBHOOK_TOKEN", "{destination}_token"),
        ],
        ["teams"] = [new("url", true, true, "TEAMS_WEBHOOK_URL", "{destination}")],
        ["resend-email"] =
        [
            new("api_key", true, true, "RESEND_API_KEY", null),
            new("from", false, true, "RESEND_FROM", null),
            new("to", false, true, "RESEND_TO", "{destination}_to"),
        ],
        ["journal-forwarder"] =
        [
            new("url", false, false, "JOURNAL_FORWARDER_URL", null),
            new("token", true, false, "JOURNAL_FORWARDER_TOKEN", null),
            new("file", false, false, "JOURNAL_FORWARDER_FILE", null),
        ],
        ["hubspot"] = [new("token", true, true, "HUBSPOT_TOKEN", null), new("create_contacts", false, false, null, null, "true,false")],
        ["pipedrive"] = [new("token", true, true, "PIPEDRIVE_API_TOKEN", null), new("create_persons", false, false, null, null, "true,false")],
        ["hunter"] = [new("api_key", true, true, "HUNTER_API_KEY", null)],
        ["apollo"] = [new("api_key", true, true, "APOLLO_API_KEY", null)],
        ["gmail"] = [new("address", false, true, null, null), new("app_password", true, true, null, null), new("name", false, false, null, null)],
        ["attio"] =
        [
            new("token", true, true, "ATTIO_ACCESS_TOKEN", null),
            new("create_persons", false, false, null, null, "true,false"),
            new("list", false, false, null, null),
        ],
        ["notion"] = [new("token", true, true, "NOTION_TOKEN", null), new("database", false, true, null, null)],
        ["people-data-labs"] = [new("api_key", true, true, "PDL_API_KEY", null)],
        ["matrix"] =
        [
            new("token", true, true, "MATRIX_ACCESS_TOKEN", null),
            new("room", false, true, null, null),
            new("homeserver", false, false, null, null),
        ],
        ["salesforce"] =
        [
            new("instance_url", false, true, null, null),
            new("target_org", false, false, null, null),
            new("create_leads", false, false, null, null, "true,false"),
            new("task_status", false, false, null, null),
        ],
        ["reply"] = [],
    };

    public static TheoryData<string> Packages() => new(Declared.Keys.Order(StringComparer.Ordinal));

    /// <summary>Every package the build carries is in the table, so a package added later is not left undeclared.</summary>
    [Fact]
    public void Every_package_in_the_tree_is_in_the_table()
    {
        var tree = Directory.GetDirectories(Path.Combine(RepositoryTree.Root(), "plugins"))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(tree, Declared.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Packages))]
    public void The_package_declares_the_settings_its_code_reads(string id)
    {
        var manifest = Manifest(id);

        Assert.NotNull(manifest.Config);
        var declared = manifest.Config.Select(entry => new Setting(
            entry.Key, entry.Secret, entry.Required, entry.Variable, entry.DestinationKey, entry.Values is null ? null : string.Join(',', entry.Values)));
        Assert.Equal(Declared[id], declared);
        Assert.All(manifest.Config, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Help), $"{id}'s {entry.Key} has no help line."));
    }

    /// <summary>
    /// Every key the package's code names to <c>host.config</c>, directly or through its own reader of a setting, is a key
    /// it declares; a key built from a destination's name is read by a declared template, which the table above holds.
    /// </summary>
    [Theory]
    [MemberData(nameof(Packages))]
    public void Every_key_the_code_names_is_declared(string id)
    {
        var package = Path.Combine(RepositoryTree.Root(), "plugins", id);
        var named = Directory.GetFiles(package, "*.js", SearchOption.AllDirectories)
            .SelectMany(file => KeyRead().Matches(File.ReadAllText(file)))
            .Select(match => match.Groups["key"].Value)
            .Distinct(StringComparer.Ordinal);

        Assert.All(named, key => Assert.Contains(key, Declared[id].Select(setting => setting.Key)));
    }

    private static PluginManifest Manifest(string id)
    {
        var package = Path.Combine(RepositoryTree.Root(), "plugins", id);
        var read = ManifestReader.Read(File.ReadAllText(Path.Combine(package, "plugin.yaml")), id, package, Bounds);
        Assert.True(read.IsValid, string.Join("; ", read.Problems.Select(problem => $"{problem.Code} at {problem.Path}")));
        return read.Manifest!;
    }

    /// <summary><c>host.config("key")</c>, and each package's own reader of a setting, <c>setting("key", …)</c> or <c>secret("key", …)</c>.</summary>
    [GeneratedRegex("""(?:host\.config|\bsetting|\bsecret)\(\s*"(?<key>[a-z][a-z0-9_-]*)"\s*[,)]""")]
    private static partial Regex KeyRead();
}
