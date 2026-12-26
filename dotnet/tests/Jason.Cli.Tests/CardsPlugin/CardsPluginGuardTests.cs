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

    /// <summary>
    /// The plugin strip's one send, as the agents strip's: its sentence, naming the plugin by the id fixed at the strip's
    /// call and held again to an id's shape, as the person's own words, backed by the words of the press. The kit never shows <c>consent</c>, so the call site is held here as written, and the consent
    /// words by the kit's own test of <c>INSTALL_CONSENT</c>.
    /// </summary>
    [Fact]
    public void The_plugin_strip_submits_its_sentence_as_the_persons_own_with_the_press_as_consent()
    {
        var strip = File.ReadAllText(Path.Combine(RepositoryRoot(), "embedded", "claude-code", "hooks", "plugin.tsx"));

        Assert.Equal(1, Regex.Count(strip, @"prompt\.submit", RegexOptions.None, TimeSpan.FromSeconds(1)));
        var call = Assert.Single(Regex.Matches(strip, @"\$\.prompt\.submit\(\s*(?<args>\{[^{}]*\})\s*\)", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(
            "{ text: sentence, asUser: true, consent: INSTALL_CONSENT }",
            Regex.Replace(call.Groups["args"].Value, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Contains("const sentence = held === null ? null : installSentenceOf(held.plugin)", strip, StringComparison.Ordinal);
        Assert.Contains("if (held === null || sentence === null || last === null || last.seq !== held.seq) {", strip, StringComparison.Ordinal);
    }

    /// <summary>
    /// The card strip's one send, as the other strips': its sentence, made again from the act fixed at the strip's call and
    /// held to the table, as the person's own words, backed by the words of the press; and a Go only once the last Start
    /// card's one Go was taken. The kit never shows <c>consent</c>, so the call site is held here as written.
    /// </summary>
    [Fact]
    public void The_card_strip_submits_its_sentence_as_the_persons_own_with_the_press_as_consent()
    {
        var strip = File.ReadAllText(Path.Combine(RepositoryRoot(), "embedded", "claude-code", "hooks", "card.tsx"));

        Assert.Equal(1, Regex.Count(strip, @"prompt\.submit", RegexOptions.None, TimeSpan.FromSeconds(1)));
        var call = Assert.Single(Regex.Matches(strip, @"\$\.prompt\.submit\(\s*(?<args>\{[^{}]*\})\s*\)", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(
            "{ text: sentence, asUser: true, consent: consentOf(act.words) }",
            Regex.Replace(call.Groups["args"].Value, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Contains("const sentence = sentenceOfAct(act.name, act.value)", strip, StringComparison.Ordinal);
        Assert.Contains("refused = held.seq !== call.go ? LATER_START : held.sent ? GO_SENT : null", strip, StringComparison.Ordinal);
    }

    /// <summary>
    /// The composer bridge arms on the cards' tools by the full names Claude Code gives them: <c>mcp__plugin_</c>, the
    /// plugin's name, <c>_</c>, the server's key in the <c>.mcp.json</c> a deployment writes, <c>__</c>, the tool's name. The
    /// plugin spells them in <c>bridge-core.ts</c>; this holds them to the registration and to the server's seven tools.
    /// </summary>
    [Fact]
    public void The_bridge_arms_on_the_cards_tools_by_the_names_the_registration_gives_them()
    {
        var files = CardsPluginFolder.Compose(@"C:\jason\jason.exe", @"C:\data", "0.52.0");
        var server = Assert.Single(JsonNode.Parse(files[$"{CardsPluginFolder.PluginName}/.mcp.json"])!["mcpServers"]!.AsObject()).Key;
        var prefix = $"mcp__plugin_{CardsPluginFolder.PluginName}_{server}__";
        var core = File.ReadAllText(Path.Combine(RepositoryRoot(), "embedded", "claude-code", "hooks", "bridge-core.ts"));

        var spelled = Regex.Match(core, @"export const CARDS_SERVER_PREFIX = '(?<prefix>[^']*)'", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.True(spelled.Success, "bridge-core.ts no longer spells CARDS_SERVER_PREFIX.");
        Assert.Equal(prefix, spelled.Groups["prefix"].Value);
        Assert.Equal("mcp__plugin_jason_jason__", prefix);

        var listed = Regex.Match(core, @"export const CARD_TOOLS: readonly string\[\] = \[(?<names>[^\]]*)\]", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.True(listed.Success, "bridge-core.ts no longer lists CARD_TOOLS.");
        var names = Regex.Matches(listed.Groups["names"].Value, "'(?<name>[^']*)'", RegexOptions.None, TimeSpan.FromSeconds(1)).Select(match => match.Groups["name"].Value);
        Assert.Equal(
            new[] { Jason.Cli.Cards.CardTools.Today, Jason.Cli.Cards.CardTools.Agent, Jason.Cli.Cards.CardTools.Needs, Jason.Cli.Cards.CardTools.Start, Jason.Cli.Cards.CardTools.Agents, Jason.Cli.Cards.CardTools.Plugins, Jason.Cli.Cards.CardTools.Plugin }.Order(StringComparer.Ordinal),
            names.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The composer bridge's one send: the sentence the box held, as the person's own words, with no <c>consent</c> (no press
    /// of the person's is under way when a timer reads the box) and the default <c>wait</c>, so a turn under way is never
    /// entered. The test kit stamps <c>wait</c> false on every plugin's submit and never shows <c>consent</c>, so the call
    /// site is held here as written. Beside it the bridge hears <c>prompt.submit</c> once, as the hook that hands the
    /// person's next prompt the card's view, and names it nowhere else.
    /// </summary>
    [Fact]
    public void The_bridge_submits_the_sentence_as_the_persons_own_with_no_consent_and_the_default_wait()
    {
        var bridge = File.ReadAllText(Path.Combine(RepositoryRoot(), "embedded", "claude-code", "hooks", "bridge.ts"));

        Assert.Equal(2, Regex.Count(bridge, @"prompt\.submit", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(1, Regex.Count(bridge, @"\$\.prompt\.submit", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(1, Regex.Count(bridge, @"on\('prompt\.submit',", RegexOptions.None, TimeSpan.FromSeconds(1)));
        var call = Assert.Single(Regex.Matches(bridge, @"\$\.prompt\.submit\(\s*(?<args>\{[^{}]*\})\s*\)", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(
            "{ text: sentence, asUser: true }",
            Regex.Replace(call.Groups["args"].Value, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)));
    }

    /// <summary>
    /// After the agents strip's press and after the composer bridge's send alike, the view follows the message sent, and
    /// both find its row through one watch, fed by one hook on the transcript's user rows: never a second hook or a
    /// second watch. The test kit cannot count a module's hooks, so the hooks' sources, their tests aside, are read here,
    /// in every folder under <c>hooks/</c>: the component's name stands once in them whatever quotes or constant would
    /// spell a hook, the watch is defined once and made once, and the hook that feeds it is defined once and called once.
    /// </summary>
    [Fact]
    public void One_hook_on_the_transcripts_user_rows_feeds_one_watch_for_the_strip_and_the_bridge()
    {
        var sources = HookSources();

        int Count(string pattern) => sources.Values.Sum(source => Regex.Count(source, pattern, RegexOptions.None, TimeSpan.FromSeconds(1)));

        Assert.Equal(1, Count("UserMessage"));
        Assert.Equal(1, Count(@"'ui\.render',\s*\{\s*component:\s*'UserMessage'"));
        Assert.Equal(2, Count(@"\browWatch\(\)"));
        Assert.Equal(2, Count(@"watchRows\("));
        Assert.True(
            Regex.IsMatch(sources["register.ts"], @"const rows = rowWatch\(\)\s+watchRows\(on, rows\)\s+registerAgents\(on, rows\)", RegexOptions.None, TimeSpan.FromSeconds(1)),
            "register.ts no longer makes the one watch, feeds it by the one hook and hands it to the strip.");
        Assert.Contains("registerBridge(on, rows)", sources["register.ts"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The view's one move, after the agents strip's press and after the composer bridge's send: to the row of the message
    /// sent, the row <c>followSent</c> hands over, its top at the top of the view. The test kit answers no move of a
    /// transcript row and shows none of its arguments, so each call site is held here as written, as the submits are:
    /// one in the strip's file, one in the bridge's, and no other in the hooks.
    /// </summary>
    [Fact]
    public void The_strip_and_the_bridge_ask_the_move_to_the_sent_rows_top_as_written()
    {
        var sources = HookSources();

        Assert.Equal(2, sources.Values.Sum(source => Regex.Count(source, @"ui\.scroll", RegexOptions.None, TimeSpan.FromSeconds(1))));
        foreach (var file in new[] { "agents.tsx", "bridge.ts" })
        {
            var call = Assert.Single(Regex.Matches(sources[file], @"requestId\s*=>\s*\$\.ui\.scroll\(\s*(?<args>\{(?:[^{}]|\{[^{}]*\})*\})\s*\)", RegexOptions.None, TimeSpan.FromSeconds(1)));
            Assert.Equal(
                "{ to: { requestId }, block: 'start' }",
                Regex.Replace(call.Groups["args"].Value, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)));
        }
    }

    /// <summary>The plugin's hook sources in every folder under <c>hooks/</c>, their tests aside, by their path there.</summary>
    private static Dictionary<string, string> HookSources()
    {
        var hooks = Path.Combine(RepositoryRoot(), "embedded", "claude-code", "hooks");
        return Directory.EnumerateFiles(hooks, "*", SearchOption.AllDirectories)
            .Where(file => (file.EndsWith(".ts", StringComparison.Ordinal) || file.EndsWith(".tsx", StringComparison.Ordinal))
                && !Path.GetFileName(file).Contains(".test.", StringComparison.Ordinal))
            .ToDictionary(file => Path.GetRelativePath(hooks, file).Replace('\\', '/'), File.ReadAllText);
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
