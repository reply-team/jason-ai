using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Installation;
using Jason.Cli.Process;
using Jason.Cli.Skills;
using Jason.Cli.Status;
using Jason.Cli.Update;
using Jason.Contracts.Discovery;

namespace Jason.Cli.CardsPlugin;

/// <summary>Which act places Claude Code's plugin: each keeps a rule of its own about a plugin the person took off.</summary>
internal enum CardsPluginAct
{
    /// <summary><c>jason skills install</c>, typed: registers it again where the person took it off, and a refusal fails it.</summary>
    Typed,

    /// <summary>
    /// <c>jason skills update</c>, typed or run by <c>jason update apply</c> and its finish: only where this installation's
    /// record of the plugin exists, or once where that run redeployed the runtime skills into Claude Code's root for this
    /// installation; one taken off stays off.
    /// </summary>
    Update,

    /// <summary><c>jason install</c>: as an update, once per installation, and never a problem.</summary>
    Setup,
}

/// <summary>What became of Claude Code's plugin, in one sentence and one word (<see cref="CardsPluginStates"/>).</summary>
/// <param name="Refused">Whether the delivery was refused, the one outcome a typed verb exits 1 on.</param>
internal sealed record CardsPluginOutcome(string State, string Line, bool Refused = false);

/// <summary>
/// Claude Code's plugin jason, placed and registered through Claude Code's own program: the one write Jason makes into a
/// host's configuration, and never by editing its files.
/// </summary>
/// <remarks>
/// <para>
/// Every line of the program is printed in full before it runs, and a dry run prints them and runs none. A program that is
/// not found registers nothing and is said; a line that fails is said with what it answered. Neither undoes the skills,
/// which are deployed before this is reached. A chat turn's run and a launched run register nothing and take nothing off.
/// </para>
/// <para>
/// One registration an account: the marketplace's name is fixed. Ownership is by the folder, the data directory's: a
/// registration Claude Code lists reading from this installation's folder is this installation's; one reading from another
/// folder, or from none Claude Code could read, is another's, and a placement takes its place and says whose it was. What
/// the program answers is held to the shapes its real program was seen to answer in, and anything else is a refusal.
/// </para>
/// </remarks>
internal static class CardsPluginDelivery
{
    /// <summary>How long one line of the program is given. A set-up run silently must never hang on another program.</summary>
    public static TimeSpan LineTimeout { get; } = TimeSpan.FromSeconds(60);

    /// <summary>The repair every outcome that is not in place names.</summary>
    public const string Repair = "jason skills install";

    public static IReadOnlyList<string> ListLine { get; } = ["plugin", "list", "--json"];

    public static IReadOnlyList<string> MarketplaceListLine { get; } = ["plugin", "marketplace", "list", "--json"];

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
    /// The jason a new terminal runs for this one, by its full path, or null with the reason none can be named. This one is
    /// the installed image (<see cref="SelfExecutable.InstalledImage"/>), never the process's own path, which under
    /// <c>dotnet</c> is the muxer. The file the search path finds for the name where it runs that image (a wrapper, a package
    /// manager's link); else the one the record names where that still runs it, since a process started by an application has
    /// a search path of its own that may not hold a person's wrapper; else the image itself, unless it is a copy kept for one
    /// version (an AppImage's under the data directory), which the next version's start replaces.
    /// </summary>
    public static (string? Executable, string? Why) ExecutableFor(CliEnvironment env, string? searchPath)
    {
        if (Image(env) is not { } installed)
        {
            return (null, "this jason runs from no installed file (a build started through dotnet, or a build's own launcher), so there is no jason a new terminal runs to name");
        }

        var image = Path.GetFullPath(installed);
        var found = Executables.OnPath("jason", searchPath ?? env.SearchPath);
        if (found is not null && NewTerminal.Runs(found, image))
        {
            return (Path.GetFullPath(found), null);
        }

        if (Recorded(env) is { } recorded && NewTerminal.Runs(recorded, image))
        {
            return (recorded, null);
        }

        return PerVersionCopy(env, image)
            ? (null, $"a new terminal does not find this jason, and the only name it has is {image}, a copy kept for one version that the next version's start replaces")
            : (image, null);
    }

