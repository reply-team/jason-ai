using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Process;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// What Claude Code's program answers, held to the shapes the real program answered in: a list that is not one is a
/// refusal and never "no plugin"; a registration is recorded only where the list read back after its lines names this
/// installation's folder; each line is printed before it is handed over; and a line that never ends is stopped and called
/// refused.
/// </summary>
public class CardsPluginAnswerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Probe G: the list answers a JSON object, not the array the program prints. The update refuses and keeps the word that
    /// this installation registered the plugin; it never reads the answer as a plugin the person took off.
    /// </summary>
    [Fact]
    public async Task A_list_in_another_shape_is_a_refusal_and_never_no_plugin()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Answers = line => line is ["plugin", "list", "--json"] ? new ProgramResult(0, "{\"error\":\"the list could not be read\"}\n", string.Empty, false) : null;

        var exit = await CliApp.RunAsync(["skills", "update"], env, Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        var record = CardsPluginRecordTests.Record(dir);
        Assert.Equal("refused", record["state"]!.GetValue<string>());
        Assert.True(record["registered"]?.GetValue<bool>() == true, record.ToJsonString());
        Assert.Contains("'claude plugin list --json' answered with no list of plugins in the shape Claude Code's program prints one", error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Lines that exit 0 are not yet a registration: the list is read again after them, and where it does not name this
    /// installation's folder the deployment is a refusal, recorded as one.
    /// </summary>
    [Fact]
    public async Task A_registration_the_list_does_not_read_back_is_a_refusal()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        claude.Answers = line => line is ["plugin", "install", ..] ? new ProgramResult(0, "{\"command\":\"install\",\"outcome\":\"ok\"}\n", string.Empty, false) : null;
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin list --json", claude.Shown.Last());
        Assert.Equal("refused", CardsPluginRecordTests.Record(dir)["state"]!.GetValue<string>());
        Assert.Contains("read back after its lines, 'claude plugin list --json' lists no plugin jason.", error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A line that exits 0 with no JSON line saying its outcome is not taken for a success.</summary>
    [Fact]
    public async Task A_line_that_exits_0_with_no_outcome_is_not_a_success()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        claude.Answers = line => line is ["plugin", "marketplace", "add", ..] ? new ProgramResult(0, "done\n", string.Empty, false) : null;
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.DoesNotContain(claude.Shown, line => line.StartsWith("plugin install", StringComparison.Ordinal));
        Assert.Contains("exited 0 with no JSON line saying its outcome", error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A new version of this installation's plugin is carried by <c>claude plugin update</c>, read back after it; the line
    /// says from which version to which.
    /// </summary>
    [Fact]
    public async Task A_new_version_runs_plugin_update_and_reads_it_back()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Ran.Clear();

        var exit = await CliApp.RunAsync(["skills", "update"], env with { BuildVersion = "0.53.0" }, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Equal(["plugin list --json", "plugin update jason@jason-cards -s user --json", "plugin list --json"], claude.Shown);
        Assert.Equal("0.53.0", claude.Plugins[CardsPluginFolder.PluginId].Version);
        Assert.Contains("Claude Code's plugin jason was updated from 0.52.0 to 0.53.0", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// This installation's plugin turned off in Claude Code: an update leaves it off and runs no line but the list; the typed
    /// install turns it on again with <c>claude plugin enable</c>, read back after it.
    /// </summary>
    [Fact]
    public async Task One_turned_off_is_left_off_by_an_update_and_turned_on_by_the_typed_install()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins[CardsPluginFolder.PluginId] = claude.Plugins[CardsPluginFolder.PluginId] with { Enabled = false };
        claude.Ran.Clear();

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.False(claude.Plugins[CardsPluginFolder.PluginId].Enabled);
        Assert.Contains("Claude Code's plugin jason is turned off in Claude Code, and stays off: 'jason skills install' turns it on again.", output.ToString(), StringComparison.Ordinal);

        claude.Ran.Clear();
        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Equal(["plugin list --json", "plugin enable jason@jason-cards --json", "plugin list --json"], claude.Shown);
        Assert.True(claude.Plugins[CardsPluginFolder.PluginId].Enabled);
        Assert.Empty(claude.EnabledNotInstalled);
    }

    /// <summary>Every line's <c>Running:</c> line is printed before the line is handed to the program, not merely somewhere.</summary>
    [Fact]
    public async Task Each_line_is_printed_before_it_is_handed_to_the_program()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var other = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName;
        claude.RegisteredBy(other, Path.Combine(dir.Paths.Root, "other", "jason.exe"));
        var (env, output, _) = CardsPluginSkillsTests.Machine(dir, claude);
        claude.Said = output.ToString;

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));

        Assert.Equal(5, claude.PrintedBefore.Count);
        Assert.All(claude.PrintedBefore, Assert.True);
    }

    /// <summary>A line the program never ends is stopped at its bound and called refused, with the skills deployed.</summary>
    [Fact]
    public async Task A_line_that_never_ends_is_stopped_and_called_refused()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        claude.Answers = line => line is ["plugin", "list", "--json"] ? new ProgramResult(-1, string.Empty, string.Empty, true) : null;
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.True(File.Exists(Path.Combine(CardsPluginSkillsTests.Home(dir), ".claude", "skills", "operating", "SKILL.md")));
        Assert.Contains("'claude plugin list --json' did not end within 60 seconds and was stopped.", error.ToString(), StringComparison.Ordinal);
        Assert.Equal("refused", CardsPluginRecordTests.Record(dir)["state"]!.GetValue<string>());
    }
}
