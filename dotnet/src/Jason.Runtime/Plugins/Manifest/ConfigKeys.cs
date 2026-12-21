using System.Text.Json.Nodes;
using Jason.Contracts.Operations;

namespace Jason.Runtime.Plugins.Manifest;

/// <summary>
/// A concrete key read as the declared setting it is for. <see cref="Destination"/> is the destination's name where the
/// key came through the setting's template, and null where the key is the setting's own.
/// </summary>
public sealed record ResolvedConfigKey(ConfigEntry Entry, string? Destination)
{
    /// <summary>Whether the key came through the setting's template rather than being its own key.</summary>
    public bool ThroughTemplate => Destination is not null;
}

/// <summary>
/// The keys a manifest's <c>config</c> section declares, read the one way every reader reads them: which declared setting
/// a concrete key a person writes is for, which of a plugin's settings hold a value, which of the required ones the
/// plugin will read and nothing gives it, and which of a setting's own texts it holds. No member answers a text a person
/// typed: a value is said only as one of the manifest's own texts.
/// </summary>
public static class ConfigKeys
{
    /// <summary>What a template names a destination by.</summary>
    public const string DestinationPlaceholder = "{destination}";

    /// <summary>The property of a notification channel's binding that names a destination, as every plugin that has one reads it.</summary>
    public const string DestinationProperty = "destination";

    /// <summary>
    /// The declared setting <paramref name="key"/> is read for, or null where it is read for none. First, a setting whose
    /// own key it is, without regard to case, as a configuration key is read; that wins over any template, so a Teams
    /// destination named <c>url</c> reads the key <c>url</c>, the account's own. Then a setting whose template's suffix
    /// ends it, without regard to case, where what stands before the suffix is a destination the binding's own
    /// <c>destination</c> property admits, matched under <paramref name="timing"/>: no pattern is composed for a key, so
    /// the keys admitted are exactly the ones the plugin reads for a destination a binding may name. The load allows no
    /// two templates whose suffixes end alike, so at most one can match.
    /// </summary>
    public static ResolvedConfigKey? Resolve(PluginManifest manifest, string key, PatternTiming timing)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(timing);

        if (manifest.Config is not { Count: > 0 } declared || key.Length == 0)
        {
            return null;
        }

