using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Discovery;

namespace Jason.Cli.CardsPlugin;

/// <summary>
/// The folder Claude Code's plugin jason is placed in, under the data directory: a local marketplace of a fixed name holding
/// the one plugin, brought at every deployment to what this executable carries.
/// </summary>
/// <remarks>
/// <para>
/// <c>&lt;data&gt;/claude-code/</c> is the marketplace (its <c>.claude-plugin/marketplace.json</c> names it
/// <see cref="Marketplace"/> and the plugin <see cref="PluginName"/>), <c>&lt;data&gt;/claude-code/jason/</c> is the plugin,
/// and <c>&lt;data&gt;/claude-code/record.json</c> is Jason's own record of what it placed, which a placement never writes
/// over. Claude Code's program says a directory marketplace's plugin "loads in place" from its folder (its own answer to a
/// second install; not observed in a session).
/// </para>
/// <para>
/// The marketplace's name is fixed and is not the repository's own (<c>jason-ai</c>, which a person may have added by hand
/// for the skill packs): one registration an account, whichever installation made it.
/// </para>
/// </remarks>
internal static class CardsPluginFolder
{
    /// <summary>The local marketplace's fixed name.</summary>
    public const string Marketplace = "jason-cards";

    /// <summary>The plugin's name, which its tools are named after in a session.</summary>
    public const string PluginName = "jason";

    /// <summary>The plugin as Claude Code's program names it.</summary>
    public const string PluginId = PluginName + "@" + Marketplace;

    /// <summary>The folder's name directly in the data directory, one of its own entries.</summary>
    public const string FolderName = JasonPaths.ClaudeCodePluginFolder;

    /// <summary>The record's name in the folder.</summary>
    public const string RecordName = "record.json";

    /// <summary>The file the hooks module reads beside <c>.claude-plugin/</c>.</summary>
    public const string InstallationName = "installation.json";

    /// <summary>The prefix every embedded file of the plugin is named under.</summary>
    internal const string ResourcePrefix = "Jason.Cli.CardsPlugin/";

    /// <summary>The marketplace folder of <paramref name="paths"/>.</summary>
    public static string Of(JasonPaths paths) => Path.Combine(paths.Root, FolderName);

    /// <summary>The plugin's own folder in the marketplace folder.</summary>
    public static string PluginOf(string folder) => Path.Combine(folder, PluginName);

    /// <summary>
    /// The plugin's files this executable carries, by their paths under the plugin's folder with forward slashes, never its
    /// tests: <c>embedded/claude-code/</c> of the tree it was built from.
    /// </summary>
    public static IReadOnlyDictionary<string, byte[]> Carried()
    {
        var assembly = typeof(CardsPluginFolder).Assembly;
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            files[name[ResourcePrefix.Length..]] = copy.ToArray();
        }

