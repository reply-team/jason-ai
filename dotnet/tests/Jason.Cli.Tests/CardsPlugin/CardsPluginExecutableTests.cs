using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Installation;
using Jason.Contracts.Discovery;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// The jason the registration names: the installed image by the tree's own rule, never the process's own path, which under
/// <c>dotnet</c> is the muxer; by the name a new terminal finds where that runs it, else the one the record names where that
/// still runs it, else the image itself. Where there is no installed image, or the only name is a copy kept for one
/// version, nothing is registered and the line says why. A data directory on a network share is refused.
/// </summary>
public class CardsPluginExecutableTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Probe H: a jason run from no installed file (here the test host, as under <c>dotnet run</c>) registers nothing, and
    /// the line says why; the process's own path is never named.
    /// </summary>
    [Fact]
    public async Task A_jason_run_from_no_installed_file_registers_nothing_and_says_why()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env with { InstallPath = null }, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        Assert.Contains("Claude Code's plugin jason was not registered: this jason runs from no installed file", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.ProcessPath!, output.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The first answer: the file a new terminal's search path finds for <c>jason</c>, where it runs this image.</summary>
    [Fact]
    public async Task It_names_the_jason_the_search_path_finds_where_that_runs_this_image()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var image = Image(dir);
        var (searchPath, found) = Front(dir, image);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env with { InstallPath = image, SearchPath = searchPath }, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        AssertNamed(found, Named(dir));
    }

    /// <summary>
    /// The second answer: where the search path finds none, the jason the record names, where that still runs this image (a
    /// process an application started has a search path of its own that may not hold the person's wrapper).
    /// </summary>
    [Fact]
    public async Task It_names_the_recorded_jason_where_the_search_path_finds_none_and_that_still_runs_this_image()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var image = Image(dir);
        var (searchPath, found) = Front(dir, image);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env with { InstallPath = image, SearchPath = searchPath }, Ct));

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env with { InstallPath = image }, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        AssertNamed(found, Named(dir));
    }

    /// <summary>The third answer: where neither names it, the installed image itself.</summary>
    [Fact]
    public async Task It_names_the_installed_image_where_nothing_else_runs_it()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var image = Image(dir);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env with { InstallPath = image }, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Equal(image, Named(dir));
    }

    /// <summary>
    /// A jason that runs as an AppImage's copy under the data directory, with no other name a new terminal finds: the copy
    /// is replaced at the next version's start, so nothing is registered naming it, and the line says why.
    /// </summary>
    [Fact]
    public async Task A_copy_kept_for_one_version_is_never_named()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, output, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var copy = Path.Combine(dir.Paths.Root, "desktop", "bundle", "0.52.0", "jason");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.WriteAllText(copy, "a copy");

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env with { InstallPath = copy }, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        Assert.Empty(claude.Ran);
        Assert.False(Directory.Exists(CardsPluginFolder.Of(dir.Paths)));
        Assert.Contains($"the only name it has is {copy}, a copy kept for one version", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A data directory on a network share is refused with a sentence of its own, before anything is read there.</summary>
    [Fact]
    public async Task A_data_directory_on_a_network_share_is_refused_with_its_own_sentence()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "a network share's path keeps its form only on Windows.");
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, said, _) = CardsPluginSkillsTests.Machine(dir, claude);
        var share = env with { Paths = new JasonPaths(@"\\jason-test.invalid\share\data", 1) };

        var outcome = await CardsPluginDelivery.PlaceAsync(share, CardsPluginAct.Typed, Image(dir), null, false, said, Ct);

        Assert.True(outcome.Refused);
        Assert.Equal(CardsPluginStates.Refused, outcome.State);
        Assert.Contains(@"the data directory \\jason-test.invalid\share\data is on a network share", outcome.Line, StringComparison.Ordinal);
        Assert.Empty(claude.Ran);
        Assert.Empty(claude.LookedUpOn);
    }

    /// <summary>An installed image of the test's own: a file at a path of its own, which nothing ever starts.</summary>
    private static string Image(TempPaths dir)
    {
        var image = Path.Combine(dir.Paths.Root, "programs", "jason", OperatingSystem.IsWindows() ? "jason.exe" : "jason");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        File.WriteAllText(image, "the image");
        return image;
    }

    /// <summary>
    /// A search path whose first <c>jason</c> runs <paramref name="image"/> under another name: elsewhere than Windows the
    /// desktop's wrapper naming it; on Windows the image's own folder spelled in other letters, which the system finds as the
    /// same file.
    /// </summary>
    private static (string SearchPath, string Found) Front(TempPaths dir, string image)
    {
        if (OperatingSystem.IsWindows())
        {
            var folder = Path.GetDirectoryName(image)!.ToUpperInvariant();
            return (folder, Path.Combine(folder, Path.GetFileName(image)));
        }

        var bin = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "local-bin")).FullName;
        var wrapper = Path.Combine(bin, "jason");
        File.WriteAllText(wrapper, CommandFiles.Wrapper(image, null));
        File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return (bin, wrapper);
    }

    /// <summary>
    /// Named by the path the search path gives: its folder spelled as that path spells it, its file as the system found it,
    /// the extension in whatever letter case the system's list of them gives.
    /// </summary>
    private static void AssertNamed(string found, string named)
    {
        Assert.Equal(found, named, StringComparer.OrdinalIgnoreCase);
        Assert.StartsWith(Path.GetDirectoryName(found)!, named, StringComparison.Ordinal);
    }

    private static string Named(TempPaths dir) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(CardsPluginFolder.Of(dir.Paths), "jason", ".mcp.json")))!["mcpServers"]!["jason"]!["command"]!.GetValue<string>();
}
