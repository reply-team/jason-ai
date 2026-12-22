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
/// What <see cref="ConfigKeys.Resolve"/> found for a concrete key: the declared setting it is read for, or none; and
/// whether the answer is unmeasured, where the destination's match never finished, which is a question the call could not
/// answer and never a refusal of the key.
/// </summary>
public sealed record ConfigKeyResolution(ResolvedConfigKey? Key, bool Unmeasured)
{
    /// <summary>A key read for no declared setting, measured.</summary>
    public static ConfigKeyResolution Undeclared { get; } = new(null, Unmeasured: false);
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
    /// The keywords at a binding's root that would hold its <c>destination</c> beyond that property's own schema. A template
    /// is read against the property alone, so a binding with any of them takes no template: a destination the property
    /// admits and the root refuses would give keys no channel can read.
    /// </summary>
    private static readonly string[] RootConstraints = ["allOf", "anyOf", "oneOf", "not", "$ref", "enum", "const"];

    /// <summary>The two separators no key a setting is read by may hold: the environment's <c>__</c> and the configuration's <c>:</c>.</summary>
    private static readonly string[] Separators = ["__", ":"];

    /// <summary>
    /// The declared setting <paramref name="key"/> is read for, or null where it is read for none. First, a setting whose
    /// own key it is, without regard to case, as a configuration key is read; that wins over any template, so a Teams
    /// destination named <c>url</c> reads the key <c>url</c>, the account's own. Then a setting whose template's suffix
    /// ends it, without regard to case, where what stands before the suffix is a destination the binding's own
    /// <c>destination</c> property admits, matched under <paramref name="timing"/>: no pattern is composed for a key, so
    /// the keys admitted are exactly the ones the plugin reads for a destination a binding may name. The load allows a
    /// template only where nothing beyond that property holds the destination, and no two templates whose suffixes end
    /// alike, so at most one can match. A key holding <c>__</c> or <c>:</c> is read for no template: no variable of the
    /// environment could spell it, since a variable's <c>__</c> is read as <c>:</c>, which the configuration reads as a
    /// path's separator, as it reads a <c>:</c> in a settings file; and a key holding <c>__</c> that a settings file holds
    /// by hand is one no verb writes. A channel whose binding names a destination a template would make such a key of is
    /// never ready (<see cref="ReadForNoSetting"/>). Where the destination's match
    /// never finished, the answer is unmeasured: a question this call could not answer, never a refusal of the key.
    /// </summary>
    public static ConfigKeyResolution Resolve(PluginManifest manifest, string key, PatternTiming timing)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(timing);

        if (manifest.Config is not { Count: > 0 } declared || key.Length == 0)
        {
            return ConfigKeyResolution.Undeclared;
        }