    /// <summary>Whether <paramref name="named"/> is this installed jason, or a wrapper or a link that runs it.</summary>
    public static bool NamesThis(CliEnvironment env, string named) =>
        Image(env) is { } image
        && (HarnessLocators.SamePath.Equals(Path.GetFullPath(named), Path.GetFullPath(image)) || NewTerminal.Runs(named, image));

    /// <summary>Whether <paramref name="executable"/> is a copy kept for one version: an AppImage's, under the data directory.</summary>
    public static bool PerVersionCopy(CliEnvironment env, string executable) =>
        HarnessLocators.SamePath.Equals(AppImageCopy.BundlesOf(executable), Path.GetFullPath(AppImageCopy.BundlesUnder(env.Paths.Root)));

    /// <summary>
    /// Whether a path is one the plugin's buttons refuse to start a program from or hand a child: a network share. The hooks
    /// module holds a path to the session system's own absolute form, a drive letter on Windows and one root elsewhere.
    /// </summary>
    public static bool OnShare(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal);

    /// <summary>
    /// Why this run stands down, or null: a chat turn's (<c>JASON_CHAT_TURN</c>) or a launched run's (<c>JASON_ATTEMPT_ID</c>)
    /// never changes Claude Code's configuration, as the server lists no tool and the hooks module registers none there.
    /// </summary>
    public static string? StandsDown(CliEnvironment env) =>
        env.ChatTurn() ? "this runs in a chat turn (JASON_CHAT_TURN)"
        : env.AttemptFromEnvironment() is { Length: > 0 } ? "this runs inside a launched run (JASON_ATTEMPT_ID)"
        : null;

