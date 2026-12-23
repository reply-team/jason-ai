using System.Globalization;
using Jason.Contracts.Plugins;

namespace Jason.Cli.Human;

/// <summary>
/// <c>--human</c> rendering for the plugin verbs. Every renderer returns null when the body is not what it
/// expects, and the runner falls back to printing the response as it came.
/// </summary>
public static class PluginRenderers
{
    /// <summary>What a capability the plugin never asked for looks like: nothing to grant, nothing to count.</summary>
    private const string Absent = "-";

    /// <summary>How many operations fit a table cell before the rest becomes an ellipsis.</summary>
    private const int OperationsShown = 2;

    /// <summary>
    /// The active snapshot as a table; under it, what each plugin still needs (<see cref="Needs"/>); and under that the
    /// diagnostics of a load that was refused — the same problems the rejected reload answered with, so the question "why
    /// is it not there" is answered here too.
    /// </summary>
    /// <param name="json">The body <c>plugin.list</c> answered.</param>
    public static string? Registry(string json)
    {
        var registry = RenderText.Read<PluginRegistryDto>(json);
        if (registry?.Snapshot is null || registry.Plugins is null)
        {
            return null;
        }

        var table = new HumanTable("ID", "VERSION", "KIND", "STATUS", "OPERATIONS", "GRANTS", "DIGEST");
        foreach (var plugin in registry.Plugins)
        {
            table.Row(
                plugin.Id,
                plugin.Version,
                RenderText.Snake(plugin.Kind),
                RenderText.Snake(plugin.Status),
                Operations(plugin.Operations, plugin.Contracts?.Events),
                Grants(plugin.Capabilities),
                RenderText.Digest(plugin.Digest));
        }

        var lines = new List<string> { table.Render() };
        var needs = Needs(registry.Plugins).ToList();
        if (needs.Count > 0)
        {
            lines.Add(string.Empty);
            lines.AddRange(needs);
        }

        var settings = registry.Plugins.Select(Settings).OfType<string>().ToList();
        if (settings.Count > 0)
        {
            lines.Add(string.Empty);
            lines.AddRange(settings);
        }

        if (registry.LastReload is { Activated: false } rejected)
        {
            lines.Add(string.Empty);
            lines.Add($"last reload rejected at {RenderText.Moment(rejected.At)}:");
            foreach (var candidate in rejected.Candidates ?? [])
            {
                foreach (var problem in candidate.Problems ?? [])
                {
                    lines.Add(RenderText.Shown($"{Location(candidate.Directory, problem.Path)}: {problem.Code} — {problem.Message}")!);
                }
            }

            // A route already names itself the way the operator wrote it, so there is no location to build.
            foreach (var route in rejected.Routes ?? [])
            {
                lines.Add(RenderText.Shown($"{route.Route}: {route.Code} — {route.Message}")!);
            }

            // And so does the order of a kind's subscribers: the setting is its location.
            foreach (var problem in rejected.Subscriptions ?? [])
            {
                lines.Add(RenderText.Shown($"{problem.Setting}: {problem.Code} — {problem.Message}")!);
            }
        }

        return RenderText.Lines(lines);
    }

    /// <summary>
    /// What <c>plugin grant</c> or <c>plugin revoke</c> left in force, said from the body the runtime answered (the
    /// plugin's granted list, compared as the runtime compares entries), then what the reload activated as
    /// <see cref="Reload"/> says it, where one ran. Where the body does not hold what was asked, it says so rather than
    /// what was asked; a revoke of <c>*</c> says what a star stands for, since what is granted by name stays.
    /// </summary>
    public static string? Granted(string json, string id, PluginGrantCapability capability, string noun, string entry, bool revoke)
    {
        var registry = RenderText.Read<PluginRegistryDto>(json);
        if (registry?.Plugins is null)
        {
            return null;
        }

        var granted = GrantedOf(registry.Plugins.FirstOrDefault(plugin => string.Equals(plugin.Id, id, StringComparison.Ordinal)), capability);
        var star = entry == "*";
        var held = star ? granted.Count > 0 : granted.Contains(entry, PluginGrantEntries.Comparer(capability));
        var lines = new List<string>
        {
            (revoke, star, held) switch
            {
                (true, true, _) => $"{id}'s grant of every {noun} its manifest names is taken back; what is granted by name stays. Work already running keeps what it was started with.",
                (true, false, false) => $"{id} is not granted the {noun} {entry} now; work already running keeps what it was started with.",
                (true, false, true) => $"{id} is still granted the {noun} {entry}: nothing in the file matched it.",
                (false, _, true) => $"{id} is granted the {noun} {entry}, in force now.",
                (false, _, false) => $"{id} is still not granted the {noun} {entry}: the grants in force do not hold it.",
            },
        };
        if (Reload(json) is { } reloaded)
        {
            lines.Add(reloaded);
        }

        return RenderText.Lines(lines);
    }

