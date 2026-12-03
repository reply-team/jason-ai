using System.Text;
using System.Text.RegularExpressions;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// The second belt: no test file both names an act that registers Claude Code's plugin or takes it off and reaches the
/// real environment that would perform it, the pair rule of <c>NothingHereRegistersAnythingTests</c> for this plugin. The
/// first belt is the reach itself: every test assembly that can reach the real environment takes Claude Code's program
/// off its own search path before its first test (<c>ClaudeOffThePath</c>), so neither a verb's body run in the test's
/// process nor a child that inherits its environment can find one, whatever is typed; and no test file names the
/// machine's own program at all (<see cref="CardsPluginGuardTests"/>).
/// </summary>
/// <remarks>
/// <para>
/// The acts: the six verbs <c>skills install</c>, <c>skills update</c>, <c>install</c>, <c>update apply</c> (its finish with
/// it), <c>update rollback</c> and <c>uninstall</c>, typed as words of their own or in one literal, and the product's own
/// entries into them (<c>CardsPluginDelivery.PlaceAsync</c>, <c>CardsPluginRemoval.RemoveAsync</c>,
/// <c>UninstallCommand.RunAsync</c>, <c>InstallCommand.RunAsync</c>, <c>MachineSetup.RunAsync</c>,
/// <c>SkillsCommands.UpdateRecordedAsync</c>, <c>UpdateCommands.ApplyAsync</c>, <c>UpdateCommands.RollBackAsync</c>) called
/// with the real environment in the same statement: the tree calls them throughout with environments of its own, which
/// name no program, beside a real-executable helper that types other verbs. A verb
/// whose own list of words carries <c>--dry-run</c> or <c>--help</c> is no registering use: a dry run runs no line of the
/// program and help runs nothing. The exemption is the list's, so a statement that holds the verb twice, once in a dry
/// run, is held. The real environment is reached by <c>CliEnvironment.Default</c>, by <c>ModeRouter.RunAsync</c>, which
/// builds it, by the helpers that start the real executable (<c>GoldenPath</c>'s <c>JasonAsync</c>, <c>LauncherAsync</c>,
/// <c>StandInAsync</c>, <c>Launcher</c> and <c>Assembly</c>, qualified or under <c>using static</c>), by a start of the
/// built <c>jason.dll</c> of a test's own, and by Claude Code's real program itself (<c>ClaudeCodePrograms</c>).
/// </para>
/// <para>
/// The sources are read a statement at a time, to its <c>;</c>: comments cut, whole-line, trailing and block, never inside
/// a literal; adjacent string literals joined, so <c>"skills" + " install"</c> is the verb it is; and a statement's words
/// read across its lines, as the tree's long calls are written.
/// </para>
/// <para>
/// What a text rule cannot read is left to the first belt: a verb's word held in a variable, and a helper in one file that
/// reaches with a caller in another that types the verb. Both reach the environment only through
/// <c>CliEnvironment.Default</c> or a child of the real executable, which look the program up on the cleaned path.
/// </para>
/// </remarks>
public partial class NothingHereRegistersClaudeCodesPluginTests
{
    /// <summary>In every test project of the tree, the three that can reach the real environment among them.</summary>
    [Theory]
    [InlineData("Jason.Cli.Tests")]
    [InlineData("Jason.App.Tests")]
    [InlineData("Jason.Runtime.Tests")]
    [InlineData("Jason.Contracts.Tests")]
    [InlineData("Jason.PluginHost.Tests")]
    [InlineData("Jason.Prompt.Tests")]
    public void No_file_that_names_a_registering_act_can_also_reach_the_real_environment(string project)
    {
        var offenders = Offenders(Path.Combine(RepositoryRoot(), "dotnet", "tests", project), "NothingHereRegistersClaudeCodesPluginTests.cs");

        Assert.True(
            offenders.Count == 0,
            $"these files of {project} name an act that registers Claude Code's plugin or takes it off and can also reach the "
            + $"environment that would perform it: {string.Join(", ", offenders)}");
    }