    /// <summary>
    /// Whether this installation is the account's own: its data directory is the one the account's home names when
    /// <c>JASON_DATA_DIR</c> names none, <c>~/.jason</c>. The harness roots an update redeploys are the account's, and only
    /// the account's own installation is taken for the one they were deployed for.
    /// </summary>
    public static bool AccountsOwn(CliEnvironment env) =>
        Same(env.Paths.Root, Path.Combine(env.Setup?.Home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), JasonPaths.DefaultFolder));

    private static string? Image(CliEnvironment env) => env.InstallPath ?? SelfExecutable.InstalledImage;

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

    /// <summary>The sentence an update and status say where Claude Code no longer lists what this installation registered.</summary>
    public static string NoLongerListed =>
        $"Claude Code no longer lists the plugin this installation registered (taken off there, or replaced by another installation and removed with it), so it stays off: '{Repair}' registers it again.";

    /// <summary>The sentence an update and status say where the plugin this installation registered is turned off in Claude Code.</summary>
    public static string TurnedOff =>
        $"Claude Code's plugin jason is turned off in Claude Code, and stays off: '{Repair}' turns it on again.";

    /// <summary>
    /// Claude Code's plugin placed and registered by <paramref name="act"/>: the folder brought to what this executable
    /// carries, naming the jason a new terminal runs (<paramref name="executable"/> where the set-up names it) and this data
    /// directory, then Claude Code's own program, each line printed to <paramref name="said"/> before it runs; with
    /// <paramref name="dryRun"/> the lines printed and nothing written or run.
    /// </summary>
    public static async Task<CardsPluginOutcome> PlaceAsync(
        CliEnvironment env,
        CardsPluginAct act,
        string? executable,
        string? searchPath,
        bool dryRun,
        TextWriter said,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(said);

        if (StandsDown(env) is { } why)
        {
            return new CardsPluginOutcome(CardsPluginStates.StoodDown, $"Claude Code's plugin jason was neither registered nor taken off: {why}, which never changes Claude Code's configuration. The skills are deployed as ever.");
        }

        var folder = CardsPluginFolder.Of(env.Paths);
        var dataDirectory = Path.GetFullPath(env.Paths.Root);
        if (OnShare(dataDirectory))
        {
            return new CardsPluginOutcome(CardsPluginStates.Refused, $"Claude Code's plugin jason was not registered: the data directory {dataDirectory} is on a network share, and the plugin's buttons never start a program from one or hand it to one, so a press would do nothing. A data directory on a drive of this machine takes it.", Refused: true);
        }

        var version = CardsPluginFolder.VersionOf(SkillsSource.BuildVersion(env));

        CardsPluginRecord? record;
        try
        {
            record = CardsPluginRecord.Read(env.Paths);
        }
        catch (CardsPluginRecordUnreadable unreadable) when (act == CardsPluginAct.Typed)
        {
            // The typed act reads the program for itself and writes a new record: an unreadable one never stands in its way.
            said.WriteLine($"{unreadable.Message} A new one is written from what Claude Code's program lists.");
            record = null;
        }
        catch (CardsPluginRecordUnreadable unreadable)
        {
            return new CardsPluginOutcome(CardsPluginStates.Refused, $"Claude Code's plugin jason was not registered: {unreadable.Message} Run: {Repair}.", Refused: true);
        }

        // One the person took off stays off for every act but the one they type: said without a program run.
        if (act != CardsPluginAct.Typed && record is { Off: true })
        {
            return new CardsPluginOutcome(CardsPluginStates.Off, record.Registered ? TurnedOff : NoLongerListed);
        }

        string? named = executable;
        if (named is null)
        {
            var (found, notNamed) = ExecutableFor(env, null);
            if (found is null)
            {
                return new CardsPluginOutcome(CardsPluginStates.NotNamed, $"Claude Code's plugin jason was not registered: {notNamed}.");
            }

            named = found;
        }
        else if (PerVersionCopy(env, named))
        {
            return new CardsPluginOutcome(CardsPluginStates.NotNamed, $"Claude Code's plugin jason was not registered: a new terminal does not find this jason, and the only name it has is {named}, a copy kept for one version that the next version's start replaces.");
        }

        if (OnShare(named))
        {
            return new CardsPluginOutcome(CardsPluginStates.Refused, $"Claude Code's plugin jason was not registered: {named} is on a network share, and the plugin's buttons never start a program from one, so a press would do nothing.", Refused: true);
        }

        if (Directory.Exists(folder) && !CardsPluginFolder.IsJasons(folder))
        {
            return new CardsPluginOutcome(CardsPluginStates.Refused, $"Claude Code's plugin jason was not registered: {folder} holds neither the marketplace file of {CardsPluginFolder.Marketplace} nor Jason's record, so it is not Jason's and nothing was written into it. Move it out of the data directory, then run: {Repair}.", Refused: true);
        }

        said.WriteLine($"Claude Code's plugin jason: its folder {folder}, brought to this build's files, naming {named} and the data directory {dataDirectory}; then Claude Code's own program, each line before it runs.");
        if (dryRun)
        {
            said.WriteLine($"Would run: {Shown(ListLine)}");
            said.WriteLine($"Would run, where none stands: {Shown(AddLine(folder))}, then {Shown(InstallLine)}, then {Shown(ListLine)} to read it back");
            said.WriteLine($"Would run, where another installation's stands: {Shown(UninstallLine)}, then {Shown(AddLine(folder))}, then {Shown(InstallLine)}, then {Shown(ListLine)}");
            said.WriteLine($"Would run, where this installation's stands turned off or at another version: {Shown(EnableLine)} or {Shown(UpdateLine)}, then {Shown(ListLine)}");
            return new CardsPluginOutcome(string.Empty, "Nothing was written or run.");
        }

        if (env.ClaudeCode is not { } program)
        {
            // Never the machine's own program found for itself: this environment names none, so nothing is registered.
            return new CardsPluginOutcome(CardsPluginStates.NotFound, "This environment runs no program of Claude Code's, so Claude Code's plugin jason was not registered.");
        }

        CardsPluginFolder.Write(folder, named, dataDirectory, version);

        // Whose registration this one took the place of is kept while this installation's own stands.
        var standing = record is { Registered: true } ? record.TakenOver : null;
        var keep = new Keeping(env, named, dataDirectory, version, record?.EverRegistered ?? false);
        var (claude, notFound) = program.Find(searchPath ?? env.SearchPath);
        if (claude is null)
        {
            // Not found lowers nothing: a registration this installation made before still stands as far as anything here knows.
            keep.Write(CardsPluginStates.NotFound, record?.Registered ?? false, standing);
            return new CardsPluginOutcome(CardsPluginStates.NotFound, $"{notFound} Claude Code's plugin jason was not registered; its folder is {folder}. Run '{Repair}' once Claude Code is installed.");
        }

        var lines = new Lines(program, claude, said, cancellationToken);
        var listed = await lines.ListAsync().ConfigureAwait(false);
        if (listed.Refusal is { } unlisted)
        {
            return keep.Refuse(unlisted, record?.Registered ?? false, standing);
        }

        var ours = CardsPluginFolder.PluginOf(folder);
        switch (listed.Jason)
        {
            case { Folder: { } from } jason when Same(from, ours):
            {
                // This installation's: seen, so registered stays raised whatever comes of the lines below.
                var ran = false;
                if (!jason.Enabled)
                {
                    if (act != CardsPluginAct.Typed)
                    {
                        keep.Write(CardsPluginStates.Off, registered: true, standing);
                        return new CardsPluginOutcome(CardsPluginStates.Off, TurnedOff);
                    }

                    if (await lines.RunAsync(EnableLine).ConfigureAwait(false) is { } unenabled)
                    {
                        return keep.Refuse(unenabled, registered: true, standing);
                    }

                    ran = true;
                }

                if (!string.Equals(jason.Version, version, StringComparison.Ordinal))
                {
                    if (await lines.RunAsync(UpdateLine).ConfigureAwait(false) is { } unupdated)
                    {
                        return keep.Refuse(unupdated, registered: true, standing);
                    }

                    ran = true;
                }

                if (!ran)
                {
                    keep.Write(CardsPluginStates.Already, registered: true, standing);
                    return new CardsPluginOutcome(CardsPluginStates.Already, $"Claude Code's plugin jason {version} is registered already, naming this installation.");
                }

                if (await lines.ReadBackAsync(ours, version).ConfigureAwait(false) is { } unread)
                {
                    return keep.Refuse(unread, registered: true, standing);
                }

                keep.Write(CardsPluginStates.Registered, registered: true, standing);
                return new CardsPluginOutcome(
                    CardsPluginStates.Registered,
                    jason.Enabled
                        ? $"Claude Code's plugin jason was updated from {jason.Version ?? "an unnamed version"} to {version}; a session started from now on loads it."
                        : $"Claude Code's plugin jason {version} was turned on again in Claude Code.");
            }

            case { } other:
            {
                // Another installation's, or one whose folder Claude Code could not read, which is never taken for this
                // installation's: one an account, so this one takes its place, and says whose it was. Its marketplace is
                // pointed at this folder by the add, as the program does; no marketplace of another's is removed.
                var whose = other.Folder is { } otherFolder
                    ? CardsPluginFolder.InstallationNamedIn(otherFolder)
                    : new CardsPluginTakenOver(null, null, await lines.MarketplaceFolderAsync().ConfigureAwait(false));
                if (await lines.RunAsync(UninstallLine).ConfigureAwait(false) is { } untaken)
                {
                    return keep.Refuse(untaken, registered: false, null);
                }

                if ((await lines.RegisterAsync(folder).ConfigureAwait(false) ?? await lines.ReadBackAsync(ours, version).ConfigureAwait(false)) is { } unregistered)
                {
                    return keep.Refuse(unregistered, registered: false, null);
                }

                keep.Write(CardsPluginStates.TakenOver, registered: true, whose);
                return new CardsPluginOutcome(CardsPluginStates.TakenOver, $"Claude Code's plugin jason {version} was registered in the place of another installation's registration, which named {whose.Named()}.");
            }

            default:
            {
                if (record is { Registered: true } && act != CardsPluginAct.Typed)
                {
                    // What this installation registered is gone from the list: never overruled, and never said to be the person's.
                    keep.Write(CardsPluginStates.Off, registered: false, null);
                    return new CardsPluginOutcome(CardsPluginStates.Off, NoLongerListed);
                }

                // A marketplace of the name left standing is pointed at this folder by the add itself, as the program does.
                if ((await lines.RegisterAsync(folder).ConfigureAwait(false) ?? await lines.ReadBackAsync(ours, version).ConfigureAwait(false)) is { } refused)
                {
                    return keep.Refuse(refused, registered: false, null);
                }

                keep.Write(CardsPluginStates.Registered, registered: true, null);
                return new CardsPluginOutcome(CardsPluginStates.Registered, $"Claude Code's plugin jason {version} was registered for this account; a session started from now on loads it.");
            }
        }
    }

    /// <summary>Whether two folders are one, as this system compares paths.</summary>
    internal static bool Same(string folder, string other) =>
        HarnessLocators.SamePath.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)));

    /// <summary>What a placement writes into the record: the last outcome, and whether this installation's registration stands.</summary>
    private sealed class Keeping(CliEnvironment env, string executable, string dataDirectory, string version, bool ever)
    {
        public void Write(string state, bool registered, CardsPluginTakenOver? takenOver) =>
            new CardsPluginRecord(CardsPluginRecord.CurrentVersion, state, registered, ever || registered, executable, dataDirectory, version, (env.Clock ?? TimeProvider.System).GetUtcNow(), registered ? takenOver : null)
                .Write(env.Paths);

        public CardsPluginOutcome Refuse(string why, bool registered, CardsPluginTakenOver? takenOver)
        {
            Write(CardsPluginStates.Refused, registered, takenOver);
            return new CardsPluginOutcome(CardsPluginStates.Refused, $"Claude Code's plugin jason was not registered: {why} Run: {Repair}.", Refused: true);
        }
    }

    /// <summary>What <c>claude plugin list --json</c> said of the plugin, or why it could not be read.</summary>
    internal sealed record Listing(Listed? Jason, string? Refusal);

    /// <summary>
    /// The plugin as the program lists it: whether it is on, the folder it loads from (null where Claude Code names none,
    /// as it names none for a marketplace whose folder it could not load), and its version.
    /// </summary>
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

            return ParseList(result!.StandardOutput) is { } parsed
                ? new Listing(parsed.Jason, null)
                : new Listing(null, $"'{Shown(ListLine)}' answered with no list of plugins in the shape Claude Code's program prints one, so it was read as neither there nor gone.");
        }

        /// <summary>
        /// The folder the marketplace of the fixed name reads, as <c>claude plugin marketplace list --json</c> names it; null
        /// where it lists none of that name, and <paramref name="unreadable"/> where its answer could not be read.
        /// </summary>
        public async Task<string?> MarketplaceFolderAsync(Action<string>? unreadable = null)
        {
            var (result, refusal) = await StartAsync(MarketplaceListLine).ConfigureAwait(false);
            if (refusal is null && ParseMarketplaces(result!.StandardOutput) is { } marketplaces)
            {
                return marketplaces.GetValueOrDefault(CardsPluginFolder.Marketplace);
            }

            unreadable?.Invoke(refusal ?? $"'{Shown(MarketplaceListLine)}' answered with no list of marketplaces in the shape Claude Code's program prints one.");
            return null;
        }

        /// <summary>
        /// Whether the marketplace list could be read, and the folder it names for the fixed name: what decides whether a
        /// marketplace is this installation's to remove.
        /// </summary>
        public async Task<(bool Read, string? Folder, string? Refusal)> MarketplaceAsync()
        {
            string? why = null;
            var folder = await MarketplaceFolderAsync(reason => why = reason).ConfigureAwait(false);
            return (why is null, folder, why);
        }

        /// <summary>The marketplace added (or pointed at this folder), then the plugin installed from it at user scope.</summary>
        public async Task<string?> RegisterAsync(string folder) =>
            await RunAsync(AddLine(folder)).ConfigureAwait(false) ?? await RunAsync(InstallLine).ConfigureAwait(false);

        /// <summary>
        /// The list read again after the registering lines: null where it names this installation's folder, on, at
        /// <paramref name="version"/>; else why not. A line that exited 0 is not yet a registration.
        /// </summary>
        public async Task<string?> ReadBackAsync(string ours, string version)
        {
            var listing = await ListAsync().ConfigureAwait(false);
            if (listing.Refusal is { } refusal)
            {
                return refusal;
            }

            if (listing.Jason is not { } jason)
            {
                return $"read back after its lines, '{Shown(ListLine)}' lists no plugin jason.";
            }

            return jason is { Folder: { } from, Enabled: true } && Same(from, ours) && string.Equals(jason.Version, version, StringComparison.Ordinal)
                ? null
                : $"read back after its lines, '{Shown(ListLine)}' lists the plugin jason {(jason.Enabled ? "on" : "off")}, at {jason.Version ?? "no version"}, reading from {jason.Folder ?? "no folder"}, not this installation's {ours} at {version}.";
        }

        /// <summary>One line run; null where it succeeded, else why not.</summary>
        public async Task<string?> RunAsync(IReadOnlyList<string> line)
        {
            var (result, refusal) = await StartAsync(line).ConfigureAwait(false);
            if (refusal is not null)
            {
                return refusal;
            }

            // A line that exits 0 answers one JSON line whose outcome is "ok"; anything else is not taken for success.
            return Member(result!.StandardOutput, "outcome") switch
            {
                "ok" => null,
                { } outcome => $"'{Shown(line)}' answered {outcome}{Detail(result)}.",
                null => $"'{Shown(line)}' exited 0 with no JSON line saying its outcome{Detail(result)}.",
            };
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
            var text = Member(result.StandardOutput, "message") ?? result.StandardError.Trim();
            return text.Length == 0 ? string.Empty : $": {Shortened(text)}";
        }

        private static string Shortened(string text)
        {
            var one = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return one.Length <= 300 ? one : one[..300] + "...";
        }
    }

    /// <summary>A member of the one JSON line a <c>--json</c> run prints last, or null where there is none.</summary>
    private static string? Member(string output, string member)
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
    /// What <c>claude plugin list --json</c> printed, held to the shape the real program prints: one JSON array, every
    /// element an object with a string <c>id</c>, a string <c>scope</c> and a boolean <c>enabled</c>. Anything else is no
    /// list, never an empty one. The plugin is the element whose id is this one's at user scope.
    /// </summary>
    internal static ListedPlugins? ParseList(string output)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(output);
        }
        catch (JsonException)
        {
            return null;
        }

        if (root is not JsonArray plugins || plugins.Any(plugin => plugin is not JsonObject { } entry || Text(entry, "id") is null || Text(entry, "scope") is null || entry["enabled"] is not JsonValue enabled || !enabled.TryGetValue<bool>(out _)))
        {
            return null;
        }

        var jason = plugins.OfType<JsonObject>()
            .FirstOrDefault(plugin => string.Equals(Text(plugin, "id"), CardsPluginFolder.PluginId, StringComparison.Ordinal) && string.Equals(Text(plugin, "scope"), "user", StringComparison.Ordinal));
        return new ListedPlugins(jason is null ? null : new Listed(jason["enabled"]!.GetValue<bool>(), Text(jason, "readFromFolder"), Text(jason, "version")));
    }

    /// <summary>A list of plugins read in the program's shape, and the plugin in it, where it is there.</summary>
    internal sealed record ListedPlugins(Listed? Jason);

    /// <summary>
    /// What <c>claude plugin marketplace list --json</c> printed, held to its shape: one JSON array of objects, each with a
    /// string <c>name</c>; the folder each names, by its <c>path</c>. Null where it is not that shape.
    /// </summary>
    internal static IReadOnlyDictionary<string, string?>? ParseMarketplaces(string output)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(output);
        }
        catch (JsonException)
        {
            return null;
        }

        if (root is not JsonArray marketplaces || marketplaces.Any(entry => entry is not JsonObject { } market || Text(market, "name") is null))
        {
            return null;
        }

        var named = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var market in marketplaces.OfType<JsonObject>())
        {
            named[Text(market, "name")!] = Text(market, "path");
        }

        return named;
    }

    private static string? Text(JsonObject node, string member) =>
        node[member] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
