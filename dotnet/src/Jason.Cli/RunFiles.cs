using Jason.Contracts.Discovery;
using Jason.Contracts.Harness;
using Jason.Contracts.Ids;

namespace Jason.Cli;

/// <summary>
/// Which file a <see cref="RequestFileOption"/> reads into a request inside a run, where the environment names an attempt
/// (<c>JASON_ATTEMPT_ID</c>): the attempt's own work directory and a person's own files as ever, and never a file under
/// one of the data directory's own entries (<see cref="JasonPaths.OwnEntries"/>) but that work directory; on Windows,
/// none on a share, by a device path or from a named stream either. Standard input is never judged here. Outside a run
/// nothing changes.
/// </summary>
/// <remarks>
/// <para>
/// A file is judged by more than how it is spelled: full, as the platform compares names, with every link on the way
/// followed one at a time — and on Windows each step is held to the same rule before it is followed, so a
/// link that leads to a share is refused without the share being reached.
/// </para>
/// <para>
/// The attempt's own work directory is the one <c>work/&lt;work item&gt;/&lt;attempt&gt;</c> that the run's variables
/// name by a work item's id and an attempt's id, and only while it stays where that is: variables that are not such ids,
/// or that name any other folder, make none the attempt's own.
/// </para>
/// <para>
/// A higher bar, not a boundary, as the runtime's refusal of a run is.
/// </para>
/// </remarks>
internal static class RunFiles
{
    /// <summary>How many links a path is followed through before it is judged as it was reached.</summary>
    private const int MaxLinks = 40;

    /// <summary>The public-id prefixes of a work item and an attempt, the two ids the run's variables name.</summary>
    private const string WorkItemPrefix = "wi";

    private const string AttemptPrefix = "att";

    /// <summary>
    /// The sentence that refuses <paramref name="path"/> for <paramref name="option"/>, or null where it may be read: always
    /// outside a run.
    /// </summary>
    public static string? Refusal(CliEnvironment env, string option, string path)
    {
        ArgumentNullException.ThrowIfNull(env);
        if (env.AttemptFromEnvironment() is not { Length: > 0 } attempt)
        {
            return null;
        }

        return Readable(env, attempt, path) ? null : Sentence(option);
    }

    /// <summary>
    /// The sentence that refuses <paramref name="path"/> as the file <paramref name="option"/> writes, by the same rule as a
    /// file read into a request, or null where it may be written: always outside a run.
    /// </summary>
    public static string? WriteRefusal(CliEnvironment env, string option, string path)
    {
        ArgumentNullException.ThrowIfNull(env);
        if (env.AttemptFromEnvironment() is not { Length: > 0 } attempt || Readable(env, attempt, path))
        {
            return null;
        }

        return $"{option} was not written: inside a run (JASON_ATTEMPT_ID names an attempt) this CLI writes no bundle under the data directory's own entries but in the attempt's own work directory"
            + (OperatingSystem.IsWindows() ? ", and none on a share, by a device path or to a named stream." : ".");
    }

    /// <summary>What a refused file option is told, on standard error: the option and the rule, nothing of the file.</summary>
    public static string Sentence(string option) =>
        $"{option} was not read: inside a run (JASON_ATTEMPT_ID names an attempt) this CLI reads no file under the data directory's own entries into a request but those in the attempt's own work directory"
        + (OperatingSystem.IsWindows() ? ", and none on a share, by a device path or from a named stream." : ".");

    private static bool Readable(CliEnvironment env, string attempt, string path)
    {
        string? file;
        try
        {
            file = Lead(path);
        }
        catch (Exception unread) when (unread is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path no file can be opened by: the reader says so in its own words.
            return true;
        }

        if (file is null)
        {
            return false;
        }

        if (Own(env, attempt) is { } own && FolderPaths.Inside(file, own))
        {
            return true;
        }

        return !JasonPaths.OwnEntries.Any(entry => Under(file, FolderPaths.Real(Path.Combine(env.Paths.Root, entry))));
    }

    /// <summary>The attempt's own work directory, where it leads, or null where the variables name none under the work folder.</summary>
    private static string? Own(CliEnvironment env, string attempt)
    {
        if (env.WorkItemFromEnvironment() is not { } workItem
            || !PublicId.IsWellFormed(WorkItemPrefix, workItem)
            || !PublicId.IsWellFormed(AttemptPrefix, attempt))
        {
            return null;
        }

        var work = FolderPaths.Normal(env.Paths.WorkDirectory);
        var own = FolderPaths.Normal(env.Paths.AttemptWorkDirectory(workItem, attempt));
        if (Path.GetDirectoryName(Path.GetDirectoryName(own)) is not { } twoUp || !FolderPaths.Same(twoUp, work))
        {
            return null;
        }

        var real = FolderPaths.Real(own);
        return FolderPaths.Inside(real, FolderPaths.Real(work)) ? real : null;
    }

    private static bool Under(string path, string place) => FolderPaths.Same(path, place) || FolderPaths.Inside(path, place);

    /// <summary>Where a path leads, each link followed one at a time, or null where it, or a step of the way, is never read inside a run.</summary>
    private static string? Lead(string path)
    {
        if (Elsewhere(path))
        {
            return null;
        }

        var at = FolderPaths.Normal(path);
        for (var hops = 0; hops < MaxLinks; hops++)
        {
            if (Elsewhere(at))
            {
                return null;
            }

            if (Followed(at) is not { } further)
            {
                return at;
            }

            at = further;
        }

        return at;
    }

    /// <summary>
    /// The path with its first part that is a link replaced by what that link names, one step and not reached, or null
    /// where no part of it is a link, or a part cannot be read.
    /// </summary>
    private static string? Followed(string path)
    {
        var top = Path.GetPathRoot(path) ?? string.Empty;
        var parts = path[top.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var at = top;
        for (var part = 0; part < parts.Length; part++)
        {
            at = Path.Combine(at, parts[part]);
            string? target;
            try
            {
                target = new DirectoryInfo(at).LinkTarget;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return null;
            }

            if (target is null)
            {
                continue;
            }

            var named = FolderPaths.Undevice(target);
            var leads = Path.IsPathRooted(named) ? named : Path.Combine(Path.GetDirectoryName(at) ?? top, named);
            return Elsewhere(leads) ? leads : FolderPaths.Normal(Path.Combine([leads, .. parts[(part + 1)..]]));
        }

        return null;
    }

    /// <summary>
    /// On Windows, whether a path is one never read inside a run, whatever it names: a device path, a share — spelled as
    /// one, reached from a folder on one, or on a drive the system maps to one — or a named stream. Decided from the
    /// spelling and the drive's kind alone; nothing is reached to decide it. Elsewhere, never.
    /// </summary>
    private static bool Elsewhere(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        if (!string.Equals(FolderPaths.Undevice(path), path, StringComparison.Ordinal) || Share(path))
        {
            return true;
        }

        var drive = path.Length >= 2 && path[1] == ':' && char.IsAsciiLetter(path[0]);
        if (path.AsSpan(drive ? 2 : 0).Contains(':'))
        {
            return true;
        }

        var full = Path.GetFullPath(path);
        if (!string.Equals(FolderPaths.Undevice(full), full, StringComparison.Ordinal) || Share(full))
        {
            return true;
        }

        try
        {
            return Path.GetPathRoot(full) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool Share(string path) => path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]);

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
}