    /// <summary>
    /// What <c>plugin set-config</c> or <c>plugin unset-config</c> left in force, said from the body the runtime answered:
    /// whether the plugin's settings hold the key now, never what it holds; then the plugin's settings as
    /// <c>plugin list --human</c> says them, and what the reload activated as <see cref="Reload"/> says it, where one ran.
    /// Where the body does not hold what was asked, it says so rather than what was asked. The key is the person's own
    /// text, shown inert.
    /// </summary>
    public static string? Configured(string json, string id, string key, bool unset)
    {
        var registry = RenderText.Read<PluginRegistryDto>(json);
        if (registry?.Plugins is null)
        {
            return null;
        }

        var plugin = registry.Plugins.FirstOrDefault(each => string.Equals(each.Id, id, StringComparison.Ordinal));
        var held = plugin?.Config?.Set?.Contains(key, StringComparer.OrdinalIgnoreCase) == true;
        var lines = new List<string>
        {
            RenderText.Shown((unset, held) switch
            {
                (true, false) => $"{id}'s setting {key} holds no value now; work already running keeps what it was started with.",
                (true, true) => $"{id}'s setting {key} still holds a value: the settings in force hold it.",
                (false, true) => $"{id}'s setting {key} holds the value given, in force now.",
                (false, false) => $"{id}'s setting {key} still holds no value: the settings in force do not hold it.",
            })!,
        };
        if (plugin is not null && Settings(plugin) is { } settings)
        {
            lines.Add(settings);
        }

        if (Reload(json) is { } reloaded)
        {
            lines.Add(reloaded);
        }

        return RenderText.Lines(lines);
    }

    /// <summary>What one plugin of the body is granted of a capability: nothing where the body does not hold it.</summary>
    private static IReadOnlyList<string> GrantedOf(PluginDto? plugin, PluginGrantCapability capability)
    {
        var capabilities = plugin?.Capabilities;
        return (capability switch
        {
            PluginGrantCapability.Exec => capabilities?.Exec?.Granted,
            PluginGrantCapability.Http => capabilities?.Http?.Granted,
            PluginGrantCapability.Env => capabilities?.Env?.Granted,
            PluginGrantCapability.Api => capabilities?.Api?.Granted,
            PluginGrantCapability.Files => capabilities?.Files?.Granted,
            PluginGrantCapability.Subscriptions => capabilities?.Subscriptions?.Granted,
            _ => null,
        }) ?? [];
    }

