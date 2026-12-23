using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Notifications;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Notifications.Desktop;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;

namespace Jason.Runtime.Notifications;

/// <summary>
/// <c>notification.name</c>: one notification plugin named as a channel, with the binding that says where it delivers,
/// through the runtime rather than by a hand edit of the settings file. The binding is written whole to
/// <c>Notifications:Plugins:&lt;id&gt;:Binding</c> through the runtime's one writer of the file
/// (<see cref="SettingsWriter"/>), which keeps every byte it does not own, and the act answers once it is in force, with
/// the notification section of <c>system.info</c> as it then stands.
/// </summary>
/// <remarks>
/// <para>
/// <b>A binding a notification will try.</b> Before anything is written, the plugin and the binding meet the checks a
/// notification meets before anything is launched (<see cref="Plugins.PluginNotificationChannel.BeforeLaunch"/>), in its
/// order: a plugin that is not loaded or does not declare the delivery contract is refused as the switches refuse it, then
/// a binding with a property named like a credential, one too large, and one the plugin's own schema refuses. The binding
/// is checked as the settings file will hand it to the plugin, read back the way a reload reads it — a string of digits
/// as a number, an empty object as nothing — since that is what a notification is given; keys the file could not read
/// back at all are refused on the field.
/// </para>
/// <para>
/// <b>Where, not whether.</b> The channel's switch, <c>Enabled</c>, is left as it stands, so a plugin named for the first
/// time is on and one a person turned off stays off; and naming is written while every notification is held off by
/// <c>Notifications:Enabled</c>, since it changes where a notification goes and not whether one goes. The toast takes no
/// binding and is no name of this act's.
/// </para>
/// <para>
/// <b>In force, or put back — the switch's order.</b> Where the section in force does not then hold the binding asked for,
/// the act is refused as <c>setting_not_in_force</c> and the file is put back. Every act that changes the binding in force
/// is journaled as <c>notification_channel_named</c> by the names of the properties the plugin's binding schema declares,
/// and a count of the rest, never their values — a topic on a public server is as good as a password, and a name a schema
/// left open can be a person's own text — the line saved inside the writer's act.
/// </para>
/// </remarks>
public sealed class NotificationNaming(
    JasonDbContext db,
    JournalWriter journal,
    ReloadGate gate,
    SettingsWriter writer,
    SettingsFile settingsFile,
    LiveSettings<NotificationsOptions> settings,
    PluginRegistry registry,
    JasonPaths paths,
    NotificationStatus status,
    Presence presence)
{
    /// <summary>The setting a plugin's binding is written to, as the configuration system spells its path.</summary>
    public static string Setting(string channel) =>
        $"{NotificationsOptions.Section}:{nameof(NotificationsOptions.Plugins)}:{channel}:{nameof(NotificationPluginEntry.Binding)}";

    public async Task<NotificationsInfo> NameAsync(NotificationNameRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = Actors.Resolve(request.Actor);
        var channel = request.Channel?.Trim();
        var binding = request.Binding?.DeepClone().AsObject() ?? [];

        var errors = new ValidationErrors();
        if (string.IsNullOrEmpty(channel))
        {
            errors.Add("channel", "required", "channel is required: the id of a notification plugin installed in this data directory.");
        }
        else if (channel == NotificationSwitch.Toast)
        {
            errors.Add("channel", "invalid", "channel is a notification plugin's id: the toast takes no binding, and jason notification enable toast turns it on.");
        }
        else if (!ManifestRules.IsPluginId(channel))
        {
            errors.Add("channel", "invalid", "channel is a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
        }

        if (request.Reason is not null && request.Reason.Trim().Length > PluginService.MaxReasonLength)
        {
            errors.Add("reason", "too_long", string.Create(CultureInfo.InvariantCulture, $"reason must be at most {PluginService.MaxReasonLength} characters."));
        }

        // What a notification would be given: the binding read back from the file the way a reload reads it.
        if (!RoutesOptions.TryCarry(binding, out var carried))
        {
            errors.Add(
                "binding",
                "not_representable",
                "binding holds keys that differ only in case, which the settings file reads as one key written twice and could not read again; give each key once.");
        }

        errors.ThrowIfAny();
        await ActorVerification.VerifyAsync(db, actor, cancellationToken).ConfigureAwait(false);
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var setting = Setting(channel!);
        var asked = carried ?? new JsonObject();

        await gate.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Check(channel!, carried);
            var before = Named(settings.Current, channel!);
            return await writer.WriteAsync(
                [SettingsEdit.Set(setting, binding)],
                NotificationsOptions.Section,
                async (wrote, token) =>
                {
                    // A write has just loaded the file under the settings lock; a file left as it was is read now, as the
                    // switch reads it, since its watch may not yet have told the runtime of a hand edit.
                    if (!wrote)
                    {
                        settingsFile.Read();
                    }

                    var now = Named(settings.Current, channel!);
                    if (now is null || !JsonNode.DeepEquals(now, asked))
                    {
                        throw DomainErrors.SettingNotInForce(setting, NotificationsOptions.Section);
                    }

                    if (before is null || !JsonNode.DeepEquals(before, now))
                    {
                        var declared = Declared(registry.Snapshot.Find(channel!)?.Manifest.Binding);
                        journal.Append(
                            db,
                            actor,
                            JournalKinds.NotificationChannelNamed,
                            campaign: null,
                            key: setting,
                            old: before is null ? null : Properties(before, declared),
                            updated: Properties(now, declared),
                            reason: reason);
                        await db.SaveChangesAsync(token).ConfigureAwait(false);
                    }

                    return status.Info(settings.Current, presence, registry.Snapshot);
                },
                (refused, putBack, _) => NotificationSwitch.PutBackSaid(refused, putBack, "binding"),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Semaphore.Release();
        }
    }

    /// <summary>
    /// What refuses before anything is written: a name that is no plugin installed here, a plugin that could not deliver,
    /// and a binding a notification would not be tried with — the one check a notification, the switch and the report make.
    /// </summary>
    private void Check(string channel, JsonNode? carried)
    {
        var plugins = registry.Snapshot;
        NotificationSwitch.Installed(channel, plugins, paths);
        var (word, detail) = NotificationStatus.Readiness(channel, new NotificationPluginEntry { Binding = carried }, plugins);
        if (word is NotAttemptedReasons.Unavailable or NotAttemptedReasons.NotDeclared)
        {
            throw DomainErrors.NotificationChannelNotNamed(channel, word, detail, NotificationAct.Name);
        }

        if (word != ChannelReadiness.Ready)
        {
            throw DomainErrors.NotificationBindingRefused(channel, detail);
        }
    }

    /// <summary>The binding the settings in force hand the plugin, the empty object where they name it with none; null where they do not name it.</summary>
    private static JsonNode? Named(NotificationsOptions options, string channel) =>
        options.Plugins.TryGetValue(channel, out var entry) ? entry.Binding ?? new JsonObject() : null;

    /// <summary>The names a binding schema declares under <c>properties</c>: none where the plugin has no schema.</summary>
    private static HashSet<string> Declared(JsonObject? schema) =>
        new((schema?["properties"] as JsonObject ?? []).Select(property => property.Key), StringComparer.Ordinal);

    /// <summary>
    /// A binding as its line records it: the names of its properties the schema declares, in ordinal order, and how many
    /// others it holds, never a value. A schema may leave its properties open, and a name it does not declare is the
    /// person's own text, so it is counted and never named.
    /// </summary>
    private static JsonObject Properties(JsonNode binding, HashSet<string> declared)
    {
        var names = (binding as JsonObject ?? []).Select(member => member.Key).ToList();
        return new JsonObject
        {
            ["properties"] = new JsonArray(
                [.. names.Where(declared.Contains).Order(StringComparer.Ordinal).Select(name => (JsonNode?)JsonValue.Create(name))]),
            ["undeclared"] = names.Count(name => !declared.Contains(name)),
        };
    }
}
