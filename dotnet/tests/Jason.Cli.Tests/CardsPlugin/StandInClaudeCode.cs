using System.Text.Json.Nodes;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Process;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// A stand-in for Claude Code's own program: it keeps the account's marketplaces and plugins in memory, answers each line
/// the way the real program answered it in an isolated home (the shape of each answer is the one recorded there), and
/// logs every line it is handed. No test reaches the real program, whose writes are the account's real configuration.
/// </summary>
internal sealed class StandInClaudeCode : IClaudeCodeProgram
{
    /// <summary>Every line it was handed, as the words after the program's own.</summary>
    public List<IReadOnlyList<string>> Ran { get; } = [];

    /// <summary>Marketplaces by name, each with the folder it reads.</summary>
    public Dictionary<string, string> Marketplaces { get; } = new(StringComparer.Ordinal);

    /// <summary>Plugins by id: the folder each loads from, whether it is on, and its version.</summary>
    public Dictionary<string, (string Folder, bool Enabled, string Version)> Plugins { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether the program is on the search path.</summary>
    public bool Installed { get; set; } = true;

    /// <summary>A line whose words start with these fails: exits 1, with an error outcome.</summary>
    public string? Refuses { get; set; }

    /// <summary>The search path each lookup was handed.</summary>
    public List<string?> LookedUpOn { get; } = [];

    public IEnumerable<string> Shown => Ran.Select(line => string.Join(' ', line));

    public (ClaudeCodeFound? Found, string? NotFound) Find(string? searchPath)
    {
        LookedUpOn.Add(searchPath);
        return Installed
            ? (new ClaudeCodeFound(@"C:\stand-in\claude.exe", [], @"C:\stand-in\claude.exe"), null)
            : (null, "Claude Code's program, claude, was not found on the search path.");
    }

    public Task<ProgramResult> RunAsync(ClaudeCodeFound program, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Ran.Add([.. arguments]);
        var line = string.Join(' ', arguments);
        if (Refuses is { } refused && line.StartsWith(refused, StringComparison.Ordinal))
        {
            return Answer(1, new JsonObject { ["outcome"] = "error", ["message"] = "the stand-in refuses this line" });
        }

        switch (arguments)
        {
            case ["plugin", "list", "--json"]:
                var listed = new JsonArray();
                foreach (var (id, plugin) in Plugins)
                {
                    listed.Add(new JsonObject
                    {
                        ["id"] = id,
                        ["version"] = plugin.Version,
                        ["scope"] = "user",
                        ["enabled"] = plugin.Enabled,
                        ["installPath"] = @"C:\cache\" + id,
                        ["readFromFolder"] = plugin.Folder,
                    });
                }

                return Task.FromResult(new ProgramResult(0, listed.ToJsonString(), string.Empty, false));

            case ["plugin", "marketplace", "add", var folder, "--json"]:
                var name = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, ".claude-plugin", "marketplace.json")))!["name"]!.GetValue<string>();
                if (Marketplaces.TryGetValue(name, out var standing) && !string.Equals(standing, folder, StringComparison.OrdinalIgnoreCase))
                {
                    return Answer(1, new JsonObject { ["outcome"] = "error", ["message"] = $"a marketplace named {name} exists already" });
                }

                Marketplaces[name] = folder;
                return Answer(0, new JsonObject { ["command"] = "marketplace-add", ["outcome"] = "ok", ["marketplace"] = name });

            case ["plugin", "install", var id, "-s", "user", "--json"]:
                var at = id.IndexOf('@', StringComparison.Ordinal);
                if (!Marketplaces.TryGetValue(id[(at + 1)..], out var market))
                {
                    return Answer(1, new JsonObject { ["outcome"] = "error", ["message"] = "no such marketplace" });
                }

                var pluginFolder = Path.Combine(market, id[..at]);
                Plugins[id] = (pluginFolder, true, Version(pluginFolder));
                return Answer(0, new JsonObject { ["command"] = "install", ["outcome"] = "ok", ["pluginId"] = id, ["scope"] = "user" });

            case ["plugin", "update", var id, "-s", "user", "--json"]:
                var current = Plugins[id];
                Plugins[id] = current with { Version = Version(current.Folder) };
                return Answer(0, new JsonObject { ["outcome"] = "ok", ["updateOutcome"] = "updated" });

            case ["plugin", "enable", var id, "--json"]:
                Plugins[id] = Plugins[id] with { Enabled = true };
                return Answer(0, new JsonObject { ["outcome"] = "ok" });

            case ["plugin", "uninstall", var id, "-s", "user", "--json"]:
                return Plugins.Remove(id)
                    ? Answer(0, new JsonObject { ["outcome"] = "ok", ["keptData"] = false })
                    : Answer(1, new JsonObject { ["outcome"] = "error", ["message"] = "not installed" });

            case ["plugin", "marketplace", "remove", var name2, "--json"]:
                return Marketplaces.Remove(name2)
                    ? Answer(0, new JsonObject { ["outcome"] = "ok" })
                    : Answer(1, new JsonObject { ["outcome"] = "error", ["message"] = "no such marketplace" });

            default:
                return Answer(1, new JsonObject { ["outcome"] = "error", ["message"] = "the stand-in knows no such line" });
        }
    }

    /// <summary>A registration another installation made, from a folder of its own naming its own executable.</summary>
    public void RegisteredBy(string otherDataDirectory, string otherExecutable)
    {
        var folder = Path.Combine(otherDataDirectory, CardsPluginFolder.FolderName);
        CardsPluginFolder.Write(folder, otherExecutable, otherDataDirectory, "0.51.0");
        Marketplaces[CardsPluginFolder.Marketplace] = folder;
        Plugins[CardsPluginFolder.PluginId] = (CardsPluginFolder.PluginOf(folder), true, "0.51.0");
    }

    private static string Version(string pluginFolder) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(pluginFolder, ".claude-plugin", "plugin.json")))!["version"]!.GetValue<string>();

    private static Task<ProgramResult> Answer(int exit, JsonObject line) =>
        Task.FromResult(new ProgramResult(exit, line.ToJsonString() + "\n", string.Empty, false));
}
