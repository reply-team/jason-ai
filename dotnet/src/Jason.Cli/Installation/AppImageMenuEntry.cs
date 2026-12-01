using Jason.Cli.Process;
using Jason.Cli.Uninstall;

namespace Jason.Cli.Installation;

/// <summary>
/// An AppImage's menu entry, in the account's <c>applications</c> folder under <see cref="Name"/>: as the install line
/// writes it (<c>install/install.sh</c>, <c>install_appimage</c>), as the move writes it from the entry the file carries,
/// and as <c>jason install</c> brings an earlier one of Jason's to. It is hidden once the file is gone (<c>TryExec</c>),
/// declares the desktop's link scheme (<c>MimeType=x-scheme-handler/jason-desktop;</c>), starts the file with
/// <c>--</c> before the address (<c>Exec=&lt;path&gt; -- %U</c>), so the system hands Jason Desktop its links, and names
/// the window it opens (<c>StartupWMClass</c>), so a dock shows that window under the entry's icon.
/// </summary>
/// <remarks>
/// The path is written bare wherever nothing in it needs quoting: xdg-open outside GNOME and KDE takes the first word of
/// <c>Exec</c> as the program, quotes and all, and never starts a quoted one. A path that holds a space or another of the
/// Desktop Entry Specification's reserved characters is quoted as the specification reads it
/// (<see cref="DesktopRemoval.DesktopEntryArgument"/>), which GLib's launchers start and xdg-open's generic mode does not.
/// After the entry is written, <c>update-desktop-database</c> writes the folder's cache, without which GIO finds no program
/// for the scheme there.
/// </remarks>
public static class AppImageMenuEntry
{
    /// <summary>The entry's file name.</summary>
    public const string Name = DesktopRemoval.MenuEntryName;

    /// <summary>The type the entry declares, the desktop's link scheme.</summary>
    public const string Type = "x-scheme-handler/jason-desktop";

    /// <summary>
    /// The name Jason Desktop's window carries on Linux, its Wayland app id and X11 class: desktop/package.json's
    /// <c>desktopName</c> without <c>.desktop</c>, which Electron names the window by. An entry written before the window
    /// had that name says <c>Jason</c>.
    /// </summary>
    public const string WindowName = "jason-desktop-app";

    /// <summary>The program that writes an <c>applications</c> folder's cache.</summary>
    public const string CacheTool = "update-desktop-database";

    /// <summary>How writing an <c>applications</c> folder's cache again went.</summary>
    public enum CacheRefresh
    {
        Written,
        Failed,
        NotHere,
    }

    /// <summary>The characters the Desktop Entry Specification reserves in <c>Exec</c>, and a per-cent, which starts a field code.</summary>
    private const string Reserved = "\"'\\><~|&;$*?#()`%";

