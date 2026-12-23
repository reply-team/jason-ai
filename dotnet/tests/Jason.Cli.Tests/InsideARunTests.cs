using System.CommandLine;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Jason.Cli;
using Jason.Cli.Http;
using Jason.Cli.Link;
using Jason.Contracts.Discovery;
using Jason.Contracts.Notifications;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests;

/// <summary>
/// A CLI launched inside an attempt says so on every request it sends, reads included, whatever actor it names: the
/// attempt's id goes in the <c>Jason-Attempt</c> header as the environment names it, trimmed and not checked. The
/// verbs that are a person's own word are refused by the runtime for it; the CLI sends them anyway, prints the refusal as
/// it came and exits 1.
/// </summary>
public class InsideARunTests
{
    private const string Attempt = "att_01K7QN0000000000000000000R";

    /// <summary>A Latin small e with an acute accent, written by its code so the source stays ASCII.</summary>
    private const char NonAscii = (char)0xE9;

    private static readonly RuntimeDescriptor Live = new("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch);

    private static readonly string[][] Rows =
    [
        ["campaign", "list"],
        ["campaign", "create", "--name", "Spring outreach"],
        ["--actor", "human:ada", "approval", "approve", "apr_A"],
        ["--actor", "human:ada", "decision", "answer", "dec_A", "--answer", "Yes, go ahead."],
        ["campaign", "reopen-contacts", "cmp_A", "--contact", "cnt_A", "--decision", "dec_A"],
        ["--actor", "human:ada", "launches", "lift"],
    ];

    public static TheoryData<string[]> Verbs() => [.. Rows];

    /// <summary>
    /// A read, a write and a person's own word each name the attempt, the last whatever person it claims; and a reopen that
    /// carries the person's answered question, which the run sends as its attempt, with no person named.
    /// </summary>
    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task A_verb_run_inside_a_run_names_its_attempt_on_the_request(string[] args)
    {
        using var run = new Run(new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = Attempt });

        var exit = await run.RunAsync(args);

        Assert.Equal(ExitCodes.Success, exit);
        var request = Assert.Single(run.Requests);
        Assert.Equal(new[] { Attempt }, request.Attempt);
    }

    /// <summary>
    /// The value goes as the environment names it, trimmed, and is not checked against any shape: the runtime only reads
    /// that it is there.
    /// </summary>
    [Theory]
    [InlineData("  att_01K7QN0000000000000000000R\t", Attempt)]
    [InlineData("att_nothing-like-an-id", "att_nothing-like-an-id")]
    public async Task The_attempt_is_sent_as_the_environment_names_it_trimmed(string named, string sent)
    {
        using var run = new Run(new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = named });

        await run.RunAsync("campaign", "list");

