using System.Text.Json.Nodes;
using Jason.Cli.CardsPlugin;
using Jason.Cli.Process;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// A stand-in for Claude Code's own program: it keeps the account's marketplaces and plugins in memory and answers each line
/// in the shape the real program (2.1.332) answered it in an isolated home, failures included, and logs every line it is
/// handed. No test reaches the real program, whose writes are the account's real configuration.
/// </summary>
/// <remarks>
/// What it copies of the real program: <c>plugin list --json</c> is one JSON array, the four built-in plugins always in it,
/// a directory marketplace's plugin carrying <c>readFromFolder</c> (its marketplace's folder as it was added, then the
/// plugin's name) only while that folder is there, and an error naming the marketplace once it is gone; a second
/// <c>marketplace add</c> of the name answers ok and, from another folder, points the marketplace there, the installed
/// plugin with it; <c>enable</c> of a plugin not installed answers ok, and of one already on fails; <c>update</c> follows
/// the folder's version down as well as up; a failing line exits 1 with one JSON line whose outcome is <c>failed</c> and a
/// line on standard error.
/// </remarks>
internal sealed class StandInClaudeCode : IClaudeCodeProgram
{
    private static readonly string[] Builtins = ["cc-plugin-agents-md@builtin", "cc-plugin-plugin-authoring@builtin", "cc-plugin-privacy@builtin", "cc-plugin-telemetry@builtin"];

    /// <summary>Every line it was handed, as the words after the program's own.</summary>
    public List<IReadOnlyList<string>> Ran { get; } = [];

    /// <summary>Marketplaces by name, each with the folder it was added from, spelled as it was added.</summary>
    public Dictionary<string, string> Marketplaces { get; } = new(StringComparer.Ordinal);

    /// <summary>Plugins installed at user scope, by id: whether each is on, and the version installed.</summary>
    public Dictionary<string, (bool Enabled, string Version)> Plugins { get; } = new(StringComparer.Ordinal);

    /// <summary>Ids <c>plugin enable</c> wrote as on while no plugin of the id was installed, as the real program does.</summary>
    public HashSet<string> EnabledNotInstalled { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether the program is on the search path.</summary>
    public bool Installed { get; set; } = true;

    /// <summary>A line whose words start with these fails, as the real program fails one.</summary>
    public string? Refuses { get; set; }

    /// <summary>A test's own answer to a line, taken before the program's; null where it has none for that line.</summary>
    public Func<IReadOnlyList<string>, ProgramResult?>? Answers { get; set; }

    /// <summary>What the verb has printed so far, read as each line is handed over.</summary>
    public Func<string>? Said { get; set; }

    /// <summary>For each line handed over while <see cref="Said"/> is set: whether its <c>Running:</c> line was printed already.</summary>
    public List<bool> PrintedBefore { get; } = [];

    /// <summary>The search path each lookup was handed.</summary>
    public List<string?> LookedUpOn { get; } = [];

    public IEnumerable<string> Shown => Ran.Select(line => string.Join(' ', line));

    /// <summary>The folder the program lists the plugin reading from, or null where its marketplace's folder is gone.</summary>
    public string? FolderOf(string id)
    {
        var at = id.IndexOf('@', StringComparison.Ordinal);
        return Marketplaces.TryGetValue(id[(at + 1)..], out var market) && Directory.Exists(market) ? Path.Combine(market, id[..at]) : null;
    }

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
        if (Said is { } said)
        {
            // As many of its Running: lines printed as it has been handed, this time included: a line run twice is printed twice.
            var printed = said().Split('\n').Count(each => each.TrimEnd('\r') == $"Running: claude {line}");
            PrintedBefore.Add(printed >= Shown.Count(each => each == line));
        }

        if (Answers?.Invoke(arguments) is { } answered)
        {
            return Task.FromResult(answered);
        }

        if (Refuses is { } refused && line.StartsWith(refused, StringComparison.Ordinal))
        {
            return Failed(arguments.Count > 1 ? arguments[1] : "plugin", "the stand-in refuses this line", "stand_in_refused");
        }

        return Task.FromResult(Answer(arguments));
    }

