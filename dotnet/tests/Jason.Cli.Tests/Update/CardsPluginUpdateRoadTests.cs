using System.Text.Json;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Commands;
using Jason.Cli.Skills;
using Jason.Cli.Tests.Autostart;
using Jason.Cli.Tests.CardsPlugin;
using Jason.Cli.Update;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Update;

namespace Jason.Cli.Tests.Update;

/// <summary>
/// Claude Code's plugin on the update's road: <c>jason update apply</c> and its finish hand the skills step a program of
/// Claude Code's (a stand-in here), whose lines go to stderr; what became of the plugin rides in the <c>skills</c> part and
/// never fails the update; and the first placement follows the rule an update keeps, only where that run redeployed the
/// runtime skills into Claude Code's root for this installation. The skills come from a directory of the test's own, read
/// where it stands, so nothing is fetched.
/// </summary>
public sealed class CardsPluginUpdateRoadTests
{
    private const string Before = "0.52.0";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_update_carries_the_plugin_with_the_stand_in_it_is_handed_and_says_its_lines_on_stderr()
    {
        using var installation = new FakeInstallation();
        var claude = new StandInClaudeCode();
        await InstallAsync(installation, claude);
        claude.Ran.Clear();

        var applier = Applier(installation, claude);
        var ledger = await applier.ApplyAsync(Request(installation), Ct);

        Assert.Equal(UpdateStep.Complete, ledger.Step);
        Assert.Equal(["plugin list --json", "plugin update jason@jason-cards -s user --json", "plugin list --json"], claude.Shown);
        Assert.Equal(installation.To.ToString(), claude.Plugins[CardsPluginFolder.PluginId].Version);
        Assert.Contains("Running: claude plugin update jason@jason-cards -s user --json", installation.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Running: claude", installation.Out.ToString(), StringComparison.Ordinal);
        Assert.Contains($"skills: Claude Code's plugin jason was updated from {Before} to {installation.To}; a session started from now on loads it.", applier.Steps);
    }

    [Fact]
    public async Task A_refusal_rides_in_the_skills_part_naming_its_repair_and_never_fails_the_update()
    {
        using var installation = new FakeInstallation();
        var claude = new StandInClaudeCode();
        await InstallAsync(installation, claude);
        claude.Refuses = "plugin update";

        var exit = await UpdateCommands.ApplyAsync(Env(installation, claude), installation.Feed.AbsoluteUri, null, 0, human: false, Ct);

        Assert.True(exit == ExitCodes.Success, $"The update exited {exit}: {installation.Error}");
        var answer = JsonSerializer.Deserialize<UpdateApplyResponse>(installation.Out.ToString(), JasonJson.Options)!;
        Assert.Equal("complete", answer.Step);
        Assert.Equal(installation.To.ToString(), installation.Installed());
        var line = Assert.Single(answer.Steps, step => step.StartsWith("skills: Claude Code's plugin jason", StringComparison.Ordinal));
        Assert.StartsWith("skills: Claude Code's plugin jason was not registered: 'claude plugin update jason@jason-cards -s user --json' exited 1", line, StringComparison.Ordinal);
        Assert.EndsWith("Run: jason skills install.", line, StringComparison.Ordinal);
    }

    /// <summary>
    /// An installation with no record of the plugin, not the account's own, whose update redeploys the runtime skills into
    /// Claude Code's root: <c>jason update apply</c> places nothing there.
    /// </summary>
    [Fact]
    public async Task An_update_apply_places_nothing_for_the_first_time_where_the_installation_is_not_the_accounts_own()
    {
        using var installation = new FakeInstallation();
        await InstallAsync(installation, claude: null);
        var claude = new StandInClaudeCode();

        var ledger = await Applier(installation, claude).ApplyAsync(Request(installation), Ct);

        Assert.Equal(UpdateStep.Complete, ledger.Step);
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(installation.Paths)));
    }

    /// <summary>
    /// The account's own installation updated from a version before the plugin: the new build's skills step redeploys its
    /// runtime skills into Claude Code's root with its own role skills, and places the plugin once.
    /// </summary>
    [Fact]
    public async Task An_update_apply_of_the_accounts_own_installation_places_it_once()
    {
        using var installation = new FakeInstallation(dataFolder: Path.Combine("home", ".jason"));
        await InstallAsync(installation, claude: null);
        var claude = new StandInClaudeCode();

        var applier = Applier(installation, claude);
        var ledger = await applier.ApplyAsync(Request(installation), Ct);

        Assert.Equal(UpdateStep.Complete, ledger.Step);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Contains(applier.Steps, step => step.StartsWith("skills: Claude Code's plugin jason", StringComparison.Ordinal) && step.Contains("was registered for this account", StringComparison.Ordinal));
    }

    /// <summary>The finishing step keeps the same rule: nothing for an installation that is not the account's own.</summary>
    [Fact]
    public async Task The_finishing_step_places_nothing_for_the_first_time_where_the_installation_is_not_the_accounts_own()
    {
        var (installation, desktop) = FakeDesktop.Carried(to: SemanticVersion.Current);
        using var _ = installation;
        using var __ = desktop;
        await InstallAsync(installation, claude: null, machine: installation.Machine!);
        var claude = new StandInClaudeCode();

        var finished = await FinishAsync(installation, claude);

        Assert.True(finished.Complete);
        Assert.Empty(claude.Ran);
    }

    /// <summary>And places it once for the account's own installation, its line among the skills part's.</summary>
    [Fact]
    public async Task The_finishing_step_of_the_accounts_own_installation_places_it_once()
    {
        var (installation, desktop) = FakeDesktop.Carried(to: SemanticVersion.Current, dataFolder: Path.Combine("home", ".jason"));
        using var _ = installation;
        using var __ = desktop;
        await InstallAsync(installation, claude: null, machine: installation.Machine!);
        var claude = new StandInClaudeCode();

        var finished = await FinishAsync(installation, claude);

        Assert.True(finished.Complete);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Contains(finished.Parts.Single(part => part.Part == "skills").Lines, line => line.StartsWith("Claude Code's plugin jason", StringComparison.Ordinal) && line.Contains("was registered for this account", StringComparison.Ordinal));
    }

    /// <summary>
    /// The skills, from a directory of the test's own, deployed into this installation and the harness of a home of its own,
    /// as the build before did; with <paramref name="claude"/> the plugin with them.
    /// </summary>
    private static async Task InstallAsync(FakeInstallation installation, StandInClaudeCode? claude, CliEnvironment? machine = null)
    {
        var source = Source(installation);
        var error = new StringWriter();
        var env = (machine ?? Env(installation, claude)) with { Out = new StringWriter(), Error = error, BuildVersion = Before, ClaudeCode = claude, InstallPath = installation.InstallPath };
        env = env with { Harnesses = HarnessLocators.ForHome(Home(installation)) };
        var exit = await CliApp.RunAsync(["skills", "install", "--source", source], env, Ct);
        Assert.True(exit == ExitCodes.Success, $"the install at {Before} exited {exit}: {error}");
        installation.Out.GetStringBuilder().Clear();
        installation.Error.GetStringBuilder().Clear();
    }

    private static async Task<UpdateFinishResponse> FinishAsync(FakeInstallation installation, StandInClaudeCode claude)
    {
        installation.Machine = installation.Machine! with { ClaudeCode = claude, Harnesses = HarnessLocators.ForHome(Home(installation)), SearchPath = string.Empty, Autostart = new RecordingRegistrar() };
        var exit = await CliApp.RunAsync(["update", "apply", "--finish", "--feed", installation.Feed.AbsoluteUri], installation.Machine!, Ct);
        Assert.True(exit == ExitCodes.Success, $"the finish exited {exit}: {installation.Error}");
        return JsonSerializer.Deserialize<UpdateFinishResponse>(installation.Out.ToString(), JasonJson.Options)!;
    }

    /// <summary>The home whose harness the installation's skills are deployed into: the account's home of the test's own tree.</summary>
    private static string Home(FakeInstallation installation)
    {
        var home = Path.Combine(installation.Root, "home");
        Directory.CreateDirectory(Path.Combine(home, ".claude"));
        return home;
    }

    /// <summary>A directory of skills shaped as the repository's: read where it stands, so an update fetches nothing.</summary>
    private static string Source(FakeInstallation installation)
    {
        var root = Path.Combine(installation.Root, "source");
        foreach (var (folder, name) in new[] { (Path.Combine("skills", "runtime", "operating"), "operating"), (Path.Combine("skills", "runtime", "roles", "researcher"), "researcher"), (Path.Combine("skills", "business", "campaign-planning"), "campaign-planning") })
        {
            var directory = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
            File.WriteAllText(Path.Combine(directory, "SKILL.md"), $"---\nname: {name}\ndescription: one line\n---\n\nbody\n");
        }

        return root;
    }

    /// <summary>
    /// The installation's own environment with a harness in a home of the test's own and the account's places naming that
    /// home; the machine the executable an update hands itself to runs on, which redeploys the skills.
    /// </summary>
    private static CliEnvironment Env(FakeInstallation installation, StandInClaudeCode? claude)
    {
        var env = installation.Env with
        {
            Harnesses = HarnessLocators.ForHome(Home(installation)),
            Autostart = new RecordingRegistrar(),
            SearchPath = string.Empty,
            ClaudeCode = claude,
            Setup = new Jason.Cli.Installation.SetupPlaces(OperatingSystem.IsWindows() ? Jason.Cli.Installation.SetupSystem.Windows : Jason.Cli.Installation.SetupSystem.MacOs, Home(installation), null, "PATH", null),
        };

        installation.Machine = env;
        return env;
    }

    private static UpdateApplier Applier(FakeInstallation installation, StandInClaudeCode claude) =>
        new(Env(installation, claude), installation.Update, TimeProvider.System, installation.InstallPath);

    private static UpdateRequest Request(FakeInstallation installation) => new(installation.Feed, null, TimeSpan.Zero);
}