        Assert.Equal(new[] { sent }, Assert.Single(run.Requests).Attempt);
        Assert.Equal(string.Empty, run.Error.ToString());
    }

    /// <summary>A non-ASCII letter, a line break that would start a second header, and a space.</summary>
    public static TheoryData<string> NotVisibleAscii =>
    [
        "att_01K7QN" + NonAscii + "0000000000000000R",
        "att_01K7QN0000000000000000000R" + (char)13 + (char)10 + "X-Other: 1",
        "att_A att_B",
    ];

    /// <summary>
    /// A value that is not all visible ASCII is not sent: a non-ASCII letter, a line break or a space inside it among
    /// them. The request goes without the header, as it would with the variable unset, and one line on stderr names the
    /// variable and never its value.
    /// </summary>
    [Theory]
    [MemberData(nameof(NotVisibleAscii))]
    public async Task A_value_that_is_not_all_visible_ASCII_is_not_sent_and_stderr_says_so(string named)
    {
        using var run = new Run(new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = named });

        var exit = await run.RunAsync("campaign", "list");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Null(Assert.Single(run.Requests).Attempt);
        var line = Assert.Single(run.Error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("JASON_ATTEMPT_ID", line, StringComparison.Ordinal);
        Assert.Contains("is not all visible ASCII, so it is not sent", line, StringComparison.Ordinal);
        Assert.DoesNotContain("att_", line, StringComparison.Ordinal);
    }

    /// <summary>
    /// A verb that makes more than one client — a human view that finds a campaign's folder, the diagnostic bundle — says
    /// it once on the stderr it was given, however many clients were made with it.
    /// </summary>
    [Fact]
    public async Task Two_clients_on_one_stderr_say_it_once()
    {
        var error = new StringWriter();
        var seen = new List<string[]?>();
        var handler = new FakeHandler(request =>
        {
            seen.Add(AttemptOf(request));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        });

        using (var first = new RuntimeClient(Live, "att_" + NonAscii, error, handler))
        using (var second = new RuntimeClient(Live, "att_" + NonAscii, error, handler))
        {
            await first.PostAsync("campaign.list", TestContext.Current.CancellationToken);
            await second.PostAsync("campaign.list", TestContext.Current.CancellationToken);
        }

        Assert.Equal(new string[]?[] { null, null }, seen);
        Assert.Single(error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Outside a run, or where the variable is empty, no request carries the header.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Outside_a_run_no_request_names_an_attempt(string? named)
    {
        var variables = new Dictionary<string, string>();
        if (named is not null)
        {
            variables["JASON_ATTEMPT_ID"] = named;
        }

        using var run = new Run(variables);

        var exit = await run.RunAsync("--actor", "human:ada", "approval", "approve", "apr_A");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Null(Assert.Single(run.Requests).Attempt);
    }

    /// <summary>A verb that asks the runtime more than once names the attempt every time.</summary>
    [Theory]
    [InlineData("runtime", "status")]
    [InlineData("status")]
    public async Task Every_request_a_verb_sends_names_the_attempt(params string[] args)
    {
        using var run = new Run(new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = Attempt });

        await run.RunAsync(args);

        Assert.NotEmpty(run.Requests);
        Assert.All(run.Requests, request => Assert.Equal(new[] { Attempt }, request.Attempt));
    }

    /// <summary>The client names the attempt it was given on every request, and none when it was given none.</summary>
    [Theory]
    [InlineData(Attempt, Attempt)]
    [InlineData(" att_X ", "att_X")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(" ", null)]
    public async Task The_client_names_the_attempt_it_was_given(string? given, string? sent)
    {
        var seen = new List<string[]?>();
        using var client = new RuntimeClient(Live, given, TextWriter.Null, new FakeHandler(request =>
        {
            seen.Add(AttemptOf(request));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }));

        await client.PostAsync("campaign.list", TestContext.Current.CancellationToken);
        await client.PostAsync("campaign.create", "{\"name\":\"x\"}", TestContext.Current.CancellationToken);

        Assert.Equal(2, seen.Count);
        Assert.All(seen, attempt => Assert.Equal(sent is null ? null : new[] { sent }, attempt));
    }

    /// <summary>
    /// Every request names the attempt because every client is made with it: each <c>new RuntimeClient(</c> under
    /// <c>dotnet/src</c> passes the attempt the CLI's environment names, and the stderr that environment writes to. Most
    /// sites are held by no row of their own, and <c>null</c> would compile, so the source is read. The text alone would
    /// miss a construction it does not spell, <c>RuntimeClient client = new(…)</c> say, so the compiled CLI is read too:
    /// every construction it makes stands at a site the text holds, and there are as many of one as of the other.
    /// </summary>
    [Fact]
    public void Every_client_the_source_makes_is_given_the_environments_attempt()
    {
        var (sites, held) = ClientSites();

        // A reading that found no client would pass on nothing, so the sites are counted first.
        Assert.NotEmpty(sites);
        Assert.Equal(sites, held);

        var constructions = CompiledCalls.In(typeof(RuntimeClient).Assembly.Location)
            .Where(call => call.Target is { Namespace: "Jason.Cli.Http", Type: nameof(RuntimeClient), Member: ".ctor" })
            .ToList();
        Assert.All(constructions, call => Assert.True(
            held.Any(site => site.File == call.File && site.Line >= call.StartLine && site.Line <= call.EndLine),
            $"{call.File}:{call.StartLine} makes a RuntimeClient at no site the text holds to the environment's attempt."));
        Assert.Equal(held.Count, constructions.Count);
    }

    /// <summary>
    /// A confined call — the desktop's chat sets <c>JASON_CONFINED</c> on every turn — says so on every request it sends, in
    /// the <c>Jason-Confined</c> header, so the runtime can record that a send was written there; a call with the variable
    /// unset or empty sends no header at all.
    /// </summary>
    [Theory]
    [InlineData("1", true)]
    [InlineData("yes", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task A_confined_call_says_so_on_every_request(string? variable, bool sent)
    {
        var variables = new Dictionary<string, string>();
        if (variable is not null)
        {
            variables["JASON_CONFINED"] = variable;
        }

        using var run = new Run(variables);

        Assert.Equal(ExitCodes.Success, await run.RunAsync("campaign", "list"));
        Assert.Equal(ExitCodes.Success, await run.RunAsync("campaign", "create", "--name", "Spring outreach"));

        Assert.Equal(2, run.Requests.Count);
        Assert.All(run.Requests, request => Assert.Equal(sent ? new[] { "1" } : null, request.Confined));
    }

    /// <summary>
    /// Every client the source makes is told whether the call is confined, from the environment, so no request leaves a
    /// confined call without the header: each <c>new RuntimeClient(</c> under <c>dotnet/src</c> passes <c>env.Confined()</c>.
    /// </summary>
    [Fact]
    public void Every_client_the_source_makes_is_told_whether_the_call_is_confined()
    {
        var (sites, _) = ClientSites();
        var told = ConfinedSites();

        Assert.NotEmpty(sites);
        Assert.Equal(sites.Count, told);
    }

    /// <summary>Each <c>new RuntimeClient(</c> under <c>dotnet/src</c> by file and line, and the ones of them that pass the environment's attempt and stderr.</summary>
    private static (List<(string File, int Line)> Sites, List<(string File, int Line)> Held) ClientSites()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var sources = Directory.EnumerateFiles(Path.Combine(root.FullName, "dotnet", "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"));

        var sites = new List<(string File, int Line)>();
        var held = new List<(string File, int Line)>();
        foreach (var path in sources)
        {
            var text = File.ReadAllText(path);
            var name = Path.GetRelativePath(root.FullName, path).Replace('\\', '/');
            (string, int) At(Match match) => (name, text.AsSpan(0, match.Index).Count('\n') + 1);
            sites.AddRange(Regex.Matches(text, @"new\s+(?:[\w.]+\.)?RuntimeClient\s*\(").Select(At));
            held.AddRange(Regex.Matches(text, @"new\s+(?:[\w.]+\.)?RuntimeClient\s*\(\s*[^,()]+,\s*env\.AttemptFromEnvironment\(\),\s*env\.Error,").Select(At));
        }

        return (sites, held);
    }

    /// <summary>How many <c>new RuntimeClient(</c> calls under <c>dotnet/src</c> name <c>confined: env.Confined()</c>.</summary>
    private static int ConfinedSites()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        return Directory.EnumerateFiles(Path.Combine(root.FullName, "dotnet", "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Sum(path => Regex.Matches(File.ReadAllText(path), @"new\s+(?:[\w.]+\.)?RuntimeClient\s*\([^;]*?confined:\s*env\.Confined\(\)\)").Count);
    }

    /// <summary>The CLI does not decide the refusal: it sends, and prints the runtime's answer as it came, exiting 1.</summary>
    [Fact]
    public async Task A_refusal_from_inside_a_run_is_printed_as_it_came_and_exits_1()
    {
        const string envelope = "{\"error\":{\"code\":\"decided_inside_a_run\",\"message\":\"This request comes from inside attempt `att_01K7QN0000000000000000000R`.\",\"retryable\":false}}";
        using var run = new Run(new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = Attempt }, HttpStatusCode.Forbidden, envelope);

        var exit = await run.RunAsync("--actor", "human:ada", "approval", "reject", "apr_A");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Single(run.Requests);
        Assert.Equal(envelope + Environment.NewLine, run.Output.ToString());
    }

    /// <summary>Exactly the verbs that are a person's own word say in their help, word for word, that a run is refused them.</summary>
    [Fact]
    public void Exactly_the_persons_verbs_say_in_their_help_that_a_run_is_refused_them()
    {
        const string sentence = "From inside a run (the environment names an attempt) this is refused: it is a person's word.";
        using var paths = new TempPaths();
        var saying = new List<string>();
        Walk(CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths)), string.Empty);

        Assert.Equal(
            new[] { "approval approve", "approval reject", "approval set-standing", "approval unset-standing", "block clear", "campaign review", "campaign set-send-mode", "campaign start", "decision answer", "feedback send", "launches lift", "notification test", "preference set", "preference unset", "subscription rewind" },
            saying.Order(StringComparer.Ordinal));

        void Walk(Command command, string path)
        {
            if (command.Subcommands.Count == 0 && command.Description?.Contains(sentence, StringComparison.Ordinal) == true)
            {
                saying.Add(path);
            }

            foreach (var sub in command.Subcommands)
            {
                Walk(sub, $"{path} {sub.Name}".Trim());
            }
        }
    }

    /// <summary>The help of <c>--actor</c> says that a run is named by the header, whatever actor is claimed.</summary>
    [Fact]
    public void The_help_of_actor_names_the_header_beside_the_default()
    {
        var description = ActorOption.Create().Description;

        Assert.Contains("Jason-Attempt", description, StringComparison.Ordinal);
        Assert.Contains("whatever actor is named", description, StringComparison.Ordinal);
    }

    private static string[]? AttemptOf(HttpRequestMessage request) =>
        request.Headers.TryGetValues("Jason-Attempt", out var values) ? [.. values] : null;

    private static string[]? ConfinedOf(HttpRequestMessage request) =>
        request.Headers.TryGetValues("Jason-Confined", out var values) ? [.. values] : null;

    private sealed record Sent(string Operation, string[]? Attempt, string[]? Confined);

    private sealed class Run : IDisposable
    {
        private readonly TempPaths _paths = new();
        private readonly CliEnvironment _environment;

        public Run(IReadOnlyDictionary<string, string> variables, HttpStatusCode status = HttpStatusCode.OK, string response = "{}")
        {
            _paths.WriteDescriptor(Live);
            _environment = new CliEnvironment(
                Output,
                Error,
                _paths.Paths,
                new FakeHandler(request =>
                {
                    Requests.Add(new Sent(request.RequestUri!.AbsolutePath, AttemptOf(request), ConfinedOf(request)));
                    return new HttpResponseMessage(status) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
                }),
                Variables: variables);
        }

        public StringWriter Output { get; } = new();

        public StringWriter Error { get; } = new();

        public List<Sent> Requests { get; } = [];

        public Task<int> RunAsync(params string[] args) => CliApp.RunAsync(args, _environment, TestContext.Current.CancellationToken);

        public void Dispose() => _paths.Dispose();
    }
}