    private ProgramResult Answer(IReadOnlyList<string> arguments)
    {
        switch (arguments)
        {
            case ["plugin", "list", "--json"]:
                var listed = new JsonArray();
                foreach (var (listedId, each) in Plugins)
                {
                    var entry = new JsonObject
                    {
                        ["id"] = listedId,
                        ["version"] = each.Version,
                        ["scope"] = "user",
                        ["enabled"] = each.Enabled,
                        ["installPath"] = @"C:\stand-in\home\.claude\plugins\cache\" + listedId.Replace('@', '\\') + "\\" + each.Version,
                    };
                    if (FolderOf(listedId) is { } readFrom)
                    {
                        entry["readFromFolder"] = readFrom;
                        entry["folderVersion"] = VersionIn(readFrom);
                    }
                    else
                    {
                        var market = listedId[(listedId.IndexOf('@', StringComparison.Ordinal) + 1)..];
                        entry["errors"] = new JsonArray($"Marketplace {market} failed to load: cache-miss");
                        entry["errorDetails"] = new JsonArray(new JsonObject { ["type"] = "marketplace-load-failed", ["marketplace"] = market });
                    }

                    entry["projectEnabled"] = false;
                    listed.Add(entry);
                }

                foreach (var builtin in Builtins)
                {
                    listed.Add(new JsonObject { ["id"] = builtin, ["version"] = "unknown", ["scope"] = "user", ["enabled"] = true });
                }

                return new ProgramResult(0, listed.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n", string.Empty, false);

            case ["plugin", "marketplace", "list", "--json"]:
                var markets = new JsonArray();
                foreach (var (marketName, path) in Marketplaces)
                {
                    markets.Add(new JsonObject { ["name"] = marketName, ["source"] = "directory", ["path"] = path, ["installLocation"] = path });
                }

                return new ProgramResult(0, markets.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n", string.Empty, false);

            case ["plugin", "marketplace", "add", var folder, "--json"]:
                if (!Directory.Exists(folder))
                {
                    return Fail("marketplace-add", $"Path does not exist: {folder}", "invalid_source");
                }

                var manifest = Path.Combine(folder, ".claude-plugin", "marketplace.json");
                if (!File.Exists(manifest))
                {
                    return Fail("marketplace-add", $"Marketplace file not found at {manifest}", "manifest_missing");
                }

                var named = JsonNode.Parse(File.ReadAllText(manifest))!["name"]!.GetValue<string>();
                if (Marketplaces.TryGetValue(named, out var standing))
                {
                    if (string.Equals(standing, folder, StringComparison.Ordinal))
                    {
                        return Ok(new JsonObject { ["command"] = "marketplace-add", ["outcome"] = "ok", ["marketplace"] = named, ["message"] = $"Marketplace '{named}' already on disk — declared in user settings" });
                    }

                    Marketplaces[named] = folder;
                    return Ok(new JsonObject
                    {
                        ["command"] = "marketplace-add",
                        ["outcome"] = "ok",
                        ["marketplace"] = named,
                        ["message"] = $"Successfully added marketplace: {named} (declared in user settings)\nMarketplace '{named}' was already added from dir:{standing} and now points at dir:{folder}.\nPlugins already installed from it now update from the new source. To undo, add the previous source again.",
                    });
                }

                Marketplaces[named] = folder;
                return Ok(new JsonObject { ["command"] = "marketplace-add", ["outcome"] = "ok", ["marketplace"] = named, ["message"] = $"Successfully added marketplace: {named} (declared in user settings)" });

            case ["plugin", "install", var id, "-s", "user", "--json"]:
                var at = id.IndexOf('@', StringComparison.Ordinal);
                var (plugin, marketplace) = (id[..at], id[(at + 1)..]);
                if (!Marketplaces.TryGetValue(marketplace, out var source) || !File.Exists(Path.Combine(source, plugin, ".claude-plugin", "plugin.json")))
                {
                    return Fail("install", $"Plugin \"{plugin}\" not found in marketplace \"{marketplace}\". Your local copy may be out of date — try `claude plugin marketplace update {marketplace}`.", "not_found", id);
                }

                if (Plugins.TryGetValue(id, out var installed))
                {
                    return Ok(new JsonObject
                    {
                        ["command"] = "install",
                        ["outcome"] = "ok",
                        ["plugin"] = id,
                        ["pluginId"] = id,
                        ["scope"] = "user",
                        ["message"] = $"Plugin \"{id}\" is already installed (scope: user) — it loads in place from {Path.Combine(source, plugin)}, so edits there take effect at the next session start or /reload-plugins",
                        ["installedVersion"] = installed.Version,
                        ["availableVersion"] = VersionIn(Path.Combine(source, plugin)),
                    });
                }

                Plugins[id] = (true, VersionIn(Path.Combine(source, plugin))!);
                EnabledNotInstalled.Remove(id);
                return Ok(new JsonObject { ["command"] = "install", ["outcome"] = "ok", ["plugin"] = id, ["pluginId"] = id, ["scope"] = "user", ["message"] = $"Successfully installed plugin: {id} (scope: user)" });

            case ["plugin", "update", var id, "-s", "user", "--json"]:
                var name = id[..id.IndexOf('@', StringComparison.Ordinal)];
                if (!Plugins.TryGetValue(id, out var current) || FolderOf(id) is not { } from)
                {
                    return Fail("update", $"Plugin \"{name}\" not found", "not_found", id);
                }

                var next = VersionIn(from)!;
                if (string.Equals(next, current.Version, StringComparison.Ordinal))
                {
                    return Ok(new JsonObject { ["command"] = "update", ["outcome"] = "ok", ["plugin"] = id, ["pluginId"] = id, ["scope"] = "user", ["message"] = $"{name} is already at the latest version ({next}).", ["updateOutcome"] = "up_to_date", ["oldVersion"] = next, ["newVersion"] = next });
                }

                Plugins[id] = current with { Version = next };
                return Ok(new JsonObject { ["command"] = "update", ["outcome"] = "ok", ["plugin"] = id, ["pluginId"] = id, ["scope"] = "user", ["message"] = $"Plugin \"{name}\" updated from {current.Version} to {next} for scope user. Restart to apply changes.", ["updateOutcome"] = "updated", ["oldVersion"] = current.Version, ["newVersion"] = next });

            case ["plugin", "enable", var id, "--json"]:
                if (!Plugins.TryGetValue(id, out var off))
                {
                    // The real program answers ok to a plugin that is not installed, and writes it as on.
                    EnabledNotInstalled.Add(id);
                    return Ok(new JsonObject { ["command"] = "enable", ["outcome"] = "ok", ["plugin"] = id, ["pluginId"] = id, ["scope"] = "user", ["message"] = $"Successfully enabled plugin: {id[..id.IndexOf('@', StringComparison.Ordinal)]} (scope: user)" });
                }

                if (off.Enabled)
                {
                    return new ProgramResult(1, new JsonObject { ["command"] = "enable", ["outcome"] = "failed", ["plugin"] = id, ["message"] = $"Plugin \"{id}\" is already enabled", ["failureCode"] = "already_in_goal_state", ["alreadyInGoalState"] = true }.ToJsonString() + "\n", $"× Failed to enable plugin \"{id}\": Plugin \"{id}\" is already enabled\n", false);
                }

                Plugins[id] = off with { Enabled = true };
                return Ok(new JsonObject { ["command"] = "enable", ["outcome"] = "ok", ["plugin"] = id, ["pluginId"] = id, ["scope"] = "user", ["message"] = $"Successfully enabled plugin: {id[..id.IndexOf('@', StringComparison.Ordinal)]} (scope: user)" });

            case ["plugin", "uninstall", var id, "-s", "user", "--json"]:
                return Plugins.Remove(id)
                    ? Ok(new JsonObject { ["command"] = "uninstall", ["outcome"] = "ok", ["plugin"] = id, ["pluginId"] = id, ["scope"] = "user", ["keptData"] = false, ["message"] = $"Successfully uninstalled plugin: {id[..id.IndexOf('@', StringComparison.Ordinal)]} (scope: user)" })
                    : Fail("uninstall", $"Plugin \"{id}\" not found in installed plugins", "not_installed", id);

            case ["plugin", "marketplace", "remove", var market2, "--json"]:
                return Marketplaces.Remove(market2)
                    ? Ok(new JsonObject { ["command"] = "marketplace-remove", ["outcome"] = "ok", ["marketplace"] = market2, ["message"] = $"Successfully removed marketplace: {market2}" })
                    : Fail("marketplace-remove", $"Marketplace '{market2}' not found", "not_configured");

            default:
                return Fail("unknown", "the stand-in knows no such line", "stand_in_unknown");
        }
    }

    /// <summary>A registration another installation made, from a folder of its own naming its own executable.</summary>
    public void RegisteredBy(string otherDataDirectory, string otherExecutable, string version = "0.51.0")
    {
        var folder = Path.Combine(otherDataDirectory, CardsPluginFolder.FolderName);
        CardsPluginFolder.Write(folder, otherExecutable, otherDataDirectory, version);
        Marketplaces[CardsPluginFolder.Marketplace] = folder;
        Plugins[CardsPluginFolder.PluginId] = (true, version);
    }

    private static string? VersionIn(string pluginFolder)
    {
        var manifest = Path.Combine(pluginFolder, ".claude-plugin", "plugin.json");
        return File.Exists(manifest) ? JsonNode.Parse(File.ReadAllText(manifest))!["version"]!.GetValue<string>() : null;
    }

    private static ProgramResult Ok(JsonObject line) => new(0, line.ToJsonString() + "\n", string.Empty, false);

    private static ProgramResult Fail(string command, string message, string code, string? plugin = null)
    {
        var line = new JsonObject { ["command"] = command, ["outcome"] = "failed" };
        if (plugin is not null)
        {
            line["plugin"] = plugin;
        }

        line["message"] = message;
        line["failureCode"] = code;
        return new ProgramResult(1, line.ToJsonString() + "\n", $"× {message}\n", false);
    }

    private static Task<ProgramResult> Failed(string command, string message, string code) => Task.FromResult(Fail(command, message, code));
}
