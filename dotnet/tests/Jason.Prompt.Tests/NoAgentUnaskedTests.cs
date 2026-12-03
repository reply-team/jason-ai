using System.Reflection;
using Jason.Prompt.Tests.Harness;
using Jason.Runtime.Tests;

namespace Jason.Prompt.Tests;

/// <summary>
/// A real agent costs money and reaches a provider, so none starts unless a person asks for it: a plain <c>dotnet test</c>,
/// the critical tier and every workflow start none.
/// </summary>
public sealed class NoAgentUnaskedTests
{
    private const string Filter = PromptGate.Trait + "=" + PromptGate.Category;

    /// <summary>
    /// The gate opens only with all four of its conditions, says which one is missing, and a host is built from an open gate
    /// alone; the real runs carry the category the filter names, and nothing else does. Remove a condition, the host's own
    /// check, or the trait, and this goes red.
    /// </summary>
    [Fact]
    [Critical(Family.B9, "a gate that opens without the person's filter, host and credential would start a paid agent from a plain run")]
    public void A_real_agent_starts_only_in_a_run_filtered_to_the_prompt_tests_with_a_host_and_its_credential_named()
    {
        string[] filtered = ["jason-prompt-tests", "--filter-trait", Filter];
        // The program is named, so a host built without the gate's word would be built, and nothing here looks one up.
        var named = new Dictionary<string, string?>
        {
            [PromptGate.HostKey] = "claude_code",
            ["ANTHROPIC_API_KEY"] = "a-key",
            [PromptGate.ProgramKey] = Path.Combine(Path.GetTempPath(), "no-such-folder", "claude"),
        };

        var cases = new (string Case, string[] CommandLine, IReadOnlyDictionary<string, string?> Variables, string Missing)[]
        {
            ("a plain run", ["jason-prompt-tests"], named, "--filter-trait"),
            ("the tier", ["jason-prompt-tests", "--filter-trait", "Category=Critical"], named, "--filter-trait"),
            ("no host", filtered, Without(named, PromptGate.HostKey), PromptGate.HostKey),
            ("a host it cannot start", filtered, With(named, PromptGate.HostKey, "codex"), "'codex'"),
            ("no credential", filtered, Without(named, "ANTHROPIC_API_KEY"), "ANTHROPIC_API_KEY"),
        };

        foreach (var (name, commandLine, variables, missing) in cases)
        {
            var gate = PromptGate.Read(commandLine, key => variables.GetValueOrDefault(key));
            Assert.False(gate.Open, name);
            Assert.Contains(missing, gate.Why, StringComparison.Ordinal);
            Assert.Throws<InvalidOperationException>(() => ClaudeCodeHost.From(gate, key => variables.GetValueOrDefault(key)));
        }

        var open = PromptGate.Read(filtered, key => named.GetValueOrDefault(key));
        Assert.True(open.Open);
        Assert.Equal("claude_code", ClaudeCodeHost.From(open, key => named.GetValueOrDefault(key)).Id);
        Assert.True(PromptGate.Read(["jason-prompt-tests", "--filter-trait=" + Filter], key => named.GetValueOrDefault(key)).Open);

        var tests = typeof(NoAgentUnaskedTests).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods())
            .Where(method => method.GetCustomAttributes<FactAttribute>().Any())
            .ToList();
        var carrying = tests.Where(method => CategoryOf(method) == PromptGate.Category).Select(method => method.Name).ToList();
        Assert.Equal([nameof(RealRunTests.Each_feedback_scenario_passes_often_enough_on_a_real_agent)], carrying);
    }

    /// <summary>Without it a workflow could open the gate by naming the category or a host, and a pull request would start a paid agent.</summary>
    [Fact]
    [Critical(Family.B9, "a workflow that names the prompt tests' category or host would start a paid agent on every push")]
    public void No_workflow_or_script_of_the_pipeline_names_the_prompt_tests_category_or_their_host()
    {
        var root = Isolation.RepositoryRoot();
        var found = Directory.EnumerateFiles(Path.Combine(root, ".github"), "*", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadLines(file).Select((line, at) => (File: Path.GetRelativePath(root, file), Line: at + 1, Text: line)))
            .Where(line => line.Text.Contains(Filter, StringComparison.OrdinalIgnoreCase)
                || line.Text.Contains(PromptGate.HostKey, StringComparison.Ordinal)
                || PromptGate.Hosts.Values.SelectMany(keys => keys).Any(key => line.Text.Contains(key, StringComparison.Ordinal)))
            .Select(line => $"{line.File}:{line.Line}: {line.Text.Trim()}")
            .ToList();

        Assert.True(found.Count == 0, "The pipeline names what opens the prompt tests' gate:\n" + string.Join('\n', found));
    }

    private static string? CategoryOf(MethodInfo method) =>
        method.DeclaringType!.GetCustomAttributes<TraitAttribute>().Concat(method.GetCustomAttributes<TraitAttribute>())
            .SelectMany(trait => trait.GetTraits())
            .Where(trait => trait.Key == PromptGate.Trait && trait.Value == PromptGate.Category)
            .Select(trait => trait.Value)
            .FirstOrDefault();

    private static Dictionary<string, string?> Without(IReadOnlyDictionary<string, string?> variables, string key) =>
        variables.Where(pair => pair.Key != key).ToDictionary();

    private static Dictionary<string, string?> With(IReadOnlyDictionary<string, string?> variables, string key, string value) =>
        new(variables) { [key] = value };
}