/// <summary>
/// Inside a run, a file option of an operation verb reads standard input, the attempt's own work directory and the
/// person's own files as it always did, and never a file under one of the data directory's own entries but that work
/// directory, however the path is spelled and wherever its links lead; on Windows, never one on a share, by a device path
/// or from a named stream either. Such a file is refused before any request, exit 1, by a sentence that names the option
/// and carries nothing of the file. Outside a run nothing changes.
/// </summary>
public class InsideARunFileOptionsTests
{
    private const string Attempt = "att_01K7QN0000000000000000000R";

    private const string WorkItem = "wi_01K7QN0000000000000000000W";

    private const string Secret = "planted-secret-key";

    private static readonly RuntimeDescriptor Live = new("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", Secret + "-token", DateTimeOffset.UnixEpoch);

    private static readonly Dictionary<string, string> InsideARun = new()
    {
        ["JASON_ATTEMPT_ID"] = Attempt,
        ["JASON_WORK_ITEM_ID"] = WorkItem,
    };

    /// <summary>What the refusal says for <paramref name="option"/>: the option, the rule, and nothing of the file.</summary>
    private static string Refusal(string option) =>
        $"{option} was not read: inside a run (JASON_ATTEMPT_ID names an attempt) this CLI reads no file under the data directory's own entries into a request but those in the attempt's own work directory"
        + (OperatingSystem.IsWindows() ? ", and none on a share, by a device path or from a named stream." : ".");

    /// <summary>Two of the installation's own files, by what each is.</summary>
    public static TheoryData<string> OwnFiles => ["settings", "token"];

