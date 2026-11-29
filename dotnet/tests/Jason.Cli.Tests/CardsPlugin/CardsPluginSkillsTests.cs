using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Skills;
using Jason.Cli.Tests.Autostart;
using Jason.Cli.Tests.Process;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// <c>jason skills install</c> and <c>jason skills update</c> with Claude Code's plugin jason: placed in the data directory and
/// registered through Claude Code's own program, a stand-in here, by the rules the verbs' help publishes.
/// </summary>
public class CardsPluginSkillsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deployment_into_Claude_Codes_root_registers_the_plugin_printing_each_line_before_it_runs()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        var folder = CardsPluginFolder.Of(dir.Paths);
        Assert.Equal(
            ["plugin list --json", $"plugin marketplace add {folder} --json", "plugin install jason@jason-cards -s user --json"],
            claude.Shown);
        var said = output.ToString();
        Assert.Contains($"Running: claude plugin marketplace add {folder} --json", said, StringComparison.Ordinal);
        Assert.Contains("Running: claude plugin install jason@jason-cards -s user --json", said, StringComparison.Ordinal);
        Assert.Contains("Claude Code's plugin jason 0.52.0 was registered for this account", said, StringComparison.Ordinal);
        Assert.True(
            said.IndexOf("Running: claude plugin install", StringComparison.Ordinal) > said.IndexOf("Written:", StringComparison.Ordinal),
            "the skills are deployed before the plugin is registered");

        // The folder names this installation: the executable, by its full path, in its mcp-server mode, and the data directory.
        var mcp = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "jason", ".mcp.json")))!["mcpServers"]!["jason"]!;
        Assert.Equal(Executable(dir), mcp["command"]!.GetValue<string>());
        Assert.Equal(["mcp-server", "--data-dir", dir.Paths.Root], mcp["args"]!.AsArray().Select(word => word!.GetValue<string>()));
        var installation = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "jason", "installation.json")))!;
        Assert.Equal(Executable(dir), installation["executable"]!.GetValue<string>());
        Assert.Equal(dir.Paths.Root, installation["data_dir"]!.GetValue<string>());
        Assert.Equal("jason-cards", JsonNode.Parse(File.ReadAllText(Path.Combine(folder, ".claude-plugin", "marketplace.json")))!["name"]!.GetValue<string>());
        Assert.Equal("0.52.0", JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "jason", ".claude-plugin", "plugin.json")))!["version"]!.GetValue<string>());

        var record = CardsPluginRecord.Read(dir.Paths);
        Assert.NotNull(record);
        Assert.Equal(CardsPluginStates.Registered, record.State);
        Assert.Equal(Executable(dir), record.Executable);
    }

    [Fact]
    public async Task A_dry_run_names_each_line_it_would_run_and_runs_none_and_writes_nothing()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", Source(dir), "--dry-run"], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        var said = output.ToString();
        Assert.Contains("Would run: claude plugin list --json", said, StringComparison.Ordinal);
        Assert.Contains($"claude plugin marketplace add {CardsPluginFolder.Of(dir.Paths)} --json, then claude plugin install jason@jason-cards -s user --json", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--roles-only")]
    [InlineData("--root")]
    [InlineData("--host codex")]
    [InlineData("--pack jason-business-skills")]
    public async Task It_is_placed_only_with_the_runtime_pack_into_Claude_Codes_own_root_as_detection_finds_it(string narrowed)
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = Machine(dir, claude, codex: true);
        List<string> args = ["skills", "install", "--source", Source(dir)];
        args.AddRange(narrowed == "--root" ? ["--root", Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "named")).FullName] : narrowed.Split(' '));

        var exit = await CliApp.RunAsync([.. args], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
    }

    [Fact]
    public async Task Where_the_program_is_not_found_nothing_is_registered_the_line_says_so_and_the_skills_are_deployed()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode { Installed = false };
        var (env, output, error) = Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.True(File.Exists(Path.Combine(Home(dir), ".claude", "skills", "operating", "SKILL.md")));
        Assert.Contains("Claude Code's program, claude, was not found on the search path. Claude Code's plugin jason was not registered", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(CardsPluginStates.NotFound, CardsPluginRecord.Read(dir.Paths)!.State);
    }

    [Fact]
    public async Task A_line_that_fails_is_a_problem_of_the_typed_verb_and_the_skills_stay_deployed()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode { Refuses = "plugin install" };
        var (env, _, error) = Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.True(File.Exists(Path.Combine(Home(dir), ".claude", "skills", "operating", "SKILL.md")));
        Assert.Contains(
            "Claude Code's plugin jason was not registered: 'claude plugin install jason@jason-cards -s user --json' exited 1: the stand-in refuses this line. Run: jason skills install.",
            error.ToString(),
            StringComparison.Ordinal);
        Assert.Equal(CardsPluginStates.Refused, CardsPluginRecord.Read(dir.Paths)!.State);
    }

    [Fact]
    public async Task Another_installations_registration_is_taken_over_and_the_line_names_the_executable_it_named()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var other = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "other-data")).FullName;
        var otherExecutable = Path.Combine(dir.Paths.Root, "other", "jason.exe");
        claude.RegisteredBy(other, otherExecutable);
        var (env, output, error) = Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        var folder = CardsPluginFolder.Of(dir.Paths);
        Assert.Equal(
            [
                "plugin list --json",
                "plugin uninstall jason@jason-cards -s user --json",
                "plugin marketplace remove jason-cards --json",
                $"plugin marketplace add {folder} --json",
                "plugin install jason@jason-cards -s user --json",
            ],
            claude.Shown);
        Assert.Contains($"in the place of another installation's, which named {otherExecutable}.", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(CardsPluginFolder.PluginOf(folder), claude.Plugins[CardsPluginFolder.PluginId].Folder);
        Assert.Equal(CardsPluginStates.TakenOver, CardsPluginRecord.Read(dir.Paths)!.State);
    }

    [Fact]
    public async Task A_second_deployment_finds_it_registered_already_and_runs_nothing_but_the_list()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, _) = Machine(dir, claude);
        await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);
        claude.Ran.Clear();

        var exit = await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.Contains("Claude Code's plugin jason 0.52.0 is registered already, naming this installation.", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_taken_off_with_Claude_Codes_own_command_stays_off_for_an_update_and_a_typed_install_registers_it_again()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, _) = Machine(dir, claude);
        await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        // The person takes it off with Claude Code's own command; the marketplace stays.
        claude.Plugins.Clear();
        claude.Ran.Clear();

        var updated = await CliApp.RunAsync(["skills", "update"], env, Ct);

        Assert.Equal(ExitCodes.Success, updated);
        Assert.Equal(["plugin list --json"], claude.Shown);
        Assert.Contains("was taken off with Claude Code's own command since it was registered, and stays off", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(CardsPluginStates.Off, CardsPluginRecord.Read(dir.Paths)!.State);

        // A later update asks the program nothing: the record says off.
        claude.Ran.Clear();
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "update"], env, Ct));
        Assert.Empty(claude.Ran);
        Assert.Empty(claude.Plugins);

        // Only the typed install registers it again.
        var installed = await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        Assert.Equal(ExitCodes.Success, installed);
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Equal(CardsPluginStates.Registered, CardsPluginRecord.Read(dir.Paths)!.State);
    }

    [Fact]
    public async Task An_update_places_it_once_where_the_runtime_skills_are_recorded_in_Claude_Codes_root()
    {
        using var dir = new TempPaths();
        var (before, _, _) = Machine(dir, claude: null);
        await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], before, Ct);
        Assert.Null(CardsPluginRecord.Read(dir.Paths));

        var claude = new StandInClaudeCode();
        var (env, _, error) = Machine(dir, claude);
        var exit = await CliApp.RunAsync(["skills", "update"], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.True(claude.Plugins.ContainsKey(CardsPluginFolder.PluginId));
        Assert.Equal(CardsPluginStates.Registered, CardsPluginRecord.Read(dir.Paths)!.State);
    }

    [Fact]
    public async Task An_update_where_no_runtime_skills_are_recorded_in_Claude_Codes_root_registers_nothing()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, _) = Machine(dir, claude);
        await CliApp.RunAsync(["skills", "install", "--source", Source(dir), "--roles-only"], env, Ct);

        await CliApp.RunAsync(["skills", "update"], env, Ct);

        Assert.Empty(claude.Ran);
        Assert.Null(CardsPluginRecord.Read(dir.Paths));
    }

    [Fact]
    public async Task An_environment_with_no_program_of_Claude_Codes_registers_nothing_and_says_so()
    {
        using var dir = new TempPaths();
        var (env, output, error) = Machine(dir, claude: null);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Contains("This environment runs no program of Claude Code's, so Claude Code's plugin jason was not registered.", output.ToString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
    }

    internal static string Executable(TempPaths dir) => Path.Combine(dir.Paths.Root, "install", "jason.exe");

    internal static string Home(TempPaths dir) => Path.Combine(dir.Paths.Root, "home");

    internal static (CliEnvironment Env, StringWriter Out, StringWriter Error) Machine(TempPaths dir, StandInClaudeCode? claude, bool codex = false)
    {
        var home = Directory.CreateDirectory(Home(dir)).FullName;
        Directory.CreateDirectory(Path.Combine(home, ".claude"));
        if (codex)
        {
            Directory.CreateDirectory(Path.Combine(home, ".codex"));
        }

        var output = new StringWriter();
        var error = new StringWriter();
        return (
            new CliEnvironment(
                output,
                error,
                dir.Paths,
                Processes: new FakeProcessControl(),
                InstallPath: Executable(dir),
                Autostart: new RecordingRegistrar(),
                Harnesses: HarnessLocators.ForHome(home),
                Programs: new FakeProgramRunner(),
                SearchPath: Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "empty-path")).FullName,
                BuildVersion: "0.52.0",
                ClaudeCode: claude),
            output,
            error);
    }

    /// <summary>A source shaped the way this repository is: two packs, one of them with roles under it.</summary>
    internal static string Source(TempPaths dir)
    {
        var root = Path.Combine(dir.Paths.Root, "source");
        if (Directory.Exists(root))
        {
            return root;
        }

        Skill(Path.Combine(root, "skills", "runtime", "operating"), "operating");
        Skill(Path.Combine(root, "skills", "runtime", "roles", "researcher"), "researcher");
        Skill(Path.Combine(root, "skills", "business", "campaign-planning"), "campaign-planning");
        return root;
    }

    private static void Skill(string directory, string name)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "SKILL.md"), $"---\nname: {name}\ndescription: one line\n---\n\nbody\n");
    }
}