        if (declared.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) is { } own)
        {
            return new ConfigKeyResolution(new ResolvedConfigKey(own, null), Unmeasured: false);
        }

        if (DestinationSchema(manifest.Binding) is not { } schema || Separators.Any(separator => key.Contains(separator, StringComparison.Ordinal)))
        {
            return ConfigKeyResolution.Undeclared;
        }

        foreach (var entry in declared)
        {
            if (entry.DestinationSuffix is not { } suffix || key.Length <= suffix.Length || !key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var destination = key[..^suffix.Length];
            var problems = SchemaValidator.Validate(JsonValue.Create(destination), schema, timing);
            return problems.Count == 0
                ? new ConfigKeyResolution(new ResolvedConfigKey(entry, destination), Unmeasured: false)
                : new ConfigKeyResolution(null, SchemaValidator.Unmeasured(problems));
        }

        return ConfigKeyResolution.Undeclared;
    }

    /// <summary>
    /// The destination a notification channel's binding names, read through the check a key is resolved by: where the
    /// binding's <c>destination</c> is text and every setting with a template resolves, by the key it would be read by,
    /// to that setting for that destination. Null otherwise, and then every setting is read by its own key, so no key is
    /// ever shaped from a name the plugin's binding refuses or no verb could set. A destination whose match never finished
    /// reads as none too: a read is never held up for it.
    /// </summary>
    public static string? NamedDestination(PluginManifest manifest, JsonNode? binding, PatternTiming timing) =>
        Reading(manifest, binding, timing) is { Read: true } reading ? reading.Destination : null;

    /// <summary>
    /// Whether the binding names, as text, a destination that some setting with a template is not read for by the key its
    /// template makes of it, every match finished: where <see cref="NamedDestination"/> answers null for a text
    /// destination on a manifest with templates, and not because a match never finished. The plugin reads that key and
    /// finds nothing, and no verb can set it, so a channel named with such a binding is never ready.
    /// </summary>
    public static bool ReadForNoSetting(PluginManifest manifest, JsonNode? binding, PatternTiming timing) =>
        Reading(manifest, binding, timing) is { Destination: not null, Read: false, Unmeasured: false };

    /// <summary>
    /// What the binding's text destination comes to against the manifest's templates: none, where there is no template or
    /// no text; read, where every template's key resolves to its own setting; and otherwise not read, measured where some
    /// template's key resolved to another setting or none with every match finished.
    /// </summary>
    private static (string? Destination, bool Read, bool Unmeasured) Reading(PluginManifest manifest, JsonNode? binding, PatternTiming timing)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(timing);

        var templates = (manifest.Config ?? []).Where(entry => entry.DestinationKey is not null).ToList();
        if (templates.Count == 0 || DestinationOf(binding) is not { } destination)
        {
            return (null, false, false);
        }

        var unmeasured = false;
        foreach (var entry in templates)
        {
            var resolution = Resolve(manifest, entry.KeyFor(destination), timing);
            if (ReferenceEquals(resolution.Key?.Entry, entry))
            {
                continue;
            }

            if (!resolution.Unmeasured)
            {
                return (destination, false, false);
            }

            unmeasured = true;
        }

        return (destination, !unmeasured, unmeasured);
    }

    /// <summary>
    /// The binding's <c>destination</c> property where it is text held to a pattern and nothing beyond it holds the
    /// destination (<see cref="HeldElsewhere"/>), the one shape a template can be read against; null otherwise.
    /// </summary>
    internal static JsonObject? DestinationSchema(JsonObject? binding) =>
        TextDestination(binding) is { } destination && HeldElsewhere(binding!, destination) is null ? destination : null;

    /// <summary>The binding's <c>destination</c> property where it is text held to a pattern; null otherwise.</summary>
    internal static JsonObject? TextDestination(JsonObject? binding) =>
        binding?["properties"] is JsonObject properties
        && properties[DestinationProperty] is JsonObject destination
        && IsText(destination["type"], "string")
        && IsText(destination["pattern"], expected: null)
            ? destination
            : null;

    /// <summary>
    /// What, beyond the <c>destination</c> property's own schema, holds the destination: a keyword at the binding's root
    /// that constrains the whole binding, or a reference inside the property, which the property read alone cannot
    /// resolve. Null where the property says everything, which is the only binding a template is read against.
    /// </summary>
    internal static string? HeldElsewhere(JsonObject binding, JsonObject destination)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(destination);

        return RootConstraints.FirstOrDefault(binding.ContainsKey) is { } keyword
            ? $"the binding's root holds {keyword}"
            : HoldsReference(destination) ? "the destination property holds a $ref" : null;
    }

    private static bool HoldsReference(JsonNode? node) => node switch
    {
        JsonObject schema => schema.ContainsKey("$ref") || schema.Any(member => HoldsReference(member.Value)),
        JsonArray list => list.Any(HoldsReference),
        _ => false,
    };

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
    /// <param name="destination">The destination the plugin's channel is named with, as <see cref="NamedDestination"/> reads it; null where it names none.</param>
    public static IReadOnlyList<string>? Missing(IReadOnlyList<ConfigEntry>? declared, IReadOnlyDictionary<string, string> config, IReadOnlyCollection<string> variables, string? destination)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(variables);

        if (declared is null)
        {
            return null;
        }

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
    /// <param name="destination">The destination the plugin's channel is named with, as <see cref="NamedDestination"/> reads it; null where it names none.</param>
    public static string? Chosen(ConfigEntry entry, IReadOnlyDictionary<string, string> config, string? destination)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(config);

        return entry.Values is { } texts && Text(config, KeyRead(entry, destination)) is { } text
            ? texts.FirstOrDefault(own => string.Equals(own, text, StringComparison.Ordinal))
            : null;
    }

    /// <summary>The destination a notification channel's binding names, where its <c>destination</c> is text, unchecked; null otherwise.</summary>
    private static string? DestinationOf(JsonNode? binding) =>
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
