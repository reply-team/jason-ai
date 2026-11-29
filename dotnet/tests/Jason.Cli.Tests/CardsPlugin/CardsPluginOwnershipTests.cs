using Jason.Cli;
using Jason.Cli.CardsPlugin;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// Whose registration it is: decided by the folder Claude Code's program lists it reading from, the data directory's. One
/// reading from another folder, or from none the program could read, is another's: a placement takes its place and says
/// whose, an uninstall keeps it and names it. A marketplace goes only where the program shows it names this folder.
/// </summary>
public class CardsPluginOwnershipTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Probe F: another installation's registration whose folder is gone, so Claude Code lists it with no folder. A placement
    /// does not take it for this installation's: it takes its place as another's, naming the folder its marketplace names.
    /// </summary>
    [Fact]
    public async Task A_registration_whose_folder_the_program_does_not_name_is_taken_over_as_another_installations()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var other = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName;
        claude.RegisteredBy(other, Path.Combine(dir.Paths.Root, "other", "jason.exe"), version: "0.52.0");
        Directory.Delete(Path.Combine(other, CardsPluginFolder.FolderName), recursive: true);
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        var folder = CardsPluginFolder.Of(dir.Paths);
        Assert.Equal(
            [
                "plugin list --json",
                "plugin marketplace list --json",
                "plugin uninstall jason@jason-cards -s user --json",
                $"plugin marketplace add {folder} --json",
                "plugin install jason@jason-cards -s user --json",
                "plugin list --json",
            ],
            claude.Shown);
        Assert.Equal(CardsPluginFolder.PluginOf(folder), claude.FolderOf(CardsPluginFolder.PluginId));
        Assert.Contains($"in the place of another installation's registration, which named the folder {Path.Combine(other, CardsPluginFolder.FolderName)}.", output.ToString(), StringComparison.Ordinal);
        Assert.Equal("taken_over", CardsPluginRecordTests.Record(dir)["state"]!.GetValue<string>());
    }

    /// <summary>And at an uninstall the same registration, folder unknown, is kept and named rather than taken off.</summary>
    [Fact]
    public async Task At_an_uninstall_a_registration_whose_folder_the_program_does_not_name_is_kept_and_named()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        var other = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName;
        claude.RegisteredBy(other, Path.Combine(dir.Paths.Root, "other", "jason.exe"));
        Directory.Delete(Path.Combine(other, CardsPluginFolder.FolderName), recursive: true);
        claude.Ran.Clear();

        var (exit, report) = await CardsPluginRecordTests.UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.DoesNotContain("plugin uninstall jason@jason-cards -s user --json", claude.Shown);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Contains(report.Kept, line => line.StartsWith("Kept the registration of Claude Code's plugin jason whose folder Claude Code could not read", StringComparison.Ordinal));
    }

    /// <summary>
    /// Probe C: the person's installation P registers; a second installation S takes its place; S is uninstalled, which takes
    /// S's own off and says whose it had taken and what puts that one back; P's next update finds none and leaves it off,
    /// with a sentence that never says the person took it off. Nothing is registered for P by S.
    /// </summary>
    [Fact]
    public async Task A_take_over_then_its_uninstall_says_whose_it_had_taken_and_the_first_installation_is_never_told_the_person_did_it()
    {
        using var first = new TempPaths();
        using var second = new TempPaths();
        var claude = new StandInClaudeCode();
        var (person, personSaid, _) = CardsPluginSkillsTests.Machine(first, claude);
        var (scratch, _, _) = CardsPluginSkillsTests.Machine(second, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(first)], person, Ct));
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(second)], scratch, Ct));
        Assert.Equal(CardsPluginFolder.PluginOf(CardsPluginFolder.Of(second.Paths)), claude.FolderOf(CardsPluginFolder.PluginId));

        claude.Ran.Clear();
        var (exit, report) = await CardsPluginRecordTests.UninstallAsync(second, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Empty(claude.Plugins);
        Assert.DoesNotContain(claude.Shown, line => line.StartsWith("plugin install", StringComparison.Ordinal) || line.StartsWith("plugin marketplace add", StringComparison.Ordinal));
        Assert.Contains(
            report.Kept,
            line => line.Contains($"in the place of another installation's registration, which named {CardsPluginSkillsTests.Executable(first)}, with the data directory {first.Paths.Root}", StringComparison.Ordinal)
                && line.EndsWith("'jason skills install' run from that installation registers it again.", StringComparison.Ordinal));

        claude.Ran.Clear();
        personSaid.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], person, Ct));

        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.DoesNotContain("with Claude Code's own command", personSaid.ToString(), StringComparison.Ordinal);
        Assert.Contains(CardsPluginNoLongerListed, personSaid.ToString(), StringComparison.Ordinal);
        var status = await CardsPluginRecordTests.CheckAsync(person);
        Assert.Equal(CardsPluginNoLongerListed, status.Fact);
        Assert.Equal("jason skills install", status.Fix);
    }

    /// <summary>
    /// Probe E: another installation's marketplace left standing after its plugin was taken off. The program points it at
    /// this folder on the add, as the real program does, so nothing blocks the registration and nothing of the other is
    /// removed first.
    /// </summary>
    [Fact]
    public async Task A_marketplace_of_another_installation_left_standing_is_pointed_at_this_folder_by_the_add()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var other = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName;
        claude.RegisteredBy(other, Path.Combine(dir.Paths.Root, "other", "jason.exe"));
        claude.Plugins.Clear();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        var folder = CardsPluginFolder.Of(dir.Paths);
        Assert.Equal(["plugin list --json", $"plugin marketplace add {folder} --json", "plugin install jason@jason-cards -s user --json", "plugin list --json"], claude.Shown);
        Assert.Equal(folder, claude.Marketplaces[CardsPluginFolder.Marketplace]);
    }

    /// <summary>
    /// The person took the plugin off and its marketplace stayed, naming this folder: the typed install adds it again, which
    /// the program answers as already there, and installs; it removes no marketplace first.
    /// </summary>
    [Fact]
    public async Task A_typed_install_after_the_person_took_it_off_removes_no_marketplace_first()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Plugins.Clear();
        await CliApp.RunAsync(["skills", "update"], env, Ct);
        claude.Ran.Clear();

        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));

        Assert.DoesNotContain("plugin marketplace remove jason-cards --json", claude.Shown);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
    }

    /// <summary>
    /// At an uninstall with no plugin listed, a marketplace of the name that names another installation's folder is kept and
    /// named, never removed: the marketplace goes only where the program shows it names this installation's folder.
    /// </summary>
    [Fact]
    public async Task A_marketplace_naming_another_folder_is_kept_at_an_uninstall()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        var other = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName;
        claude.RegisteredBy(other, Path.Combine(dir.Paths.Root, "other", "jason.exe"));
        claude.Plugins.Clear();
        claude.Ran.Clear();

        var (exit, report) = await CardsPluginRecordTests.UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.DoesNotContain("plugin marketplace remove jason-cards --json", claude.Shown);
        Assert.Equal(Path.Combine(other, CardsPluginFolder.FolderName), claude.Marketplaces[CardsPluginFolder.Marketplace]);
        Assert.Contains($"Kept the marketplace jason-cards, which names {Path.Combine(other, CardsPluginFolder.FolderName)}: it may be another installation's.", report.Kept);
    }

    /// <summary>Where the marketplace list cannot be read, the marketplace is left and named, never removed blind.</summary>
    [Fact]
    public async Task A_marketplace_list_that_cannot_be_read_leaves_the_marketplace_and_names_it()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        claude.Ran.Clear();
        claude.Answers = line => line is ["plugin", "marketplace", "list", "--json"] ? new Jason.Cli.Process.ProgramResult(0, "{\"error\":\"no\"}\n", string.Empty, false) : null;

        var (exit, report) = await CardsPluginRecordTests.UninstallAsync(dir, claude);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.DoesNotContain("plugin marketplace remove jason-cards --json", claude.Shown);
        Assert.True(claude.Marketplaces.ContainsKey(CardsPluginFolder.Marketplace));
        Assert.Contains(report.Kept, line => line.StartsWith("The marketplace jason-cards was left:", StringComparison.Ordinal) && line.Contains("'claude plugin marketplace remove jason-cards' takes it off", StringComparison.Ordinal));
    }

    private const string CardsPluginNoLongerListed =
        "Claude Code no longer lists the plugin this installation registered (taken off there, or replaced by another installation and removed with it), so it stays off: 'jason skills install' registers it again.";
}
