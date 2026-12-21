using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Ids;
using Jason.Contracts.Json;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;

namespace Jason.Runtime.Notifications;

/// <summary>
/// <c>notification.test</c>: one test notification sent on one channel, now, as a person's own check of it — the toast, or
/// a plugin the settings name, whether its switch has it on or not, since a person checks a channel before turning it on.
/// The answer says what the channel did and whether it is on; a delivery that failed is an answer like any other.
/// </summary>
/// <remarks>
/// <para>
/// <b>One try, off the scan.</b> The channel is resolved alone from the settings in force and given the test inside the
/// request, through the sender's one try (<see cref="NotificationSender.AttemptAsync"/>): a channel that throws is its own
/// fault, ambiguous, and a transient failure is never tried again, so the answer comes back within the delivery's own
/// budget. Nothing of the notifier's governs it — no quiet time, no wait for a burst, no floor between two notifications, no
/// queue — and nothing of the notifier's is moved by it: its state, its watermark and the report's last outcomes are the
/// last real notification's. Once the channel is handed the test, the request's end no longer stops it: the try runs to its
/// end within the channel's own time limit and its line is written, since the test may already have reached the person.
/// </para>
/// <para>
/// <b>Refused where a notification would not be tried.</b> A name that is no channel, a plugin nothing names, a named
/// channel a notification would not be tried on, and every notification held off by <c>Notifications:Enabled</c> — off
/// means nothing is sent, a test included — are refused by the switch's own check, in words that say the channel cannot be
/// tested.
/// </para>
/// <para>
/// <b>A line of its own.</b> What the channel did is recorded in a <c>notification_tested</c> line under the person who
/// asked, the channel's outcome exactly as a <c>notification_sent</c> line records a channel, and no watermark: no reader
/// of <c>notification_sent</c> ever sees a test, so a test is never counted as a notification that reached anybody.
/// </para>
/// </remarks>
public sealed class NotificationTester(
    JasonDbContext db,
    JournalWriter journal,
    LiveSettings<NotificationsOptions> settings,
    PluginRegistry registry,
    JasonPaths paths,
    INotificationChannels channels)
{
    /// <summary>
    /// What a test says, in the shape of every pointer — a title, a summary and where to look — with nothing counted: it is
    /// within the delivery contract's bounds, and says it waits for nothing so that nobody looks for what is not there. It
    /// has nothing to open, so a toast that waits for its click is not held for it.
    /// </summary>
    public static NotificationMessage Message { get; } = new(
        "Jason",
        "A test notification from Jason: this channel works.",
        "Nothing is waiting for you.",
        Approvals: 0,
        Decisions: 0)
    {
        Opens = false,
    };

    public async Task<NotificationTestResponse> TestAsync(NotificationTestRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = Actors.Resolve(request.Actor);
        var channel = request.Channel?.Trim();

        var errors = new ValidationErrors();
        if (string.IsNullOrEmpty(channel))
        {
            errors.Add("channel", "required", "channel is required: toast, or the id of a notification plugin named in the settings.");
        }
        else if (channel != NotificationSwitch.Toast && !ManifestRules.IsPluginId(channel))
        {
            errors.Add("channel", "invalid", "channel is toast, or a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
        }

        if (request.Reason is not null && request.Reason.Trim().Length > PluginService.MaxReasonLength)
        {
            errors.Add("reason", "too_long", string.Create(CultureInfo.InvariantCulture, $"reason must be at most {PluginService.MaxReasonLength} characters."));
        }

        errors.ThrowIfAny();
        await ActorVerification.VerifyAsync(db, actor, cancellationToken).ConfigureAwait(false);
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

        var options = settings.Current;
        NotificationSwitch.Check(channel!, NotificationAct.Test, options, registry.Snapshot, paths);
        var on = channel == NotificationSwitch.Toast ? options.Toast : options.Plugins[channel!].Enabled;

        // Up to here a request that ended has sent nothing. From here the channel holds the test, and may already have shown
        // it, so the request's end no longer stops it: the channel's own time limit bounds the try, and the line that says
        // what it did is written whatever became of the request.
        cancellationToken.ThrowIfCancellationRequested();
        var notificationId = PublicId.New("ntf");
        var outcome = await NotificationSender.AttemptAsync(channels.Alone(options, channel!), Message, notificationId, CancellationToken.None).ConfigureAwait(false);
        var entry = NotificationLine.Entry(outcome);

        journal.Append(
            db,
            actor,
            JournalKinds.NotificationTested,
            campaign: null,
            key: channel,
            updated: new JsonObject { ["notification_id"] = notificationId, ["channel"] = entry.DeepClone() },
            reason: reason);
        await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

        return new NotificationTestResponse(notificationId, on, entry.Deserialize<ChannelOutcomeDto>(JasonJson.Options)!);
    }
}
