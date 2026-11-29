using System.Text.Json;
using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Tests.Uninstall;
using Jason.Cli.Uninstall;
using Jason.Contracts.Json;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// <c>jason uninstall</c> and Claude Code's plugin jason: its registration taken off through Claude Code's own program where
/// it names this installation, then its folder, the data kept; a registration naming another executable never touched.
/// </summary>
public class CardsPluginUninstallTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task This_installations_registration_is_taken_off_through_Claude_Codes_program_and_then_its_folder()
    {
        using var dir = new TempPaths();
        var claude = await DeployedAsync(dir);

        var (exit, report, _) = await UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(["plugin list --json", "plugin uninstall jason@jason-cards -s user --json", "plugin marketplace list --json", "plugin marketplace remove jason-cards --json"], claude.Shown);
        Assert.Empty(claude.Plugins);
        Assert.Empty(claude.Marketplaces);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        Assert.Contains("Took Claude Code's plugin jason off through Claude Code's own program.", report.Done);
        Assert.Contains("Took the marketplace jason-cards off through Claude Code's own program.", report.Done);
        Assert.True(Directory.Exists(dir.Paths.Root), "the data directory is kept");
    }

    [Fact]
    public async Task Where_the_program_is_not_found_the_folder_goes_and_the_registration_is_named_with_the_lines_that_take_it_off()
    {
        using var dir = new TempPaths();
        var claude = await DeployedAsync(dir);
        claude.Installed = false;

        var (exit, report, _) = await UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        Assert.Contains(
            "The registration of Claude Code's plugin jason was left: Claude Code's program, claude, was not found on the search path. claude plugin uninstall jason@jason-cards -s user, then claude plugin marketplace remove jason-cards take it off.",
            report.Kept);
    }

    [Fact]
    public async Task A_registration_naming_another_executable_is_never_touched()
    {
        using var dir = new TempPaths();
        var claude = await DeployedAsync(dir);
        var otherExecutable = Path.Combine(dir.Paths.Root, "other", "jason.exe");
        var other = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName;
        claude.RegisteredBy(other, otherExecutable);

        var (exit, report, _) = await UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(["plugin list --json", "plugin marketplace list --json"], claude.Shown);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.True(claude.Marketplaces.ContainsKey(CardsPluginFolder.Marketplace));
        Assert.Contains($"Kept the registration of Claude Code's plugin jason that names {otherExecutable}, with the data directory {other}: it may be another installation's.", report.Kept);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
    }

    [Fact]
    public async Task A_take_off_the_program_refuses_is_a_problem_and_the_folder_stays_with_the_registration()
    {
        using var dir = new TempPaths();
        var claude = await DeployedAsync(dir);
        claude.Refuses = "plugin uninstall";

        var (exit, report, _) = await UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Contains(report.Problems, problem => problem.StartsWith("Claude Code's plugin jason was not taken off: 'claude plugin uninstall jason@jason-cards -s user --json' exited 1", StringComparison.Ordinal));
        Assert.True(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
    }

    [Fact]
    public async Task A_dry_run_names_it_in_the_plan_and_runs_nothing()
    {
        using var dir = new TempPaths();
        var claude = await DeployedAsync(dir);

        var (exit, _, output) = await UninstallAsync(dir, claude, human: true, dryRun: true);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Empty(claude.Ran);
        Assert.Contains(
            $"  Claude Code's plugin jason, where Claude Code's program lists it reading from this installation's folder, through Claude Code's own program (claude plugin uninstall jason@jason-cards -s user, then claude plugin marketplace remove jason-cards), then its folder {CardsPluginFolder.Of(dir.Paths)}",
            output,
            StringComparison.Ordinal);
        Assert.True(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
    }

    /// <summary>
    /// The plugin's folder is one of the data directory's own entries, so a purge knows it; one of that name that is not
    /// Jason's is the person's, and the purge keeps it and names it as it keeps anything else of theirs.
    /// </summary>
    [Fact]
    public async Task A_purge_takes_Jasons_folder_and_keeps_one_of_the_name_that_is_not_Jasons()
    {
        using var ours = new TempPaths();
        var claude = await DeployedAsync(ours);
        using var elsewhere = new TempPaths();
        var (oursExit, _, oursSaid) = await UninstallAsync(ours, claude, purgeData: true, installedElsewhere: elsewhere);

        Assert.True(oursExit == ExitCodes.Success, oursSaid);
        Assert.Contains("claude-code", Contracts.Discovery.JasonPaths.OwnEntries);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(ours.Paths)));

        using var theirs = new TempPaths();
        var folder = Directory.CreateDirectory(CardsPluginFolder.Of(theirs.Paths)).FullName;
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "a person's own");
        var (theirsExit, report, theirsSaid) = await UninstallAsync(theirs, new StandInClaudeCode(), purgeData: true, installedElsewhere: elsewhere);

        Assert.True(theirsExit == ExitCodes.Success, theirsSaid);
        Assert.True(File.Exists(Path.Combine(folder, "notes.txt")), "the purge removed a folder of the name that is not Jason's");
        Assert.Contains(report.Kept, line => line.Contains("'claude-code'", StringComparison.Ordinal));
    }

    /// <summary>A take-off the program refuses keeps the folder the registration reads from, through a purge as well.</summary>
    [Fact]
    public async Task A_refused_take_off_keeps_the_folder_through_a_purge()
    {
        using var dir = new TempPaths();
        var claude = await DeployedAsync(dir);
        claude.Refuses = "plugin uninstall";

        using var elsewhere = new TempPaths();
        var (exit, report, said) = await UninstallAsync(dir, claude, purgeData: true, installedElsewhere: elsewhere);

        Assert.True(exit == ExitCodes.ApiError, said);
        Assert.True(Directory.Exists(CardsPluginFolder.Of(dir.Paths)), "the purge removed the folder a registration still reads from");
        Assert.Contains(report.Kept, line => line.Contains("Claude Code's registration of its plugin still reads from that folder", StringComparison.Ordinal));
    }

    private static async Task<StandInClaudeCode> DeployedAsync(TempPaths dir)
    {
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId), error.ToString());
        claude.Ran.Clear();
        return claude;
    }

    /// <param name="installedElsewhere">
    /// Where the executable is installed for a purge, which refuses a data directory that holds the installation itself.
    /// </param>
    private static async Task<(int Exit, UninstallReport Report, string Output)> UninstallAsync(TempPaths dir, StandInClaudeCode claude, bool human = false, bool dryRun = false, bool purgeData = false, TempPaths? installedElsewhere = null)
    {
        var (machine, output, _) = CardsPluginSkillsTests.Machine(dir, claude);
        var env = machine with { Removes = new RecordingRemover { ReallyRemoves = true } };
        if (installedElsewhere is not null)
        {
            env = env with { InstallPath = Path.Combine(installedElsewhere.Paths.Root, "jason.exe") };
        }

        var exit = await UninstallCommand.RunAsync(env, new UninstallOptions(Human: human, DryRun: dryRun, PurgeData: purgeData, Yes: true, Force: false), Ct);

        var said = output.ToString();
        return (exit, human ? null! : JsonSerializer.Deserialize<UninstallReport>(said, JasonJson.Options)!, said);
    }
}
