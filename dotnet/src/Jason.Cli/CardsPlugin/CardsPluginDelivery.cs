using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Installation;
using Jason.Cli.Process;
using Jason.Cli.Skills;
using Jason.Cli.Status;

namespace Jason.Cli.CardsPlugin;

/// <summary>Which act places Claude Code's plugin: each keeps a rule of its own about a plugin the person took off.</summary>
internal enum CardsPluginAct
{
    /// <summary><c>jason skills install</c>, typed: registers it again where the person took it off, and a refusal fails it.</summary>
    Typed,

    /// <summary>
    /// <c>jason skills update</c>, typed or run by <c>jason update apply</c> and its finish: only where a record says a
    /// deployment placed it, or once where the runtime skills are recorded in Claude Code's root; one taken off stays off.
    /// </summary>
    Update,

    /// <summary><c>jason install</c>: as an update, once per installation, and never a problem.</summary>
    Setup,
}

/// <summary>What became of Claude Code's plugin, in one sentence and one word (<see cref="CardsPluginStates"/>).</summary>
/// <param name="Refused">Whether a line of Claude Code's program ran and failed, the one outcome a typed verb exits 1 on.</param>
internal sealed record CardsPluginOutcome(string State, string Line, bool Refused = false);

/// <summary>
/// Claude Code's plugin jason, placed and registered through Claude Code's own program: the one write Jason makes into a
/// host's configuration, and never by editing its files.
/// </summary>
/// <remarks>
/// <para>
/// Every line of the program is printed in full before it runs, and a dry run prints them and runs none. A program that is
/// not found registers nothing and is said; a line that fails is said with what it answered. Neither undoes the skills,
/// which are deployed before this is reached.
/// </para>
/// <para>
/// One registration an account: the marketplace's name is fixed, so a registration another installation made is taken off
/// and this one put in its place, and the line names the executable the other named. A plugin a person took off with
/// Claude Code's own command is known by Jason's record saying this installation registered it and the program listing
/// none: only <see cref="CardsPluginAct.Typed"/> registers it again.
/// </para>
/// </remarks>
internal static class CardsPluginDelivery
{
    /// <summary>How long one line of the program is given. A set-up run silently must never hang on another program.</summary>
    public static TimeSpan LineTimeout { get; } = TimeSpan.FromSeconds(60);

    /// <summary>The repair every outcome that is not in place names.</summary>
    public const string Repair = "jason skills install";

    public static IReadOnlyList<string> ListLine { get; } = ["plugin", "list", "--json"];

    public static IReadOnlyList<string> InstallLine { get; } = ["plugin", "install", CardsPluginFolder.PluginId, "-s", "user", "--json"];

    public static IReadOnlyList<string> UpdateLine { get; } = ["plugin", "update", CardsPluginFolder.PluginId, "-s", "user", "--json"];

    public static IReadOnlyList<string> EnableLine { get; } = ["plugin", "enable", CardsPluginFolder.PluginId, "--json"];

    public static IReadOnlyList<string> UninstallLine { get; } = ["plugin", "uninstall", CardsPluginFolder.PluginId, "-s", "user", "--json"];

    public static IReadOnlyList<string> RemoveLine { get; } = ["plugin", "marketplace", "remove", CardsPluginFolder.Marketplace, "--json"];

    public static IReadOnlyList<string> AddLine(string folder) => ["plugin", "marketplace", "add", folder, "--json"];

    /// <summary>A line as a person would type it: the program's word, then each word, quoted where it holds a space.</summary>
    public static string Shown(IReadOnlyList<string> line) =>
        string.Join(' ', new[] { ClaudeCodePrograms.Word }.Concat(line).Select(word => word.Contains(' ', StringComparison.Ordinal) || word.Length == 0 ? $"\"{word}\"" : word));

    /// <summary>The two lines that take the registration off by hand, as a person types them.</summary>
    public static string TakeOffByHand => $"{Shown([.. UninstallLine.SkipLast(1)])}, then {Shown([.. RemoveLine.SkipLast(1)])}";

    /// <summary>
    /// The jason a new terminal runs for this one, by its full path: the file the search path finds for the name where it
    /// runs this executable (a wrapper, a package manager's link); else the one the record names where that still runs it,
    /// since a process started by an application has a search path of its own that may not hold a person's wrapper; else
    /// this executable itself. Never a versioned file that a wrapper or a link in front of it names, where one is found.
    /// </summary>
    public static string ExecutableFor(CliEnvironment env, string? searchPath)
    {
        var image = Image(env);
        var found = Executables.OnPath("jason", searchPath ?? env.SearchPath);
        if (found is not null && NewTerminal.Runs(found, image))
        {
            return Path.GetFullPath(found);
        }

        return Recorded(env) is { } recorded && NewTerminal.Runs(recorded, image) ? recorded : Path.GetFullPath(image);
    }

