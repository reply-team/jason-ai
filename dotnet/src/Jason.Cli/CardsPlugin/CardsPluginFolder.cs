using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Discovery;

namespace Jason.Cli.CardsPlugin;

/// <summary>
/// The folder Claude Code's plugin jason is placed in, under the data directory: a local marketplace of a fixed name holding
/// the one plugin, written whole from what this executable carries at every deployment.
/// </summary>
/// <remarks>
/// <para>
/// <c>&lt;data&gt;/claude-code/</c> is the marketplace (its <c>.claude-plugin/marketplace.json</c> names it
/// <see cref="Marketplace"/> and the plugin <see cref="PluginName"/>), <c>&lt;data&gt;/claude-code/jason/</c> is the plugin,
/// and <c>&lt;data&gt;/claude-code/record.json</c> is Jason's own record of what it placed, kept across rewrites. Claude Code
/// reads a directory marketplace's plugin where it stands, so what is written here is what a session loads at its next start.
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

    /// <summary>The folder's name directly in the data directory.</summary>
    public const string FolderName = "claude-code";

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
    /// The folder written whole: everything in it but the record goes, then every file of <see cref="Compose"/> is written.
    /// Nothing in it is a person's to edit, and an edit there is written over.
    /// </summary>
    public static void Write(string folder, string executable, string dataDirectory, string version)
    {
        var files = Compose(executable, dataDirectory, version);
        Directory.CreateDirectory(folder);
        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (string.Equals(entry.Name, RecordName, StringComparison.Ordinal))
            {
                continue;
            }

            Remove(entry);
        }

        foreach (var (relative, bytes) in files)
        {
            var path = Path.Combine([folder, .. relative.Split('/')]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
    }

    /// <summary>The folder taken off, the record with it; nothing outside it is touched, and a link in it goes as itself.</summary>
    public static void Remove(string folder)
    {
        if (new DirectoryInfo(folder) is { Exists: true } directory)
        {
            Remove(directory);
        }
    }

    /// <summary>
    /// The executable a folder names in its <c>installation.json</c>, or null where it names none that can be read: how a
    /// registration of another installation is named before this one takes its place. A file of Jason's, never Claude Code's.
    /// </summary>
    public static string? ExecutableNamedIn(string? pluginFolder)
    {
        if (string.IsNullOrWhiteSpace(pluginFolder))
        {
            return null;
        }

        try
        {
            var text = File.ReadAllText(Path.Combine(pluginFolder, InstallationName));
            return JsonNode.Parse(text) is JsonObject installation && installation["executable"] is JsonValue value && value.TryGetValue<string>(out var executable)
                ? executable
                : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            return null;
        }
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
