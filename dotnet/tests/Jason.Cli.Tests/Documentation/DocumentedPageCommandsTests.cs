using Jason.Cli;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Documentation;

/// <summary>
/// The commands the published pages tell somebody to type, typed. A page is often the first thing a new operator
/// runs, and an example that answers "unrecognized option" teaches them the tool is broken before it teaches
/// them anything else.
/// <para>
/// Every line in the pages that begins with one of the nouns below is run against the real command line,
/// pointed at a data directory with no runtime in it. What is asserted is that it is not a **usage** error:
/// exit 2 is the CLI saying it does not understand what was typed, which is the way a documented command stops
/// working when an option is renamed. Exit 3 — no runtime listening — is the right answer here and is what a
/// passing line gives.
/// </para>
/// </summary>
[Pages]
public class DocumentedPageCommandsTests
{
    private const int UsageError = 2;

    /// <summary>
    /// The verb groups these pages print. Anything an operator is told to type belongs here; what keeps the
    /// list honest is that a noun added to the pages and not to this list is simply unguarded, which is how the
    /// profile pages came to document an option the CLI did not have.
    /// </summary>
    private static readonly string[] Nouns =
    [
        "jason profile ", "jason rolenote ", "jason campaign ", "jason project ", "jason preference ", "jason workitem ", "jason decision ", "jason reply ", "jason update ",
        // Two lists called Nouns, two different questions. VerbMapTests.Nouns is "top-level names that are
        // nouns", and `uninstall` is not one -- it is declared there beside `status`, as a name no operation
        // stands behind. This list is "command prefixes whose printed lines this guard types", where the
        // prefix is only how a line is recognised in a page.
        "jason runtime autostart ", "jason status", "jason skills ", "jason uninstall",
        // The two verbs that read the installation's files. `jason doctor` also writes one, and its lines are typed
        // for real all the same: the data directory it writes under is this test's own, and an `--output` a page
        // printed is moved there too (see Named).
        "jason logs", "jason doctor",
        // The verb that starts a person's own agent host. Typed for real as the others are: with no runtime in this test's
        // data directory its first read finds no descriptor and it exits 3 before a host is looked for or a terminal named.
        "jason session ",
        // The two verbs that move an installation. Typed for real: `export` writes its archive in this test's own directory
        // from this test's own data directory and harness root, the home and the root being named below so nothing resolves
        // to a real one; `import` is given an archive that is not there and refuses it before it reads or writes anything else.
        "jason export", "jason import ",
    ];

    /// <summary>
    /// Lines typed whole rather than by prefix. <c>docs/INSTALL.md</c> prints eighteen <c>jason</c> lines and
    /// four of these went untyped while the commit and the pull request said every line was; a prefix would also
    /// catch prose, such as the README prompt's "…other than through jason runtime start." at the end of a
    /// sentence, which the prompt said until it pointed at the install page instead.
    /// </summary>
    /// <remarks>
    /// Safe to type, all five: <c>--version</c> prints a string, <c>status</c> and <c>stop</c> find no
    /// descriptor in this test's data directory, <c>start</c> launches through the recording process table
    /// below, whose child has already exited — nothing is started — and <c>ui install</c> downloads through the
    /// handler below, which reaches nothing. What stays untyped on these pages, and why:
    /// <c>jason runtime run</c>, which keeps a runtime in the foreground of this very process and does not
    /// return, and <c>jason runtime restart</c>, which starts one; neither is printed as a line here today.
    /// </remarks>
    private static readonly string[] Lines = ["jason --version", "jason runtime start", "jason runtime status", "jason runtime stop", "jason ui install"];

