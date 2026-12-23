namespace Jason.Runtime.Notifications;

/// <summary>
/// What a person asked of one notification channel, so that a refusal says what is true for that act: a channel that
/// cannot be turned on, named, or tested is refused in words of its own, under the same code and the same reason.
/// </summary>
public enum NotificationAct
{
    /// <summary><c>notification.enable</c>.</summary>
    TurnOn,

    /// <summary><c>notification.disable</c>.</summary>
    TurnOff,

    /// <summary><c>notification.name</c>.</summary>
    Name,

    /// <summary><c>notification.test</c>.</summary>
    Test,
}