        if (declared.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) is { } own)
        {
            return new ResolvedConfigKey(own, null);
        }

        if (DestinationSchema(manifest.Binding) is not { } schema)
        {
            return null;
        }

        foreach (var entry in declared)
        {
            if (entry.DestinationSuffix is not { } suffix || key.Length <= suffix.Length || !key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var destination = key[..^suffix.Length];
            return SchemaValidator.Validate(JsonValue.Create(destination), schema, timing).Count == 0
                ? new ResolvedConfigKey(entry, destination)
                : null;
        }

        return null;
    }

    /// <summary>
    /// The binding's <c>destination</c> property where it is text held to a pattern, the one shape a template can be read
    /// against; null otherwise.
    /// </summary>
    internal static JsonObject? DestinationSchema(JsonObject? binding) =>
        binding?["properties"] is JsonObject properties
        && properties[DestinationProperty] is JsonObject destination
        && IsText(destination["type"], "string")
        && IsText(destination["pattern"], expected: null)
            ? destination
            : null;

    /// <summary>
    /// The keys under <c>Plugins:Config:&lt;id&gt;</c> that hold a value in force, declared or not: names spelled as in
    /// force and sorted without regard to case. A key written as empty text holds nothing a plugin would read.
    /// </summary>
    public static IReadOnlyList<string> Set(IReadOnlyDictionary<string, string> config)
    {
        ArgumentNullException.ThrowIfNull(config);

        return
        [
            .. config
                .Where(pair => pair.Value.Length > 0)
                .Select(pair => pair.Key)
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(key => key, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// The variables that stand in for declared settings and that <paramref name="granted"/> holds and
    /// <paramref name="environment"/> gives text, in the manifest's order: names only, since only whether one is there is
    /// ever said.
    /// </summary>
    public static IReadOnlyList<string> PresentVariables(IReadOnlyList<ConfigEntry>? declared, IReadOnlyCollection<string> granted, IReadOnlyDictionary<string, string> environment)
    {
        ArgumentNullException.ThrowIfNull(granted);
        ArgumentNullException.ThrowIfNull(environment);

        return
        [
            .. (declared ?? [])
                .Select(entry => entry.Variable)
                .OfType<string>()
                .Where(variable => granted.Contains(variable, StringComparer.Ordinal)
                    && environment.TryGetValue(variable, out var value)
                    && value.Length > 0),
        ];
    }

    /// <summary>
    /// The keys of the required settings the plugin will read and that nothing gives it, in the manifest's order; null where
    /// the manifest has no section. Where a notification channel is named with a binding whose <c>destination</c> is text,
    /// a setting with a template is read by its template with that name in place and nothing stands in for it, as the
    /// plugin's own code reads it; otherwise a setting is read by its own key, and its variable, where one present is
    /// granted, gives it too.
    /// </summary>
    /// <param name="declared">The manifest's settings.</param>
    /// <param name="config">The plugin's configuration as the load froze it; a key is matched without regard to case.</param>
    /// <param name="variables">The variables <see cref="PresentVariables"/> found.</param>
    /// <param name="binding">The binding the plugin is named with as a notification channel; null where it is not named.</param>
    public static IReadOnlyList<string>? Missing(IReadOnlyList<ConfigEntry>? declared, IReadOnlyDictionary<string, string> config, IReadOnlyCollection<string> variables, JsonNode? binding)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(variables);

        if (declared is null)
        {
            return null;
        }

        var destination = DestinationOf(binding);
        var missing = new List<string>();
        foreach (var entry in declared.Where(entry => entry.Required))
        {
            var key = KeyRead(entry, destination);
            var standsIn = !ReadForDestination(entry, destination) && entry.Variable is { } variable && variables.Contains(variable, StringComparer.Ordinal);
            if (Text(config, key) is not { Length: > 0 } && !standsIn)
            {
                missing.Add(key);
            }
        }

        return missing;
    }

    /// <summary>
    /// Which of the setting's own texts the key the plugin will read holds, as <see cref="Missing"/> names that key: the
    /// manifest's string, never the settings' one; null where the setting lists no texts, where the key holds nothing, and
    /// where it holds a text that equals none of them exactly, whoever wrote it. A stand-in variable is never read for it.
    /// </summary>
    /// <param name="entry">The declared setting.</param>
    /// <param name="config">The plugin's configuration as the load froze it; a key is matched without regard to case.</param>
    /// <param name="destination">The destination the plugin's channel is named with; null where it names none.</param>
    public static string? Chosen(ConfigEntry entry, IReadOnlyDictionary<string, string> config, string? destination)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(config);

        return entry.Values is { } texts && Text(config, KeyRead(entry, destination)) is { } text
            ? texts.FirstOrDefault(own => string.Equals(own, text, StringComparison.Ordinal))
            : null;
    }

    /// <summary>The destination a notification channel's binding names, where its <c>destination</c> is text; null otherwise.</summary>
    public static string? DestinationOf(JsonNode? binding) =>
        binding is JsonObject named && named[DestinationProperty] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

    /// <summary>The key the plugin reads a setting by: its template with the destination in place, where both are there, else its own.</summary>
    private static string KeyRead(ConfigEntry entry, string? destination) =>
        ReadForDestination(entry, destination) ? entry.KeyFor(destination!) : entry.Key;

    private static bool ReadForDestination(ConfigEntry entry, string? destination) =>
        destination is not null && entry.DestinationKey is not null;

    /// <summary>The text a key holds, compared without regard to case whatever the dictionary's own comparer is; null where none is written.</summary>
    private static string? Text(IReadOnlyDictionary<string, string> config, string key) =>
        config.FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    private static bool IsText(JsonNode? node, string? expected) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && (expected is null || string.Equals(text, expected, StringComparison.Ordinal));
}