    /// <summary>The pages whose printed commands are guarded.</summary>
    private static readonly string[] Pages =
    [
        "README.md",
        Path.Combine("docs", "handbook.md"),
        Path.Combine("skills", "README.md"),
        Path.Combine("skills", "runtime", "README.md"),
        Path.Combine("skills", "business", "README.md"),
        Path.Combine("docs", "execution-profiles.md"),
        Path.Combine("docs", "campaign-manager.md"),
        Path.Combine("docs", "release-and-update.md"),
        Path.Combine("docs", "INSTALL.md"),
        Path.Combine("docs", "notifications.md"),
        Path.Combine("docs", "projects.md"),
        Path.Combine("docs", "contracts", "preferences", "agent.interactive_host.md"),
        Path.Combine("docs", "contracts", "preferences", "feedback.level.md"),
        Path.Combine("docs", "contracts", "preferences", "sender.identity.md"),
        Path.Combine("docs", "contracts", "preferences", "tone_of_voice.md"),
        Path.Combine("docs", "contracts", "context", "goals.md"),
        Path.Combine("plugins", "ntfy", "README.md"),
        Path.Combine("plugins", "journal-forwarder", "README.md"),
    ];

    public static TheoryData<string, string> DocumentedCommands()
    {
        var data = new TheoryData<string, string>();
        foreach (var (page, line) in Printed())
        {
            data.Add(page, line);
        }

        return data;
    }

    private static IEnumerable<(string Page, string Command)> Printed() =>
        Pages.SelectMany(page => Commands(page).Select(line => (page, line)));

    [Theory]
    [MemberData(nameof(DocumentedCommands))]
    [Critical(Family.D1, BrokenUntouched.PrintedCommand)]
    public async Task Every_documented_command_is_understood(string page, string command)
    {
        using var dir = new TempPaths();
        var error = new StringWriter();

        var exit = await CliApp.RunAsync(
            Named(Tokens(command), dir.Paths.Root),
            Machine(dir, error),
            TestContext.Current.CancellationToken);

        Assert.True(exit != UsageError, $"{page} documents `{command}`, and the CLI answers: {error}");
    }

    /// <summary>At least one line, or the theory above asserts nothing at all.</summary>
    [Fact]
    [Critical(Family.D1, BrokenUntouched.PrintedCommand)]
    public void The_pages_carry_commands_to_check() => Assert.NotEmpty(DocumentedCommands());

    /// <summary>
    /// A file a printed command writes lands in this test's own directory, never where the suite happens to run: these
    /// lines are typed for real, and a page that printed <c>jason doctor --output bundle.json</c> would otherwise leave a
    /// bundle in the repository, or in the test host's own directory, every time the suite ran. Every spelling of the
    /// option the parser accepts is typed, and the bundle has to be written — inside this test's own directory — for the
    /// test to pass: a line the verb refused would leave no stray either.
    /// </summary>
    [Theory]
    [InlineData("jason doctor --output {0}")]
    [InlineData("jason doctor --output={0}")]
    [InlineData("jason doctor --output:{0}")]
    public async Task A_file_a_printed_command_writes_lands_in_this_tests_own_directory(string line)
    {
        var name = $"guard-{Guid.NewGuid():N}.json";
        var stray = Path.Combine(Directory.GetCurrentDirectory(), name);
        try
        {
            using var dir = new TempPaths();
            var error = new StringWriter();

            var exit = await CliApp.RunAsync(
                Named(Tokens(string.Format(System.Globalization.CultureInfo.InvariantCulture, line, name)), dir.Paths.Root),
                Machine(dir, error),
                TestContext.Current.CancellationToken);

            Assert.True(exit == 0, $"Typing '{line}' exited {exit}: {error}");
            Assert.True(File.Exists(Path.Combine(dir.Paths.Root, name)), $"Typing '{line}' wrote nothing inside this test's own directory.");
            Assert.False(File.Exists(stray), $"Typing '{line}' wrote {stray}, outside this test's own directory.");
        }
        finally
        {
            File.Delete(stray);
        }
    }