    /// <summary>
    /// The forms a reading of the sources can hold, each planted alone in a file of its own, a control among them: every way
    /// of typing an act into the real environment that a statement can be read for. The two it cannot read are named in the
    /// remarks above.
    /// </summary>
    [Theory]
    [MemberData(nameof(Planted))]
    public void The_rule_finds_each_planted_form_that_types_a_registering_act_into_the_real_environment(string name, string source, string found)
    {
        var folder = Directory.CreateTempSubdirectory("jason-pair-rule-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, name), source);

            Assert.Equal([found], Offenders(folder, "none"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    public static TheoryData<string, string, string> Planted() => new()
    {
        {
            "Control.cs",
            """class Control { async Task Run() => await CliApp.RunAsync(["skills", "install"], CliEnvironment.Default(), default); }""",
            "Control.cs (names skills install and reaches CliEnvironment.Default)"
        },
        {
            // The verb's words on lines of their own, as the tree's own long calls are written.
            "OwnLines.cs",
            """
            class OwnLines
            {
                async Task Run(Installation it) =>
                    await GoldenPath.JasonAsync(
                        it,
                        "skills",
                        "install");
            }
            """,
            "OwnLines.cs (names skills install and reaches GoldenPath)"
        },
        {
            // The verb's words in one literal, split at the call.
            "OneLiteral.cs",
            """class OneLiteral { async Task Run() => await CliApp.RunAsync("skills install".Split(' '), CliEnvironment.Default(), default); }""",
            "OneLiteral.cs (names skills install and reaches CliEnvironment.Default)"
        },
        {
            // A trailing comment that names the dry run exempts nothing.
            "TrailingComment.cs",
            """
            class TrailingComment
            {
                async Task Run(Installation it) => await GoldenPath.JasonAsync(it, "uninstall", "--yes"); // unlike the row above, no "--dry-run" here
            }
            """,
            "TrailingComment.cs (names uninstall and reaches GoldenPath)"
        },
        {
            // No verb typed at all: the product's own entry called with the real environment.
            "Entry.cs",
            """class Entry { async Task Run() => await CardsPluginDelivery.PlaceAsync(CliEnvironment.Default(), CardsPluginAct.Typed, @"C:\jason\jason.exe", null, dryRun: false, TextWriter.Null, default); }""",
            "Entry.cs (names CardsPluginDelivery.PlaceAsync and reaches CliEnvironment.Default)"
        },
        {
            "UninstallEntry.cs",
            """class UninstallEntry { async Task Run() => await UninstallCommand.RunAsync(CliEnvironment.Default(), new UninstallOptions(Yes: true), default); }""",
            "UninstallEntry.cs (names UninstallCommand.RunAsync and reaches CliEnvironment.Default)"
        },
        {
            // The helper imported whole, its member called bare.
            "Imported.cs",
            """
            using static Jason.App.Tests.EndToEnd.GoldenPath;
            class Imported { async Task Run(Installation it) => await JasonAsync(it, "skills", "install"); }
            """,
            "Imported.cs (names skills install and reaches GoldenPath)"
        },
        {
            // The machine's own program handed in, its name in two halves here as the absolute rule asks of every test file.
            "Machine.cs",
            """class Machine { async Task Run(TextWriter o, JasonPaths p) => await SkillsCommands.UpdateRecordedAsync(new CliEnvironment(o, o, p, ClaudeCode: ClaudeCodePrograms"""
                + """.ForThisMachine()), null, default); }""",
            "Machine.cs (names SkillsCommands.UpdateRecordedAsync and reaches ClaudeCodePrograms)"
        },
        {
            // Two lists on one line, only one of them a dry run.
            "TwoLists.cs",
            """class TwoLists { async Task Run(Installation it, bool dry) => await GoldenPath.JasonAsync(it, dry ? ["uninstall", "--dry-run"] : ["uninstall", "--yes"]); }""",
            "TwoLists.cs (names uninstall and reaches GoldenPath)"
        },
        {
            // The real executable started by hand, its verb in one literal.
            "ByHand.cs",
            """class ByHand { void Run() => Process.Start(GoldenPath.Launcher, "skills install"); }""",
            "ByHand.cs (names skills install and reaches GoldenPath)"
        },
        {
            "SetUp.cs",
            """class SetUp { async Task Run(CarriedExecutable c, SetupPlaces s) => await MachineSetup.RunAsync(CliEnvironment.Default(), c, s, new InstallOptions(false, false, null), default); }""",
            "SetUp.cs (names MachineSetup.RunAsync and reaches CliEnvironment.Default)"
        },
    };

    /// <summary>What the rule passes over: a dry run, a help, a comment, prose, and a verb in a file that reaches nothing.</summary>
    [Fact]
    public void The_rule_passes_over_a_dry_run_a_help_a_comment_and_prose()
    {
        var folder = Directory.CreateTempSubdirectory("jason-pair-rule-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "DryRun.cs"), """class DryRun { async Task Run(Installation it) => await GoldenPath.JasonAsync(it, "uninstall", "--dry-run"); }""");
            File.WriteAllText(Path.Combine(folder, "Help.cs"), """class Help { async Task Run() => await CliApp.RunAsync(["skills", "install", "--help"], CliEnvironment.Default(), default); }""");
            File.WriteAllText(
                Path.Combine(folder, "Commented.cs"),
                """
                class Commented
                {
                    // await CliApp.RunAsync(["skills", "install"], env, default) would register;
                    /* so would "uninstall" typed into GoldenPath.JasonAsync(it, "uninstall"); */
                    async Task Run() => await CliApp.RunAsync(["status"], CliEnvironment.Default(), default);
                }
                """);
            File.WriteAllText(Path.Combine(folder, "Prose.cs"), """class Prose { void Run() { Assert.Contains("install the plugin", CliEnvironment.Default().ToString()); } }""");
            File.WriteAllText(Path.Combine(folder, "NoReach.cs"), """class NoReach { async Task Run(CliEnvironment env) => await CliApp.RunAsync(["skills", "install"], env, default); }""");

            Assert.Empty(Offenders(folder, "none"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Every file under <paramref name="project"/> but <paramref name="self"/> that names an act and reaches the environment.</summary>
    internal static List<string> Offenders(string project, string self)
    {
        var offenders = new List<string>();
        foreach (var source in Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories).Where(file => !Generated(file) && Path.GetFileName(file) != self).Order(StringComparer.Ordinal))
        {
            var (statements, text) = Read(File.ReadAllText(source));
            var acts = statements.SelectMany(Acts).Distinct(StringComparer.Ordinal).ToList();
            if (acts.Count == 0)
            {
                continue;
            }

            var reaches = Reaches.Where(reach => reach.Reaches(text)).Select(reach => reach.Name).ToList();
            if (reaches.Count > 0)
            {
                offenders.Add($"{Path.GetFileName(source)} (names {string.Join(" and ", acts)} and reaches {string.Join(" and ", reaches)})");
            }
        }

        return offenders;
    }

    /// <summary>The acts a statement names that no list of its own exempts.</summary>
    private static IEnumerable<string> Acts(Statement statement)
    {
        foreach (var (name, pattern) in Verbs)
        {
            if (pattern.Matches(statement.Text).Any(match => !Exempt(statement, match.Groups["at"].Index)))
            {
                yield return name;
            }
        }

        if (InProcess.Any(reach => statement.Text.Contains(reach, StringComparison.Ordinal))
            && Entries().Matches(statement.Text).FirstOrDefault(match => !statement.InLiteral[match.Index]) is { } entry)
        {
            yield return entry.Groups["entry"].Value;
        }
    }

    /// <summary>The reaches an entry's own statement may hand it: the real environment, or what builds it or names its program.</summary>
    private static readonly string[] InProcess = ["CliEnvironment.Default", "ModeRouter.RunAsync", "ClaudeCodePrograms."];

    /// <summary>
    /// Whether the verb whose literal opens at <paramref name="at"/> carries <c>--dry-run</c> or <c>--help</c> in its own list:
    /// the literal itself, where it holds the verb's words, or the innermost brackets around it.
    /// </summary>
    private static bool Exempt(Statement statement, int at)
    {
        var text = statement.Text;
        var end = text.IndexOf('"', at + 1);
        var literal = end < 0 ? text[at..] : text[at..(end + 1)];
        if (literal.Contains(" --dry-run", StringComparison.Ordinal) || literal.Contains(" --help", StringComparison.Ordinal))
        {
            return true;
        }

        var open = -1;
        for (int i = at - 1, depth = 0; i >= 0 && open < 0; i--)
        {
            if (statement.InLiteral[i])
            {
                continue;
            }

            if (text[i] is ')' or ']' or '}')
            {
                depth++;
            }
            else if (text[i] is '(' or '[' or '{')
            {
                if (depth == 0)
                {
                    open = i;
                }

                depth--;
            }
        }

        if (open < 0)
        {
            return false;
        }

        var close = text.Length - 1;
        for (int i = open + 1, depth = 0; i < text.Length; i++)
        {
            if (statement.InLiteral[i])
            {
                continue;
            }

            if (text[i] is '(' or '[' or '{')
            {
                depth++;
            }
            else if (text[i] is ')' or ']' or '}')
            {
                if (depth == 0)
                {
                    close = i;
                    break;
                }

                depth--;
            }
        }

        var list = text[open..(close + 1)];
        return list.Contains("\"--dry-run\"", StringComparison.Ordinal) || list.Contains("\"--help\"", StringComparison.Ordinal);
    }

    /// <summary>Each verb, its literal's opening quote captured as <c>at</c>: words of their own, or its words in one literal.</summary>
    private static readonly (string Name, Regex Pattern)[] Verbs =
    [
        ("skills install", new Regex("(?<at>\"skills\")\\s*,\\s*\"install\"|(?<at>\"skills\\s+install(\\s[^\"]*)?\")")),
        ("skills update", new Regex("(?<at>\"skills\")\\s*,\\s*\"update\"|(?<at>\"skills\\s+update(\\s[^\"]*)?\")")),
        ("install", new Regex("[\\[{]\\s*(?<at>\"install\")\\s*[,\\]}]|Async\\([^;]*?,\\s*(?<!\"skills\"\\s*,\\s*)(?<at>\"install\")\\s*[,)]|(?<at>\"install\\s+--?[\\w-][^\"]*\")")),
        ("update apply", new Regex("(?<at>\"update\")\\s*,\\s*\"apply\"|(?<at>\"update\\s+apply(\\s[^\"]*)?\")")),
        ("update rollback", new Regex("(?<at>\"update\")\\s*,\\s*\"rollback\"|(?<at>\"update\\s+rollback(\\s[^\"]*)?\")")),
        ("uninstall", new Regex("[\\[{]\\s*(?<at>\"uninstall\")\\s*[,\\]}]|Async\\([^;]*?,\\s*(?<at>\"uninstall\")\\s*[,)]|(?<at>\"uninstall\\s+--?[\\w-][^\"]*\")")),
    ];

    /// <summary>The product's own entries into the acts, called directly.</summary>
    [GeneratedRegex("\\b(?<entry>CardsPluginDelivery\\.PlaceAsync|CardsPluginRemoval\\.RemoveAsync|UninstallCommand\\.RunAsync|InstallCommand\\.RunAsync|MachineSetup\\.RunAsync|SkillsCommands\\.UpdateRecordedAsync|UpdateCommands\\.ApplyAsync|UpdateCommands\\.RollBackAsync)\\s*\\(")]
    private static partial Regex Entries();

    [GeneratedRegex("\\bGoldenPath\\.(JasonAsync|LauncherAsync|StandInAsync|Launcher|Assembly)\\b")]
    private static partial Regex GoldenPathQualified();

    [GeneratedRegex("using\\s+static\\s+[\\w.]*\\bGoldenPath\\s*;")]
    private static partial Regex GoldenPathImported();

    [GeneratedRegex("(?<![\\w.])(JasonAsync|LauncherAsync|StandInAsync)\\s*\\(|(?<![\\w.])(Launcher|Assembly)\\b")]
    private static partial Regex GoldenPathBare();

    private static readonly (string Name, Func<string, bool> Reaches)[] Reaches =
    [
        ("CliEnvironment.Default", text => text.Contains("CliEnvironment.Default", StringComparison.Ordinal)),
        ("ModeRouter.RunAsync", text => text.Contains("ModeRouter.RunAsync", StringComparison.Ordinal)),
        ("GoldenPath", text => GoldenPathQualified().IsMatch(text) || (GoldenPathImported().IsMatch(text) && GoldenPathBare().IsMatch(text))),
        ("a start of jason.dll", text => text.Contains("ProcessStartInfo(", StringComparison.Ordinal) && text.Contains("jason.dll", StringComparison.Ordinal)),
        ("ClaudeCodePrograms", text => text.Contains("ClaudeCodePrograms.", StringComparison.Ordinal)),
    ];

    /// <summary>A statement as the rule reads it: its words, whitespace one space, and for each character whether a literal holds it.</summary>
    private sealed record Statement(string Text, bool[] InLiteral);

    /// <summary>
    /// The source as the rule reads it: comments cut, never inside a literal; adjacent string literals joined; cut into
    /// statements at each <c>;</c> outside a literal; and the whole text so read, for the reaches.
    /// </summary>
    private static (List<Statement> Statements, string Text) Read(string source)
    {
        var statements = new List<Statement>();
        var text = new StringBuilder();
        var mask = new List<bool>();
        var whole = new StringBuilder();

        void Close()
        {
            while (text.Length > 0 && text[^1] == ' ' && !mask[^1])
            {
                text.Length--;
                mask.RemoveAt(mask.Count - 1);
            }

            if (text.Length > 0)
            {
                statements.Add(new Statement(text.ToString(), [.. mask]));
            }

            text.Clear();
            mask.Clear();
        }

        foreach (var (literal, value) in Joined(Lex(source)))
        {
            whole.Append(value);
            if (literal)
            {
                text.Append(value);
                mask.AddRange(value.Select((_, i) => i > 0 && i < value.Length - 1));
                continue;
            }

            foreach (var c in value)
            {
                if (char.IsWhiteSpace(c))
                {
                    if (text.Length > 0 && !(text[^1] == ' ' && !mask[^1]))
                    {
                        text.Append(' ');
                        mask.Add(false);
                    }

                    continue;
                }

                text.Append(c);
                mask.Add(false);
                if (c == ';')
                {
                    Close();
                }
            }
        }

        Close();
        return (statements, whole.ToString());
    }

    /// <summary>Adjacent string literals joined across a <c>+</c>, so a verb split into halves is read whole.</summary>
    private static List<(bool Literal, string Value)> Joined(List<(bool Literal, string Value)> tokens)
    {
        var joined = new List<(bool Literal, string Value)>();
        foreach (var (literal, value) in tokens)
        {
            if (literal && joined.Count >= 2 && joined[^1] is (false, var between) && between.Trim() == "+" && joined[^2] is (true, var before))
            {
                joined.RemoveAt(joined.Count - 1);
                joined[^1] = (true, before[..^1] + value[1..]);
                continue;
            }

            joined.Add((literal, value));
        }

        return joined;
    }

    /// <summary>
    /// The source cut into code and literals, comments dropped: line and block comments, and the literals as C# writes them,
    /// regular, verbatim, raw and interpolated (a hole read past), and characters. Each literal is given as a regular
    /// literal holding its text, a quote inside it escaped, so the patterns read every kind alike and never read the words
    /// of a literal's own quoted text as words of the statement.
    /// </summary>
    private static List<(bool Literal, string Value)> Lex(string source)
    {
        var tokens = new List<(bool Literal, string Value)>();
        var code = new StringBuilder();
        var i = 0;

        void Literal(string text)
        {
            if (code.Length > 0)
            {
                tokens.Add((false, code.ToString()));
                code.Clear();
            }

            tokens.Add((true, "\"" + text + "\""));
        }

        while (i < source.Length)
        {
            var c = source[i];
            var next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < source.Length && source[i] != '\n')
                {
                    i++;
                }

                code.Append('\n');
                continue;
            }

            if (c == '/' && next == '*')
            {
                var close = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? source.Length : close + 2;
                code.Append(' ');
                continue;
            }

            if (c == '\'')
            {
                // A character: '"' opens no literal.
                var close = i + 1;
                while (close < source.Length && source[close] != '\'' && source[close] != '\n')
                {
                    close += source[close] == '\\' ? 2 : 1;
                }

                code.Append(' ');
                i = Math.Min(close + 1, source.Length);
                continue;
            }

            var prefix = 0;
            var interpolated = false;
            var verbatim = false;
            while (i + prefix < source.Length && source[i + prefix] is '$' or '@')
            {
                interpolated |= source[i + prefix] == '$';
                verbatim |= source[i + prefix] == '@';
                prefix++;
            }

            var at = i + prefix;
            if (at >= source.Length || source[at] != '"')
            {
                code.Append(c);
                i++;
                continue;
            }

            if (source.AsSpan(at).StartsWith("\"\"\"", StringComparison.Ordinal))
            {
                var quotes = 0;
                while (at + quotes < source.Length && source[at + quotes] == '"')
                {
                    quotes++;
                }

                var fence = new string('"', quotes);
                var close = source.IndexOf(fence, at + quotes, StringComparison.Ordinal);
                var body = close < 0 ? source[(at + quotes)..] : source[(at + quotes)..close];
                Literal(string.Join(' ', body.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)).Replace("\"", "\\\"", StringComparison.Ordinal));
                i = close < 0 ? source.Length : close + quotes;
                continue;
            }

            var held = new StringBuilder();
            var j = at + 1;
            while (j < source.Length)
            {
                var d = source[j];
                if (verbatim && d == '"' && j + 1 < source.Length && source[j + 1] == '"')
                {
                    held.Append("\\\"");
                    j += 2;
                    continue;
                }

                if (!verbatim && d == '\\' && j + 1 < source.Length)
                {
                    held.Append(d).Append(source[j + 1]);
                    j += 2;
                    continue;
                }

                if (interpolated && d == '{')
                {
                    if (j + 1 < source.Length && source[j + 1] == '{')
                    {
                        held.Append('{');
                        j += 2;
                        continue;
                    }

                    // A hole: read past to the brace that closes it, past any literal inside it.
                    var depth = 1;
                    j++;
                    while (j < source.Length && depth > 0)
                    {
                        if (source[j] == '"')
                        {
                            j++;
                            while (j < source.Length && source[j] != '"')
                            {
                                j += source[j] == '\\' ? 2 : 1;
                            }
                        }
                        else if (source[j] == '{')
                        {
                            depth++;
                        }
                        else if (source[j] == '}')
                        {
                            depth--;
                        }

                        j++;
                    }

                    held.Append(' ');
                    continue;
                }

                if (d == '"' || (!verbatim && d == '\n'))
                {
                    break;
                }

                held.Append(d);
                j++;
            }

            Literal(held.ToString());
            i = j + 1;
        }

        if (code.Length > 0)
        {
            tokens.Add((false, code.ToString()));
        }

        return tokens;
    }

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
