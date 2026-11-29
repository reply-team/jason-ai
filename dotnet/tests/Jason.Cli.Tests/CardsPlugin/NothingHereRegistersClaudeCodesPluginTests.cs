using System.Text.RegularExpressions;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// No test can register Claude Code's plugin in the Claude Code of whoever runs the suite: the pair rule of
/// <c>NothingHereRegistersAnythingTests</c>, for the six verbs that register or take it off. A file may name one of them, and
/// a file may reach the real environment, but no file may do both.
/// </summary>
/// <remarks>
/// <para>
/// The six: <c>skills install</c>, <c>skills update</c>, <c>install</c>, <c>update apply</c> (its finish with it),
/// <c>update rollback</c> and <c>uninstall</c>. A line that names one with <c>--dry-run</c> or <c>--help</c> is no
/// registering use: a dry run runs no line of the program and help runs nothing. The real environment is reached by
/// <c>CliEnvironment.Default</c>, by <c>ModeRouter.RunAsync</c>, which builds it, by the helpers that type a verb into the
/// real executable (<c>GoldenPath.JasonAsync</c>, <c>LauncherAsync</c>, <c>StandInAsync</c>), by a start of the built
/// <c>jason.dll</c> of a test's own, and by Claude Code's real program itself (<c>ClaudeCodePrograms</c>).
/// </para>
/// <para>
/// The sources are read as the rule beside it reads them: whole-line comments removed, adjacent string literals joined, so
/// <c>"skills" + " install"</c> is the verb it is and prose may name the hazard it guards.
/// </para>
/// </remarks>
public partial class NothingHereRegistersClaudeCodesPluginTests
{
    /// <summary>In both test projects that type the CLI's verbs: this one, and the one that runs the real executable.</summary>
    [Theory]
    [InlineData("Jason.Cli.Tests")]
    [InlineData("Jason.App.Tests")]
    public void No_file_that_names_a_registering_verb_can_also_reach_the_real_environment(string project)
    {
        var offenders = Offenders(Path.Combine(RepositoryRoot(), "dotnet", "tests", project), "NothingHereRegistersClaudeCodesPluginTests.cs");

        Assert.True(
            offenders.Count == 0,
            $"these files of {project} name a verb that registers Claude Code's plugin or takes it off and can also reach the "
            + $"environment that would perform it: {string.Join(", ", offenders)}");
    }

    /// <summary>The rule finds what it is about: a planted file that types a registering verb into the real environment.</summary>
    [Fact]
    public void The_rule_finds_a_file_that_types_a_registering_verb_into_the_real_environment()
    {
        var folder = Directory.CreateTempSubdirectory("jason-pair-rule-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "Planted.cs"), "class Planted { async Task Run() => await CliApp.RunAsync([\"skills\", \"install\"], CliEnvironment.Default(), default); }");
            File.WriteAllText(Path.Combine(folder, "Split.cs"), "class Split { async Task Run() => await GoldenPath.JasonAsync(it, \"update\" + \"\", \"apply\"); }");
            File.WriteAllText(Path.Combine(folder, "DryRun.cs"), "class DryRun { async Task Run() => await GoldenPath.JasonAsync(it, \"uninstall\", \"--dry-run\"); }");

            Assert.Equal(["Planted.cs (names skills install and reaches CliEnvironment.Default)", "Split.cs (names update apply and reaches GoldenPath.JasonAsync)"], Offenders(folder, "none"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Every file under <paramref name="project"/> but <paramref name="self"/> that names a verb and reaches the environment.</summary>
    internal static List<string> Offenders(string project, string self)
    {
        var offenders = new List<string>();
        foreach (var source in Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories).Where(file => !Generated(file) && Path.GetFileName(file) != self).Order(StringComparer.Ordinal))
        {
            var lines = Joined(File.ReadAllText(source)).Split('\n');
            var verbs = lines
                .Where(line => !line.Contains("\"--dry-run\"", StringComparison.Ordinal) && !line.Contains("\"--help\"", StringComparison.Ordinal))
                .SelectMany(line => Verbs.Where(verb => verb.Pattern.IsMatch(line)).Select(verb => verb.Name))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (verbs.Count == 0)
            {
                continue;
            }

            var text = string.Join('\n', lines);
            var reaches = Reaches.Where(reach => reach.Reaches(text)).Select(reach => reach.Name).ToList();
            if (reaches.Count > 0)
            {
                offenders.Add($"{Path.GetFileName(source)} (names {string.Join(" and ", verbs)} and reaches {string.Join(" and ", reaches)})");
            }
        }

        return offenders;
    }

    private static readonly (string Name, Regex Pattern)[] Verbs =
    [
        ("skills install", new Regex("\"skills\"\\s*,\\s*\"install\"")),
        ("skills update", new Regex("\"skills\"\\s*,\\s*\"update\"")),
        ("install", new Regex("[\\[{]\\s*\"install\"\\s*[,\\]}]|Async\\([^;]*?,\\s*\"install\"\\s*[,)]")),
        ("update apply", new Regex("\"update\"\\s*,\\s*\"apply\"")),
        ("update rollback", new Regex("\"update\"\\s*,\\s*\"rollback\"")),
        ("uninstall", new Regex("[\\[{]\\s*\"uninstall\"\\s*[,\\]}]|Async\\([^;]*?,\\s*\"uninstall\"\\s*[,)]")),
    ];

    private static readonly (string Name, Func<string, bool> Reaches)[] Reaches =
    [
        ("CliEnvironment.Default", text => text.Contains("CliEnvironment.Default", StringComparison.Ordinal)),
        ("ModeRouter.RunAsync", text => text.Contains("ModeRouter.RunAsync", StringComparison.Ordinal)),
        ("GoldenPath.JasonAsync", text => text.Contains("GoldenPath.JasonAsync", StringComparison.Ordinal)),
        ("GoldenPath.LauncherAsync", text => text.Contains("GoldenPath.LauncherAsync", StringComparison.Ordinal)),
        ("GoldenPath.StandInAsync", text => text.Contains("GoldenPath.StandInAsync", StringComparison.Ordinal)),
        ("a start of jason.dll", text => text.Contains("ProcessStartInfo(", StringComparison.Ordinal) && text.Contains("jason.dll", StringComparison.Ordinal)),
        ("ClaudeCodePrograms", text => text.Contains("ClaudeCodePrograms.", StringComparison.Ordinal)),
    ];

    /// <summary>The source with whole-line comments removed and adjacent string literals joined, as the rule beside it reads one.</summary>
    private static string Joined(string text) =>
        Concatenation().Replace(string.Join('\n', text.Split('\n').Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))), string.Empty);

    [GeneratedRegex("\"\\s*\\+\\s*\"")]
    private static partial Regex Concatenation();

    private static bool Generated(string file) =>
        file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    internal static string RepositoryRoot()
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
