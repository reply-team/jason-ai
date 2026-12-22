using Jason.Contracts.Api;
using Jason.Contracts.Notifications;

namespace Jason.Cli.Human;

/// <summary>
/// <c>--human</c> rendering for the notification verbs: the channels as the runtime's report says them once a switch or a
/// name is in force, and what one channel did with a test. A body that is not what the verb answers renders as null, and
/// the runner prints it as it came.
/// </summary>
public static class NotificationRenderers
{
    /// <summary>
    /// Whether notifications are on as a whole, then one line per channel: its name, on or off, and what keeps it from
    /// reaching anybody — a plugin channel that could not deliver now, or a toast with no desktop or one the operating
    /// system did not show, which is the person's own switch there and not this one.
    /// </summary>
    public static string? Channels(string json)
    {
        var report = RenderText.Read<NotificationsInfo>(json);
        if (report?.Channels is null)
        {
            return null;
        }

        var width = report.Channels.Select(channel => channel.Channel.Length).DefaultIfEmpty(0).Max() + 3;
        return RenderText.Lines(
        [
            report.Enabled ? "Notifications: on" : "Notifications: off (Notifications:Enabled is false in the settings file)",
            .. report.Channels.Select(channel => (channel.Channel.PadRight(width) + (channel.On ? "on" : "off").PadRight(5) + Note(channel)).TrimEnd()),
        ]);
    }

    /// <summary>
    /// What one channel did with a test, in a line: delivered, with the plugin's receipt where it gave one; failed, with
    /// the code, the class and the detail; not shown by the operating system, or not tried, with the reason. A channel
    /// turned off is said to be off on a second line, since it was tried all the same. The detail is the plugin's text and
    /// the receipt the provider's, so the line is shown by the one rule the human views hold for text somebody else wrote.
    /// </summary>
    public static string? Test(string json)
    {
        var answer = RenderText.Read<NotificationTestResponse>(json);
        if (answer?.Channel is not { } channel)
        {
            return null;
        }

        var said = channel.Outcome switch
        {
            ChannelResults.Delivered => channel.Receipt is { } receipt ? $"delivered (receipt {receipt})" : "delivered",
            ChannelResults.Failed => $"failed: {channel.Code} ({channel.Class})" + (channel.Detail is { } detail ? $": {detail}" : string.Empty),
            ChannelResults.Silenced => $"not shown: the operating system held it back ({channel.Reason})",
            _ => $"not tried: {channel.Reason}" + (channel.Detail is { } why ? $" ({why})" : string.Empty),
        };
        return RenderText.Lines(
        [
            RenderText.Shown($"Test {answer.NotificationId} on {channel.Channel}: {said}")!,
            .. answer.On ? Array.Empty<string>() : [$"{channel.Channel} is turned off, so no notification but a test reaches it; jason notification enable {channel.Channel} turns it on."],
        ]);
    }

    private static string Note(NotificationChannelInfo channel) =>
        channel.Readiness is { } readiness && readiness != ChannelReadiness.Ready
            ? channel.ReadinessDetail is { } missing ? $"cannot deliver: {readiness} ({missing})" : $"cannot deliver: {readiness}"
            : channel.Presence == ChannelPresence.NoDesktop
                ? channel.PresenceDetail is { } why ? $"no desktop to show it on ({why})" : "no desktop to show it on"
                : channel.Outcome == ChannelResults.Silenced
                    ? $"the operating system did not show the last one ({channel.Reason})"
                    : string.Empty;
}
