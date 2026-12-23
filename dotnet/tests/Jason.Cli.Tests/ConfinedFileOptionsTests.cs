using System.CommandLine;
using System.Net;
using System.Text;
using Jason.Contracts.Discovery;

namespace Jason.Cli.Tests;

/// <summary>
/// Under <c>JASON_CONFINED</c>, an option of an operation verb that reads a file's content into a request takes only
/// <c>-</c>: the content comes by standard input, so whatever reads the file is the shell the caller's host already
/// checks, never this CLI. Anything else is refused before the file is opened and before any request, exit 1, naming
/// the cure. Unset or empty, nothing changes.
/// </summary>
public class ConfinedFileOptionsTests
{
    private const string Variable = "JASON_CONFINED";

    private const string ChatTurn = "JASON_CHAT_TURN";

    /// <summary>
    /// The options the command tree says read a file into a request, each with the words its verb needs besides it. A
    /// file option added later is a difference here before it is a path the confinement does not cover.
    /// </summary>
    internal static readonly Dictionary<string, string[]> Rows = new(StringComparer.Ordinal)
    {
        ["campaign archive --file"] = ["campaign", "archive", "cmp_A"],
        ["campaign create --file"] = ["campaign", "create"],
        ["campaign pause --file"] = ["campaign", "pause", "cmp_A"],
        ["campaign start --file"] = ["campaign", "start", "cmp_A"],
        ["campaign update --file"] = ["campaign", "update", "cmp_A"],
        ["campaign update-context --file"] = ["campaign", "update-context", "cmp_A"],
        ["campaign add-contacts --file"] = ["campaign", "add-contacts", "cmp_A"],
        ["campaign remove-contacts --file"] = ["campaign", "remove-contacts", "cmp_A"],
        ["campaign finish-contacts --file"] = ["campaign", "finish-contacts", "cmp_A"],
        ["campaign continue-contacts --file"] = ["campaign", "continue-contacts", "cmp_A"],
        ["campaign reopen-contacts --file"] = ["campaign", "reopen-contacts", "cmp_A", "--actor", "human:ada"],
        ["contact create --file"] = ["contact", "create"],
        ["contact update --file"] = ["contact", "update", "cnt_A"],
        ["contact archive --file"] = ["contact", "archive", "cnt_A"],
        ["feedback preview --file"] = ["feedback", "preview"],
        ["journal append --file"] = ["journal", "append", "cmp_A", "--kind", "decision"],
        ["notification name --binding-file"] = ["notification", "name", "ntfy", "--actor", "human:ada"],
        ["preference set --value-file"] = ["preference", "set", "tone_of_voice", "--actor", "human:ada"],
        ["profile create --file"] = ["profile", "create", "local-claude"],
        ["profile update --file"] = ["profile", "update", "local-claude"],
        ["project create --file"] = ["project", "create"],
        ["project update --file"] = ["project", "update", "prj_A"],
        ["report submit --file"] = ["report", "submit", "--actor", "human:ada"],
        ["role add --file"] = ["role", "add", "fake"],
        ["rolenote set --note-file"] = ["rolenote", "set", "cmp_A", "researcher"],
        ["workitem create --file"] = ["workitem", "create", "cmp_A"],
        ["workitem update --file"] = ["workitem", "update", "wi_A"],
        ["workitem cancel --file"] = ["workitem", "cancel", "wi_A"],
        ["workitem resume --file"] = ["workitem", "resume", "wi_A", "--actor", "human:ada"],
        ["workitem set-result --result-file"] = ["workitem", "set-result", "wi_A", "--attempt", "att_A"],
        ["workitem complete --result-file"] = ["workitem", "complete", "wi_A", "--attempt", "att_A", "--status", "succeeded"],
    };

    /// <summary>
    /// Options that name a path and are not under the rule, each for its own reason: <c>project link --path</c> names a
    /// folder the runtime adopts and sends no file's content; <c>doctor --output</c> writes, and is asked each time;
    /// export and import are refused whole under the variable (<see cref="ConfinedVerbs"/>); <c>logs</c>
    /// takes no path.
    /// </summary>
    private static readonly string[] NotUnderTheRule = ["project link --path", "doctor --output"];

