using System.Text.Json.Nodes;
using Jason.Runtime.Plugins.Registry;

namespace Jason.Runtime.Plugins.Invocation;

/// <summary>
/// A package a caller has already chosen, with the snapshot the choice was made from. It is what lets one
/// decision be acted on later: a route decided when work was claimed runs the package it decided on even if a
/// reload swaps the registry in between, and the provenance names the snapshot that was reasoned about rather
/// than whichever one happens to be active when the child starts.
/// </summary>
/// <remarks>
/// Pinning says which package runs, never that it may do more: the plugin's status, its kind and the operation
/// it offers are checked exactly as they are for a package looked up now, and the child recomputes the package's
/// digest before it runs a line of it, so a package edited after the decision is still refused by the child. A
/// running attempt therefore keeps the package it was claimed with; what should happen to work still queued
/// against a package a reload has changed or removed is deliberately left open.
/// </remarks>
public sealed record PinnedPlugin(LoadedPlugin Plugin, string SnapshotId);

/// <summary>
/// One thing a caller wants a plugin to do. The input is the operation's own arguments; the binding is the
/// caller's opaque note to the plugin; the correlation id is what ties the invocation to whatever caused it, and
/// it is one of only four values a process listing will show. <see cref="Pinned"/> is the package the caller has
/// already chosen; absent, the invoker chooses it from the active snapshot itself. <see cref="UnsettledSince"/> is when
/// the earliest earlier attempt of the work item that may have acted was claimed, or null where none did, and
/// <see cref="UnsettledReference"/> the work item's send the latest such attempt to return one returned.
/// <see cref="Door"/> asks for the handler's door to the Runtime API, which opens only for a plugin granted a family of it.
/// </summary>
/// <remarks>
/// Nothing here carries a secret. A plugin reaches its credentials through the environment variables the user
/// granted it, which the runtime places in the child's environment by name and never writes into an envelope. A door's
/// capability is not here either: the invoker mints it for the one invocation, and it goes to the child on stdin alone.
/// </remarks>
public sealed record PluginInvocationRequest(
    string PluginId,
    string Operation,
    JsonObject Input,
    JsonObject? Binding,
    string CorrelationId,
    string? AttemptId = null,
    int? AttemptNumber = null,
    string? WorkItemId = null,
    string? CampaignId = null,
    TimeSpan? Timeout = null,
    PinnedPlugin? Pinned = null,
    InvocationPurpose Purpose = InvocationPurpose.CanonicalOperation,
    DateTimeOffset? UnsettledSince = null,
    string? UnsettledReference = null,
    DoorRequest? Door = null);

/// <summary>
/// A handler's door to the Runtime API, asked for about one journal line: what it calls speaks as its plugin, and every
/// call's reason names that line. Which operations it opens is the plugin's frozen grant, never the caller's to say.
/// </summary>
public sealed record DoorRequest(string LineId);

/// <summary>
/// What a plugin is invoked for, which decides the kind of plugin that may answer: a provider performs a canonical
/// operation, a notification plugin performs the delivery contract, a provider that declares the events contract reads an
/// account's events, a provider that declares the feedback contract sends a person's feedback, and a plugin of any kind
/// takes a journal line of a kind it was granted a subscription to. None is ever invoked for another.
/// </summary>
public enum InvocationPurpose
{
    CanonicalOperation,
    Delivery,
    Events,
    Subscription,
    Feedback,
}
