using System.Text.Json.Nodes;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Tests.CardsPlugin;
using Jason.Cli.Update;
using Jason.Contracts.Update;

namespace Jason.Cli.Tests.Update;

/// <summary>
/// <c>jason update rollback</c> and Claude Code's plugin jason: going back to a version with no cards takes the plugin off
/// before that version's executable is put back, since it has no mode the registration starts; going back to one with cards
/// leaves it. The record stays where it holds the person's word that the plugin is off, so updating again keeps it off.
/// </summary>
public sealed class CardsPluginRollbackTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Going_back_to_a_version_with_no_cards_takes_the_plugin_off_first()
    {
        using var installation = await UpdatedAsync(SemanticVersion.Parse("0.51.2"));
        var claude = Registered(installation);
        var rollback = new UpdateRollback(installation.Env with { ClaudeCode = claude }, installation.Update, TimeProvider.System);

        await rollback.RollBackAsync(Ct);

        Assert.Empty(claude.Plugins);
        Assert.Empty(claude.Marketplaces);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(installation.Paths)));
        var took = rollback.Steps.ToList().IndexOf("0.51.2 has no cards: Took Claude Code's plugin jason off through Claude Code's own program.");
        var moved = rollback.Steps.ToList().FindIndex(step => step.StartsWith("moved 9.9.9 aside", StringComparison.Ordinal));
        Assert.True(took >= 0, string.Join(" | ", rollback.Steps));
        Assert.True(moved > took, $"the plugin was not taken off before the executable was put back: {string.Join(" | ", rollback.Steps)}");
        Assert.Contains("0.51.2 has no cards: Took the marketplace jason-cards off through Claude Code's own program.", rollback.Steps);
    }

    [Fact]
    public async Task Going_back_to_a_version_with_cards_leaves_the_plugin_registered()
    {
        using var installation = await UpdatedAsync(SemanticVersion.Parse("0.52.0"));
        var claude = Registered(installation);
        var rollback = new UpdateRollback(installation.Env with { ClaudeCode = claude }, installation.Update, TimeProvider.System);

        await rollback.RollBackAsync(Ct);

        Assert.Empty(claude.Ran);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.True(Directory.Exists(CardsPluginFolder.Of(installation.Paths)));
    }

    /// <summary>
    /// A rollback keeps the record where it holds the person's word that the plugin is off, and takes the rest of the folder
    /// away: going back and updating once more must not register again a plugin the person took off.
    /// </summary>
    [Fact]
    public async Task Going_back_keeps_the_persons_word_that_the_plugin_is_off_and_removes_the_rest()
    {
        using var installation = await UpdatedAsync(SemanticVersion.Parse("0.51.2"));
        var claude = Registered(installation, state: "off", registered: false);
        claude.Plugins.Clear();
        var rollback = new UpdateRollback(installation.Env with { ClaudeCode = claude }, installation.Update, TimeProvider.System);

        await rollback.RollBackAsync(Ct);

        var folder = CardsPluginFolder.Of(installation.Paths);
        Assert.True(Directory.Exists(folder), $"the rollback took the record of the person's word away with the folder: {string.Join(" | ", rollback.Steps)}");
        Assert.Equal([CardsPluginFolder.RecordName], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, CardsPluginFolder.RecordName)))!;
        Assert.Equal("off", record["state"]!.GetValue<string>());
        Assert.Empty(claude.Plugins);
    }

    [Theory]
    [InlineData("0.51.2", false)]
    [InlineData("0.52.0-rc.1", true)]
    [InlineData("0.52.0", true)]
    [InlineData("1.0.0", true)]
    public void A_version_has_cards_from_0_52_on(string version, bool cards) =>
        Assert.Equal(cards, CardsPluginRemoval.HasCards(SemanticVersion.Parse(version)));

    /// <summary>
    /// The first version with cards and the version this tree builds cannot disagree silently. A rollback takes the plugin
    /// off first only when it goes back to a version before <see cref="CardsPluginRemoval.FirstWithCards"/>, so the
    /// executable this tree builds must be one that has cards: a constant set past the tree's version, or a candidate
    /// numbered below it, would have a rollback to this build take the plugin off. And 0.51.2, the last release before
    /// cards, must have none, or a rollback to it would leave a registration naming a mode its executable lacks. For the
    /// release that introduces cards the two hold the constant to the tree's own major and minor.
    /// </summary>
    [Fact]
    public void The_first_version_with_cards_is_never_past_the_version_this_tree_builds()
    {
        var tree = SemanticVersion.Parse(TreeVersion.Prefix());
        Assert.True(
            CardsPluginRemoval.HasCards(tree),
            $"This tree builds {tree}, and CardsPluginRemoval.FirstWithCards is {CardsPluginRemoval.FirstWithCards}: a rollback to this build would take Claude Code's plugin off.");
        Assert.False(
            CardsPluginRemoval.HasCards(SemanticVersion.Parse("0.51.2")),
            $"CardsPluginRemoval.FirstWithCards is {CardsPluginRemoval.FirstWithCards}: a rollback to 0.51.2, which has no cards, would leave Claude Code's plugin registered.");
    }

    /// <summary>
    /// The plugin as a deployment of this installation left it: its folder, the record (written as the file a build writes
    /// it, with every member either shape of the record has), and the account's registration in the stand-in, reading from
    /// that folder.
    /// </summary>
    private static StandInClaudeCode Registered(FakeInstallation installation, string state = "registered", bool registered = true)
    {
        var claude = new StandInClaudeCode();
        var folder = CardsPluginFolder.Of(installation.Paths);
        CardsPluginFolder.Write(folder, installation.InstallPath, installation.Paths.Root, installation.To.ToString());
        File.WriteAllText(Path.Combine(folder, CardsPluginFolder.RecordName), new JsonObject
        {
            ["version"] = 2,
            ["state"] = state,
            ["registered"] = registered,
            ["ever_registered"] = true,
            ["executable"] = installation.InstallPath,
            ["data_dir"] = installation.Paths.Root,
            ["plugin_version"] = installation.To.ToString(),
            ["at"] = "2026-11-29T00:00:00+00:00",
        }.ToJsonString());
        claude.Marketplaces[CardsPluginFolder.Marketplace] = folder;
        claude.Plugins[CardsPluginFolder.PluginId] = (true, installation.To.ToString());
        return claude;
    }

    private static async Task<FakeInstallation> UpdatedAsync(SemanticVersion from)
    {
        var installation = new FakeInstallation();
        installation.WithRuntime();
        await installation.Applier().ApplyAsync(new UpdateRequest(installation.Feed, null, TimeSpan.FromSeconds(5)), Ct);

        // The version gone back to is the one the ledger names, the running build's: named here as the row needs it.
        (installation.Ledger()! with { FromVersion = from }).Write(installation.Update.Ledger);
        return installation;
    }
}
