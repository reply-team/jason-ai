using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Process;
using Jason.Cli.Status;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// Claude Code's plugin's delivery, case by case as the real program and the stand-in were seen to answer: the word that a
/// registration was ever made raised as soon as a registering line is handed to the program, a rollback that keeps a
/// take-off it reads itself, an update that reads the word "off" again, a take-over by add and update that turns nothing
/// on and takes nothing off, an uninstall that knows its own registration by its marketplace, and the list read in the
/// shape of this plugin's own element only.
/// </summary>
public class CardsPluginLifecycleTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The registering lines answer ok and the list read back after them times out. The registration stands; the record
    /// must say one may have been made, so an uninstall with no program names the lines that take it off.
    /// </summary>
    [Fact]
    public async Task A_registration_whose_read_back_failed_is_named_by_an_uninstall_with_no_program()
    {
        using var dir = new TempPaths();
        var claude = TimesOutTheSecondList();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);

        Assert.Equal(ExitCodes.ApiError, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        var record = CardsPluginRecordTests.Record(dir);
        Assert.True(record["ever_registered"]?.GetValue<bool>() == true, $"The record says no registration was ever made, while one stands: {record.ToJsonString()}");
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        var status = await CardsPluginRecordTests.CheckAsync(env);
        Assert.Equal(CheckState.Failed, status.State);
        Assert.EndsWith("its list did not show the registration after them: whether it stands is not known.", status.Fact, StringComparison.Ordinal);

        claude.Answers = null;
        claude.Installed = false;
        var (exit, report) = await CardsPluginRecordTests.UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains(report.Kept, line => line.Contains("claude plugin uninstall jason@jason-cards -s user, then claude plugin marketplace remove jason-cards take it off", StringComparison.Ordinal));
    }

    /// <summary>The same, and then the person takes the plugin off; an update reads none listed and leaves it off.</summary>
    [Fact]
    public async Task A_registration_whose_read_back_failed_and_was_then_taken_off_is_left_off_by_an_update()
    {
        using var dir = new TempPaths();
        var claude = TimesOutTheSecondList();
        var (env, output, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.ApiError, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Answers = null;
        claude.Plugins.Clear();
        claude.Ran.Clear();
        output.GetStringBuilder().Clear();

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.Empty(claude.Plugins);
        Assert.Equal("off", CardsPluginRecordTests.Record(dir)["state"]!.GetValue<string>());
    }

    /// <summary>
    /// As soon as the line is handed: the record holds the word before the program has answered the first registering
    /// line, so a run stopped there still leaves it. Read by the stand-in at the moment the add is handed to it.
    /// </summary>
    [Fact]
    public async Task The_record_holds_the_word_as_the_first_registering_line_is_handed()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var recorded = (string?)null;
        var file = Path.Combine(CardsPluginFolder.Of(dir.Paths), CardsPluginFolder.RecordName);
        claude.Answers = line =>
        {
            if (line is ["plugin", "marketplace", "add", ..])
            {
                recorded = File.Exists(file) ? File.ReadAllText(file) : null;
            }

            return null;
        };
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));

        Assert.NotNull(recorded);
        Assert.True(JsonNode.Parse(recorded)!["ever_registered"]?.GetValue<bool>() == true, $"As the add was handed, the record said: {recorded}");
    }

    /// <summary>
    /// After a read-back that failed, an update that finds no program keeps the word that the lines answered ok with nothing read back, so once the
    /// person has taken the plugin off the next update with the program leaves it off.
    /// </summary>
    [Fact]
    public async Task The_word_that_nothing_was_read_back_is_kept_through_an_update_that_finds_no_program()
    {
        using var dir = new TempPaths();
        var claude = TimesOutTheSecondList();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.ApiError, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Answers = null;
        claude.Installed = false;
        await CliApp.RunAsync(["skills", "update"], env, Ct);
        claude.Installed = true;
        claude.Plugins.Clear();
        claude.Ran.Clear();

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.Empty(claude.Plugins);
    }

    /// <summary>
    /// A record that cannot be read, replaced by a typed install that finds no program, where a registration stands:
    /// the new record starts with the word that one may have been made, so an uninstall with no program names the lines.
    /// </summary>
    [Fact]
    public async Task A_record_written_anew_in_the_place_of_an_unreadable_one_lets_an_uninstall_name_the_lines()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        File.WriteAllText(Path.Combine(CardsPluginFolder.Of(dir.Paths), CardsPluginFolder.RecordName), "{ not a record");
        claude.Installed = false;
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));

        var (exit, report) = await CardsPluginRecordTests.UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Contains(report.Kept, line => line.Contains("claude plugin uninstall jason@jason-cards -s user, then claude plugin marketplace remove jason-cards take it off", StringComparison.Ordinal));
    }

    /// <summary>
    /// Another installation's registration, turned off in Claude Code. An update of this one leaves it as it is and says
    /// so in one line; it never turns on what the person turned off.
    /// </summary>
    [Fact]
    public async Task An_update_leaves_another_installations_registration_turned_off_as_it_is()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.RegisteredBy(Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName, Path.Combine(dir.Paths.Root, "other", "jason.exe"));
        claude.Plugins[CardsPluginFolder.PluginId] = claude.Plugins[CardsPluginFolder.PluginId] with { Enabled = false };
        claude.Ran.Clear();
        output.GetStringBuilder().Clear();

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.False(claude.Plugins[CardsPluginFolder.PluginId].Enabled);
        const string Said = "Claude Code's plugin jason is registered for another installation and turned off in Claude Code, and is left as it is: 'jason skills install' registers this installation's in its place.";
        Assert.Equal(1, output.ToString().Split(Said).Length - 1);
    }

    /// <summary>
    /// As the real program was seen to answer: a take-over is the add, which points the marketplace and the installed plugin at this folder, the
    /// update, and at the typed install alone the enable of one turned off; never an uninstall.
    /// </summary>
    [Fact]
    public async Task The_typed_install_takes_another_installations_place_by_add_and_update_and_turns_it_on()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        claude.RegisteredBy(Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName, Path.Combine(dir.Paths.Root, "other", "jason.exe"));
        claude.Plugins[CardsPluginFolder.PluginId] = claude.Plugins[CardsPluginFolder.PluginId] with { Enabled = false };
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        var folder = CardsPluginFolder.Of(dir.Paths);
        Assert.Equal(
            ["plugin list --json", $"plugin marketplace add {folder} --json", "plugin update jason@jason-cards -s user --json", "plugin enable jason@jason-cards --json", "plugin list --json"],
            claude.Shown);
        Assert.True(claude.Plugins[CardsPluginFolder.PluginId].Enabled);
        Assert.Equal(CardsPluginFolder.PluginOf(folder), claude.FolderOf(CardsPluginFolder.PluginId));
    }

    /// <summary>A take-over that fails after its first line leaves the registration that stood: nothing was taken off.</summary>
    [Fact]
    public async Task A_take_over_that_fails_leaves_what_stood()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode { Refuses = "plugin update" };
        claude.RegisteredBy(Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName, Path.Combine(dir.Paths.Root, "other", "jason.exe"));
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);

        Assert.Equal(ExitCodes.ApiError, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));

        Assert.DoesNotContain(claude.Shown, line => line.StartsWith("plugin uninstall", StringComparison.Ordinal));
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId), "a take-over that failed left the account with no registration");
    }

    /// <summary>
    /// Taken off by hand, then a rollback before any deployment saw it. The rollback reads the list, sees this
    /// installation's registration gone, writes the word that it is off and keeps the record, so the next update leaves it off.
    /// </summary>
    [Fact]
    public async Task A_rollback_that_sees_the_registration_gone_keeps_the_word_and_the_next_update_leaves_it_off()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginWhereTests.Own(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins.Clear();

        var plan = CardsPluginRemoval.Read(env.Paths)!;
        await CardsPluginRemoval.RemoveAsync(env, plan, [], [], [], Ct, keepTheirWord: true);

        var folder = CardsPluginFolder.Of(env.Paths);
        Assert.True(File.Exists(Path.Combine(folder, CardsPluginFolder.RecordName)), "the rollback took away the record of the take-off it had just read");
        Assert.Equal("off", JsonNode.Parse(File.ReadAllText(Path.Combine(folder, CardsPluginFolder.RecordName)))!["state"]!.GetValue<string>());

        claude.Ran.Clear();
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.DoesNotContain(claude.Shown, line => line.StartsWith("plugin install", StringComparison.Ordinal));
        Assert.Empty(claude.Plugins);
    }

    /// <summary>The same for one turned off: the rollback takes it off, keeps the word, and the next update installs nothing.</summary>
    [Fact]
    public async Task A_rollback_of_one_turned_off_keeps_the_word()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginWhereTests.Own(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins[CardsPluginFolder.PluginId] = claude.Plugins[CardsPluginFolder.PluginId] with { Enabled = false };

        await CardsPluginRemoval.RemoveAsync(env, CardsPluginRemoval.Read(env.Paths)!, [], [], [], Ct, keepTheirWord: true);
        claude.Ran.Clear();
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.DoesNotContain(claude.Shown, line => line.StartsWith("plugin install", StringComparison.Ordinal));
        Assert.Empty(claude.Plugins);
    }

    /// <summary>
    /// Turned off in Claude Code, recorded off by an update, then turned on again there. The next update reads the list
    /// again, finds this installation's registration on, carries it to the new version, and the record says registered.
    /// </summary>
    [Fact]
    public async Task One_recorded_off_and_turned_on_again_in_Claude_Code_is_carried_by_the_next_update()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins[CardsPluginFolder.PluginId] = claude.Plugins[CardsPluginFolder.PluginId] with { Enabled = false };
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));
        Assert.Equal("off", CardsPluginRecordTests.Record(dir)["state"]!.GetValue<string>());
        claude.Plugins[CardsPluginFolder.PluginId] = claude.Plugins[CardsPluginFolder.PluginId] with { Enabled = true };
        claude.Ran.Clear();

        var newer = env with { BuildVersion = "0.53.0" };
        var exit = await CliApp.RunAsync(["skills", "update"], newer, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Equal(["plugin list --json", "plugin update jason@jason-cards -s user --json", "plugin list --json"], claude.Shown);
        Assert.Equal("0.53.0", claude.Plugins[CardsPluginFolder.PluginId].Version);
        Assert.Equal("registered", CardsPluginRecordTests.Record(dir)["state"]!.GetValue<string>());
        Assert.Equal(CheckState.Ok, (await CardsPluginRecordTests.CheckAsync(newer)).State);
    }

    /// <summary>One taken off stays off: an update with the word recorded reads the list, finds none, and runs nothing else.</summary>
    [Fact]
    public async Task One_recorded_off_and_still_gone_is_left_off_after_one_line()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins.Clear();
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));
        claude.Ran.Clear();

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.Empty(claude.Plugins);
    }

    /// <summary>
    /// A typed install that could not finish (here no program) after the plugin was taken off is the
    /// person's word, and the next update finishes it.
    /// </summary>
    [Fact]
    public async Task A_typed_install_that_could_not_finish_is_finished_by_the_next_update()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins.Clear();
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));
        claude.Installed = false;
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Installed = true;

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));

        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
    }

    /// <summary>
    /// Claude Code lists this installation's plugin with no folder it could read, and the marketplace list shows its
    /// marketplace naming this installation's folder: the registration is this installation's, and both are taken off.
    /// </summary>
    [Fact]
    public async Task At_an_uninstall_a_registration_with_no_folder_is_ours_where_its_marketplace_names_this_folder()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Ran.Clear();
        claude.Answers = line => line is ["plugin", "list", "--json"]
            ? new ProgramResult(0, $"[{{\"id\":\"jason@jason-cards\",\"version\":\"0.52.0\",\"scope\":\"user\",\"enabled\":true,\"errors\":[\"Marketplace jason-cards failed to load: cache-miss\"]}}]\n", string.Empty, false)
            : null;

        var (exit, report) = await CardsPluginRecordTests.UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("plugin uninstall jason@jason-cards -s user --json", claude.Shown);
        Assert.Contains("plugin marketplace remove jason-cards --json", claude.Shown);
        Assert.Empty(claude.Plugins);
        Assert.Empty(claude.Marketplaces);
        Assert.DoesNotContain(report.Kept, line => line.StartsWith("Kept the registration", StringComparison.Ordinal));
    }

    /// <summary>
    /// An account holds plugins of kinds no reading of the program saw. An element of another plugin in another shape is passed
    /// over; only this plugin's own element is held to the shape.
    /// </summary>
    [Fact]
    public async Task An_element_of_another_plugin_in_another_shape_is_passed_over()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        var ours = claude.FolderOf(CardsPluginFolder.PluginId)!.Replace("\\", "\\\\", StringComparison.Ordinal);
        claude.Answers = line => line is ["plugin", "list", "--json"]
            ? new ProgramResult(0, $"[{{\"id\":\"skills-dir-thing@skills-dir\",\"scope\":7,\"kind\":\"managed\"}},\"a string\",{{\"id\":\"jason@jason-cards\",\"version\":\"0.52.0\",\"scope\":\"user\",\"enabled\":true,\"readFromFolder\":\"{ours}\"}}]\n", string.Empty, false)
            : null;

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Equal("already", CardsPluginRecordTests.Record(dir)["state"]!.GetValue<string>());
    }

    /// <summary>
    /// The help of <c>jason skills update</c> and the release page's skills step say the same sentence of
    /// who an update places the plugin for, and that an installation on another data directory never gets it from one.
    /// </summary>
    [Fact]
    [Pages]
    public async Task The_update_help_and_the_release_page_say_one_sentence_of_who_an_update_places_the_plugin_for()
    {
        const string Rule =
            "an update places the plugin for the account's own installation (its data directory is `~/.jason`) where that update "
            + "redeploys Jason's runtime skills in Claude Code's root together with this installation's role skills, whichever "
            + "installation put them there; an installation on another data directory gets it from `jason install` or a typed "
            + "`jason skills install`, never from an update.";
        using var dir = new TempPaths();
        var (env, output, _) = CardsPluginSkillsTests.Machine(dir, null);

        await CliApp.RunAsync(["skills", "update", "--help"], env, Ct);
        var page = File.ReadAllText(Path.Combine(NothingHereRegistersClaudeCodesPluginTests.RepositoryRoot(), "docs", "release-and-update.md"));

        Assert.Contains(Flat(Rule), Flat(output.ToString()), StringComparison.Ordinal);
        Assert.Contains(Flat(Rule), Flat(page), StringComparison.Ordinal);
        Assert.DoesNotContain("--roles-only` places nothing", page, StringComparison.Ordinal);
    }

    /// <summary>The help of <c>jason skills install</c> says in one sentence that the next update finishes a typed install.</summary>
    [Fact]
    public async Task The_install_help_says_the_next_update_finishes_a_typed_install_that_could_not()
    {
        using var dir = new TempPaths();
        var (env, output, _) = CardsPluginSkillsTests.Machine(dir, null);

        await CliApp.RunAsync(["skills", "install", "--help"], env, Ct);

        Assert.Contains(
            Flat("Typing this verb is your word to register: where it could not finish (no claude program, or a refusal), the next update or set-up finishes it."),
            Flat(output.ToString()),
            StringComparison.Ordinal);
    }

    /// <summary>Text with its line breaks and runs of spaces read as one space, as a help's wrapping and a page's lines leave it.</summary>
    private static string Flat(string text) => string.Join(' ', text.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A stand-in whose list, the second time it is asked in a run, never ends: the read-back after the registering lines.</summary>
    private static StandInClaudeCode TimesOutTheSecondList()
    {
        var claude = new StandInClaudeCode();
        var lists = 0;
        claude.Answers = line => line is ["plugin", "list", "--json"] && ++lists == 2 ? new ProgramResult(-1, string.Empty, string.Empty, true) : null;
        return claude;
    }
}
