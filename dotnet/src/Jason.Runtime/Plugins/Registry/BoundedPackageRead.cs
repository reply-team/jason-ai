using System.Globalization;
using Jason.Contracts.Plugins;

namespace Jason.Runtime.Plugins.Registry;

/// <summary>A folder <c>plugin.validate</c> will not read on: an entry in it is a link, or no file or folder at all.</summary>
public sealed class PackageEntryRefusedException(string message) : Exception(message);

/// <summary>
/// The read <c>plugin.validate</c> makes of a folder a request named: the package's files, walked without following a
/// link, and its <c>plugin.yaml</c>, read up to a size. A reload reads the plugins directory, which the runtime keeps;
/// a validation reads a folder anyone who may ask named, so nothing in it leads the walk elsewhere and nothing in it
/// holds the request for longer than a package's size allows.
/// </summary>
/// <remarks>
/// <para>
/// The walk enters one folder at a time and never descends into a link, a junction or another reparse point: each is
/// refused where it is met, <c>plugin.yaml</c> included, so a folder that leads back into itself or out of the package
/// is never followed. A name that starts with a dot is outside the package, as the digest has it, so it is neither
/// counted nor entered, and a link there is never followed. The files and the folders are counted as the walk meets
/// them, and the walk stops at the first past <see cref="PackageDigest.MaxFiles"/> of either, or at the first byte past
/// <see cref="PackageDigest.MaxBytes"/>, as a reload refuses such a package, before any file is opened.
/// </para>
/// <para>
/// A file is opened only where it holds bytes, and read only up to the length the walk saw: a pipe or a socket, which
/// reports none, is never opened and never waited on, and a file that grows while it is read is refused rather than
/// read on. Where the system cannot say what is no regular file (a pipe on Linux or macOS), that is how it is kept
/// from holding the request. A hard link is a file of its own to every system, and is read as one.
/// </para>
/// <para>A refusal names the entry by its path inside the folder, never by the folder's own path or where a link leads.</para>
/// </remarks>
public static class BoundedPackageRead
{
    /// <summary>
    /// The package's files under <paramref name="root"/>, as the digest takes them: each a forward-slashed relative path,
    /// its length, and its bytes, read only when asked for.
    /// </summary>
    /// <exception cref="PackageEntryRefusedException">An entry is a link, or neither a file nor a folder.</exception>
    /// <exception cref="PackageTooLargeException">The package holds more files, folders or bytes than a plugin may.</exception>
    public static IReadOnlyList<PackageFile> Files(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false,
            MatchType = MatchType.Win32,
        };

        var files = new List<PackageFile>();
        var folders = 0;
        var bytes = 0L;
        var waiting = new Stack<(DirectoryInfo Folder, string Relative)>();
        waiting.Push((new DirectoryInfo(root), string.Empty));
        while (waiting.TryPop(out var current))
        {
            foreach (var entry in current.Folder.EnumerateFileSystemInfos("*", options))
            {
                if (entry.Name.StartsWith('.'))
                {
                    continue;
                }

                var relative = current.Relative.Length == 0 ? entry.Name : current.Relative + "/" + entry.Name;
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
                {
                    throw new PackageEntryRefusedException(
                        $"'{relative}' is a link, a junction or another reparse point, and a validation reads a package without following one.");
                }

                switch (entry)
                {
                    case DirectoryInfo folder:
                        if (++folders > PackageDigest.MaxFiles)
                        {
                            throw new PackageTooLargeException(string.Create(
                                CultureInfo.InvariantCulture,
                                $"A plugin package holds at most {PackageDigest.MaxFiles} folders; this one holds more."));
                        }

                        waiting.Push((folder, relative));
                        break;
                    case FileInfo file when !file.Attributes.HasFlag(FileAttributes.Device):
                        bytes += file.Length;
                        if (files.Count == PackageDigest.MaxFiles)
                        {
                            throw new PackageTooLargeException(string.Create(
                                CultureInfo.InvariantCulture,
                                $"A plugin package holds at most {PackageDigest.MaxFiles} files; this one holds more."));
                        }

                        if (bytes > PackageDigest.MaxBytes)
                        {
                            throw new PackageTooLargeException(string.Create(
                                CultureInfo.InvariantCulture,
                                $"A plugin package holds at most {PackageDigest.MaxBytes} bytes; this one holds more."));
                        }

                        var full = file.FullName;
                        var length = file.Length;
                        files.Add(new PackageFile(relative, length, () => new MemoryStream(Bytes(full, relative, length), writable: false)));
                        break;
                    default:
                        throw new PackageEntryRefusedException($"'{relative}' is neither a file nor a folder.");
                }
            }
        }

        return files;
    }

    /// <summary>
    /// The text of the package's <c>plugin.yaml</c>, from the files <see cref="Files"/> walked: refused by its size before a
    /// byte is read where it is over <paramref name="limit"/>.
    /// </summary>
    /// <exception cref="PackageTooLargeException">It holds more than <paramref name="limit"/> bytes.</exception>
    /// <exception cref="PackageEntryRefusedException">The walk found no such file: it was a link, a folder, or went away.</exception>
    public static string Manifest(IReadOnlyList<PackageFile> files, string name, long limit)
    {
        ArgumentNullException.ThrowIfNull(files);
        var manifest = files.FirstOrDefault(file => string.Equals(file.Path, name, StringComparison.Ordinal))
            ?? files.FirstOrDefault(file => !OperatingSystem.IsLinux() && string.Equals(file.Path, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new PackageEntryRefusedException($"'{name}' is no file of the package.");
        if (manifest.Length > limit)
        {
            throw new PackageTooLargeException(string.Create(
                CultureInfo.InvariantCulture,
                $"A plugin's {name} holds at most {limit} bytes; this one holds {manifest.Length}."));
        }

        using var stream = manifest.Open();
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// A file's bytes, exactly as many as the walk saw: none opened where it saw none, refused where it has become a link
    /// or holds another number of bytes by the time it is read.
    /// </summary>
    private static byte[] Bytes(string full, string relative, long length)
    {
        if (length == 0)
        {
            return [];
        }

        var now = new FileInfo(full);
        if (!now.Exists || now.Attributes.HasFlag(FileAttributes.ReparsePoint) || now.LinkTarget is not null || now.Length != length)
        {
            throw new PackageEntryRefusedException($"'{relative}' changed while the package was read.");
        }

        using var stream = new FileStream(full, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.ReadWrite | FileShare.Delete,
        });
        var bytes = new byte[length];
        var read = 0;
        while (read < bytes.Length)
        {
            var got = stream.Read(bytes, read, bytes.Length - read);
            if (got == 0)
            {
                throw new PackageEntryRefusedException($"'{relative}' changed while the package was read.");
            }

            read += got;
        }

        if (stream.Read(new byte[1], 0, 1) != 0)
        {
            throw new PackageEntryRefusedException($"'{relative}' changed while the package was read.");
        }

        return bytes;
    }
}