    /// <summary>
    /// What the reload activated, and what each plugin still needs (<see cref="Needs"/>). A refused reload never reaches
    /// here: it is an API error, printed verbatim with exit code 1.
    /// </summary>
    /// <param name="json">The body <c>plugin.reload</c> answered.</param>
    public static string? Reload(string json)
    {
        var registry = RenderText.Read<PluginRegistryDto>(json);
        if (registry?.Snapshot?.Id is null || registry.Plugins is null || !registry.Activated)
        {
            return null;
        }

        var count = registry.Plugins.Count;
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"activated snapshot {registry.Snapshot.Id} with {count} {(count == 1 ? "plugin" : "plugins")}"),
        };

        lines.AddRange(Needs(registry.Plugins));
        return RenderText.Lines(lines);
    }

    /// <summary>
    /// What a validation found: the package, its kind and status as a reload would load it, its digest in full, and each
    /// problem with the runtime's message, then that nothing was loaded. A package the validation refuses never reaches here:
    /// it is an API error, printed verbatim with exit code 1.
    /// </summary>
    /// <param name="json">The body <c>plugin.validate</c> answered.</param>
    public static string? Validated(string json)
    {
        var plugin = RenderText.Read<PluginDto>(json);
        if (plugin?.Id is null || plugin.Digest is null)
        {
            return null;
        }

        var lines = new List<string>
        {
            RenderText.Shown($"{plugin.Id} {plugin.Version} ({RenderText.Snake(plugin.Kind)}) passes the checks a reload makes: {RenderText.Snake(plugin.Status)}.")!,
            $"Digest: {plugin.Digest}",
        };
        foreach (var problem in plugin.Problems ?? [])
        {
            lines.Add(RenderText.Shown($"{problem.Code} — {problem.Message}")!);
        }

        lines.Add("Nothing was loaded.");
        return RenderText.Lines(lines);
    }

    /// <summary>
    /// What each plugin that cannot do its work yet still needs, in the snapshot's order: for a plugin the machine cannot
    /// run, its problems (<see cref="Problems"/>); then, for it and for one that loaded <c>valid</c>, the capabilities it
    /// asks for and is granted nothing of (<see cref="Ungranted"/>), as <c>jason plugin install</c> says them. The runtime
    /// resolves a plugin's grants before its status, so they are as true of a plugin it holds back. A plugin granted what
    /// it asks for, and able to run, has no line.
    /// </summary>
    private static IEnumerable<string> Needs(IEnumerable<PluginDto> plugins) =>
        plugins
            .SelectMany(plugin => plugin.Status switch
            {
                PluginStatus.Unavailable => new[] { Problems(plugin), Ungranted(plugin.Id, plugin.Capabilities, plugin.Config) },
                PluginStatus.Valid => new[] { Ungranted(plugin.Id, plugin.Capabilities, plugin.Config) },
                _ => Array.Empty<string?>(),
            })
            .OfType<string>();

    /// <summary>
    /// One line of a plugin's settings, by key and never by value: the keys set, the variables of the environment that
    /// stand in, and the keys of required settings the plugin will miss, or that nothing is missing; where the manifest
    /// declares no setting, nobody can say what is missing, so the line stops at what is set. Null for a plugin that
    /// declares none and has none set. A key is the settings' text, which anybody may have written, so the line is shown
    /// inert.
    /// </summary>
    private static string? Settings(PluginDto plugin)
    {
        var config = plugin.Config;
        if (config is null || ((config.Declared is null or { Count: 0 }) && (config.Set is null or { Count: 0 })))
        {
            return null;
        }

        var set = config.Set is { Count: > 0 } keys ? $"{string.Join(", ", keys)} set" : "nothing set";
        if (config.Variables is { Count: > 0 } variables)
        {
            set += $", {string.Join(", ", variables)} in the environment";
        }

        var missing = config.Missing switch
        {
            null => string.Empty,
            { Count: 0 } => "; nothing missing",
            var names => $"; {string.Join(", ", names)} missing",
        };
        return RenderText.Shown($"{plugin.Id} settings: {set}{missing}.");
    }

    /// <summary>
    /// Each problem that makes a plugin unavailable, by its code and the runtime's message, never the code alone: the
    /// message is where the runtime says what to do. Null for a plugin with none. The message is the runtime's words about
    /// what a manifest names, so it is shown inert.
    /// </summary>
    public static string? Problems(PluginDto plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (plugin.Problems is not { Count: > 0 } problems || plugin.Status != PluginStatus.Unavailable)
        {
            return null;
        }

        return RenderText.Shown($"{plugin.Id} unavailable: {string.Join(" ", problems.Select(problem => $"{problem.Code} — {problem.Message}"))}");
    }

    /// <summary>
    /// What a loaded plugin asks for and is granted nothing of, as one sentence a person or an agent can act on: what it
    /// asks for and the <c>jason plugin grant</c> command that grants it, in force at once, per capability in the
    /// manifest's order. A capability granted part of what it asks has no sentence: it is granted something, and the
    /// table counts the rest. The CLI compares granted with requested, as the table's counts do, and reads no manifest.
    /// A plugin whose manifest says <c>any_granted_host</c> reaches the host of the address it sends to, a flow's or a
    /// server's: the person's own, or the plugin's default where it has one and the person set none. So its sentence asks
    /// for that host, with its port where that is not the scheme's default, since a grant is matched on host and port
    /// (<c>HttpService.HostKey</c>), and names the host the manifest declares only as its default or an example, which may
    /// not be that host: a declared host is there as an example (a Teams flow's) or a default (ntfy's public server, which a
    /// binding that names no server uses), and offered as the answer it is the wrong one for anybody whose address is
    /// elsewhere. The CLI cannot tell which of the two it is, so it names both.
    /// Null when there is nothing to say. What the manifest asks for is its author's text, so the sentence is shown inert.
    /// </summary>
    /// <param name="id">The plugin's id.</param>
    /// <param name="capabilities">Its capabilities, as the runtime answered them.</param>
    /// <param name="config">Its settings, as the runtime answered them: a variable that stands in for one that holds a value is not asked for (<see cref="StoodIn"/>).</param>
    public static string? Ungranted(string id, PluginCapabilitiesDto? capabilities, PluginConfigDto? config)
    {
        if (capabilities is null)
        {
            return null;
        }

        var asked = Asked(capabilities, config);
        if (asked.Count == 0)
        {
            return null;
        }

        var grantedAnything = new[]
        {
            capabilities.Exec?.Granted, capabilities.Http?.Granted, capabilities.Env?.Granted, capabilities.Api?.Granted,
            capabilities.Subscriptions?.Granted, capabilities.Files?.Granted,
        }.Any(granted => granted is { Count: > 0 });

        var sentence = new System.Text.StringBuilder(grantedAnything
            ? $"{id} is loaded and granted only part of what it asks for."
            : $"{id} is loaded and granted nothing.");
        foreach (var (key, verb, names) in asked)
        {
            sentence.Append(
                verb is null
                    ? $" It asks for directories to write to; grant one with `jason plugin grant {id} --files <absolute path> --actor human:<Name>`."
                : key == "Http" && capabilities.AnyGrantedHost == true
                    ? $" It asks to reach the host of the address it sends to: the one you set, or its default where it has one and you set none (its manifest names {string.Join(", ", names)}, its default or an example, which may not be that host). Grant that host with `jason plugin grant {id} --http <host[:port]> --actor human:<Name>`, the port only where it is not the scheme's default, in force at once."
                : $" It asks to {verb}: {string.Join(", ", names)}. Grant {(names.Count == 1 ? "it" : "them")} with `jason plugin grant {id} {GrantFlags[key]} --actor human:<Name>`, in force at once.");
        }

        return RenderText.Shown(sentence.ToString());
    }

    /// <summary>The flag of <c>jason plugin grant</c> that grants each capability, with its placeholder.</summary>
    private static readonly Dictionary<string, string> GrantFlags = new(StringComparer.Ordinal)
    {
        ["Exec"] = "--exec <program>",
        ["Http"] = "--http <host>",
        ["Env"] = "--env <name>",
        ["Api"] = "--api <family>",
        ["Subscriptions"] = "--subscription <kind>",
    };

    /// <summary>
    /// Each capability a plugin asks for and is granted nothing of, in the manifest's order: its key under
    /// <c>Plugins:Grants:&lt;id&gt;</c>, the verb that says it, and what it asks for. A capability granted part of what it
    /// asks for is not one of them. <c>Files</c> names nothing requested, since a manifest names no directory. A variable
    /// that stands in for a setting holding a value is not asked for (<see cref="StoodIn"/>): <c>plugin list --human</c>,
    /// <c>plugin install --human</c> and the status check <c>plugin_grants</c> all read this one list.
    /// </summary>
    internal static IReadOnlyList<(string Key, string? Verb, IReadOnlyList<string> Names)> Asked(PluginCapabilitiesDto capabilities, PluginConfigDto? config)
    {
        var stoodIn = StoodIn(config);
        var asked = new List<(string Key, string? Verb, IReadOnlyList<string> Names)>();
        void Ask(string key, string verb, IReadOnlyList<string>? requested, IReadOnlyList<string>? granted)
        {
            if (requested is { Count: > 0 } && granted is not { Count: > 0 })
            {
                asked.Add((key, verb, requested));
            }
        }

        Ask("Exec", "run", capabilities.Exec?.Requested?.Select(executable => executable.Name).ToList(), capabilities.Exec?.Granted);
        Ask("Http", "reach", capabilities.Http?.Requested, capabilities.Http?.Granted);
        Ask("Env", "read", capabilities.Env?.Requested?.Where(variable => !stoodIn.Contains(variable)).ToList(), capabilities.Env?.Granted);
        Ask("Api", "call", capabilities.Api?.Requested, capabilities.Api?.Granted);
        Ask("Subscriptions", "be told of", capabilities.Subscriptions?.Requested, capabilities.Subscriptions?.Granted);

        // A manifest names no directory, so there is nothing requested to name: it asks for places, and the person names them.
        if (capabilities.Files is { } files && files.Granted is not { Count: > 0 })
        {
            asked.Add(("Files", null, []));
        }

        return asked;
    }

    /// <summary>
    /// The variables a plugin does not need granted because the setting each stands in for holds a value: the
    /// <c>variable</c> of every setting the manifest declares whose key is among those set under
    /// <c>Plugins:Config:&lt;id&gt;</c>, by the settings file or a <c>JASON_</c> variable alike, the key matched without regard to
    /// case as the settings are. The plugin reads the key first and the variable only where the key says nothing, so a
    /// grant of it would add nothing, and asking for it sends a person who has done the set-up to do one more step.
    /// </summary>
    internal static IReadOnlySet<string> StoodIn(PluginConfigDto? config) =>
        (config?.Declared ?? [])
            .Where(entry => entry?.Variable is { Length: > 0 } && config!.Set is { } set && set.Contains(entry.Key, StringComparer.OrdinalIgnoreCase))
            .Select(entry => entry.Variable!)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The operations the plugin implements, two of them at most — the full list is in the JSON — and whether it reads
    /// its accounts' events, which is no operation a route carries.
    /// </summary>
    private static string? Operations(IReadOnlyList<string>? operations, IReadOnlyList<int>? events)
    {
        var listed = operations is not { Count: > 0 } ? null
            : operations.Count <= OperationsShown ? string.Join(", ", operations)
            : string.Join(", ", operations.Take(OperationsShown)) + " ...";
        return events is not { Count: > 0 } ? listed
            : listed is null ? "events"
            : listed + " + events";
    }

    /// <summary>Granted against requested for each capability: declaration is not permission, and it shows.</summary>
    private static string? Grants(PluginCapabilitiesDto? capabilities)
    {
        if (capabilities is null
            || (capabilities.Exec is null && capabilities.Http is null && capabilities.Env is null && capabilities.Api is null
                && capabilities.Subscriptions is null && capabilities.Files is null))
        {
            return null;
        }

        var exec = capabilities.Exec is null ? Absent : Counts(capabilities.Exec.Granted?.Count ?? 0, capabilities.Exec.Requested?.Count ?? 0);
        var http = capabilities.Http is null ? Absent : Counts(capabilities.Http.Granted?.Count ?? 0, capabilities.Http.Requested?.Count ?? 0);
        var env = capabilities.Env is null ? Absent : Counts(capabilities.Env.Granted?.Count ?? 0, capabilities.Env.Requested?.Count ?? 0);
        var subscriptions = capabilities.Subscriptions is null
            ? Absent
            : Counts(capabilities.Subscriptions.Granted?.Count ?? 0, capabilities.Subscriptions.Requested?.Count ?? 0);

        // The door is a handler's alone, so a plugin that asks for none keeps the line it always had.
        var line = $"exec {exec} | http {http} | env {env}";
        if (capabilities.Api is not null)
        {
            line += $" | api {Counts(capabilities.Api.Granted?.Count ?? 0, capabilities.Api.Requested?.Count ?? 0)}";
        }

        line += $" | subscriptions {subscriptions}";

        // A manifest names no place, so the directories granted stand alone, and a plugin that asks for none keeps its line.
        if (capabilities.Files is not null)
        {
            line += string.Create(CultureInfo.InvariantCulture, $" | files {capabilities.Files.Granted?.Count ?? 0}");
        }

        // A host the grant names beyond the declared ones counts as any grant does; the word that allows it stands beside them.
        return capabilities.AnyGrantedHost == true ? line + " | any_granted_host" : line;
    }

    private static string Counts(int granted, int requested) =>
        string.Create(CultureInfo.InvariantCulture, $"{granted}/{requested}");

    /// <summary>
    /// Where a problem is, the way the runtime's own error details spell it: the file is named exactly once. A
    /// field path (<c>kind</c>, <c>capabilities.http.hosts[1]</c>) gets the manifest in front of it; a YAML
    /// syntax error already carries <c>plugin.yaml#line:col</c> and is left alone.
    /// </summary>
    private static string Location(string directory, string path) =>
        path.StartsWith("plugin.yaml#", StringComparison.Ordinal) ? $"{directory}/{path}" : $"{directory}/plugin.yaml#{path}";
}