    /// <summary>
    /// Inside a run, a role note is never read from one of the installation's own files: the file is refused before anything
    /// is sent, and the refusal says nothing of what it holds.
    /// </summary>
    [Theory]
    [MemberData(nameof(OwnFiles))]
    public async Task Inside_a_run_a_role_note_is_never_read_from_the_installation_s_own_files(string which)
    {
        using var run = new Run(InsideARun);

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", run.Own(which));

        run.AssertRefused(exit, "--note-file");
    }

    /// <summary>Every entry the installation puts directly in its data directory, by its name.</summary>
    public static TheoryData<string> OwnEntries => [.. JasonPaths.OwnEntries];

    /// <summary>
    /// Inside a run, no file under any of the data directory's own entries is read into a request, the layout's stamp,
    /// which is one file, among them; under <c>work</c>, a work directory that is not the attempt's own is one of them.
    /// </summary>
    [Theory]
    [MemberData(nameof(OwnEntries))]
    public async Task Inside_a_run_no_file_under_any_of_the_data_directory_s_own_entries_is_read(string entry)
    {
        using var run = new Run(InsideARun);

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", run.Plant(entry));

        run.AssertRefused(exit, "--note-file");
    }

    /// <summary>Each option that reads a file's content into a request, with a verb that takes it, the file's path last.</summary>
    public static TheoryData<string, string[]> Readers => new()
    {
        { "--file", ["workitem", "create", "cmp_A", "--input", "{}", "--file"] },
        { "--file", ["campaign", "add-contacts", "cmp_A", "--file"] },
        { "--value-file", ["preference", "set", "tone_of_voice", "--actor", "human:Marta", "--value-file"] },
        { "--note-file", ["rolenote", "set", "cmp_A", "researcher", "--note-file"] },
        { "--result-file", ["workitem", "set-result", "wi_A", "--attempt", "att_A", "--result-file"] },
    };

    /// <summary>Inside a run, every option that reads a file's content into a request refuses the installation's settings file.</summary>
    [Theory]
    [MemberData(nameof(Readers))]
    public async Task Inside_a_run_every_option_that_reads_a_file_into_a_request_refuses_the_installation_s_own(string option, string[] words)
    {
        using var run = new Run(InsideARun);

        var exit = await run.RunAsync([.. words, run.Own("settings")]);

        run.AssertRefused(exit, option);
    }

    /// <summary>Other spellings of the settings file's path, as this platform's file system reads them.</summary>
    public static TheoryData<string> Spellings =>
        OperatingSystem.IsWindows() ? ["parent", "dot", "upper", "forward", "short"]
        : OperatingSystem.IsMacOS() ? ["parent", "dot", "upper"]
        : ["parent", "dot"];

    /// <summary>Inside a run the file is judged by more than how it is spelled: another spelling of the same path is refused too.</summary>
    [Theory]
    [MemberData(nameof(Spellings))]
    public async Task Inside_a_run_another_spelling_of_the_same_file_is_refused_too(string spelling)
    {
        using var run = new Run(InsideARun);
        var settings = run.Own("settings");
        Directory.CreateDirectory(run.Paths.WorkDirectory);
        var path = spelling switch
        {
            "parent" => Path.Combine(run.Paths.WorkDirectory, "..", Path.GetFileName(Path.GetDirectoryName(settings))!, Path.GetFileName(settings)),
            "dot" => Path.Combine(Path.GetDirectoryName(settings)!, ".", Path.GetFileName(settings)),
            "upper" => settings.ToUpperInvariant(),
            "forward" => settings.Replace('\\', '/'),
            "short" => Jason.Cli.Doctor.ShortPaths.Of(Path.GetDirectoryName(settings)!) is { } folder
                ? Path.Combine(folder, Path.GetFileName(settings))
                : null,
            _ => throw new ArgumentOutOfRangeException(nameof(spelling), spelling, "No such spelling."),
        };
        if (path is null)
        {
            Assert.Skip("This volume keeps no short names.");
        }

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", path);

        run.AssertRefused(exit, "--note-file");
    }

    /// <summary>A link in the attempt's own work directory that leads to the installation's settings: a folder's and a file's.</summary>
    public static TheoryData<string> Links => ["folder", "file"];

    /// <summary>
    /// Inside a run a link is followed before the file is judged: one in the attempt's own work directory that leads to the
    /// installation's settings is refused as the settings are.
    /// </summary>
    [Theory]
    [MemberData(nameof(Links))]
    public async Task Inside_a_run_a_link_that_leads_to_the_installation_s_own_files_is_refused(string kind)
    {
        using var run = new Run(InsideARun);
        var settings = run.Own("settings");
        var work = run.Paths.AttemptWorkDirectory(WorkItem, Attempt);
        Directory.CreateDirectory(work);
        var path = kind == "folder"
            ? Path.Combine(await FolderLinks.MakeAsync(Path.Combine(work, "config"), Path.GetDirectoryName(settings)!), Path.GetFileName(settings))
            : FileLink(Path.Combine(work, "settings.json"), settings);

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", path);

        run.AssertRefused(exit, "--note-file");
    }

    /// <summary>
    /// Inside a run the attempt's own work directory is the one under the data directory's <c>work</c> folder that the
    /// variables name: variables that name a folder above it make no other folder the attempt's own.
    /// </summary>
    [Fact]
    public async Task Inside_a_run_the_attempt_s_own_work_directory_is_only_ever_one_under_the_work_folder()
    {
        using var run = new Run(new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = "..", ["JASON_WORK_ITEM_ID"] = ".." });

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", run.Own("settings"));