    /// <summary>Whether <paramref name="named"/> is this executable, or a wrapper or a link that runs it.</summary>
    public static bool NamesThis(CliEnvironment env, string named) =>
        HarnessLocators.SamePath.Equals(Path.GetFullPath(named), Path.GetFullPath(Image(env))) || NewTerminal.Runs(named, Image(env));

    private static string Image(CliEnvironment env) =>
        env.InstallPath ?? Environment.ProcessPath ?? throw new InvalidOperationException("This process cannot name its own executable.");

    private static string? Recorded(CliEnvironment env)
    {
        try
        {
            return CardsPluginRecord.Read(env.Paths)?.Executable;
        }
        catch (CardsPluginRecordUnreadable)
        {
            return null;
        }
    }

    /// <summary>
    /// Claude Code's plugin placed and registered by <paramref name="act"/>: the folder written whole naming
    /// <paramref name="executable"/> and this data directory, then Claude Code's own program, each line printed to
    /// <paramref name="said"/> before it runs; with <paramref name="dryRun"/> the lines printed and nothing written or run.
    /// </summary>
    public static async Task<CardsPluginOutcome> PlaceAsync(
        CliEnvironment env,
        CardsPluginAct act,
        string executable,
        string? searchPath,
        bool dryRun,
        TextWriter said,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(said);

        var folder = CardsPluginFolder.Of(env.Paths);
        var dataDirectory = Path.GetFullPath(env.Paths.Root);
        var version = CardsPluginFolder.VersionOf(SkillsSource.BuildVersion(env));

        CardsPluginRecord? record;
        try
        {
            record = CardsPluginRecord.Read(env.Paths);
        }
        catch (CardsPluginRecordUnreadable unreadable)
        {
            return new CardsPluginOutcome(CardsPluginStates.Refused, $"Claude Code's plugin jason was not registered: {unreadable.Message} Run: {Repair}.", Refused: true);
        }

        // One the person took off stays off for every act but the one they type: said without a program run.
        if (act != CardsPluginAct.Typed && record?.State == CardsPluginStates.Off)
        {
            return new CardsPluginOutcome(CardsPluginStates.Off, $"Claude Code's plugin jason was taken off with Claude Code's own command, and stays off: '{Repair}' registers it again.");
        }

        said.WriteLine($"Claude Code's plugin jason: its folder {folder}, written whole, naming {executable} and the data directory {dataDirectory}; then Claude Code's own program, each line before it runs.");
        if (dryRun)
        {
            said.WriteLine($"Would run: {Shown(ListLine)}");
            said.WriteLine($"Would run, where another installation's registration stands: {Shown(UninstallLine)}, then {Shown(RemoveLine)}");
            said.WriteLine($"Would run, where none of this installation's stands: {Shown(AddLine(folder))}, then {Shown(InstallLine)}");
            return new CardsPluginOutcome(string.Empty, "Nothing was written or run.");
        }

        if (env.ClaudeCode is not { } program)
        {
            // Never the machine's own program found for itself: this environment names none, so nothing is registered.
            return new CardsPluginOutcome(CardsPluginStates.NotFound, "This environment runs no program of Claude Code's, so Claude Code's plugin jason was not registered.");
        }

        CardsPluginFolder.Write(folder, executable, dataDirectory, version);
        var (found, notFound) = program.Find(searchPath ?? env.SearchPath);
        if (found is null)
        {
            Record(env, record, CardsPluginStates.NotFound, executable, dataDirectory, version);
            return new CardsPluginOutcome(CardsPluginStates.NotFound, $"{notFound} Claude Code's plugin jason was not registered; its folder is {folder}. Run '{Repair}' once Claude Code is installed.");
        }

        var lines = new Lines(program, found, said, cancellationToken);
        var listed = await lines.ListAsync().ConfigureAwait(false);
        if (listed.Refusal is { } unlisted)
        {
            return Refuse(env, record, executable, dataDirectory, version, unlisted);
        }

        var ours = CardsPluginFolder.PluginOf(folder);
        string state;
        string? tookOverFrom = null;
        string line;
        switch (listed.Jason)
        {
            case { } jason when jason.Folder is null || HarnessLocators.SamePath.Equals(Path.GetFullPath(jason.Folder), Path.GetFullPath(ours)):
                if (!jason.Enabled)
                {
                    if (act != CardsPluginAct.Typed)
                    {
                        Record(env, record, CardsPluginStates.Off, executable, dataDirectory, version);
                        return new CardsPluginOutcome(CardsPluginStates.Off, $"Claude Code's plugin jason is turned off in Claude Code, and stays off: '{Repair}' turns it on again.");
                    }

                    if (await lines.RunAsync(EnableLine).ConfigureAwait(false) is { } unenabled)
                    {
                        return Refuse(env, record, executable, dataDirectory, version, unenabled);
                    }

                    (state, line) = (CardsPluginStates.Registered, $"Claude Code's plugin jason {version} was turned on again in Claude Code.");
                    break;
                }

                if (!string.Equals(jason.Version, version, StringComparison.Ordinal))
                {
                    if (await lines.RunAsync(UpdateLine).ConfigureAwait(false) is { } unupdated)
                    {
                        return Refuse(env, record, executable, dataDirectory, version, unupdated);
                    }

                    (state, line) = (CardsPluginStates.Registered, $"Claude Code's plugin jason was updated from {jason.Version ?? "an unnamed version"} to {version}; a session started from now on loads it.");
                    break;
                }

                (state, line) = (CardsPluginStates.Already, $"Claude Code's plugin jason {version} is registered already, naming this installation.");
                break;

            case { } other:
                // Another installation's registration: one an account, so this one takes its place, and says whose it was.
                tookOverFrom = CardsPluginFolder.ExecutableNamedIn(other.Folder) ?? other.Folder;
                foreach (var takeOff in new[] { UninstallLine, RemoveLine })
                {
                    if (await lines.RunAsync(takeOff).ConfigureAwait(false) is { } untaken)
                    {
                        return Refuse(env, record, executable, dataDirectory, version, untaken);
                    }
                }

                if (await lines.RegisterAsync(folder).ConfigureAwait(false) is { } unregistered)
                {
                    return Refuse(env, record, executable, dataDirectory, version, unregistered);
                }

                (state, line) = (CardsPluginStates.TakenOver, $"Claude Code's plugin jason {version} was registered in the place of another installation's, which named {tookOverFrom}.");
                break;

            default:
                if (record is { Registered: true } && act != CardsPluginAct.Typed)
                {
                    // This installation registered it, and Claude Code lists none now: the person took it off. Left off.
                    Record(env, record, CardsPluginStates.Off, executable, dataDirectory, version);
                    return new CardsPluginOutcome(CardsPluginStates.Off, $"Claude Code's plugin jason was taken off with Claude Code's own command since it was registered, and stays off: '{Repair}' registers it again.");
                }

                // A marketplace this installation added may be left where only the plugin was taken off: taken off first, and a
                // refusal of that is no refusal of the registration, since it is what a marketplace already gone answers.
                if (record is { Registered: true } or { State: CardsPluginStates.Off })
                {
                    _ = await lines.RunAsync(RemoveLine).ConfigureAwait(false);
                }

                if (await lines.RegisterAsync(folder).ConfigureAwait(false) is { } refused)
                {
                    return Refuse(env, record, executable, dataDirectory, version, refused);
                }

                (state, line) = (CardsPluginStates.Registered, $"Claude Code's plugin jason {version} was registered for this account; a session started from now on loads it.");
                break;
        }

        Record(env, record, state, executable, dataDirectory, version, tookOverFrom);
        return new CardsPluginOutcome(state, line);
    }

