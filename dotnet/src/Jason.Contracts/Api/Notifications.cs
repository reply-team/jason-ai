using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Jason.Contracts.Api;

/// <summary>
/// The body of <c>notification.enable</c> and <c>notification.disable</c>: one notification channel, the toast or a
/// notification plugin by its id, turned on or off in the settings file. There is no request for every channel at once:
/// notifications as a whole are switched by a line of the settings file, <c>Notifications:Enabled</c>. The answer is
/// <see cref="NotificationsInfo"/>, the notification section of <c>system.info</c> as it stands once the switch is in force.
/// </summary>
/// <param name="Channel"><c>toast</c>, or the id of a notification plugin named under <c>Notifications:Plugins</c>.</param>
public sealed record NotificationSwitchRequest(string? Channel, ActorRef? Actor, string? Reason);

/// <summary>
/// The body of <c>notification.name</c>: one notification plugin named as a channel, with the binding that says where it
/// delivers, written whole to <c>Notifications:Plugins:&lt;id&gt;:Binding</c> in the settings file. The binding is checked
/// as the settings file will hand it to the plugin, by the checks a notification meets before anything is launched, so a
/// binding this takes is one a notification will try. The answer is <see cref="NotificationsInfo"/>, as the switches give it.
/// </summary>
/// <param name="Channel">The id of a notification plugin installed in the data directory; never <c>toast</c>, which takes no binding.</param>
/// <param name="Binding">
/// Where the plugin delivers, as a JSON object its own schema takes; absent is the empty object, for a plugin that needs
/// none. It names an account and never a credential.
/// </param>
public sealed record NotificationNameRequest(string? Channel, JsonObject? Binding, ActorRef? Actor, string? Reason);

/// <summary>
/// The body of <c>notification.test</c>: one test notification sent on one channel, now, as a person's own check of it,
/// whether the channel is turned on or not. The answer is <see cref="NotificationTestResponse"/>.
/// </summary>
/// <param name="Channel"><c>toast</c>, or the id of a notification plugin named under <c>Notifications:Plugins</c>.</param>
public sealed record NotificationTestRequest(string? Channel, ActorRef? Actor, string? Reason);

/// <summary>
/// What one test notification did: its id, whether the channel is turned on in the settings in force, and what the
/// channel did with it, as its <c>notification_tested</c> line records it. A delivery that failed is an answer like any
/// other, never a refusal: the outcome is the fact a test is asked for.
/// </summary>
/// <param name="NotificationId">The test's own id, <c>ntf_…</c>, the correlation id a plugin's invocation carried.</param>
/// <param name="On">Whether the channel is turned on; a channel turned off is tried all the same.</param>
public sealed record NotificationTestResponse(string NotificationId, bool On, ChannelOutcomeDto Channel);

/// <summary>
/// One channel's outcome, exactly as a notification's line records a channel: its name and kind, one of
/// <c>delivered</c>, <c>silenced</c>, <c>failed</c> and <c>not_attempted</c>, and the members that outcome carries — a
/// failure's code and class, the reason a channel was silenced or not tried, a diagnostic, a plugin's receipt, and how many
/// times it was tried. A member with nothing to say is left out, as the line leaves it out.
/// </summary>
public sealed record ChannelOutcomeDto(
    string Channel,
    string Kind,
    string Outcome,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Class = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Receipt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Attempts = null);
