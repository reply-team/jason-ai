using System.Text.Json.Nodes;
using Jason.Contracts.Plugins;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Routing;

namespace Jason.Runtime.Events;

/// <summary>
/// One account a route binds at a plugin that reads its accounts' events: the plugin, the identity of the binding — or
/// <see cref="EventSource.NoBinding"/> for a route that names none — and the binding as the active snapshot holds it.
/// </summary>
public sealed record BoundAccount(string PluginId, string BindingIdentity, JsonObject? Binding);

/// <summary>A span of an account asked for again, as a read of it names it: its row and its public id.</summary>
public sealed record EventBackfillRef(int Id, string PublicId);

/// <summary>
/// One read of one account, as the scan hands it to the reader: which source, the account's binding as the snapshot held
/// it, the cursor the read holds — the fence the page's cursor replaces — what the read starts from, and the package and
/// snapshots it runs under. A read of a span asked for again names the span: the cursor it holds is the span's own, and
/// nothing of the account's own reading is touched by it. A read of the account a signal brought forward says so.
/// <paramref name="At"/> is a moment before the snapshots it runs under were taken, and the read is dated from it: whatever
/// changes them signals the account later than that, so no change is taken for one this read has seen. Null dates the read
/// from when the reader begins it.
/// </summary>
public sealed record EventRead(
    int SourceId,
    string SourcePublicId,
    string PluginId,
    string BindingIdentity,
    JsonObject? Binding,
    string? HeldCursor,
    EventReadPlan Plan,
    PinnedPlugin Plugin,
    string RoutingSnapshotId,
    EventBackfillRef? Backfill = null,
    bool Signalled = false,
    DateTime? At = null);

/// <summary>
/// Which accounts are read: every distinct plugin and binding identity a route names — the global routes and every
/// campaign's alike, channel routes included — whose plugin is loaded, valid here and declares the events contract. A pure function of the two
/// active snapshots, so an account's events are held before any campaign links there, and an account no route names any
/// more is not read.
/// </summary>
public static class EventAccounts
{
    public static IReadOnlyList<BoundAccount> Bound(RouteSnapshot routes, PluginSnapshot plugins)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(plugins);
        var bound = new List<BoundAccount>();
        var seen = new HashSet<(string, string)>();
        foreach (var route in routes.EveryRoute())
        {
            if (plugins.Find(route.PluginId) is not { Status: PluginStatus.Valid } plugin || !plugin.Manifest.ReadsEvents)
            {
                continue;
            }

            var identity = route.BindingIdentity ?? EventSource.NoBinding;
            if (seen.Add((route.PluginId, identity)))
            {
                bound.Add(new BoundAccount(route.PluginId, identity, route.Binding));
            }
        }

        return bound;
    }
}

/// <summary>
/// How the reader invokes a plugin for a page: the plugin host through <see cref="PluginInvoker"/> in the runtime, and a
/// test's own pages in a test, which is what lets the reader's rules be held without a child.
/// </summary>
public interface IEventsInvoker
{
    Task<PluginInvocationResult> InvokeAsync(PluginInvocationRequest request, CancellationToken cancellationToken);
}

/// <summary>The runtime's invoker: one child of the plugin host per page, made at the one door every child is made at.</summary>
public sealed class PluginEventsInvoker(PluginInvoker invoker) : IEventsInvoker
{
    public Task<PluginInvocationResult> InvokeAsync(PluginInvocationRequest request, CancellationToken cancellationToken) =>
        invoker.InvokeAsync(request, cancellationToken);
}
