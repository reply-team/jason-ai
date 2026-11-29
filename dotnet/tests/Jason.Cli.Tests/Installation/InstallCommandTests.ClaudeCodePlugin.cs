using System.Text.Json;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Installation;
using Jason.Cli.Tests.CardsPlugin;

namespace Jason.Cli.Tests.Installation;

/// <summary>
/// Set-up's registration of Claude Code's plugin jason, at the end of step 4: as <c>jason skills install</c> registers it, only
/// where the data directory holds an installation or the run is --roles, once per installation, and never a problem. Against
/// a stand-in for Claude Code's program: nothing here reaches the real one.
/// </summary>
public sealed partial class InstallCommandTests
{
    [Fact]
    public async Task Claude_Codes_plugin_is_not_placed_where_the_data_directory_holds_no_installation_and_the_run_is_not_roles()
    {
        PlantHosts(claude: true, codex: false);
        var claude = new StandInClaudeCode();
        var (env, output) = Environment(MacPlaces(), Carried());

        Assert.Equal(ExitCodes.Success, await InstallCommand.RunAsync(env with { ClaudeCode = claude }, new InstallOptions(false, false, null), Ct));

        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(_data.Paths)));
        var report = Report(output);
        Assert.Equal("no_installation", report.GetProperty("claude_code_plugin").GetString());
        Assert.Contains(report.GetProperty("left").EnumerateArray(), said => said.GetString()!.StartsWith("Claude Code's plugin jason was not registered: the data directory holds no installation yet", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_install_scripts_run_registers_Claude_Codes_plugin_looking_its_program_up_on_the_terminals_path()
    {
        PlantHosts(claude: true, codex: false);
        var claude = new StandInClaudeCode();
        var (env, output) = Environment(MacPlaces(), Carried());

        Assert.Equal(ExitCodes.Success, await InstallCommand.RunAsync(env with { ClaudeCode = claude }, new InstallOptions(false, true, null, TerminalPath: "/opt/person/bin:/usr/bin"), Ct));

        Assert.Equal(["/opt/person/bin:/usr/bin"], claude.LookedUpOn);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        var report = Report(output);
        Assert.Equal("registered", report.GetProperty("claude_code_plugin").GetString());
        Assert.Contains(report.GetProperty("done").EnumerateArray(), said => said.GetString()!.StartsWith("Claude Code's plugin jason", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_program_that_refuses_is_said_under_left_and_never_fails_the_set_up()
    {
        PlantHosts(claude: true, codex: false);
        PlantInstallation();
        var claude = new StandInClaudeCode { Refuses = "plugin marketplace add" };
        var (env, output) = Environment(MacPlaces(), Carried());

        var exit = await InstallCommand.RunAsync(env with { ClaudeCode = claude }, new InstallOptions(false, false, null), Ct);

        var report = Report(output);
        Assert.Equal("refused", report.GetProperty("claude_code_plugin").GetString());
        Assert.DoesNotContain(report.GetProperty("problems").EnumerateArray(), said => said.GetString()!.Contains("Claude Code's plugin", StringComparison.Ordinal));
        Assert.Contains(report.GetProperty("left").EnumerateArray(), said => said.GetString()!.EndsWith("Run: jason skills install.", StringComparison.Ordinal));
        Assert.Equal(report.GetProperty("completed").GetBoolean() ? ExitCodes.Success : ExitCodes.ApiError, exit);
    }

    /// <summary>
    /// The set-up counts Claude Code's root only where its deployment there succeeded: a plan refused for Claude Code's root
    /// (here a skill folder with no SKILL.md in the carried skills) puts no skills there, and the plugin is not placed with them.
    /// </summary>
    [Fact]
    public async Task A_set_up_whose_deployment_into_Claude_Codes_root_was_refused_places_no_plugin()
    {
        PlantHosts(claude: true, codex: false);
        PlantInstallation();
        var claude = new StandInClaudeCode();
        var carried = Carried();
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(carried)!, "skills", "runtime", "no-skill-file"));
        var (env, output) = Environment(MacPlaces(), carried);

        await InstallCommand.RunAsync(env with { ClaudeCode = claude }, new InstallOptions(false, false, null), Ct);

        var report = Report(output);
        Assert.Contains(report.GetProperty("problems").EnumerateArray(), said => said.GetString()!.Contains("has no SKILL.md", StringComparison.Ordinal));
        Assert.Empty(claude.Ran);
        Assert.Equal(JsonValueKind.Null, report.GetProperty("claude_code_plugin").ValueKind);
    }

    /// <summary>
    /// Where a new terminal does not find this jason and the only name it has is an AppImage's copy under the data directory,
    /// which the next version's start replaces, nothing is registered naming it, and the reason is said under left.
    /// </summary>
    [Fact]
    public async Task A_jason_named_only_by_a_copy_kept_for_one_version_registers_nothing_and_says_so_under_left()
    {
        PlantHosts(claude: true, codex: false);
        PlantInstallation();
        var claude = new StandInClaudeCode();
        var copy = Carried(under: Path.Combine(_data.Paths.Root, "desktop", "bundle", "0.52.0"), linux: "appimage");

        // The terminal command's place holds a file of the person's own, so no wrapper is written there, and a new terminal,
        // whose PATH holds nothing else, finds no jason.
        Directory.CreateDirectory(Path.Combine(Home, ".local", "bin"));
        File.WriteAllText(Path.Combine(Home, ".local", "bin", "jason"), "a program of the person's own");
        var (env, output) = Environment(LinuxPlaces(), copy);

        await InstallCommand.RunAsync(env with { ClaudeCode = claude }, new InstallOptions(false, false, null, TerminalPath: ""), Ct);

        var report = Report(output);
        Assert.Equal("not_named", report.GetProperty("claude_code_plugin").GetString());
        Assert.Empty(claude.Ran);
        Assert.Contains(report.GetProperty("left").EnumerateArray(), said => said.GetString()!.StartsWith($"Claude Code's plugin jason was not registered: a new terminal does not find this jason, and the only name it has is {copy}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task One_taken_off_is_left_off_by_every_later_set_up()
    {
        PlantHosts(claude: true, codex: false);
        PlantInstallation();
        var claude = new StandInClaudeCode();
        var (env, _) = Environment(MacPlaces(), Carried());
        await InstallCommand.RunAsync(env with { ClaudeCode = claude }, new InstallOptions(false, false, null), Ct);
        claude.Plugins.Clear();

        var (again, output) = Environment(MacPlaces(), Carried());
        await InstallCommand.RunAsync(again with { ClaudeCode = claude }, new InstallOptions(false, false, null), Ct);
        claude.Ran.Clear();
        var (third, thirdOutput) = Environment(MacPlaces(), Carried());
        await InstallCommand.RunAsync(third with { ClaudeCode = claude }, new InstallOptions(false, false, null), Ct);

        // The third reads the word again by the list alone, as an update does, and leaves it off: none of this installation's is listed.
        Assert.Equal("off", Report(output).GetProperty("claude_code_plugin").GetString());
        Assert.Equal("off", Report(thirdOutput).GetProperty("claude_code_plugin").GetString());
        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.Empty(claude.Plugins);
    }
}
