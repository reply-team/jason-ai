using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.CardsPlugin;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// The guards on Claude Code's plugin jason: what the executable carries is the plugin's source folder, never its tests; it
/// is placed at this Jason's version, never the source's own; and nothing but the real environment names Claude Code's
/// real program, so no test reaches it.
/// </summary>
public class CardsPluginGuardTests
{
    [Fact]
    public void The_executable_carries_the_plugins_source_folder_whole_and_none_of_its_tests()
    {
        var source = Path.Combine(RepositoryRoot(), "embedded", "claude-code");
        var expected = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(source, file).Replace('\\', '/'))
            .Where(path => !path.EndsWith(".test.ts", StringComparison.Ordinal) && !path.EndsWith(".test.tsx", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        var carried = CardsPluginFolder.Carried();

        Assert.Equal(expected, carried.Keys.Order(StringComparer.Ordinal));
        Assert.Contains(".claude-plugin/plugin.json", carried.Keys);
        Assert.Contains("hooks/hooks.json", carried.Keys);
        Assert.DoesNotContain(carried.Keys, path => path.Contains(".test.", StringComparison.Ordinal));
        foreach (var path in expected)
        {
            Assert.True(File.ReadAllBytes(Path.Combine(source, path)).AsSpan().SequenceEqual(carried[path]), $"{path} is not carried as the source folder has it.");
        }
    }

    [Theory]
    [InlineData("0.52.0", "0.52.0")]
    [InlineData("0.52.0-rc.1", "0.52.0-rc.1")]
    [InlineData("0.52.0-dev.7+3f2a1c", "0.52.0-dev.7")]
    public void The_plugin_is_placed_at_this_Jasons_version_and_never_at_the_sources_own(string jason, string placed)
    {
        // The source's own version is a placeholder no deployment ships: the guard means something only while it is.
        var source = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "embedded", "claude-code", ".claude-plugin", "plugin.json")))!;
        Assert.Equal("0.0.0", source["version"]!.GetValue<string>());

        var files = CardsPluginFolder.Compose(@"C:\jason\jason.exe", @"C:\data", jason);

        Assert.Equal(placed, JsonNode.Parse(files["jason/.claude-plugin/plugin.json"])!["version"]!.GetValue<string>());
    }

    [Fact]
    public void The_registration_always_names_the_data_directory_and_the_executable_in_its_server_mode()
    {
        var files = CardsPluginFolder.Compose(@"C:\Program Files\Jason\jason.exe", @"C:\Users\someone\.jason", "0.52.0");

        var server = JsonNode.Parse(files["jason/.mcp.json"])!["mcpServers"]!["jason"]!;
        Assert.Equal(@"C:\Program Files\Jason\jason.exe", server["command"]!.GetValue<string>());
        Assert.Equal(["mcp-server", "--data-dir", @"C:\Users\someone\.jason"], server["args"]!.AsArray().Select(word => word!.GetValue<string>()));
        var installation = JsonNode.Parse(files["jason/installation.json"])!;
        Assert.Equal(@"C:\Users\someone\.jason", installation["data_dir"]!.GetValue<string>());
    }

    /// <summary>
    /// The real environment is the one place Claude Code's real program is named: an environment a test makes names none
    /// unless it hands in a stand-in, and a deployment with none registers nothing (<see cref="CardsPluginSkillsTests"/>).
    /// </summary>
    [Fact]
    public void Only_the_real_environment_names_Claude_Codes_real_program_and_no_test_names_it()
    {
        const string Machine = "ClaudeCodePrograms.ForThisMachine";
        var root = RepositoryRoot();
        var production = Sources(Path.Combine(root, "dotnet", "src")).Where(file => File.ReadAllText(file).Contains(Machine, StringComparison.Ordinal)).Select(Path.GetFileName);
        var tests = Sources(Path.Combine(root, "dotnet", "tests"))
            .Where(file => !string.Equals(Path.GetFileName(file), "CardsPluginGuardTests.cs", StringComparison.Ordinal))
            .Where(file => File.ReadAllText(file).Contains(Machine, StringComparison.Ordinal))
            .Select(Path.GetFileName);

        Assert.Equal(["CliEnvironment.cs"], production);
        Assert.Empty(tests);
        Assert.Null(new CliEnvironment(TextWriter.Null, TextWriter.Null, new Contracts.Discovery.JasonPaths(Path.GetTempPath(), 1)).ClaudeCode);
    }

    private static IEnumerable<string> Sources(string under) =>
        Directory.EnumerateFiles(under, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static string RepositoryRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        return root.FullName;
    }
}
