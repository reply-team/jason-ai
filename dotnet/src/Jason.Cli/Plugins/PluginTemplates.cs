using Jason.Cli.Files;
using System.Text;

namespace Jason.Cli.Plugins;

/// <summary>A skeleton refused before anything was written: the folder is there already, or another got there first.</summary>
public sealed class PluginTemplateException(string message) : Exception(message);

/// <summary>
/// The skeletons <c>jason plugin new</c> writes, one per kind of plugin, carried by this executable (<c>Plugins/Templates/</c>
/// of the tree it was built from). Each is a whole package: <c>plugin.yaml</c>, <c>main.js</c>, any module, a README and a
/// changelog, every one of them naming the package by the placeholder id <c>yourname-&lt;kind&gt;</c>, which a skeleton
/// written for an id carries in its place. Each passes the checks a reload makes, which a test holds it to through the
/// runtime's own <c>plugin.validate</c>; its handler's vendor calls are placeholders for the author's own.
/// </summary>
public static class PluginTemplates
{
    /// <summary>The code of the refusal <c>plugin new</c> prints when the folder is there already.</summary>
    public const string FolderExists = "plugin_folder_exists";

    /// <summary>The prefix every embedded file of a skeleton is named under, before its kind.</summary>
    internal const string ResourcePrefix = "Jason.Cli.PluginTemplates/";

    /// <summary>The kind <c>plugin new</c> writes when none is named.</summary>
    public const string DefaultKind = "provider";

    /// <summary>The kinds a skeleton is carried for, in order: each a kind a manifest declares.</summary>
    public static IReadOnlyList<string> Kinds { get; } =
        [.. Carried().Keys.Select(path => path[..path.IndexOf('/', StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>The id a skeleton of <paramref name="kind"/> names itself by until it is written for an id of its own.</summary>
    public static string Placeholder(string kind) => "yourname-" + kind;

    /// <summary>
    /// The files of the skeleton of <paramref name="kind"/> written for <paramref name="id"/>, by their paths in the package
    /// with forward slashes, in order.
    /// </summary>
    public static IReadOnlyList<(string Path, string Text)> Files(string kind, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var prefix = kind + "/";
        var placeholder = Placeholder(kind);
        return
        [
            .. Carried()
                .Where(file => file.Key.StartsWith(prefix, StringComparison.Ordinal))
                .Select(file => (file.Key[prefix.Length..], file.Value.Replace(placeholder, id, StringComparison.Ordinal))),
        ];
    }

    /// <summary>
    /// Writes the skeleton of <paramref name="kind"/> for <paramref name="id"/> as the new folder <paramref name="folder"/>,
    /// whole or not at all: the files go into a staging folder beside it, whose name starts with a dot so no reload reads it,
    /// which is then moved into place in one rename. A folder already there is refused before anything is written, and
    /// so is one made there meanwhile, when the rename finds it; nothing that was there is ever touched.
    /// </summary>
    /// <returns>The paths written, in the package, with forward slashes.</returns>
    /// <exception cref="PluginTemplateException">The folder is there already.</exception>
    public static IReadOnlyList<string> Write(string folder, string kind, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var files = Files(kind, id);
        if (files.Count == 0)
        {
            throw new ArgumentException($"No skeleton is carried for the kind '{kind}'.", nameof(kind));
        }

        if (There(folder))
        {
            throw new PluginTemplateException($"{folder} is there already; plugin new writes only a new folder and changes nothing in one.");
        }

        var parent = Path.GetDirectoryName(Path.GetFullPath(folder))!;
        Directory.CreateDirectory(parent);
        var staging = Path.Combine(parent, $".staging-{id}-{Guid.NewGuid():N}");
        try
        {
            foreach (var (path, text) in files)
            {
                var file = Path.Combine(staging, path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text, new UTF8Encoding(false));
            }

            try
            {
                Directory.Move(staging, folder);
            }
            catch (IOException) when (There(folder))
            {
                throw new PluginTemplateException($"{folder} is there already; plugin new writes only a new folder and changes nothing in one.");
            }
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                DirectoryTrees.Delete(staging);
            }
        }

        return [.. files.Select(file => file.Path)];
    }

    /// <summary>
    /// Whether anything stands at <paramref name="path"/>: a folder, a file, or a link, its target there or not. On Linux
    /// and macOS a link whose target is gone is neither a folder nor a file to the system's own checks, and a move onto it
    /// fails all the same.
    /// </summary>
    private static bool There(string path) =>
        Directory.Exists(path) || File.Exists(path) || new FileInfo(path).LinkTarget is not null;

    /// <summary>Every embedded file of every skeleton, by its kind and its path in the package with forward slashes.</summary>
    private static SortedDictionary<string, string> Carried()
    {
        var assembly = typeof(PluginTemplates).Assembly;
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream, new UTF8Encoding(false));
            files[name[ResourcePrefix.Length..]] = reader.ReadToEnd();
        }

        return files;
    }
}
