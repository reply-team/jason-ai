using System.Text.Json;
using System.Text.Json.Serialization;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;

namespace Jason.Cli.CardsPlugin;

/// <summary>
/// Jason's own record of what a deployment did with Claude Code's plugin jason: what <c>jason status</c>, an update and
/// <c>jason uninstall</c> read, and never a file of Claude Code's. It lives in the plugin's folder beside the marketplace
/// (<see cref="CardsPluginFolder.RecordName"/>), the one file a rewrite of the folder keeps.
/// </summary>
/// <param name="State">What became of the plugin at the last deployment (<see cref="CardsPluginStates"/>).</param>
/// <param name="Executable">The jason the registration names, by the full path a new terminal runs.</param>
/// <param name="DataDir">The data directory it names.</param>
/// <param name="PluginVersion">The version the plugin was placed at, this Jason's.</param>
/// <param name="At">When.</param>
/// <param name="TookOverFrom">The executable another installation's registration named where this one took its place; else null.</param>
internal sealed record CardsPluginRecord(
    int Version,
    string State,
    string Executable,
    string DataDir,
    string PluginVersion,
    DateTimeOffset At,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TookOverFrom = null)
{
    public const int CurrentVersion = 1;

    /// <summary>Whether the record says Claude Code holds a registration this installation made.</summary>
    public bool Registered => State is CardsPluginStates.Registered or CardsPluginStates.Already or CardsPluginStates.TakenOver;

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

        try
        {
            var record = JsonSerializer.Deserialize<CardsPluginRecord>(File.ReadAllText(path), JasonJson.Options);
            return record is { State.Length: > 0, Executable.Length: > 0, DataDir.Length: > 0 }
                ? record
                : throw new CardsPluginRecordUnreadable(path, "it is not a record of Claude Code's plugin.");
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            throw new CardsPluginRecordUnreadable(path, unread.Message, unread);
        }
    }

    public void Write(JasonPaths paths)
    {
        var path = PathOf(paths);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, JasonJson.Options));
        File.Move(temporary, path, overwrite: true);
    }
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

    /// <summary>Taken off with Claude Code's own command, and left off.</summary>
    public const string Off = "off";

    /// <summary>Claude Code's program was not found, so nothing was registered.</summary>
    public const string NotFound = "not_found";

    /// <summary>The data directory holds no installation yet, so nothing was placed.</summary>
    public const string NoInstallation = "no_installation";

    /// <summary>A line of Claude Code's program ran and failed.</summary>
    public const string Refused = "refused";
}
