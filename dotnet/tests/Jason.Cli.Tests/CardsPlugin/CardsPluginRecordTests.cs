using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Status;
using Jason.Cli.Tests.Uninstall;
using Jason.Cli.Uninstall;
using Jason.Contracts.Json;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// Jason's record of Claude Code's plugin holds two facts apart: whether Claude Code holds a registration this installation
/// made, and what the last deployment came to. A deployment that does not find the program, or that the program refuses,
/// changes the second and never the first; an uninstall asks the program whatever the record says.
/// </summary>
public class CardsPluginRecordTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Probe A of the review: registered, then an update in a shell where the program is not found, then an uninstall with
    /// the program found again. The uninstall asks the program and takes this installation's registration off, and status
    /// in between never says the plugin is not registered.
    /// </summary>
    [Fact]
    public async Task A_deployment_that_finds_no_program_keeps_the_word_that_this_installation_registered_it()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));

        claude.Installed = false;
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));
        var record = Record(dir);
        Assert.Equal("not_found", record["state"]!.GetValue<string>());
        Assert.True(record["registered"]?.GetValue<bool>() == true, $"The record lost the word that this installation registered it: {record.ToJsonString()}");

        var status = await CheckAsync(env);
        Assert.Equal(CheckState.Failed, status.State);
        Assert.Equal("jason skills install", status.Fix);
        Assert.DoesNotContain("is not registered", status.Fact, StringComparison.Ordinal);

        claude.Installed = true;
        claude.Ran.Clear();
        var (exit, report) = await UninstallAsync(dir, claude);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Equal(
            ["plugin list --json", "plugin uninstall jason@jason-cards -s user --json", "plugin marketplace list --json", "plugin marketplace remove jason-cards --json"],
            claude.Shown);
        Assert.Empty(claude.Plugins);
        Assert.Empty(claude.Marketplaces);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        Assert.Empty(report.Problems);
    }

    /// <summary>
    /// Probe B: registered; the person takes it off; an update that finds no program; then an update that does. The second
    /// update reads the program, sees none of this installation's, and leaves it off: the word survived the update between.
    /// </summary>
    [Fact]
    public async Task One_the_person_took_off_stays_off_across_an_update_that_found_no_program()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins.Clear();

        claude.Installed = false;
        await CliApp.RunAsync(["skills", "update"], env, Ct);
        claude.Installed = true;
        claude.Ran.Clear();
        output.GetStringBuilder().Clear();

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.Empty(claude.Plugins);
        Assert.Equal("off", Record(dir)["state"]!.GetValue<string>());
        Assert.Contains(
            "Claude Code no longer lists the plugin this installation registered (taken off there, or replaced by another installation and removed with it), so it stays off: 'jason skills install' registers it again.",
            output.ToString(),
            StringComparison.Ordinal);
    }

    /// <summary>A record that cannot be read never stands in the typed act's way: it reads the program and writes a new one.</summary>
    [Fact]
    public async Task An_unreadable_record_is_written_anew_by_the_typed_install()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        File.WriteAllText(Path.Combine(CardsPluginFolder.Of(dir.Paths), CardsPluginFolder.RecordName), "{ not a record");
        claude.Plugins.Clear();

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Equal("registered", Record(dir)["state"]!.GetValue<string>());
        Assert.Contains("could not be read", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A refusal after a registration: the registration this installation made stands as far as anything here knows, and
    /// status says the last deployment failed and names its repair, never that all is well.
    /// </summary>
    [Fact]
    public async Task A_refusal_after_a_registration_is_shown_by_status_as_failed_with_its_repair()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Refuses = "plugin update";

        var newer = env with { BuildVersion = "0.53.0" };
        Assert.Equal(ExitCodes.ApiError, await CliApp.RunAsync(["skills", "update"], newer, Ct));

        var record = Record(dir);
        Assert.Equal("refused", record["state"]?.GetValue<string>());
        Assert.True(record["registered"]?.GetValue<bool>() == true, $"The record lost the word that this installation registered it: {record.ToJsonString()}");
        var status = await CheckAsync(newer);
        Assert.Equal(CheckState.Failed, status.State);
        Assert.Equal("jason skills install", status.Fix);
    }

    /// <summary>
    /// The program is asked at an uninstall whatever the record says: a record that says the plugin is off does not keep the
    /// uninstall from taking off a registration the program lists reading from this installation's folder.
    /// </summary>
    [Fact]
    public async Task An_uninstall_asks_the_program_even_where_the_record_says_none_of_this_installations_stands()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        var record = Record(dir);
        record["state"] = "off";
        record["registered"] = false;
        File.WriteAllText(Path.Combine(CardsPluginFolder.Of(dir.Paths), CardsPluginFolder.RecordName), record.ToJsonString());
        claude.Ran.Clear();

        var (exit, _) = await UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("plugin uninstall jason@jason-cards -s user --json", claude.Shown);
        Assert.Empty(claude.Plugins);
    }

    /// <summary>
    /// With no program to ask, an uninstall names the two lines that take a registration off unless the record shows this
    /// installation never registered one: a deployment that only ever met a machine with no program leaves nothing to name.
    /// </summary>
    [Fact]
    public async Task With_no_program_the_lines_are_named_unless_the_record_shows_none_was_ever_registered()
    {
        using var never = new TempPaths();
        var absent = new StandInClaudeCode { Installed = false };
        var (env, _, _) = CardsPluginSkillsTests.Machine(never, absent);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(never)], env, Ct));

        var (neverExit, neverReport) = await UninstallAsync(never, absent);

        Assert.Equal(ExitCodes.Success, neverExit);
        Assert.DoesNotContain(neverReport.Kept, line => line.Contains("claude plugin uninstall", StringComparison.Ordinal));
        Assert.False(Directory.Exists(CardsPluginFolder.Of(never.Paths)));

        using var once = new TempPaths();
        var claude = new StandInClaudeCode();
        var (registered, _, _) = CardsPluginSkillsTests.Machine(once, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(once)], registered, Ct));
        claude.Plugins.Clear();
        await CliApp.RunAsync(["skills", "update"], registered, Ct);
        claude.Installed = false;

        var (onceExit, onceReport) = await UninstallAsync(once, claude);

        Assert.Equal(ExitCodes.Success, onceExit);
        Assert.Contains(onceReport.Kept, line => line.Contains("claude plugin uninstall jason@jason-cards -s user, then claude plugin marketplace remove jason-cards take it off", StringComparison.Ordinal));
    }

    internal static JsonObject Record(TempPaths dir) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(CardsPluginFolder.Of(dir.Paths), CardsPluginFolder.RecordName)))!.AsObject();

    internal static async Task<StatusCheck> CheckAsync(CliEnvironment env)
    {
        var report = await StatusChecks.ComposeAsync(env, null, Ct);
        return Assert.Single(report.Checks, check => check.Name == "claude_code_plugin");
    }

    internal static async Task<(int Exit, UninstallReport Report)> UninstallAsync(TempPaths dir, StandInClaudeCode claude, IReadOnlyDictionary<string, string>? variables = null)
    {
        var (machine, output, _) = CardsPluginSkillsTests.Machine(dir, claude);
        var env = machine with { Removes = new RecordingRemover { ReallyRemoves = true }, Variables = variables };

        var exit = await UninstallCommand.RunAsync(env, new UninstallOptions(Human: false, DryRun: false, PurgeData: false, Yes: true, Force: false), Ct);

        return (exit, JsonSerializer.Deserialize<UninstallReport>(output.ToString(), JasonJson.Options)!);
    }
}
