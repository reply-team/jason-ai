using Jason.Cli.Status;
using Jason.Contracts.Api;

namespace Jason.Cli.Tests.Status;

/// <summary>
/// What jason status says of the plugins after a refused load, by how many are in force: a refused reload leaves the set
/// loaded before it working, and a start with a broken package loads nothing. Neither is ready, since the package that was
/// refused is still there for the next start to refuse.
/// </summary>
public class PluginRegistryCheckTests
{
    private const string Name = "plugin_registry";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1, "The last plugin load was rejected, so the 1 plugin loaded before it is still active; until what was refused is repaired, the next start may load none.")]
    [InlineData(2, "The last plugin load was rejected, so the 2 plugins loaded before it are still active; until what was refused is repaired, the next start may load none.")]
    [InlineData(0, "The last plugin load was rejected, and nothing is loaded.")]
    public async Task A_refused_load_says_how_many_plugins_are_in_force(int active, string fact)
    {
        var (report, exit) = await StatusAsync(active, activated: false);

        var check = Assert.Single(report.Checks, c => c.Name == Name);
        Assert.Equal(fact, check.Fact);
        Assert.Equal(CheckState.Failed, check.State);
        Assert.True(check.Required);
        Assert.Equal("jason plugin reload", check.Fix);
        Assert.False(report.Ready);
        Assert.Equal(ExitCodes.ApiError, exit);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public async Task A_load_that_was_not_refused_is_alive(bool? activated)
    {
        var (report, exit) = await StatusAsync(2, activated);

        var check = Assert.Single(report.Checks, c => c.Name == Name);
        Assert.Equal("Alive: 2 plugins active, snapshot snp_1.", check.Fact);
        Assert.Equal(CheckState.Ok, check.State);
        Assert.True(report.Ready);
        Assert.Equal(ExitCodes.Success, exit);
    }

    private static async Task<(StatusReport Report, int Exit)> StatusAsync(int active, bool? activated)
    {
        using var dir = new TempPaths();
        StatusCommandTests.Running(dir);
        StatusCommandTests.Plugins(dir, new PluginsInfo(active, "snp_1", DateTimeOffset.UnixEpoch, activated));
        var output = new StringWriter();
        var exit = await CliApp.RunAsync(["status"], StatusCommandTests.Machine(dir, output), Ct);
        return (StatusCommandTests.Read(output), exit);
    }
}
