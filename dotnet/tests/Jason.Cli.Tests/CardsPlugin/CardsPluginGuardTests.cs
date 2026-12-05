using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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
    /// The real environment is the one place in the product that names Claude Code's real program, no test file names it at
    /// all, and an environment a test makes names none unless it hands in a stand-in: a deployment with none registers
    /// nothing (<see cref="CardsPluginSkillsTests"/>). What holds the reach is the search path every test assembly that can
    /// reach the real environment cleans before its first test (<c>ClaudeOffThePath</c>); the pair rule
    /// (<see cref="NothingHereRegistersClaudeCodesPluginTests"/>) is the second belt. The name is spelled here in two
    /// halves, as the tree's other such guards spell theirs, so this file does not name it either.
    /// </summary>
    [Fact]
    public void Only_the_real_environment_names_Claude_Codes_real_program_and_no_test_file_names_it()
    {
        var machine = string.Concat("ClaudeCodePrograms", ".ForThisMachine");
        var production = Sources(Path.Combine(RepositoryRoot(), "dotnet", "src")).Where(file => File.ReadAllText(file).Contains(machine, StringComparison.Ordinal)).Select(Path.GetFileName);
        var tests = Sources(Path.Combine(RepositoryRoot(), "dotnet", "tests"))
            .Where(file => File.ReadAllText(file).Contains(machine, StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(RepositoryRoot(), file).Replace('\\', '/'));

        Assert.Equal(["CliEnvironment.cs"], production);
        Assert.Empty(tests);
        Assert.Null(new CliEnvironment(TextWriter.Null, TextWriter.Null, new Contracts.Discovery.JasonPaths(Path.GetTempPath(), 1)).ClaudeCode);
    }

    /// <summary>
    /// The agents strip's one send: its fixed sentence, as the person's own words, backed by the words of the press. The
    /// plugin's test kit shows the words and <c>asUser</c> but never <c>consent</c>, which the engine takes before any hook
    /// hears the prompt, and its <c>$.prompt</c> is read-only, so no stand-in of <c>$.prompt.submit</c> can see the call;
    /// the call site is held here as written, and the consent words by the kit's own test of <c>actConsent</c>.
    /// </summary>
    [Fact]
    public void The_agents_strip_submits_its_sentence_as_the_persons_own_with_the_press_as_consent()
    {
        var strip = File.ReadAllText(Path.Combine(RepositoryRoot(), "embedded", "claude-code", "hooks", "agents.tsx"));

        Assert.Equal(1, Regex.Count(strip, @"prompt\.submit", RegexOptions.None, TimeSpan.FromSeconds(1)));
        var call = Assert.Single(Regex.Matches(strip, @"\$\.prompt\.submit\(\s*(?<args>\{[^{}]*\})\s*\)", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(
            "{ text: actSentence[act], asUser: true, consent: actConsent[act] }",
            Regex.Replace(call.Groups["args"].Value, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)));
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
