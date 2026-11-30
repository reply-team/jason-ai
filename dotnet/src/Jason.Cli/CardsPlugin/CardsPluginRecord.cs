using System.Text.Json;
using System.Text.Json.Serialization;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;

namespace Jason.Cli.CardsPlugin;

/// <summary>
/// Jason's own record of Claude Code's plugin jason: what <c>jason status</c>, an update, a rollback and
/// <c>jason uninstall</c> read, and never a file of Claude Code's. It lives in the plugin's folder beside the marketplace
/// (<see cref="CardsPluginFolder.RecordName"/>), the one file a placement never writes over and a rollback keeps where it
/// holds the person's word that the plugin is off.
/// </summary>
/// <remarks>
/// It holds two facts apart. <see cref="Registered"/> is whether Claude Code holds a registration this installation made:
/// raised where a registration naming this installation's folder is made or seen, and lowered only where a read of the
/// program shows it gone or another's, or by this installation's own take-off. <see cref="State"/> is what the last
/// deployment came to. A deployment that does not find the program, or that the program refuses, changes the second and
/// never the first: one fact must not erase the other.
/// </remarks>
/// <param name="State">What the last deployment came to (<see cref="CardsPluginStates"/>).</param>
/// <param name="Registered">Whether Claude Code holds a registration this installation made, as last known.</param>
/// <param name="EverRegistered">
/// Whether a registration this installation made was ever made or seen: never lowered, so an uninstall that cannot ask the
/// program names the lines that take one off unless this record shows there never was one.
/// </param>
/// <param name="Executable">The jason the folder names, by the full path a new terminal runs.</param>
/// <param name="DataDir">The data directory it names.</param>
/// <param name="PluginVersion">The version the folder was written at, this Jason's.</param>
/// <param name="At">When.</param>
/// <param name="TakenOver">
/// The registration of another installation this one took the place of, while this installation's stands; else null.
/// </param>
/// <param name="Unconfirmed">
/// Whether the last deployment handed its registering lines to the program, every one answered ok, and the list read
/// after them did not show the registration: Claude Code may hold it, so a later list that shows none is read as a
/// take-off, never as a registration still to make.
/// </param>
internal sealed record CardsPluginRecord(
    int Version,
    string State,
    bool Registered,
    bool EverRegistered,
    string Executable,
    string DataDir,
    string PluginVersion,
    DateTimeOffset At,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CardsPluginTakenOver? TakenOver = null,
    bool Unconfirmed = false)
{
    public const int CurrentVersion = 2;

    /// <summary>
    /// Whether the word stands that the plugin is off: Claude Code no longer listed what this installation registered (taken
    /// off there, or replaced by another installation and removed with it), or listed it turned off. Nothing but a typed
    /// <c>jason skills install</c> goes against it.
    /// </summary>
    [JsonIgnore]
    public bool Off => State == CardsPluginStates.Off;

    public static string PathOf(JasonPaths paths) => Path.Combine(CardsPluginFolder.Of(paths), CardsPluginFolder.RecordName);

    /// <summary>The record, or null where no deployment left one.</summary>
    /// <exception cref="CardsPluginRecordUnreadable">There is one and it cannot be read.</exception>
    public static CardsPluginRecord? Read(JasonPaths paths)
    {
        var path = PathOf(paths);
        if (!File.Exists(path))
        {
            return null;
        }

        Stored? stored;
        try
        {
            stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(path), JasonJson.Options);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            throw new CardsPluginRecordUnreadable(path, unread.Message, unread);
        }

        if (stored is not { State.Length: > 0, Executable.Length: > 0, DataDir.Length: > 0 })
        {
            throw new CardsPluginRecordUnreadable(path, "it is not a record of Claude Code's plugin.");
        }

        if (stored.Version > CurrentVersion)
        {
            throw new CardsPluginRecordUnreadable(path, $"it is version {stored.Version} and this build reads up to {CurrentVersion}.");
        }

        // The first record, which a build of this release's branch wrote before the two facts were kept apart, said the
        // registration in its one word.
        var registered = stored.Registered ?? stored.State is CardsPluginStates.Registered or CardsPluginStates.Already or CardsPluginStates.TakenOver;
        return new CardsPluginRecord(CurrentVersion, stored.State, registered, stored.EverRegistered ?? registered, stored.Executable, stored.DataDir, stored.PluginVersion ?? string.Empty, stored.At, stored.TakenOver, stored.Unconfirmed ?? false);
    }

    public void Write(JasonPaths paths)
    {
        var path = PathOf(paths);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, JasonJson.Options));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The record as it is stored, every member optional, so a record of the first shape is read too.</summary>
    private sealed record Stored(int Version, string State, bool? Registered, bool? EverRegistered, string Executable, string DataDir, string? PluginVersion, DateTimeOffset At, CardsPluginTakenOver? TakenOver, bool? Unconfirmed);
}

/// <summary>Another installation's registration, as its own <c>installation.json</c> or its marketplace named it.</summary>
/// <param name="Executable">The jason it named, where its folder could be read.</param>
/// <param name="DataDir">The data directory it named, where its folder could be read.</param>
/// <param name="Folder">The folder Claude Code read it from, or the one its marketplace named.</param>
internal sealed record CardsPluginTakenOver(string? Executable, string? DataDir, string? Folder)
{
    /// <summary>Whose it was, in the words a line uses: its executable and data directory, else its folder.</summary>
    public string Named() =>
        Executable is { } executable
            ? DataDir is { } data ? $"{executable}, with the data directory {data}" : executable
            : Folder is { } folder ? $"the folder {folder}" : "a folder Claude Code could not read";
}

/// <summary>There is a record of Claude Code's plugin and it cannot be read: never taken for none.</summary>
internal sealed class CardsPluginRecordUnreadable(string path, string reason, Exception? cause = null)
    : Exception($"The record of Claude Code's plugin at {path} could not be read: {reason}", cause);

/// <summary>
/// What became of Claude Code's plugin: the words <c>jason install</c>'s <c>claude_code_plugin</c> member takes, and the
/// record's.
/// </summary>
internal static class CardsPluginStates
{
    /// <summary>Registered by this run.</summary>
    public const string Registered = "registered";

    /// <summary>Registered already, naming this installation.</summary>
    public const string Already = "already";

    /// <summary>Registered by this run in the place of another installation's.</summary>
    public const string TakenOver = "taken_over";

    /// <summary>Taken off or turned off in Claude Code since this installation registered it, and left off.</summary>
    public const string Off = "off";

    /// <summary>Claude Code's program was not found, so nothing was registered.</summary>
    public const string NotFound = "not_found";

    /// <summary>The data directory holds no installation yet, so nothing was placed.</summary>
    public const string NoInstallation = "no_installation";

    /// <summary>
    /// No jason a new terminal runs could be named for it: this one runs from no installed file (the muxer, a build's own
    /// launcher), or the only name is a copy kept for one version. Nothing was placed.
    /// </summary>
    public const string NotNamed = "not_named";

    /// <summary>A chat turn's or a launched run's: nothing was registered or taken off.</summary>
    public const string StoodDown = "stood_down";

    /// <summary>A line of Claude Code's program failed, or the delivery itself refused, saying why.</summary>
    public const string Refused = "refused";
}