    private static CardsPluginOutcome Refuse(CliEnvironment env, CardsPluginRecord? record, string executable, string dataDirectory, string version, string why)
    {
        Record(env, record, CardsPluginStates.Refused, executable, dataDirectory, version);
        return new CardsPluginOutcome(CardsPluginStates.Refused, $"Claude Code's plugin jason was not registered: {why} Run: {Repair}.", Refused: true);
    }

    private static void Record(CliEnvironment env, CardsPluginRecord? before, string state, string executable, string dataDirectory, string version, string? tookOverFrom = null)
    {
        // A refusal after a registration of this installation's keeps the word that it was registered: whether the person
        // took it off is read from the program next time, and only a record of a registration can say so.
        var kept = state == CardsPluginStates.Refused && before is { Registered: true } ? before.State : state;
        new CardsPluginRecord(CardsPluginRecord.CurrentVersion, kept, executable, dataDirectory, version, (env.Clock ?? TimeProvider.System).GetUtcNow(), tookOverFrom)
            .Write(env.Paths);
    }

    /// <summary>What <c>claude plugin list --json</c> said of the plugin, or why it could not be read.</summary>
    internal sealed record Listing(Listed? Jason, string? Refusal);

    /// <summary>The plugin as the program lists it: whether it is on, the folder it loads from, and its version.</summary>
    internal sealed record Listed(bool Enabled, string? Folder, string? Version);

    /// <summary>The program's lines, each printed in full before it runs and judged by its exit and its one JSON line.</summary>
    internal sealed class Lines(IClaudeCodeProgram program, ClaudeCodeFound found, TextWriter said, CancellationToken cancellationToken)
    {
        private bool _named;

