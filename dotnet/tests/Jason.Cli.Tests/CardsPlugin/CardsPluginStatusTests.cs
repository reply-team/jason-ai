using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Status;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// <c>jason status</c>'s <c>claude_code_plugin</c> check: read from Jason's own record of the last deployment, with no program
/// started, and never deciding readiness.
/// </summary>
public class CardsPluginStatusTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Absent_where_no_deployment_placed_it()
    {
        using var dir = new TempPaths();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, new StandInClaudeCode());

        var check = await CheckAsync(env);

        Assert.Equal(CheckState.Absent, check.State);
        Assert.False(check.Required);
        Assert.Equal("No deployment placed Claude Code's plugin jason for this installation.", check.Fact);
    }

    [Fact]
    public async Task Ok_where_the_record_names_this_installation_at_this_build_and_no_program_is_started()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);
        claude.Ran.Clear();
        claude.LookedUpOn.Clear();

        var check = await CheckAsync(env);

        Assert.Equal(CheckState.Ok, check.State);
        Assert.Equal($"Claude Code's plugin jason 0.52.0 is registered for this installation, naming {CardsPluginSkillsTests.Executable(dir)}.", check.Fact);
        Assert.Empty(claude.Ran);
        Assert.Empty(claude.LookedUpOn);
    }

    [Fact]
    public async Task It_fails_with_its_repair_where_the_record_names_another_executable_or_another_version()
    {
        using var dir = new TempPaths();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, new StandInClaudeCode());
        await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        var moved = await CheckAsync(env with { InstallPath = Path.Combine(dir.Paths.Root, "elsewhere", "jason.exe") });
        var newer = await CheckAsync(env with { BuildVersion = "0.53.0" });

        Assert.Equal(CheckState.Failed, moved.State);
        Assert.Equal("jason skills install", moved.Fix);
        Assert.StartsWith($"Claude Code's plugin jason names {CardsPluginSkillsTests.Executable(dir)}; this installation runs ", moved.Fact, StringComparison.Ordinal);
        Assert.Equal(CheckState.Failed, newer.State);
        Assert.Equal("Claude Code's plugin jason was placed at 0.52.0; this build is 0.53.0.", newer.Fact);
    }

    [Fact]
    public async Task Absent_each_as_itself_where_the_person_took_it_off_and_where_the_program_was_not_found()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode { Installed = false };
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);
        var notFound = await CheckAsync(env);

        claude.Installed = true;
        await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);
        claude.Plugins.Clear();
        await CliApp.RunAsync(["skills", "update"], env, Ct);
        var off = await CheckAsync(env);

        Assert.Equal(CheckState.Absent, notFound.State);
        Assert.Equal("Claude Code's program was not found at the last deployment, so Claude Code's plugin jason is not registered.", notFound.Fact);
        Assert.Equal(CheckState.Absent, off.State);
        Assert.Equal("Claude Code no longer lists the plugin this installation registered (taken off there, or replaced by another installation and removed with it), so it stays off: 'jason skills install' registers it again.", off.Fact);
    }

    /// <summary>The check stands where the help lists it: after notifications, before the UI.</summary>
    [Fact]
    public async Task The_check_stands_where_the_help_lists_it_after_notifications_and_before_the_ui()
    {
        using var dir = new TempPaths();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, new StandInClaudeCode());

        var names = (await StatusChecks.ComposeAsync(env, null, Ct)).Checks.Select(check => check.Name).ToList();

        Assert.Equal(names.IndexOf("notifications") + 1, names.IndexOf("claude_code_plugin"));
        Assert.Equal(names.IndexOf("claude_code_plugin") + 1, names.IndexOf("ui_module"));
    }

    private static async Task<StatusCheck> CheckAsync(CliEnvironment env)
    {
        var report = await StatusChecks.ComposeAsync(env, null, Ct);
        return Assert.Single(report.Checks, check => check.Name == "claude_code_plugin");
    }
}