    /// <summary>
    /// The entry made from another one's text, the entry the file carries or one written earlier, for <paramref name="file"/>:
    /// every group kept as it is but <c>[Desktop Entry]</c>, where <c>TryExec</c> and <c>MimeType</c> come first after the
    /// group's name, <c>Exec</c> is put in the form above, and <c>StartupWMClass</c> is <see cref="WindowName"/>: in its own
    /// place where the entry has one, else after <c>MimeType</c>.
    /// </summary>
    public static string Form(string text, string file)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(file);
        var entry = new List<string>();
        var inEntry = false;
        var named = false;
        var nameAt = -1;
        foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.StartsWith('['))
            {
                inEntry = line == "[Desktop Entry]";
                entry.Add(line);
                if (inEntry)
                {
                    entry.Add($"TryExec={DesktopRemoval.DesktopEntryString(file)}");
                    entry.Add($"MimeType={Type};");
                    nameAt = entry.Count;
                }
            }
            else if (inEntry && (line.StartsWith("TryExec=", StringComparison.Ordinal) || line.StartsWith("MimeType=", StringComparison.Ordinal)))
            {
                continue;
            }
            else if (inEntry && line.StartsWith("StartupWMClass=", StringComparison.Ordinal))
            {
                if (!named)
                {
                    entry.Add($"StartupWMClass={WindowName}");
                    named = true;
                }
            }
            else
            {
                entry.Add(inEntry && line.StartsWith("Exec=", StringComparison.Ordinal) ? $"Exec={Argument(file)} -- %U" : line);
            }
        }

        if (nameAt >= 0 && !named)
        {
            entry.Insert(nameAt, $"StartupWMClass={WindowName}");
        }

        while (entry.Count > 0 && entry[^1].Length == 0)
        {
            entry.RemoveAt(entry.Count - 1);
        }

        return string.Join('\n', entry) + "\n";
    }

    /// <summary>The path as <c>Exec</c>'s first argument: bare where nothing in it needs quoting, else quoted as the specification reads it.</summary>
    public static string Argument(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Length > 0 && path.All(character => character > ' ' && character != '\u007f' && !Reserved.Contains(character, StringComparison.Ordinal))
            ? path
            : DesktopRemoval.DesktopEntryArgument(path);
    }

    /// <summary>
    /// Whether an entry is the one Jason wrote for <paramref name="file"/>, as the install line and the move write it: it is
    /// hidden once that file is gone, or it starts that file.
    /// </summary>
    public static bool Starts(string text, string file)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(file);
        return (DesktopRemoval.DesktopEntryValue(text, "TryExec") is { } tried && DesktopRemoval.SamePath(tried, file))
            || (DesktopRemoval.DesktopEntryProgram(text) is { } starts && DesktopRemoval.SamePath(starts, file));
    }

    /// <summary>
    /// <c>jason install</c> from an AppImage's copy: the entry Jason wrote for <paramref name="file"/> brought to the form
    /// above where it differs, and the folder's cache written again. An entry that is not there, or not Jason's for that
    /// file, is left as it is. Null where nothing was to do; else what was done, or why not: where only the window's name
    /// differed, the entry took its links already, and the words say it now names the window.
    /// </summary>
    public static async Task<(bool Changed, string Said)?> BringUpToDateAsync(CliEnvironment env, string applications, string file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        var menu = Path.Combine(applications, Name);
        if (!File.Exists(menu) || CommandFiles.ReadSmall(menu) is not { } text || !Starts(text, file))
        {
            return null;
        }

        var current = Form(text, file);
        if (string.Equals(current, text, StringComparison.Ordinal))
        {
            return null;
        }

        var staged = menu + ".jason-new";
        try
        {
            File.WriteAllText(staged, current);
            File.Move(staged, menu, overwrite: true);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            TryDelete(staged);
            return (false, $"Jason Desktop's menu entry {menu} could not be brought up to date ({refused.Message}), so the system may not hand it its links.");
        }

        var cache = await RefreshCacheAsync(env, applications, cancellationToken).ConfigureAwait(false);
        var done = string.Equals(WithoutWindowName(current), WithoutWindowName(text), StringComparison.Ordinal)
            ? $"Jason Desktop's menu entry {menu} now names Jason Desktop's window, so the dock shows it under Jason's icon"
            : $"Brought Jason Desktop's menu entry {menu} up to date, so the system hands it its links";
        return (true, $"{done}{cache switch
        {
            CacheRefresh.Written => string.Empty,
            CacheRefresh.Failed => $"; {CacheTool} failed to write the folder's cache, so GNOME may not find it until something does",
            _ => $"; {CacheTool} is not here to write the folder's cache, so GNOME may not find it until something does",
        }}.");
    }

    /// <summary>
    /// The folder's cache written again by <c>update-desktop-database</c>, found on the search path: written where it ran and
    /// ended 0, failed where it ran otherwise, not here where nothing could run it. Bounded: a tool that hangs is a step
    /// that says so, never one that holds the rest.
    /// </summary>
    public static async Task<CacheRefresh> RefreshCacheAsync(CliEnvironment env, string applications, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        if (env.Programs is not { } programs
            || ProgramRunners.FullPathOf(CacheTool, env.SearchPath ?? Environment.GetEnvironmentVariable("PATH"), null) is not { } tool)
        {
            return CacheRefresh.NotHere;
        }

        var result = await programs.RunAsync(tool, [applications], null, TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
        return result is { NotStarted: false, TimedOut: false, ExitCode: 0 } ? CacheRefresh.Written : CacheRefresh.Failed;
    }

    private static string WithoutWindowName(string text) =>
        string.Join('\n', text.Split('\n').Where(line => !line.StartsWith("StartupWMClass=", StringComparison.Ordinal)));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception unremoved) when (unremoved is IOException or UnauthorizedAccessException)
        {
            // Left beside the entry, where it changes nothing a launcher reads.
        }
    }
}
