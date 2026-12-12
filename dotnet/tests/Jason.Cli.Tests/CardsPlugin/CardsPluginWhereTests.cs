using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Installation;
using Jason.Cli.Skills;
using Jason.Contracts.Discovery;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// Where Claude Code's plugin is placed: a typed deployment only with the runtime pack into Claude Code's own root as
/// detection finds it; an update for the first time only where that run redeployed the runtime skills into Claude Code's
/// root for this installation; and nowhere, with nothing taken off, in a chat turn's run or a launched run.
/// </summary>
public class CardsPluginWhereTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// <c>--root</c> with <c>--host claude_code</c> names a directory Claude Code reads, as the desktop's Live bring-up types
    /// it; the registration is the account's and not that directory's, so nothing is registered and nothing is written.
    /// </summary>
    [Fact]
    public async Task A_root_named_for_Claude_Code_registers_nothing()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var named = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "named", ".claude", "skills")).FullName;

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir), "--root", named, "--host", "claude_code"], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.True(File.Exists(Path.Combine(named, "operating", "SKILL.md")), "the skills went into the named root");
        Assert.Empty(claude.Ran);
        Assert.Empty(claude.LookedUpOn);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
    }

    /// <summary>
    /// Probe D: an installation whose own deployment was --roles-only, beside an account whose Claude Code root records the
    /// runtime skills another installation deployed. Its update redeploys that root, as every update does, and places no
    /// plugin: a record another installation left in the account's root does not count.
    /// </summary>
    [Fact]
    public async Task An_update_of_an_installation_whose_own_deployment_was_roles_only_places_nothing()
    {
        using var first = new TempPaths();
        using var second = new TempPaths();
        var (other, _, _) = CardsPluginSkillsTests.Machine(first, claude: null);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(first)], other, Ct));
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(second, claude);
        env = env with { Harnesses = HarnessLocators.ForHome(CardsPluginSkillsTests.Home(first)) };
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(second), "--roles-only"], env, Ct));

        var exit = await CliApp.RunAsync(["skills", "update"], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.Empty(claude.Plugins);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(second.Paths)));
    }

    /// <summary>
    /// The account's own installation (its data directory the one the account's home names), whose deployment put the
    /// runtime skills into Claude Code's root and its own role skills from one source: its update places the plugin once.
    /// </summary>
    [Fact]
    public async Task An_update_of_the_accounts_own_installation_places_it_once_where_that_run_redeployed_the_runtime_skills_into_Claude_Codes_root()
    {
        using var dir = new TempPaths();
        var (before, _, _) = Own(dir, claude: null);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], before, Ct));
        Assert.False(File.Exists(Path.Combine(CardsPluginFolder.Of(before.Paths), CardsPluginFolder.RecordName)));

        var claude = new StandInClaudeCode();
        var (env, _, error) = Own(dir, claude);
        var exit = await CliApp.RunAsync(["skills", "update"], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Equal(CardsPluginFolder.PluginOf(CardsPluginFolder.Of(env.Paths)), claude.FolderOf(CardsPluginFolder.PluginId));
    }

    /// <summary>
    /// The account's own installation, where the runtime skills in Claude Code's root came from another deployment than its
    /// own role skills: that run redeployed them, but not for this installation, so nothing is placed.
    /// </summary>
    [Fact]
    public async Task An_update_where_Claude_Codes_root_holds_another_deployment_than_this_installations_own_places_nothing()
    {
        using var dir = new TempPaths();
        var (before, _, _) = Own(dir, claude: null);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir), "--roles-only"], before, Ct));

        // Another installation's deployment of the runtime skills into the account's Claude Code root, from a source of its own.
        using var elsewhere = new TempPaths();
        var (other, _, _) = CardsPluginSkillsTests.Machine(elsewhere, claude: null);
        other = other with { Harnesses = HarnessLocators.ForHome(OwnHome(dir)) };
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(elsewhere)], other, Ct));

        var claude = new StandInClaudeCode();
        var (env, _, error) = Own(dir, claude);
        var exit = await CliApp.RunAsync(["skills", "update"], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(env.Paths)));
    }

    /// <summary><c>jason skills update --dry-run</c> names each line it would run, runs none and writes nothing.</summary>
    [Fact]
    public async Task An_update_dry_run_names_each_line_and_runs_none()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Ran.Clear();
        var before = Snapshot(CardsPluginFolder.Of(dir.Paths));
        output.GetStringBuilder().Clear();

        var exit = await CliApp.RunAsync(["skills", "update", "--dry-run"], env with { BuildVersion = "0.53.0" }, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.Equal(before, Snapshot(CardsPluginFolder.Of(dir.Paths)));
        Assert.Contains("Would run: claude plugin list --json", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("claude plugin update jason@jason-cards -s user --json", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A chat turn's run (<c>JASON_CHAT_TURN</c>) deploys the skills as before and registers nothing, saying so in one line;
    /// an uninstall there takes nothing off and keeps the folder. A launched run deploys nothing at all: the verb is refused
    /// there (<see cref="Inside_a_launched_run_the_deployment_is_refused_before_anything_is_written"/>).
    /// </summary>
    [Theory]
    [InlineData("JASON_CHAT_TURN", "1", "a chat turn (JASON_CHAT_TURN)")]
    public async Task A_chat_turn_registers_nothing_and_takes_nothing_off(string variable, string value, string said)
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var inside = env with { Variables = new Dictionary<string, string> { [variable] = value } };

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], inside, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.True(File.Exists(Path.Combine(CardsPluginSkillsTests.Home(dir), ".claude", "skills", "operating", "SKILL.md")), "the skills are deployed as before");
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        Assert.Single(output.ToString().Split('\n'), line => line.StartsWith("Claude Code's plugin jason was neither registered nor taken off:", StringComparison.Ordinal) && line.Contains(said, StringComparison.Ordinal));

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Ran.Clear();
        var (uninstalled, report) = await CardsPluginRecordTests.UninstallAsync(dir, claude, new Dictionary<string, string> { [variable] = value });

        Assert.Equal(ExitCodes.Success, uninstalled);
        Assert.Empty(claude.Ran);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.True(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        Assert.Contains(report.Kept, line => line.StartsWith("Claude Code's plugin jason was neither taken off nor its folder", StringComparison.Ordinal) && line.Contains(said, StringComparison.Ordinal));
    }

    /// <summary>
    /// A dry run inside a chat turn says the plugin would be neither registered nor taken off, and that nothing was written
    /// or run: a dry run deploys no skill, so the real run's word that the skills are deployed is not its.
    /// </summary>
    [Theory]
    [InlineData("JASON_CHAT_TURN", "1", "this runs in a chat turn (JASON_CHAT_TURN)")]
    public async Task A_dry_run_in_a_chat_turn_says_what_would_be_and_that_nothing_was_written(string variable, string value, string why)
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var inside = env with { Variables = new Dictionary<string, string> { [variable] = value } };

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir), "--dry-run"], inside, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        var lines = output.ToString().Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        Assert.Contains($"Claude Code's plugin jason would be neither registered nor taken off: {why}, which never changes Claude Code's configuration. Nothing was written or run.", lines);
        Assert.DoesNotContain(lines, line => line.Contains("deployed as ever", StringComparison.Ordinal));
    }

    /// <summary>A real run inside a chat turn keeps its sentence: the skills are deployed as ever.</summary>
    [Theory]
    [InlineData("JASON_CHAT_TURN", "1", "this runs in a chat turn (JASON_CHAT_TURN)")]
    public async Task A_real_run_in_a_chat_turn_says_the_skills_are_deployed_as_ever(string variable, string value, string why)
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var inside = env with { Variables = new Dictionary<string, string> { [variable] = value } };

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], inside, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        var lines = output.ToString().Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        Assert.Contains($"Claude Code's plugin jason was neither registered nor taken off: {why}, which never changes Claude Code's configuration. The skills are deployed as ever.", lines);
        Assert.DoesNotContain(lines, line => line.Contains("Nothing was written or run.", StringComparison.Ordinal));
    }

    /// <summary>
    /// Inside a launched run the deployment is not run at all, a dry run or a real one: the verb is refused before anything
    /// is written, Claude Code's program is not run, and the plugin's folder is not made.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Inside_a_launched_run_the_deployment_is_refused_before_anything_is_written(bool dryRun)
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var inside = env with { Variables = new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = "att_01JATTEMPT" } };
        string[] words = dryRun
            ? ["skills", "install", "--source", CardsPluginSkillsTests.Source(dir), "--dry-run"]
            : ["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)];

        var exit = await CliApp.RunAsync(words, inside, Ct);

        Assert.True(exit == ExitCodes.ApiError, $"exit {exit}: {output}{error}");
        Assert.Equal(RunVerbs.Sentence + Environment.NewLine, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
    }

    /// <summary>The home of the account's own installation in a row: its data directory is <c>~/.jason</c> under it.</summary>
    internal static string OwnHome(TempPaths dir) => Path.Combine(dir.Paths.Root, "own-home");

    /// <summary>
    /// An environment of the account's own installation: the data directory the account's home names, <c>.jason</c> under
    /// it, with the account's places naming that home and the harnesses detected there.
    /// </summary>
    internal static (CliEnvironment Env, StringWriter Out, StringWriter Error) Own(TempPaths dir, StandInClaudeCode? claude)
    {
        var home = Directory.CreateDirectory(OwnHome(dir)).FullName;
        Directory.CreateDirectory(Path.Combine(home, ".claude"));
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        return (
            env with
            {
                Paths = new JasonPaths(Directory.CreateDirectory(Path.Combine(home, JasonPaths.DefaultFolder)).FullName, 1),
                Harnesses = HarnessLocators.ForHome(home),
                Setup = new SetupPlaces(OperatingSystem.IsWindows() ? SetupSystem.Windows : SetupSystem.MacOs, home, null, "PATH", null),
            },
            output,
            error);
    }

    internal static Dictionary<string, string> Snapshot(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetRelativePath(folder, file), file => $"{File.GetLastWriteTimeUtc(file):O} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))}", StringComparer.Ordinal);
}
