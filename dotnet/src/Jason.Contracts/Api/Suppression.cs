namespace Jason.Contracts.Api;

/// <summary>A do-not-contact entry. Suppression is global: opting out of email is not opting out of LinkedIn.</summary>
public sealed record SuppressionDto(string Id, string Channel, string Value, string? Reason, DateTimeOffset CreatedAt);

/// <summary>
/// What to stop: one value of one channel, or, by <c>Read</c>, the address a reply came from. <c>Read</c> is the <c>wi_</c>
/// id of a <c>conversation.get</c> that succeeded, of any campaign, and it names the pair alone: the runtime takes the
/// channel from that read's thread and the address from its last inbound message, so <c>Channel</c> and <c>Value</c> are
/// left out.
/// </summary>
public sealed record SuppressionAddRequest(string? Channel, string? Value, ActorRef? Actor, string? Reason, string? Read = null);

/// <summary>
/// Lifting a suppression is a deliberate act: <c>reason</c> is required and lands in the journal. The entry is named by its
/// channel and its value, or by <c>EntryId</c>, its <c>sup_</c> id, alone.
/// </summary>
public sealed record SuppressionRemoveRequest(string? Channel, string? Value, ActorRef? Actor, string? Reason, string? EntryId = null);

public sealed record SuppressionRemovedDto(string Channel, string Value, bool Removed);

public sealed record SuppressionListRequest(string? Channel, string? Value, int? Limit, string? Cursor);