        public async Task<Listing> ListAsync()
        {
            var (result, refusal) = await StartAsync(ListLine).ConfigureAwait(false);
            if (refusal is not null)
            {
                return new Listing(null, refusal);
            }

            var parsed = Parse(result!.StandardOutput);
            return parsed.Read
                ? new Listing(parsed.Jason, null)
                : new Listing(null, $"'{Shown(ListLine)}' answered with nothing Jason could read as a list of plugins.");
        }

        /// <summary>The marketplace added, then the plugin installed from it at user scope; the first refusal, or null.</summary>
        public async Task<string?> RegisterAsync(string folder) =>
            await RunAsync(AddLine(folder)).ConfigureAwait(false) ?? await RunAsync(InstallLine).ConfigureAwait(false);

        /// <summary>One line run; null where it succeeded, else why not.</summary>
        public async Task<string?> RunAsync(IReadOnlyList<string> line)
        {
            var (result, refusal) = await StartAsync(line).ConfigureAwait(false);
            if (refusal is not null)
            {
                return refusal;
            }

            return Outcome(result!.StandardOutput) is { } outcome && !string.Equals(outcome, "ok", StringComparison.Ordinal)
                ? $"'{Shown(line)}' answered {outcome}{Detail(result)}."
                : null;
        }

        private async Task<(ProgramResult? Result, string? Refusal)> StartAsync(IReadOnlyList<string> line)
        {
            if (!_named)
            {
                said.WriteLine($"Claude Code's program: {found.File}");
                _named = true;
            }

            said.WriteLine($"Running: {Shown(line)}");
            var result = await program.RunAsync(found, line, LineTimeout, cancellationToken).ConfigureAwait(false);
            return result switch
            {
                { NotStarted: true } => (null, $"'{Shown(line)}' could not be started: {result.StandardError.Trim()}"),
                { TimedOut: true } => (null, $"'{Shown(line)}' did not end within {LineTimeout.TotalSeconds:0} seconds and was stopped."),
                { ExitCode: not 0 } => (null, $"'{Shown(line)}' exited {result.ExitCode}{Detail(result)}."),
                _ => (result, null),
            };
        }

        private static string Detail(ProgramResult result)
        {
            var text = Outcome(result.StandardOutput, member: "message") ?? result.StandardError.Trim();
            return text.Length == 0 ? string.Empty : $": {Shortened(text)}";
        }

        private static string Shortened(string text)
        {
            var one = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return one.Length <= 300 ? one : one[..300] + "...";
        }
    }

    /// <summary>A member of the one JSON line a <c>--json</c> run prints last, or null where there is none.</summary>
    private static string? Outcome(string output, string member = "outcome")
    {
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Reverse())
        {
            try
            {
                return JsonNode.Parse(line) is JsonObject answer && answer[member] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
            }
            catch (JsonException)
            {
                // Not the JSON line; the one before it may be.
            }
        }

        return null;
    }

    /// <summary>
    /// The plugin in what the program lists, by its id: every object holding an <c>id</c> is a plugin, wherever the list
    /// nests it. A user-scope one is taken before one of another scope.
    /// </summary>
    private static (bool Read, Listed? Jason) Parse(string output)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(output);
        }
        catch (JsonException)
        {
            var last = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
            try
            {
                root = last is null ? null : JsonNode.Parse(last);
            }
            catch (JsonException)
            {
                return (false, null);
            }
        }

        if (root is not (JsonArray or JsonObject))
        {
            return (false, null);
        }

        var plugins = new List<JsonObject>();
        Collect(root, plugins);
        var jason = plugins
            .Where(plugin => string.Equals(Text(plugin, "id"), CardsPluginFolder.PluginId, StringComparison.Ordinal))
            .OrderBy(plugin => string.Equals(Text(plugin, "scope"), "user", StringComparison.Ordinal) ? 0 : 1)
            .FirstOrDefault();
        return (true, jason is null
            ? null
            : new Listed(jason["enabled"] is not JsonValue enabled || !enabled.TryGetValue<bool>(out var on) || on, Text(jason, "readFromFolder"), Text(jason, "version")));
    }

    private static void Collect(JsonNode? node, List<JsonObject> plugins)
    {
        switch (node)
        {
            case JsonObject plugin when plugin["id"] is JsonValue:
                plugins.Add(plugin);
                break;
            case JsonObject other:
                foreach (var (_, child) in other)
                {
                    Collect(child, plugins);
                }

                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    Collect(child, plugins);
                }

                break;
        }
    }

    private static string? Text(JsonObject node, string member) =>
        node[member] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