        run.AssertRefused(exit, "--note-file");
    }

    /// <summary>
    /// The attempt's own work directory is one the run's variables name by a work item's id and an attempt's id: variables
    /// that name any other folder two levels under the work folder, as a plugin invocation's, make none the attempt's own.
    /// </summary>
    [Fact]
    public async Task Inside_a_run_variables_that_are_no_work_item_and_attempt_ids_make_no_folder_the_attempt_s_own()
    {
        const string Invocation = "inv_01K7QN0000000000000000000I";
        using var run = new Run(new Dictionary<string, string> { ["JASON_ATTEMPT_ID"] = Invocation, ["JASON_WORK_ITEM_ID"] = "plugins" });
        var file = Path.Combine(run.Paths.AttemptWorkDirectory("plugins", Invocation), "state.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{\"key\":\"" + Secret + "\"}");

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", file);

        run.AssertRefused(exit, "--note-file");
    }

    /// <summary>
    /// Inside a run the diagnostic bundle's <c>--output</c> is held to the same rule: a file under one of the data
    /// directory's own entries is refused before anything is collected or written, and nothing is put there; the attempt's
    /// own work directory is not refused, and nor is a dry run, which writes nothing.
    /// </summary>
    [Fact]
    public async Task Inside_a_run_the_doctor_s_output_is_never_written_under_the_installation_s_own_entries()
    {
        using var run = new Run(InsideARun);
        var held = Path.Combine(run.Paths.Root, "plugins", "jason-doctor.json");
        var own = Path.Combine(run.Paths.AttemptWorkDirectory(WorkItem, Attempt), "jason-doctor.json");
        Directory.CreateDirectory(Path.GetDirectoryName(own)!);

        var exit = await run.RunAsync("doctor", "--output", held);
        var (refused, asked) = (run.Output.ToString(), run.Requests.Count);
        await run.RunAsync("doctor", "--dry-run", "--output", held);
        await run.RunAsync("doctor", "--output", own);

        Assert.True((exit, asked) == (ExitCodes.ApiError, 0), $"exit {exit}, {asked} requests: {refused}{run.Error}");
        Assert.Equal(DoctorRefusal, (string?)System.Text.Json.Nodes.JsonNode.Parse(refused)?["error"]?["message"]);
        Assert.False(File.Exists(held), "The bundle was written under the installation's own entries.");
        Assert.DoesNotContain("--output was not written", run.Output.ToString()[refused.Length..], StringComparison.Ordinal);
        Assert.NotEqual(asked, run.Requests.Count);
    }

    /// <summary>What a refused <c>--output</c> says: the option and the rule, and nothing of the file.</summary>
    private static string DoctorRefusal =>
        "--output was not written: inside a run (JASON_ATTEMPT_ID names an attempt) this CLI writes no bundle under the data directory's own entries but in the attempt's own work directory"
        + (OperatingSystem.IsWindows() ? ", and none on a share, by a device path or to a named stream." : ".");

    /// <summary>On Windows, the paths a run never reads, whatever they lead to.</summary>
    public static TheoryData<string> NeverRead => ["share", "device", "device_share", "stream"];

    /// <summary>
    /// On Windows, inside a run, a path on a share, a device path and a named stream are never read, even where what they
    /// name is a person's own file: each is refused before it is opened.
    /// </summary>
    [Theory]
    [MemberData(nameof(NeverRead))]
    public async Task On_Windows_inside_a_run_a_share_a_device_path_and_a_named_stream_are_never_read(string which)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("These are Windows' own spellings.");
        }

        using var run = new Run(InsideARun);
        var person = run.PersonsFile("""{"voice":"plain words"}""");
        var path = which switch
        {
            "share" => @"\\localhost\jason-not-a-share\note.json",
            "device" => @"\\?\" + person,
            "device_share" => @"\\?\UNC\localhost\jason-not-a-share\note.json",
            "stream" => person + ":note",
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, "No such path."),
        };
        if (which == "stream")
        {
            File.WriteAllText(path, """{"voice":"in a stream"}""");
        }

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", path);

        run.AssertRefused(exit, "--note-file");
    }

    /// <summary>Outside a run the same command reads the same file and sends it, as it always did: nothing changes for a person.</summary>
    [Theory]
    [MemberData(nameof(OwnFiles))]
    public async Task Outside_a_run_the_same_file_is_read_as_before(string which)
    {
        using var run = new Run(new Dictionary<string, string>());
        var file = run.Own(which);

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", file);

        Assert.True((exit, run.Requests.Count) == (ExitCodes.Success, 1), $"exit {exit}, {run.Requests.Count} requests: {run.Error}");
    }

    /// <summary>On Windows, outside a run, a device path is read as it always was.</summary>
    [Fact]
    public async Task On_Windows_outside_a_run_a_device_path_is_read_as_before()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("A device path is Windows' own spelling.");
        }

        using var run = new Run(new Dictionary<string, string>());
        var person = run.PersonsFile("""{"voice":"plain words"}""");

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", @"\\?\" + person);

        Assert.True((exit, run.Requests.Count) == (ExitCodes.Success, 1), $"exit {exit}, {run.Requests.Count} requests: {run.Error}");
        Assert.Contains("plain words", Assert.Single(run.Requests), StringComparison.Ordinal);
    }

    /// <summary>Inside a run the attempt's own work directory is read as it always was: a role's result is written there.</summary>
    [Fact]
    public async Task Inside_a_run_a_file_of_the_attempt_s_own_work_directory_is_read()
    {
        using var run = new Run(InsideARun);
        var work = run.Paths.AttemptWorkDirectory(WorkItem, Attempt);
        Directory.CreateDirectory(work);
        var note = Path.Combine(work, "note.json");
        File.WriteAllText(note, """{"voice":"short sentences"}""");

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", note);

        Assert.True((exit, run.Requests.Count) == (ExitCodes.Success, 1), $"exit {exit}, {run.Requests.Count} requests: {run.Error}");
        Assert.Contains("short sentences", Assert.Single(run.Requests), StringComparison.Ordinal);
    }

    /// <summary>Inside a run a person's own file, outside the installation, is read as it always was, and so is standard input.</summary>
    [Fact]
    public async Task Inside_a_run_a_person_s_own_file_and_standard_input_are_read()
    {
        using var run = new Run(InsideARun);
        var note = run.PersonsFile("""{"voice":"plain words"}""");

        var exit = await run.RunAsync("rolenote", "set", "cmp_A", "researcher", "--note-file", note);
        var piped = await run.RunAsync(new StringReader("""{"voice":"from a pipe"}"""), "rolenote", "set", "cmp_A", "researcher", "--note-file", "-");

        Assert.True((exit, piped, run.Requests.Count) == (ExitCodes.Success, ExitCodes.Success, 2), $"exit {exit}, {piped}, {run.Requests.Count} requests: {run.Error}");
        Assert.Contains("plain words", run.Requests[0], StringComparison.Ordinal);
        Assert.Contains("from a pipe", run.Requests[1], StringComparison.Ordinal);
    }

    /// <summary>A symbolic link to a file, or a skip where this account may not make one.</summary>
    private static string FileLink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("A file's symbolic link needs a privilege this account does not hold.");
        }

        return link;
    }

    /// <summary>One CLI call against a runtime that answers every request with an empty object, and the bodies it was sent.</summary>
    private sealed class Run : IDisposable
    {
        private readonly TempPaths _paths = new();
        private readonly string _person = Path.Combine(Path.GetTempPath(), "jason-cli-tests", Guid.NewGuid().ToString("N") + "-person");
        private readonly IReadOnlyDictionary<string, string> _variables;

        public Run(IReadOnlyDictionary<string, string> variables)
        {
            _variables = variables;
            _paths.WriteDescriptor(Live);
            Directory.CreateDirectory(Path.GetDirectoryName(_paths.Paths.UserSettingsFile)!);
            File.WriteAllText(_paths.Paths.UserSettingsFile, "{\"Plugins\":{\"Config\":{\"reply\":{\"ApiKey\":\"" + Secret + "\"}}}}");
        }

        public JasonPaths Paths => _paths.Paths;

        public StringWriter Output { get; } = new();

        public StringWriter Error { get; } = new();

        public List<string> Requests { get; } = [];

        /// <summary>The installation's own file <paramref name="which"/> names.</summary>
        public string Own(string which) => which switch
        {
            "settings" => _paths.Paths.UserSettingsFile,
            "token" => _paths.Paths.DescriptorFile,
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, "No such file of the installation's."),
        };

        /// <summary>
        /// A file holding the secret under the data directory's own entry <paramref name="entry"/>: the entry itself where it
        /// is a file, another attempt's work directory under <c>work</c>, and a file in the folder otherwise.
        /// </summary>
        public string Plant(string entry)
        {
            var file = entry switch
            {
                LayoutStamp.FileName => Path.Combine(_paths.Paths.Root, entry),
                "work" => Path.Combine(_paths.Paths.AttemptWorkDirectory(WorkItem, "att_01K7QN00000000000000000OTH"), "note.json"),
                _ => Path.Combine(_paths.Paths.Root, entry, "note.json"),
            };
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "{\"key\":\"" + Secret + "\"}");
            return file;
        }

        /// <summary>A file of the person's own, beside the data directory and outside it, holding <paramref name="json"/>.</summary>
        public string PersonsFile(string json)
        {
            Directory.CreateDirectory(_person);
            var file = Path.Combine(_person, "note.json");
            File.WriteAllText(file, json);
            return file;
        }

        /// <summary>That the call was refused before any request, by the sentence for <paramref name="option"/> and nothing else.</summary>
        public void AssertRefused(int exit, string option)
        {
            Assert.True((exit, Requests.Count) == (ExitCodes.ApiError, 0), $"exit {exit}, {Requests.Count} requests: {Error}");
            Assert.Equal(Refusal(option) + Environment.NewLine, Error.ToString());
            Assert.DoesNotContain(Secret, Output.ToString(), StringComparison.Ordinal);
        }

        public Task<int> RunAsync(params string[] args) => RunAsync(null, args);

        public Task<int> RunAsync(TextReader? input, params string[] args) =>
            CliApp.RunAsync(
                args,
                new CliEnvironment(
                    Output,
                    Error,
                    _paths.Paths,
                    new FakeHandler(request =>
                    {
                        Requests.Add(request.Content is null ? string.Empty : request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
                    }),
                    Variables: _variables) { In = input },
                TestContext.Current.CancellationToken);

        public void Dispose()
        {
            _paths.Dispose();
            try
            {
                Directory.Delete(_person, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}

/// <summary>
/// Inside a run, the verbs that write this installation — its executable, its skills, its UI, its plugins, its runtime and
/// its logon registration — or carry it off the machine or onto it, or start a program in a terminal, are refused before
/// anything is read, written or asked, exit 1; every read stays. Outside a run nothing changes.
/// </summary>
public class InsideARunInstallationVerbsTests
{
    private const string Attempt = "att_01K7QN0000000000000000000R";

    private const string WorkItem = "wi_01K7QN0000000000000000000W";

    private const string Sentence =
        "Inside a run (JASON_ATTEMPT_ID names an attempt) this is refused before anything is read, written or asked: it changes this installation, and nothing inside a run changes Jason itself; the person does it in Jason's window or a terminal.";

    /// <summary>
    /// The refusal of <c>plugin submit</c>, in its own words: it changes nothing here, it opens the person's browser on the
    /// plugin store's form, or prints that form's address for them.
    /// </summary>
    private const string SubmitSentence =
        "Inside a run (JASON_ATTEMPT_ID names an attempt) this is refused before anything is read or asked: it hands the person's browser the plugin store's form, or prints that form's address for them to open, which is the person's to open and send, not a run's; the person does it in a terminal.";

    private static readonly RuntimeDescriptor Live = new("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch);

    private static readonly Dictionary<string, string> InsideARun = new()
    {
        ["JASON_ATTEMPT_ID"] = Attempt,
        ["JASON_WORK_ITEM_ID"] = WorkItem,
    };

    /// <summary>Some of the verbs the bar refuses, the runtime's controls and the installation's moves, by their words.</summary>
    public static TheoryData<string> ControlsAndMoves => ["runtime drain", "runtime resume", "runtime stop", "update rollback", "export <file>", "import <file>"];

    /// <summary>
    /// The runtime drained, resumed or stopped, an update rolled back, the installation exported or imported: each, typed
    /// inside a run, is refused by its words alone, before the runtime is asked anything and before a file is read or
    /// written, and says why on standard error.
    /// </summary>
    [Theory]
    [MemberData(nameof(ControlsAndMoves))]
    public async Task Inside_a_run_the_runtime_s_controls_and_the_installation_s_moves_are_refused_before_anything_is_asked(string words)
    {
        using var run = new Run(InsideARun);
        var before = run.Tree();

        var exit = await run.RunAsync(run.Words(words));

        Assert.True((exit, run.Requests.Count) == (ExitCodes.ApiError, 0), $"exit {exit}, {run.Requests.Count} requests: {run.Error}");
        Assert.Equal(Sentence + Environment.NewLine, run.Error.ToString());
        Assert.Equal(before, run.Tree());
        Assert.False(File.Exists(run.Archive), "An archive was written.");
    }

    /// <summary>Every verb this bar refuses inside a run, and no other: the writes of the installation's verbs, by their words.</summary>
    public static TheoryData<string> Writes =>
    [
        "install",
        "uninstall",
        "export <file>",
        "import <file>",
        "update apply",
        "update rollback",
        "skills install",
        "skills update",
        "ui install",
        "plugin install reply",
        "plugin update",
        "plugin remove reply",
        "plugin new acme-crm",
        "plugin submit acme-crm",
        "session open",
        "runtime start",
        "runtime stop",
        "runtime restart",
        "runtime drain",
        "runtime resume",
        "runtime autostart enable",
        "runtime autostart disable",
    ];

    /// <summary>
    /// Every verb that writes this installation, typed inside a run, is refused by its words alone: nothing is read,
    /// written, started or asked, and standard error says why.
    /// </summary>
    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Inside_a_run_every_verb_that_writes_the_installation_is_refused_before_anything_is_read_written_or_asked(string words)
    {
        using var run = new Run(InsideARun);
        var before = run.Tree();

        var exit = await run.RunAsync(run.Words(words));

        Assert.True((exit, run.Requests.Count) == (ExitCodes.ApiError, 0), $"exit {exit}, {run.Requests.Count} requests: {run.Error}");
        Assert.Equal((words.StartsWith("plugin submit", StringComparison.Ordinal) ? SubmitSentence : Sentence) + Environment.NewLine, run.Error.ToString());
        Assert.Equal(string.Empty, run.Output.ToString());
        Assert.Equal(before, run.Tree());
    }

    /// <summary>
    /// <c>plugin submit</c> changes nothing on this machine, so its refusal inside a run, and its help, say why in their own
    /// words, that a run opens no page in the person's browser, and never that it changes this installation or Jason itself.
    /// </summary>
    [Fact]
    public async Task Inside_a_run_submit_is_refused_in_its_own_words()
    {
        using var run = new Run(InsideARun);

        Assert.Equal(ExitCodes.ApiError, await run.RunAsync(["plugin", "submit", "acme-crm"]));

        Assert.Equal(SubmitSentence + Environment.NewLine, run.Error.ToString());
        Assert.Equal(SubmitSentence, RunVerbs.SentenceFor("plugin submit"));
        Assert.Equal(Sentence, RunVerbs.SentenceFor("plugin new"));
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var help = root.Subcommands.Single(sub => sub.Name == "plugin").Subcommands.Single(sub => sub.Name == "submit").Description!;
        Assert.Contains(RunVerbs.SubmitHelp, help, StringComparison.Ordinal);
        Assert.Equal("From inside a run (the environment names an attempt) this is refused: the store's form is the person's to open, not a run's.", RunVerbs.SubmitHelp);
        Assert.DoesNotContain(ActorOption.ChangesJasonInsideARun, help, StringComparison.Ordinal);
        Assert.DoesNotContain("changes this installation", run.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>An approval and a question, each by a well-formed id.</summary>
    public static TheoryData<string> Items => ["apr_01K7QN0000000000000000000A", "dec_01K7QN0000000000000000000D"];

    /// <summary>
    /// The link that opens a session on an approval or a question, the one Jason's window and its notifications write, does
    /// what the verb does, so inside a run it is refused as the verb is: before the runtime is asked anything, by the same
    /// sentence, exit 1.
    /// </summary>
    [Theory]
    [MemberData(nameof(Items))]
    public async Task Inside_a_run_the_link_that_opens_a_session_is_refused_before_anything_is_asked(string id)
    {
        using var run = new Run(InsideARun);

        var exit = await run.LinkAsync(AttentionLinks.Session(id)!);

        Assert.True((exit, run.Requests.Count) == (ExitCodes.ApiError, 0), $"exit {exit}, {run.Requests.Count} requests: {run.Error}");
        Assert.Equal(Sentence + Environment.NewLine, run.Error.ToString());
        Assert.Equal(string.Empty, run.Output.ToString());
    }

    /// <summary>Outside a run the same link reads its item from the runtime, as it always did.</summary>
    [Theory]
    [MemberData(nameof(Items))]
    public async Task Outside_a_run_the_link_that_opens_a_session_reads_its_item_as_before(string id)
    {
        using var run = new Run(new Dictionary<string, string>());

        await run.LinkAsync(AttentionLinks.Session(id)!);

        Assert.DoesNotContain(Sentence, run.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(id.StartsWith("apr_", StringComparison.Ordinal) ? "/v1/approval.get" : "/v1/decision.get", Assert.Single(run.Requests));
    }

    /// <summary>The table is these verbs and no more, so a write added to it is added here, and one taken out is seen.</summary>
    [Fact]
    public void The_bar_refuses_exactly_these_verbs()
    {
        Assert.Equal(
            Writes.Select(row => row.Data.Replace(" <file>", string.Empty, StringComparison.Ordinal).Replace(" reply", string.Empty, StringComparison.Ordinal).Replace(" acme-crm", string.Empty, StringComparison.Ordinal)).Order(StringComparer.Ordinal),
            RunVerbs.Writes.Order(StringComparer.Ordinal));
    }

    /// <summary>Every verb the bar refuses says so in its help, word for word, and no other verb says that sentence for the bar.</summary>
    [Fact]
    public void Each_refused_verb_says_so_in_its_help()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));

        Assert.All(RunVerbs.Writes, verb =>
        {
            var command = verb.Split(' ').Aggregate((Command)root, (at, name) => at.Subcommands.Single(sub => sub.Name == name));
            Assert.Contains(RunVerbs.HelpFor(verb), command.Description, StringComparison.Ordinal);
        });
    }

    /// <summary>The reads of the installation, typed inside a run, are not refused by this bar: each is answered as ever.</summary>
    public static TheoryData<string> Reads => ["runtime status", "profile list", "update status", "runtime autostart status", "logs", "doctor --dry-run"];

    /// <summary>Every read of the installation stays inside a run: none is refused by the bar, and the ones that ask the runtime ask it.</summary>
    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Inside_a_run_every_read_of_the_installation_stays(string words)
    {
        using var run = new Run(InsideARun);

        await run.RunAsync(run.Words(words));

        Assert.DoesNotContain(Sentence, run.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Some of the same verbs, outside a run: two that ask the runtime, and two that answer for themselves.</summary>
    public static TheoryData<string> AsEver => ["runtime drain", "runtime resume", "update rollback", "import <file>"];

    /// <summary>
    /// Outside a run the same verbs run as they always did: the runtime is asked to drain and to resume, and the bar is not
    /// what answers a rollback with nothing to roll back or an import of an archive that is not there.
    /// </summary>
    [Theory]
    [MemberData(nameof(AsEver))]
    public async Task Outside_a_run_the_same_verbs_run_as_before(string words)
    {
        using var run = new Run(new Dictionary<string, string>());

        await run.RunAsync(run.Words(words));

        Assert.DoesNotContain(Sentence, run.Error.ToString(), StringComparison.Ordinal);
        if (words is "runtime drain" or "runtime resume")
        {
            Assert.Single(run.Requests);
        }
    }

    /// <summary>One CLI call against a runtime that answers every request with an empty object, and the paths it was sent to.</summary>
    private sealed class Run : IDisposable
    {
        private readonly TempPaths _paths = new();
        private readonly string _beside = Path.Combine(Path.GetTempPath(), "jason-cli-tests", Guid.NewGuid().ToString("N") + "-beside");
        private readonly CliEnvironment _environment;

        public Run(IReadOnlyDictionary<string, string> variables)
        {
            _paths.WriteDescriptor(Live);
            Directory.CreateDirectory(_beside);
            _environment = new CliEnvironment(
                Output,
                Error,
                _paths.Paths,
                new FakeHandler(request =>
                {
                    Requests.Add(request.RequestUri!.AbsolutePath);
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
                }),
                Variables: variables);
        }

        public StringWriter Output { get; } = new();

        public StringWriter Error { get; } = new();

        public List<string> Requests { get; } = [];

        /// <summary>Where an export would write its archive, and an import would read one: beside the data directory.</summary>
        public string Archive => Path.Combine(_beside, "jason.zip");

        /// <summary>The words, with the archive's path for <c>&lt;file&gt;</c>.</summary>
        public string[] Words(string words) => words.Split(' ').Select(word => word == "<file>" ? Archive : word).ToArray();

        /// <summary>Every file of the data directory, with its size: what a refused verb must leave as it was.</summary>
        public string Tree() =>
            string.Join(
                "\n",
                Directory.EnumerateFiles(_paths.Paths.Root, "*", SearchOption.AllDirectories)
                    .Select(file => Path.GetRelativePath(_paths.Paths.Root, file) + ":" + new FileInfo(file).Length)
                    .Order(StringComparer.Ordinal));

        public Task<int> RunAsync(string[] args) => CliApp.RunAsync(args, _environment, TestContext.Current.CancellationToken);

        /// <summary>A link handed to the link handler as the shell hands it, in this call's environment.</summary>
        public Task<int> LinkAsync(string link) => LinkHandler.RunAsync([link], _environment, TestContext.Current.CancellationToken);

        public void Dispose()
        {
            _paths.Dispose();
            try
            {
                Directory.Delete(_beside, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
