using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Routing;

namespace Jason.Runtime.Plugins.Registry;

/// <summary>
/// A plugin's settings from the command line: <c>plugin.set_config</c> gives one setting the plugin's manifest declares a
/// value under <c>Plugins:Config:&lt;id&gt;</c>, and <c>plugin.unset_config</c> takes it out. Each writes the settings
/// file through the runtime's one writer of it, which keeps every byte it does not own, and runs the plugin reload in the
/// same act, so the setting is in force when the request answers; a reload that refuses puts the file back.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stricter than the file.</b> A key written into the file by hand that the manifest does not declare still reaches the
/// plugin; these verbs refuse one (<c>config_key_undeclared</c>), for a set and an unset alike, since a verb that writes
/// what no declared setting reads misleads whoever ran it. A key is read as <see cref="ConfigKeys.Resolve"/> reads it, a
/// setting's own or the one its template makes for a destination the plugin's binding admits. A member the file already
/// holds for that key keeps the file's spelling and takes the value in place; a key the file does not hold is written as
/// the manifest spells it. The file never holds the key twice.
/// </para>
/// <para>
/// <b>The state asked for.</b> A set the file already holds and an unset of a key it does not hold write nothing and
/// answer success; one the load has not frozen yet, written or taken out by hand, is put in force by the same request.
/// </para>
/// <para>
/// <b>A value is a secret of the invocation.</b> No answer, refusal, journal line or log holds it: a refusal names the
/// field and the rule, the line names the declared setting and whether it held a value, and the writer logs its section
/// alone. A key a destination shaped holds a person's text, so the line names the setting it is for and says that a
/// destination shaped the key, never the key itself.
/// </para>
/// </remarks>
public sealed class PluginConfigService(
    JasonDbContext db,
    JournalWriter journal,
    PluginRegistry plugins,
    PluginService reload,
    ReloadGate gate,
    SettingsWriter writer,
    SettingsFile settingsFile,
    PatternTiming timing)
{
    /// <summary>The longest text a setting is given: far beyond any token, address or id a plugin reads.</summary>
    public const int MaxValueLength = 4000;

    /// <summary>A setting, as <c>plugin set-config</c> and <c>plugin unset-config</c> write it, in the put-back's sentences.</summary>
    internal static PutBackNouns SettingNouns { get; } = new("setting", "settings", "took back", "the setting was not changed");

    public async Task<PluginRegistryDto> SetAsync(PluginSetConfigRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new ValidationErrors();
        var (actor, reason, id, key) = Read(request.Actor, request.Reason, request.PluginId, request.Key, errors);
        var value = Value(request.Value, errors);
        errors.ThrowIfAny();
        await ActorVerification.VerifyAsync(db, actor, cancellationToken).ConfigureAwait(false);
        return await WriteAsync(id, key, value, actor, reason, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PluginRegistryDto> UnsetAsync(PluginUnsetConfigRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new ValidationErrors();
        var (actor, reason, id, key) = Read(request.Actor, request.Reason, request.PluginId, request.Key, errors);
        errors.ThrowIfAny();
        await ActorVerification.VerifyAsync(db, actor, cancellationToken).ConfigureAwait(false);
        return await WriteAsync(id, key, value: null, actor, reason, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The one shape of both, <paramref name="value"/> null for an unset: under the reload gate, the key is resolved against
    /// the manifest the gate holds, the settings writer sets or takes out the one key, and the reload freezes it with a
    /// <c>plugin_config_updated</c> line in the same save as its <c>plugins_reloaded</c>, written only where the text in
    /// force under that key changed. A file the edit left as it was is reloaded only where the text in force is not already
    /// what the file says; otherwise nothing is activated, and the answer is <c>plugin.list</c>'s with <c>activated</c> false.
    /// </summary>
    private async Task<PluginRegistryDto> WriteAsync(string id, string key, string? value, ActorRef actor, string? reason, CancellationToken cancellationToken)
    {
        await gate.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The manifest is the one the write reads under the gate, so no reload between the check and the write can
            // replace it with one that does not declare the setting.
            var before = plugins.Snapshot;
            var loaded = before.Find(id) ?? throw DomainErrors.PluginNotFound(id, "no setting was written");
            var resolved = Resolved(loaded.Manifest, key);
            if (value is not null && resolved.Entry.Values is { } texts && !texts.Contains(value, StringComparer.Ordinal))
            {
                throw new ValidationException(
                    [new ErrorDetail("value", "not_allowed", $"value must be one of the texts the setting lists: {string.Join(", ", texts)}.")]);
            }

            var written = resolved.ThroughTemplate ? resolved.Entry.KeyFor(resolved.Destination!) : resolved.Entry.Key;
            var path = Path(id, written);
            return await writer.WriteAsync(
                held => value is not null ? [SettingsEdit.Set(path, JsonValue.Create(value))]
                    : InFile(held, path) ? Removal(id, path)
                    : [],
                [path],
                PluginsOptions.Section,
                async (wrote, token) =>
                {
                    if (!wrote && string.Equals(Held(loaded, written), value, StringComparison.Ordinal))
                    {
                        return reload.List() with { Activated = false };
                    }

                    var (answer, _) = await reload.ReloadHeldAsync(
                        actor,
                        reason,
                        wrote ? null : settingsFile.Read(),
                        recordRefusal: !wrote,
                        routeRefusal: null,
                        besides: (now, _) =>
                        {
                            var old = Held(before.Find(id), written);
                            var updated = Held(now.Find(id), written);
                            if (!string.Equals(old, updated, StringComparison.Ordinal))
                            {
                                journal.Append(
                                    db,
                                    actor,
                                    JournalKinds.PluginConfigUpdated,
                                    campaign: null,
                                    key: $"{id}/{resolved.Entry.Key}",
                                    old: new JsonObject { ["set"] = old is not null },
                                    updated: Recorded(id, resolved, set: updated is not null),
                                    reason: reason);
                            }
                        },
                        token).ConfigureAwait(false);
                    return answer;
                },
                (refused, putBack, held) => RouteService.PutBackSaid(
                    refused,
                    putBack,
                    value is null ? GlobalRouteWrite.TakenAway : InFile(held, path) ? GlobalRouteWrite.Replaced : GlobalRouteWrite.Added,
                    SettingNouns),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Semaphore.Release();
        }
    }

    /// <summary>The request's common half, checked: the actor, the reason, the plugin's id and the key, each required.</summary>
    private static (ActorRef Actor, string? Reason, string Id, string Key) Read(ActorRef? claimed, string? reason, string? id, string? key, ValidationErrors errors)
    {
        var actor = Actors.Resolve(claimed);
        if (reason is not null && reason.Trim().Length > PluginService.MaxReasonLength)
        {
            errors.Add("reason", "too_long", string.Create(CultureInfo.InvariantCulture, $"reason must be at most {PluginService.MaxReasonLength} characters."));
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            errors.Add("plugin_id", "required", "plugin_id is required: the plugin whose setting this is.");
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            errors.Add("key", "required", "key is required: the key of a setting the plugin's manifest declares, or the key its template makes for a destination.");
        }

        return (actor, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(), id?.Trim() ?? string.Empty, key?.Trim() ?? string.Empty);
    }

    /// <summary>
    /// The text a setting is given, checked: one line a person pasted, of at most <see cref="MaxValueLength"/> characters.
    /// Each rule it breaks is said by the field and the rule, never the text, and at most one is said.
    /// </summary>
    private static string Value(string? value, ValidationErrors errors)
    {
        if (string.IsNullOrEmpty(value))
        {
            errors.Add("value", "required", "value is required: the text the setting holds, on standard input to jason plugin set-config.");
            return string.Empty;
        }

        if (value.Length > MaxValueLength)
        {
            errors.Add("value", "too_long", string.Create(CultureInfo.InvariantCulture, $"value must be at most {MaxValueLength} characters."));
        }
        else if (value.Any(char.IsControl))
        {
            errors.Add("value", "invalid", "value must hold no control character: a line break, a tab or another control character is no part of a setting's text.");
        }
        else if (!Paired(value))
        {
            errors.Add("value", "invalid", "value must hold no half of a surrogate pair, which no settings file can hold.");
        }
        else if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
        {
            errors.Add("value", "invalid", "value must not begin or end with white space, which a paste often carries and no setting's text holds.");
        }

        return value;
    }

    /// <summary>Whether every surrogate in the text is one of a pair: anything else cannot be written as UTF-8 and read back the same.</summary>
    private static bool Paired(string text)
    {
        for (var at = 0; at < text.Length; at++)
        {
            if (char.IsHighSurrogate(text[at]) && at + 1 < text.Length && char.IsLowSurrogate(text[at + 1]))
            {
                at++;
            }
            else if (char.IsSurrogate(text[at]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The declared setting the key is read for, or the refusal: <c>config_key_undeclared</c> for a key no setting reads,
    /// and the answer to send again for a destination whose match never finished, which is no refusal of the key.
    /// </summary>
    private ResolvedConfigKey Resolved(PluginManifest manifest, string key)
    {
        var resolution = ConfigKeys.Resolve(manifest, key, timing);
        if (resolution.Unmeasured)
        {
            var unmeasured = new ValidationErrors();
            unmeasured.Unmeasured(
                "key",
                "The destination this key is made for was not measured against the plugin's binding: its pattern did not finish matching in time, twice.");
            unmeasured.ThrowIfAny();
        }

        return resolution.Key ?? throw DomainErrors.ConfigKeyUndeclared(Undeclared(manifest));
    }

    /// <summary>
    /// The sentence of a key the manifest does not declare, saying what it does declare where it declares anything. The key
    /// itself is never quoted: a value given by habit in its place would be printed back where a transcript keeps it.
    /// </summary>
    private static string Undeclared(PluginManifest manifest)
    {
        var declared = manifest.Config ?? [];
        if (declared.Count == 0)
        {
            return $"{manifest.Id}'s manifest declares no settings, so nothing was written; a key a plugin reads without declaring it is written into the settings file by hand.";
        }

        var said = $"{manifest.Id}'s manifest declares no such setting, so nothing was written; it declares: {string.Join(", ", declared.Select(entry => entry.Key))}";
        var templates = declared.Where(entry => entry.DestinationKey is not null).Select(entry => entry.DestinationKey!).ToList();
        return templates.Count > 0 && ConfigKeys.DestinationSchema(manifest.Binding) is not null
            ? $"{said}; and for a destination its binding admits: {string.Join(", ", templates)}."
            : $"{said}.";
    }

    /// <summary>The text in force under a key in one snapshot, as the plugin reads it: null where it holds none, or no text.</summary>
    private static string? Held(LoadedPlugin? plugin, string key) =>
        plugin is not null && plugin.Config.TryGetValue(key, out var text) && text.Length > 0 ? text : null;

    /// <summary>Whether the file, as the configuration system flattens it, holds anything at the path: a text, a null, an object or a list.</summary>
    private static bool InFile(IReadOnlyDictionary<string, string?> held, string path) =>
        held.Keys.Any(key => string.Equals(key, path, StringComparison.OrdinalIgnoreCase)
            || key.StartsWith(path + ":", StringComparison.OrdinalIgnoreCase));

    private static string Path(string id, string key) => $"{PluginsOptions.Section}:{nameof(PluginsOptions.Config)}:{id}:{key}";

    /// <summary>The key taken out, and each object it leaves empty with it, as a revoke takes the last grant of a list.</summary>
    private static IReadOnlyList<SettingsEdit> Removal(string id, string path) =>
    [
        SettingsEdit.Remove(path),
        SettingsEdit.RemoveIfEmpty($"{PluginsOptions.Section}:{nameof(PluginsOptions.Config)}:{id}"),
        SettingsEdit.RemoveIfEmpty($"{PluginsOptions.Section}:{nameof(PluginsOptions.Config)}"),
        SettingsEdit.RemoveIfEmpty(PluginsOptions.Section),
    ];

    /// <summary>
    /// What the line records of the setting after the act: the plugin, the declared setting's own key, whether a
    /// destination shaped the key the act wrote, and whether the setting holds a value. Never the key a destination shaped.
    /// </summary>
    private static JsonObject Recorded(string id, ResolvedConfigKey resolved, bool set) => new()
    {
        ["plugin"] = id,
        ["entry"] = resolved.Entry.Key,
        ["destination"] = resolved.ThroughTemplate,
        ["set"] = set,
    };
}