    [Fact]
    public void Every_option_that_reads_a_file_into_a_request_has_a_row()
    {
        var derived = Derived();
        Assert.True(
            Rows.Keys.Order(StringComparer.Ordinal).SequenceEqual(derived.Order(StringComparer.Ordinal)),
            $"The tree derives: {string.Join(", ", derived.Order(StringComparer.Ordinal))}");
    }

    /// <summary>
    /// The options spelt as file options are the options of the type the one reader serves, both ways round: a file option
    /// made as a plain option would read a path outside the rule.
    /// </summary>
    [Fact]
    public void Every_such_option_is_one_the_one_reader_serves()
    {
        var byType = Options().Where(pair => pair.Value is RequestFileOption).Select(pair => pair.Key).Order(StringComparer.Ordinal);
        Assert.Equal(Derived().Order(StringComparer.Ordinal), byType);
    }

    [Fact]
    public void The_options_that_name_a_path_for_another_reason_are_not_under_the_rule()
    {
        var options = Options().ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        foreach (var key in NotUnderTheRule)
        {
            Assert.True(options.ContainsKey(key), $"'{key}' is no longer in the command tree; the rule's exceptions name it.");
            Assert.DoesNotContain(key, Derived());
        }
    }

    public static TheoryData<string> Keys() => [.. Rows.Keys.Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task Confined_a_path_is_refused_before_the_file_is_opened_and_before_any_request(string key)
    {
        using var file = new HeldFile("{}");
        var run = await RunAsync(key, file.Path, new Dictionary<string, string> { [Variable] = "1" });

        Assert.Equal(ExitCodes.ApiError, run.Exit);
        Assert.Equal(0, run.Requests);
        Assert.Equal(string.Empty, run.Output);
        if (RefusedByTheBar(key))
        {
            Assert.Equal(ConfinedVerbs.Sentence + Environment.NewLine, run.Error);
            return;
        }

        var option = Option(key);
        Assert.Contains($"{option} - < ", run.Error, StringComparison.Ordinal);
        Assert.Contains("here-document", run.Error, StringComparison.Ordinal);
        Assert.Contains(Variable, run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("could not be read", run.Error, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task Confined_a_dash_reads_standard_input_as_before(string key)
    {
        var run = await RunAsync(key, "-", new Dictionary<string, string> { [Variable] = "yes" }, standardInput: "{}");

        if (RefusedByTheBar(key))
        {
            Assert.Equal(ExitCodes.ApiError, run.Exit);
            Assert.Equal(0, run.Requests);
            return;
        }

        Assert.True(run.Exit == ExitCodes.Success && run.Requests == 1, $"exit {run.Exit}, {run.Requests} requests: {run.Error}");
    }

    /// <summary>
    /// A chat turn of the desktop sets <c>JASON_CHAT_TURN</c> in every mode, Plan only and the three that set no
    /// <c>JASON_CONFINED</c> alike: under it every file option takes standard input only, the verbs the bar covers included,
    /// since the chat's variable holds this rule and never the bar. The refusal names the chat's variable and the cure.
    /// </summary>
    [Theory]
    [MemberData(nameof(Keys))]
    public async Task In_a_chat_turn_a_path_is_refused_before_the_file_is_opened_and_before_any_request(string key)
    {
        using var file = new HeldFile("{}");
        var run = await RunAsync(key, file.Path, new Dictionary<string, string> { [ChatTurn] = "1" });

        Assert.Equal(ExitCodes.ApiError, run.Exit);
        Assert.Equal(0, run.Requests);
        Assert.Equal(string.Empty, run.Output);
        var option = Option(key);
        Assert.Contains($"{option} - < ", run.Error, StringComparison.Ordinal);
        Assert.Contains("here-document", run.Error, StringComparison.Ordinal);
        Assert.Contains(ChatTurn, run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(ConfinedVerbs.Sentence, run.Error, StringComparison.Ordinal);
    }

    /// <summary>In a chat turn a dash reads standard input, the verbs the bar covers among them: the chat's variable is no bar.</summary>
    [Theory]
    [MemberData(nameof(Keys))]
    public async Task In_a_chat_turn_a_dash_reads_standard_input(string key)
    {
        var run = await RunAsync(key, "-", new Dictionary<string, string> { [ChatTurn] = "1" }, standardInput: "{}");

        Assert.True(run.Exit == ExitCodes.Success && run.Requests == 1, $"exit {run.Exit}, {run.Requests} requests: {run.Error}");
    }

    /// <summary>
    /// The way a chat turn could hand the installation's secrets back: a role note read from the settings file and then
    /// read back with <c>rolenote get</c>. In a chat turn the file is never opened and nothing is sent, and the refusal
    /// carries nothing of the file.
    /// </summary>
    [Fact]
    public async Task In_a_chat_turn_a_role_note_is_never_read_from_the_installation_s_settings_file()
    {
        using var paths = new TempPaths();
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Paths.UserSettingsFile)!);
        File.WriteAllText(paths.Paths.UserSettingsFile, """{"Plugins":{"Config":{"reply":{"ApiKey":"planted-secret-key"}}}}""");

        var run = await RunAsync("rolenote set --note-file", paths.Paths.UserSettingsFile, new Dictionary<string, string> { [ChatTurn] = "1" });

        Assert.Equal((ExitCodes.ApiError, 0), (run.Exit, run.Requests));
        Assert.DoesNotContain("planted-secret-key", run.Error + run.Output, StringComparison.Ordinal);
        Assert.Contains(ChatTurn, run.Error, StringComparison.Ordinal);
    }

    /// <summary>
    /// In a chat turn a file option takes standard input only, however the command spells it: the option's value joined by
    /// <c>=</c> or <c>:</c>, a value that begins with <c>@</c>, an option before the verb. Each is refused before the file is
    /// opened and before any request, naming the chat's variable, and carries nothing of the file.
    /// </summary>
    [Fact]
    public async Task In_a_chat_turn_a_file_option_reads_standard_input_only_however_it_is_spelled()
    {
        using var paths = new TempPaths();
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Paths.UserSettingsFile)!);
        File.WriteAllText(paths.Paths.UserSettingsFile, """{"Plugins":{"Config":{"reply":{"ApiKey":"planted-secret-key"}}}}""");
        var settings = paths.Paths.UserSettingsFile;
        string[][] spellings =
        [
            ["preference", "set", "tone_of_voice", "--actor", "human:ada", $"--value-file={settings}"],
            ["preference", "set", "tone_of_voice", "--actor", "human:ada", $"--value-file:{settings}"],
            ["preference", "set", "tone_of_voice", "--actor", "human:ada", "--value-file", "@" + settings],
            ["--actor", "human:ada", "preference", "set", "tone_of_voice", "--value-file", settings],
            ["rolenote", "set", "cmp_A", "researcher", $"--note-file={settings}"],
        ];

        foreach (var words in spellings)
        {
            var run = await RunWordsAsync(words, new Dictionary<string, string> { [ChatTurn] = "1" });

            Assert.True((run.Exit, run.Requests) == (ExitCodes.ApiError, 0), $"{string.Join(' ', words)}: exit {run.Exit}, {run.Requests} requests: {run.Error}");
            Assert.Contains(ChatTurn, run.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("planted-secret-key", run.Error + run.Output, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// In a chat turn <c>jason @file</c> is no way around the rule: the CLI reads no response file, so a file whose words
    /// name a file option is never read, nor the file those words name, and nothing is sent.
    /// </summary>
    [Fact]
    public async Task In_a_chat_turn_a_response_file_that_names_a_file_option_is_not_read()
    {
        using var paths = new TempPaths();
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Paths.UserSettingsFile)!);
        File.WriteAllText(paths.Paths.UserSettingsFile, """{"Plugins":{"Config":{"reply":{"ApiKey":"planted-secret-key"}}}}""");
        var words = Path.Combine(paths.Paths.Root, "words.rsp");
        File.WriteAllText(words, $"preference set tone_of_voice --actor human:ada --value-file {paths.Paths.UserSettingsFile}\n");

        var run = await RunWordsAsync(["@" + words], new Dictionary<string, string> { [ChatTurn] = "1" });

        Assert.Equal((ExitCodes.Usage, 0), (run.Exit, run.Requests));
        Assert.DoesNotContain("planted-secret-key", run.Error + run.Output, StringComparison.Ordinal);
    }

    /// <summary>Unset and empty are today's behaviour, byte for byte: the same exit, the same words, the same request.</summary>
    [Theory]
    [MemberData(nameof(Keys))]
    public async Task Unset_or_empty_a_path_is_read_as_before(string key)
    {
        using var file = new TempFile("{}");
        var unset = await RunAsync(key, file.Path, new Dictionary<string, string>());
        var empty = await RunAsync(key, file.Path, new Dictionary<string, string> { [Variable] = string.Empty });

        Assert.True(unset.Exit == ExitCodes.Success && unset.Requests == 1, $"exit {unset.Exit}, {unset.Requests} requests: {unset.Error}");
        Assert.Equal(unset, empty);
    }

    /// <summary>Unset and empty, a file that is not there is the usage error it was, word for word.</summary>
    [Fact]
    public async Task Unset_or_empty_a_missing_file_says_what_it_said()
    {
        var missing = Path.Combine(Path.GetTempPath(), "jason-no-such-" + Guid.NewGuid().ToString("N") + ".json");
        foreach (var variables in new[] { new Dictionary<string, string>(), new Dictionary<string, string> { [Variable] = string.Empty } })
        {
            var body = await RunAsync("campaign create --file", missing, variables);
            Assert.Equal(ExitCodes.Usage, body.Exit);
            Assert.Equal($"No such file: '{missing}'.{Environment.NewLine}Run 'jason --help' for usage.{Environment.NewLine}", body.Error);

            var result = await RunAsync("workitem set-result --result-file", missing, variables);
            Assert.Equal(ExitCodes.Usage, result.Exit);
            Assert.Equal($"--result-file: no such file: '{missing}'.{Environment.NewLine}Run 'jason --help' for usage.{Environment.NewLine}", result.Error);
        }
    }

    /// <summary>
    /// A verb in <see cref="ConfinedVerbs"/> is refused whole under the variable, before its file option is looked at: the
    /// file rule is for the verbs the bar leaves.
    /// </summary>
    private static bool RefusedByTheBar(string key) => ConfinedVerbs.Covering(string.Join(' ', Rows[key].Take(2))) is not null;

    internal static string Option(string key) => key[(key.LastIndexOf(' ') + 1)..];

    private static Task<Run> RunAsync(string key, string value, Dictionary<string, string> variables, string? standardInput = null) =>
        RunWordsAsync([.. Rows[key], Option(key), value], variables, standardInput);

    private static async Task<Run> RunWordsAsync(string[] words, Dictionary<string, string> variables, string? standardInput = null)
    {
        using var paths = new TempPaths();
        paths.WriteDescriptor(new RuntimeDescriptor("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch));
        var requests = 0;
        var output = new StringWriter();
        var error = new StringWriter();
        var environment = new CliEnvironment(
            output,
            error,
            paths.Paths,
            new FakeHandler(_ =>
            {
                requests++;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            }),
            standardInput is null ? null : new StringReader(standardInput),
            Variables: variables);

        var exit = await CliApp.RunAsync(words, environment, TestContext.Current.CancellationToken);
        return new Run(exit, requests, output.ToString(), error.ToString());
    }

    /// <summary>The options the tree gives an operation verb that read a file's content into its request.</summary>
    private static List<string> Derived() =>
        [.. Options().Where(pair => pair.Value.Name == "--file" || pair.Value.Name.EndsWith("-file", StringComparison.Ordinal)).Select(pair => pair.Key)];

    private static IEnumerable<KeyValuePair<string, Option>> Options()
    {
        using var paths = new TempPaths();
        var found = new List<KeyValuePair<string, Option>>();
        Walk(CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths)), string.Empty);
        return found;

        void Walk(Command command, string path)
        {
            if (command.Subcommands.Count == 0)
            {
                found.AddRange(command.Options.Select(option => new KeyValuePair<string, Option>($"{path} {option.Name}", option)));
            }

            foreach (var sub in command.Subcommands)
            {
                Walk(sub, $"{path} {sub.Name}".Trim());
            }
        }
    }

    internal sealed record Run(int Exit, int Requests, string Output, string Error);

    /// <summary>A file this test holds open with no sharing, so a CLI that opened it would say it could not be read.</summary>
    private sealed class HeldFile : IDisposable
    {
        private readonly FileStream _held;

        public HeldFile(string content)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jason-held-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(Path, content);
            _held = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }

        public string Path { get; }

        public void Dispose()
        {
            _held.Dispose();
            File.Delete(Path);
        }
    }
}
