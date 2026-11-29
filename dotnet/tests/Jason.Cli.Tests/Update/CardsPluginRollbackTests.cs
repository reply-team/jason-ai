using Jason.Cli.CardsPlugin;
using Jason.Cli.Tests.CardsPlugin;
using Jason.Cli.Update;
using Jason.Contracts.Update;

namespace Jason.Cli.Tests.Update;

/// <summary>
/// <c>jason update rollback</c> and Claude Code's plugin jason: going back to a version with no cards takes the plugin off
/// before that version's executable is put back, since it has no mode the registration starts; going back to one with cards
/// leaves it.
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
        Assert.False(Directory.Exists(CardsPluginFolder.Of(installation.Paths)));
        Assert.Equal("0.51.2 has no cards: Took Claude Code's plugin jason off through Claude Code's own program, and its marketplace with it.", rollback.Steps[1]);
        Assert.StartsWith("moved 9.9.9 aside", rollback.Steps[3], StringComparison.Ordinal);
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

    [Theory]
    [InlineData("0.51.2", false)]
    [InlineData("0.52.0-rc.1", true)]
    [InlineData("0.52.0", true)]
    [InlineData("1.0.0", true)]
    public void A_version_has_cards_from_0_52_on(string version, bool cards) =>
        Assert.Equal(cards, CardsPluginRemoval.HasCards(SemanticVersion.Parse(version)));

    private static StandInClaudeCode Registered(FakeInstallation installation)
    {
        var claude = new StandInClaudeCode();
        var folder = CardsPluginFolder.Of(installation.Paths);
        CardsPluginFolder.Write(folder, installation.InstallPath, installation.Paths.Root, installation.To.ToString());
        new CardsPluginRecord(CardsPluginRecord.CurrentVersion, CardsPluginStates.Registered, installation.InstallPath, installation.Paths.Root, installation.To.ToString(), DateTimeOffset.UtcNow)
            .Write(installation.Paths);
        claude.Marketplaces[CardsPluginFolder.Marketplace] = folder;
        claude.Plugins[CardsPluginFolder.PluginId] = (CardsPluginFolder.PluginOf(folder), true, installation.To.ToString());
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
