using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Jason.Contracts.Feedback;
using Jason.Runtime.Domain;

namespace Jason.Runtime.Feedback;

/// <summary>A file that goes with an item: its absolute path, its base name and its size when the runtime read it.</summary>
internal sealed record FeedbackFile(string Path, string Name, long Size);

/// <summary>
/// The files a person names for an item, read as the file system describes them and never opened: the runtime neither
/// reads, copies nor masks what a file holds, and the plugin's tooling opens it at its path when it sends it. A refusal
/// names the rule a file broke and its base name, never the folder it is in.
/// </summary>
internal static class FeedbackFiles
{
    /// <summary>The files a preview names, each read once; what is wrong with any of them goes into <paramref name="errors"/>.</summary>
    public static IReadOnlyList<FeedbackFile> Read(IReadOnlyList<string?>? paths, ValidationErrors errors)
    {
        if (paths is null || paths.Count == 0)
        {
            return [];
        }

        if (paths.Count > FeedbackContract.MaxFiles)
        {
            errors.Add("files", "too_many", string.Create(CultureInfo.InvariantCulture, $"an item carries at most {FeedbackContract.MaxFiles} files, and {paths.Count} were named."));
            return [];
        }

        var files = new List<FeedbackFile>();
        var seen = new Dictionary<string, int>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        for (var index = 0; index < paths.Count; index++)
        {
            var field = string.Create(CultureInfo.InvariantCulture, $"files[{index}]");
            var path = paths[index];
            if (string.IsNullOrWhiteSpace(path))
            {
                errors.Add(field, "required", field + " names no file.");
                continue;
            }

            var name = Path.GetFileName(path);
            if (!Path.IsPathFullyQualified(path))
            {
                errors.Add(field, "not_absolute", $"{field} {Said(name)} is not an absolute path, and a file is taken by its absolute path alone.");
                continue;
            }

            // No file system holds a NUL in a name, and GetFullPath throws on one.
            if (path.Contains('\0', StringComparison.Ordinal))
            {
                errors.Add(field, "not_found", $"{field} {Said(name)} is not there, or this account cannot see it.");
                continue;
            }

            var full = Path.GetFullPath(path);
            if (seen.TryGetValue(full, out var first))
            {
                errors.Add(field, "duplicate", string.Create(CultureInfo.InvariantCulture, $"{field} {Said(name)} names the file files[{first}] names."));
                continue;
            }

            seen[full] = index;
            var (state, size) = Look(path);
            switch (state)
            {
                case FileState.Missing:
                    errors.Add(field, "not_found", $"{field} {Said(name)} is not there, or this account cannot see it.");
                    break;
                case FileState.NotAFile:
                    errors.Add(field, "not_a_file", $"{field} {Said(name)} is a folder, not a file.");
                    break;
                case FileState.File when size < 1:
                    errors.Add(field, "empty", $"{field} {Said(name)} has nothing to send: it is empty, or is not a regular file (a device, a pipe or a socket). A file goes with 1 byte at least.");
                    break;
                case FileState.File when size > FeedbackContract.MaxFileBytes:
                    errors.Add(field, "too_large", string.Create(CultureInfo.InvariantCulture, $"{field} {Said(name)} is {size} bytes, and a file goes with 25 MB ({FeedbackContract.MaxFileBytes} bytes) at most."));
                    break;
                default:
                    files.Add(new FeedbackFile(path, name, size));
                    break;
            }
        }

        return files;
    }

    /// <summary>The first file that is no longer what the preview read — gone, no longer a file, or of another size — or null.</summary>
    public static FeedbackFile? Changed(IReadOnlyList<FeedbackFile> files) =>
        files.FirstOrDefault(file => Look(file.Path) is not (FileState.File, var size) || size != file.Size);

    /// <summary>
    /// The key a provider makes one request by: the SHA-256 of what goes, the kind, the title and the description, each
    /// on a line of its own, in lowercase hex. Neither the kind nor the title holds a line break, so no two items share one.
    /// </summary>
    public static string Key(string kind, string title, string description) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(kind + "\n" + title + "\n" + description)));

    /// <summary>
    /// What the file system says of a path, without opening it: a file and its size, following a link to what it names; a
    /// folder, or a link to one; or nothing this account can see. A device, a pipe or a socket says a size of 0 and nothing
    /// else that tells it from an empty file, short of opening it, so it is refused with the empty one.
    /// </summary>
    private static (FileState State, long Size) Look(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                return (FileState.NotAFile, 0);
            }

            // A link describes itself, its own few bytes, so it is read through to the file it names, which is what goes.
            var info = new FileInfo(path);
            if (info.LinkTarget is not null)
            {
                if (info.ResolveLinkTarget(returnFinalTarget: true) is not FileInfo target)
                {
                    return (FileState.Missing, 0);
                }

                info = target;
            }

            return info.Exists ? (FileState.File, info.Length) : (FileState.Missing, 0);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (FileState.Missing, 0);
        }
    }

    private static string Said(string name) => name.Length == 0 ? "(no file name)" : "'" + name + "'";

    private enum FileState
    {
        Missing,
        NotAFile,
        File,
    }
}