        return files;
    }

    /// <summary>
    /// The version the plugin is placed at: this Jason's, without build metadata, which Claude Code's program compares to
    /// tell an update from a plugin already in place.
    /// </summary>
    public static string VersionOf(string jasonVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jasonVersion);
        var plus = jasonVersion.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? jasonVersion : jasonVersion[..plus];
    }

    /// <summary>
    /// Every file of the folder as a deployment writes it, by its path under the marketplace folder with forward slashes:
    /// the marketplace, the plugin's carried files with <c>plugin.json</c> at <paramref name="version"/>, the server's
    /// registration naming <paramref name="executable"/> in its <c>mcp-server</c> mode with <paramref name="dataDirectory"/>,
    /// always, and <c>installation.json</c> naming the same two.
    /// </summary>
    public static IReadOnlyDictionary<string, byte[]> Compose(string executable, string dataDirectory, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);

        var carried = Carried();
        if (!carried.TryGetValue(".claude-plugin/plugin.json", out var manifestBytes))
        {
            throw new InvalidOperationException("Claude Code's plugin is not embedded in this executable: it carries no .claude-plugin/plugin.json.");
        }

        var manifest = JsonNode.Parse(manifestBytes)!.AsObject();
        manifest["version"] = VersionOf(version);

        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (path, bytes) in carried)
        {
            files[$"{PluginName}/{path}"] = bytes;
        }

        files[$"{PluginName}/.claude-plugin/plugin.json"] = Json(manifest);
        files[$"{PluginName}/.mcp.json"] = Json(new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                [PluginName] = new JsonObject
                {
                    ["command"] = executable,
                    ["args"] = new JsonArray("mcp-server", "--data-dir", dataDirectory),
                },
            },
        });
        files[$"{PluginName}/{InstallationName}"] = Json(new JsonObject
        {
            ["executable"] = executable,
            ["data_dir"] = dataDirectory,
        });
        files[".claude-plugin/marketplace.json"] = Json(new JsonObject
        {
            ["name"] = Marketplace,
            ["owner"] = new JsonObject { ["name"] = "Jason" },
            ["plugins"] = new JsonArray(new JsonObject
            {
                ["name"] = PluginName,
                ["source"] = "./" + PluginName,
                ["description"] = manifest["description"]?.GetValue<string>() ?? "Jason's cards",
            }),
        });
        return files;
    }

    /// <summary>
    /// The folder brought to what <see cref="Compose"/> makes of it: each file whose bytes differ written beside itself and
    /// moved into its place, and each entry no longer carried taken away; the record stays. It is never emptied first, so a
    /// session that starts while a deployment writes reads the plugin as it was or as it is, file by file, and a deployment
    /// that changes nothing writes nothing. Nothing in it is a person's to edit, and an edit there is written over.
    /// </summary>
    /// <returns>How many files were written or taken away.</returns>
    public static int Write(string folder, string executable, string dataDirectory, string version)
    {
        var files = Compose(executable, dataDirectory, version);
        Directory.CreateDirectory(folder);

        // A link in the folder goes as itself before anything is written, so nothing is ever written through one into
        // what it names.
        var changed = Unlink(new DirectoryInfo(folder));
        foreach (var (relative, bytes) in files)
        {
            var path = Path.Combine([folder, .. relative.Split('/')]);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            {
                continue;
            }

            if (Directory.Exists(path))
            {
                Remove(new DirectoryInfo(path));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var beside = path + ".writing";
            File.WriteAllBytes(beside, bytes);
            File.Move(beside, path, overwrite: true);
            changed++;
        }

        var carried = new HashSet<string>(files.Keys, StringComparer.Ordinal) { RecordName };
        return changed + Prune(new DirectoryInfo(folder), string.Empty, carried);
    }

    /// <summary>
    /// Whether a folder named <see cref="FolderName"/> is Jason's: it holds this marketplace's own file, naming
    /// <see cref="Marketplace"/>, or Jason's own record of the plugin (all a rollback leaves where the person's word that it
    /// is off stands). Anything else there was put by somebody else and is never written into or removed.
    /// </summary>
    public static bool IsJasons(string folder)
    {
        try
        {
            if (new DirectoryInfo(folder).LinkTarget is not null)
            {
                return false;
            }

            var marketplace = Path.Combine(folder, ".claude-plugin", "marketplace.json");
            if (File.Exists(marketplace)
                && JsonNode.Parse(File.ReadAllText(marketplace)) is JsonObject named
                && named["name"] is JsonValue name
                && name.TryGetValue<string>(out var text)
                && string.Equals(text, Marketplace, StringComparison.Ordinal))
            {
                return true;
            }

            var record = Path.Combine(folder, RecordName);
            return File.Exists(record) && JsonNode.Parse(File.ReadAllText(record)) is JsonObject kept && kept["executable"] is JsonValue && kept["state"] is JsonValue;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    /// <summary>Every link under <paramref name="directory"/> taken away as itself, never followed.</summary>
    private static int Unlink(DirectoryInfo directory)
    {
        var removed = 0;
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null)
            {
                Remove(entry);
                removed++;
            }
            else if (entry is DirectoryInfo child)
            {
                removed += Unlink(child);
            }
        }

        return removed;
    }

    /// <summary>Every entry under <paramref name="directory"/> that is not carried taken away, a directory emptied by it too.</summary>
    private static int Prune(DirectoryInfo directory, string under, HashSet<string> carried)
    {
        var removed = 0;
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            var relative = under.Length == 0 ? entry.Name : $"{under}/{entry.Name}";
            if (entry is DirectoryInfo child && child.LinkTarget is null && carried.Any(path => path.StartsWith(relative + "/", StringComparison.Ordinal)))
            {
                removed += Prune(child, relative, carried);
                continue;
            }

            if (!carried.Contains(relative) || entry is DirectoryInfo)
            {
                Remove(entry);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>The folder taken off, the record with it; nothing outside it is touched, and a link in it goes as itself.</summary>
    public static void Remove(string folder)
    {
        if (new DirectoryInfo(folder) is { Exists: true } directory)
        {
            Remove(directory);
        }
    }

    /// <summary>Everything in the folder but the record taken off: what a rollback leaves where the person's word stands.</summary>
    public static void RemoveAllButRecord(string folder)
    {
        if (new DirectoryInfo(folder) is not { Exists: true } directory)
        {
            return;
        }

        foreach (var entry in directory.EnumerateFileSystemInfos().Where(entry => !string.Equals(entry.Name, RecordName, StringComparison.Ordinal)))
        {
            Remove(entry);
        }
    }

    /// <summary>
    /// The installation a plugin folder names in its <c>installation.json</c>, its executable and data directory, each null
    /// where it cannot be read: how a registration of another installation is named before this one takes its place, or
    /// left. A file of Jason's, never Claude Code's.
    /// </summary>
    public static CardsPluginTakenOver InstallationNamedIn(string pluginFolder)
    {
        try
        {
            var text = File.ReadAllText(Path.Combine(pluginFolder, InstallationName));
            return JsonNode.Parse(text) is JsonObject installation
                ? new CardsPluginTakenOver(Named(installation, "executable"), Named(installation, "data_dir"), pluginFolder)
                : new CardsPluginTakenOver(null, null, pluginFolder);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            return new CardsPluginTakenOver(null, null, pluginFolder);
        }

        static string? Named(JsonObject installation, string member) =>
            installation[member] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;
    }

    private static void Remove(FileSystemInfo entry)
    {
        // A link goes as itself and what it points to is never followed: Jason owns the folder, not what a link in it names.
        if (entry.LinkTarget is not null || entry is FileInfo)
        {
            if (entry is DirectoryInfo link)
            {
                link.Delete();
            }
            else
            {
                entry.Attributes = FileAttributes.Normal;
                entry.Delete();
            }

            return;
        }

        foreach (var child in ((DirectoryInfo)entry).EnumerateFileSystemInfos())
        {
            Remove(child);
        }

        ((DirectoryInfo)entry).Delete();
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static byte[] Json(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString(Indented) + "\n");
}