    /// <summary>
    /// And every noun in that list is really printed by one of these pages. A noun nobody prints is a guard
    /// over nothing, which looks exactly like a guard: the list above is only honest if adding to it is what
    /// brings lines under the theory, and removing a documented command is what takes them out.
    /// </summary>
    [Theory]
    [MemberData(nameof(GuardedNouns))]
    [Critical(Family.D1, BrokenUntouched.PrintedCommand)]
    public void Every_guarded_noun_is_printed_by_a_page(string noun) =>
        Assert.Contains(Printed(), printed => printed.Command.StartsWith(noun, StringComparison.Ordinal));

    public static TheoryData<string> GuardedNouns() => [.. Nouns, .. Lines];

    /// <summary>
    /// Every <c>jason</c> line the install page prints in a code block is typed — all of them, so that the
    /// sentence saying so is a fact this test keeps rather than a claim in a commit message.
    /// </summary>
    [Fact]
    [Critical(Family.D1, BrokenUntouched.PrintedCommand)]
    public void Every_jason_line_the_install_page_prints_is_typed()
    {
        var printed = Printed().Where(line => line.Page == Path.Combine("docs", "INSTALL.md")).Select(line => line.Command).ToHashSet(StringComparer.Ordinal);
        var inBlocks = new List<string>();
        var fenced = false;
        foreach (var line in File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "INSTALL.md")).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced && line.Trim().StartsWith("jason ", StringComparison.Ordinal))
            {
                inBlocks.Add(line.Trim());
            }
        }

        Assert.True(inBlocks.Count >= 18, $"the install page printed {inBlocks.Count} jason lines; the reading above has stopped finding them.");
        Assert.All(inBlocks, line => Assert.Contains(line, printed));
    }

    /// <summary>
    /// The machine every printed line is typed against: a data directory of this test's own, no network, and a
    /// registrar that records rather than registers.
    /// </summary>
    /// <remarks>
    /// The last one is not a nicety. These lines are typed <em>for real</em>, and one of the nouns above is
    /// <c>jason runtime autostart </c>: with this machine's own registrar behind it, running this guard would
    /// leave a logon task on the machine that ran it — a developer's, and three CI runners' — every time the
    /// suite ran.
    /// </remarks>
    internal static CliEnvironment Machine(TempPaths dir, StringWriter error) =>
        new(
            new StringWriter(),
            error,
            dir.Paths,
            new Unreachable(),
            // A child that has already exited: `jason runtime start` is one of the lines typed, and a launch
            // must start nothing and must not wait out the verb's thirty seconds for a descriptor.
            Processes: new Process.FakeProcessControl { OnLaunch = _ => new Process.FakeProcessHandle(4242) { HasExited = true, ExitCode = 1 } },
            Autostart: new Autostart.RecordingRegistrar(),
            Harnesses: Jason.Cli.Skills.HarnessLocators.At(dir.Paths.Root),
            Programs: new Process.FakeProgramRunner(),
            // The fourth seam this guard has to supply, for the same reason as the third. These lines are
            // typed for real, and one of the nouns above now removes files, edits this account's PATH and
            // deletes an executable it resolves for itself -- which, with no InstallPath given, is the test
            // host. A remover that records rather than removes is the only safe one here, and forgetting it
            // costs a refusal rather than a developer's PATH.
            Removes: new Uninstall.RecordingRemover(),
            // A person types each line in a shell that stands in some folder, and a relative path is read from it — a
            // `~` too, which a shell would have expanded and these lines are not. This test's own directory, so no line
            // names a folder of the machine's; a walk up from it for a project's marker writes nothing, and what a
            // marker it meets names is asked of a runtime that is not there.
            WorkingDirectory: dir.Paths.Root,
            // A home and a harness root of this test's own, read where a verb resolves a folder from them: `jason export`
            // walks the harness root, and the real one is a person's.
            Identity: new Jason.Cli.Doctor.IdentityFacts(Path.Combine(dir.Paths.Root, "home"), "pat", "BENCH-3", null, null),
            Variables: new Dictionary<string, string>(StringComparer.Ordinal) { ["JASON_Harness__Root"] = Path.Combine(dir.Paths.Root, "harness") });

    /// <summary>
    /// Every request refused before it leaves the process. Most of these commands never get this far — there is
    /// no runtime behind the data directory, so they stop at the missing descriptor — but <c>jason update check</c>
    /// reads the release feed rather than the runtime, and typing it for real would be the first test in this
    /// repository to open a socket to the internet. Refusing the request leaves the verb doing exactly what it
    /// does on a machine with no network: exit 1 with a code, which is not the usage error under test.
    /// </summary>
    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("no network in tests");
    }

    /// <summary>
    /// The documents a printed command names, made to exist. The CLI reads such a file while it parses, so
    /// without this the guard would be reporting that a page's example data is not on this machine rather than
    /// that its command has the wrong spelling. The placeholder differs by option because the CLI checks the
    /// shape as it reads: a list of contacts is an array, a note or a result is an object.
    /// </summary>
    /// <remarks>
    /// A file a command writes is moved inside this test's own directory, whatever the page printed: <c>--output</c>,
    /// which <c>jason doctor</c> takes, in each of the spellings the parser accepts. These lines are typed for real,
    /// and a relative name would otherwise be written wherever the suite runs — the repository, or the test host's
    /// own directory. It is not made to exist, because the verb refuses a file that is already there.
    /// </remarks>
    private static string[] Named(string[] tokens, string root)
    {
        const string Output = "--output";
        for (var index = 0; index < tokens.Length; index++)
        {
            if (tokens[index].Length > Output.Length + 1
                && tokens[index].StartsWith(Output, StringComparison.Ordinal)
                && tokens[index][Output.Length] is '=' or ':')
            {
                tokens[index] = tokens[index][..(Output.Length + 1)] + Path.Combine(root, Path.GetFileName(tokens[index][(Output.Length + 1)..]));
                continue;
            }

            if (index == tokens.Length - 1)
            {
                break;
            }

            if (tokens[index] == Output)
            {
                tokens[index + 1] = Path.Combine(root, Path.GetFileName(tokens[index + 1]));
                continue;
            }

            var content = tokens[index] switch
            {
                "--file" => "[]",
                "--note-file" or "--result-file" or "--value-file" => "{}",
                _ => null,
            };

            if (content is null || File.Exists(tokens[index + 1]))
            {
                continue;
            }

            Directory.CreateDirectory(root);
            var placeholder = Path.Combine(root, Path.GetFileName(tokens[index + 1]));
            File.WriteAllText(placeholder, content);
            tokens[index + 1] = placeholder;
        }

        return tokens;
    }

    private static IEnumerable<string> Commands(string page)
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot(), page));

        // A shell continuation is one command spread over two lines; the reader types it as one.
        var joined = text.Replace("\\\r\n", " ", StringComparison.Ordinal).Replace("\\\n", " ", StringComparison.Ordinal);
        foreach (var line in joined.Split('\n'))
        {
            var trimmed = WithoutComment(line.Trim());
            if (Nouns.Any(noun => trimmed.StartsWith(noun, StringComparison.Ordinal)) || Lines.Contains(trimmed, StringComparer.Ordinal))
            {
                yield return trimmed;
            }
        }
    }

    /// <summary>
    /// The line as a shell runs it: an unquoted word that begins with <c>#</c> starts a comment, which the shell drops
    /// with the rest of the line, so a page may say beside a printed command what it does.
    /// </summary>
    private static string WithoutComment(string line)
    {
        var quote = '\0';
        for (var at = 0; at < line.Length; at++)
        {
            var c = line[at];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '\'' or '"')
            {
                quote = c;
            }
            else if (c == '#' && (at == 0 || char.IsWhiteSpace(line[at - 1])))
            {
                return line[..at].TrimEnd();
            }
        }

        return line;
    }

    /// <summary>The tokens a shell would hand the program, by the one splitter every such guard here uses.</summary>
    private static string[] Tokens(string command) => [.. ShellWords.Split(command)];

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
