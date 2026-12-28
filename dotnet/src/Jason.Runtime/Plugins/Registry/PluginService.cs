using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Events;
using Jason.Runtime.Journal;
using Jason.Runtime.Notifications;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Subscriptions;
using Jason.Runtime.Routing;
using Microsoft.Extensions.Logging;

namespace Jason.Runtime.Plugins.Registry;

/// <summary>
/// The registry as an operation: read it, or reload it. A reload is explicit and atomic — every candidate is
/// validated, and the new snapshot replaces the old one only when the whole candidate set is loadable. There are
/// no filesystem watchers: what is installed becomes what is active because somebody said so.
/// </summary>
public sealed class PluginService(
    JasonDbContext db,
    JournalWriter journal,
    PluginRegistry registry,
    PluginLoader loader,
    RouteRegistry routes,
    RouteActivator activator,
    SubscriptionOrderSource subscriptions,
    ReloadGate gate,
    SettingsFile settingsFile,
    TimeProvider clock,
    ILogger<PluginService> logger,
    LiveSettings<NotificationsOptions> notifications)
{
    public const int MaxReasonLength = 2000;

    // The reason is free text typed by a person or an agent, so it goes to the journal and never to a log: the logs
    // hold no value that arrived in a request body.
    private static readonly Action<ILogger, string, int, Exception?> Activated = LoggerMessage.Define<string, int>(
        LogLevel.Information,
        new EventId(1, nameof(Activated)),
        "Plugin reload activated snapshot {SnapshotId} with {Plugins} plugins");

    private static readonly Action<ILogger, int, Exception?> Rejected = LoggerMessage.Define<int>(
        LogLevel.Information,
        new EventId(2, nameof(Rejected)),
        "Plugin reload rejected with {Problems} problems; the previous snapshot stays active");

    private static readonly Action<ILogger, string, string, Exception?> NotSignalled = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(3, nameof(NotSignalled)),
        "The accounts of the changed plugin {PluginId} could not be signalled ({Code}); the reload stands, and they are read when their wait ends");

    public PluginRegistryDto List() =>
        PluginMapper.ToDto(registry.Snapshot, routes.Snapshot.Id, registry.LastReload, registry.LastReload?.Activated ?? true, ChannelBindings(notifications));

    /// <summary>
    /// The binding each plugin is named with as a notification channel, as the settings in force hold it, for what a plugin
    /// will miss and which of a setting's texts it holds to be read against. A section the validator refuses with nothing
    /// to fall back to names no channel.
    /// </summary>
    internal static Func<string, JsonNode?> ChannelBindings(LiveSettings<NotificationsOptions> notifications) =>
        notifications.TryCurrent(out var options) ? options.BindingOf : PluginMapper.Unnamed;

    public async Task<PluginRegistryDto> ReloadAsync(PluginReloadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = Actors.Resolve(request.Actor);

        var errors = new ValidationErrors();
        if (request.Reason is not null && request.Reason.Trim().Length > MaxReasonLength)
        {
            errors.Add("reason", "too_long", string.Create(CultureInfo.InvariantCulture, $"reason must be at most {MaxReasonLength} characters."));
        }

        errors.ThrowIfAny();
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

        await gate.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The grants and the global routes are resolved from the settings file as it stands. Its watch tells the
            // runtime of an edit only after a delay of its own, and a reload sent straight after an edit used to resolve
            // what the file held before it. A file that is there and cannot be read rejects the reload, as a refused
            // Plugins section does; one that is not there refuses nothing, and the settings in force are resolved.
            var (answer, _) = await ReloadHeldAsync(actor, reason, settingsFile.Read(), recordRefusal: true, routeRefusal: null, besides: null, cancellationToken).ConfigureAwait(false);
            return answer;
        }
        finally
        {
            gate.Semaphore.Release();
        }
    }

    /// <summary>
    /// The reload itself, for a caller that already holds the reload gate: <see cref="ReloadAsync"/>, and the settings
    /// writer's callers, whose write has just loaded the settings file under its own lock and so has nothing to read again.
    /// </summary>
    /// <param name="unreadable">The failure of a settings file the caller read and could not use, which rejects the reload; null to load.</param>
    /// <param name="recordRefusal">
    /// Whether a refusal is kept for <c>plugin.list</c> to say why nothing changed. A writer that puts the file back after
    /// the refusal does not keep it: the report would describe a file that is no longer there.
    /// </param>
    /// <param name="routeRefusal">
    /// What a refused route set is answered with, where the packages loaded and only the routes stood in the way; null,
    /// or a null answer, for the rejected reload every other refusal is.
    /// </param>
    /// <param name="besides">More lines for the journal, written in the same save as the activation's own, given the new plugins and routes.</param>
    /// <returns>The registry as it now stands, and the route snapshot the reload activated.</returns>
    internal async Task<(PluginRegistryDto Answer, RouteSnapshot Routes)> ReloadHeldAsync(
        ActorRef actor,
        string? reason,
        SettingsFileFailure? unreadable,
        bool recordRefusal,
        Func<RouteCandidate, DomainException?>? routeRefusal,
        Action<PluginSnapshot, RouteSnapshot>? besides,
        CancellationToken cancellationToken)
    {
        var load = unreadable is null
            ? await loader.LoadAsync(SnapshotSource.Reload, cancellationToken).ConfigureAwait(false)
            : loader.Unreadable(SnapshotSource.Reload, unreadable);
        if (load.Snapshot is null)
        {
            // The previous snapshot stays: a partly working registry would hide the problem, and the fix is
            // always the same — repair the package and reload again.
            throw Reject(load.Report, recordRefusal);
        }

        // Every route and the order of every kind's subscribers are checked against the candidate plugin set
        // before either registry is touched, so a route or an order naming a plugin this load does not have keeps
        // both snapshots exactly where they were. Both are asked before the answer, which names whatever is wrong.
        var candidate = await activator.BuildAsync(load.Snapshot, GlobalRouteSource.FromSettings, cancellationToken).ConfigureAwait(false);
        var chains = subscriptions.Build(load.Snapshot);
        if (candidate.Snapshot is null || chains.Chains is null)
        {
            // A route whose binding no pattern could finish measuring is unanswered rather than wrong: alone, nothing
            // is activated or recorded as rejected and the reload is answered as one to send again; beside a real
            // problem it is left out of the refusal, which names only what is wrong.
            if (candidate.Unmeasured && chains.Problems.Count == 0)
            {
                throw DomainErrors.ValidationTimedOut(candidate.Problems);
            }

            if (candidate.Snapshot is null && chains.Problems.Count == 0 && routeRefusal?.Invoke(candidate) is { } refusedRoutes)
            {
                throw refusedRoutes;
            }

            throw Reject(load.Report with { Activated = false, Routes = candidate.Refusals, Subscriptions = chains.Problems }, recordRefusal);
        }

        var snapshot = load.Snapshot with { Subscriptions = chains.Chains };

        // The record first, the swap second: the swap is in memory and cannot fail, the save can. A reload that
        // could not be written down leaves the previous snapshot active and is simply repeated, instead of a new
        // snapshot running with no trace of when it began.
        JournalActivation(journal, db, actor, snapshot, candidate.Snapshot, reason);
        besides?.Invoke(snapshot, candidate.Snapshot);
        await SubscriptionCursors.ReconcileAsync(db, chains.Chains, clock.GetUtcNow().UtcDateTime, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var before = registry.Snapshot;
        registry.Replace(snapshot, load.Report);
        activator.Activate(candidate.Snapshot);
        Activated(logger, snapshot.Id, snapshot.Plugins.Count, null);
        await SignalChangedAsync(before, snapshot, candidate.Snapshot).ConfigureAwait(false);
        return (PluginMapper.ToDto(snapshot, candidate.Snapshot.Id, load.Report, activated: true, ChannelBindings(notifications)), candidate.Snapshot);
    }

    /// <summary>
    /// Has the accounts of every plugin this reload changed read again: a read that failed on a setting, a grant or a package
    /// waits a day, and what it failed on may just have been mended. After the swap, so that no scan spends the signal on what
    /// was in force before. The reload has happened by now, so nothing here undoes it: a caller that has gone away does not stop
    /// the write, and a write that fails is logged by the plugin's id and a code, never by what the failure says.
    /// </summary>
    private async Task SignalChangedAsync(PluginSnapshot before, PluginSnapshot after, RouteSnapshot bound)
    {
        var changed = PluginChanges.Between(before, after);
        foreach (var plugin in EventAccounts.Bound(bound, after).GroupBy(account => account.PluginId, StringComparer.Ordinal).Where(plugin => changed.Contains(plugin.Key)))
        {
            try
            {
                await EventSignals.ChangedAsync(db, plugin.Key, [.. plugin.Select(account => account.BindingIdentity)], clock.GetUtcNow().UtcDateTime, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                NotSignalled(logger, plugin.Key, EventSignals.Code(ex), null);
            }
        }
    }

    /// <summary>
    /// A load that will change nothing: the report is kept so that <c>plugin.list</c> can say why, and the
    /// problems are answered to the caller. Both halves of the registry stay exactly as they were.
    /// </summary>
    private DomainException Reject(ReloadReport report, bool record)
    {
        if (record)
        {
            registry.Record(report);
        }

        var details = PluginMapper.ToDetails(report);
        Rejected(logger, details.Count, null);
        return DomainErrors.PluginReloadRejected(details);
    }

    /// <summary>
    /// One global entry per activated snapshot, shared with the load at startup. It is the audit trail that
    /// invocation pinning leans on: which package, at which digest, was active when. The journal kinds the load froze
    /// travel as counts only — how many each plugin is granted, how many have a chain, how many plugins are in one —
    /// never a kind or an order: <c>plugin.list</c> says which.
    /// </summary>
    public static void JournalActivation(
        JournalWriter journal,
        JasonDbContext db,
        ActorRef actor,
        PluginSnapshot snapshot,
        RouteSnapshot routes,
        string? reason)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(routes);

        var plugins = new JsonArray();
        foreach (var plugin in snapshot.Plugins)
        {
            plugins.Add(new JsonObject
            {
                ["id"] = plugin.Manifest.Id,
                ["version"] = plugin.Manifest.Version,
                ["digest"] = plugin.Digest,
                ["status"] = SnakeCase.Convert(plugin.Status.ToString()),
                ["subscriptions"] = plugin.Grants.Subscriptions.Count,
            });
        }

        var chains = snapshot.Subscriptions;

        journal.Append(
            db,
            actor,
            JournalKinds.PluginsReloaded,
            campaign: null,
            key: snapshot.Id,
            updated: new JsonObject
            {
                ["snapshot_id"] = snapshot.Id,
                ["source"] = SnakeCase.Convert(snapshot.Source.ToString()),
                ["plugins"] = plugins,

                // The routes the same act froze. Which package was active when is only half of "what was
                // running": the other half is where each operation was being sent.
                ["routes"] = new JsonObject
                {
                    ["snapshot_id"] = routes.Id,
                    ["global_default"] = routes.Global.Default?.PluginId,
                    ["override_count"] = RouteCounts.GlobalOverrides(routes),
                    ["campaign_route_count"] = RouteCounts.CampaignRoutes(routes),
                },
                ["subscriptions"] = new JsonObject
                {
                    ["kind_count"] = chains.Kinds.Count,
                    ["subscriber_count"] = chains.Kinds.SelectMany(chains.For).Distinct(StringComparer.Ordinal).Count(),
                },
            },
            reason: reason);
    }
}
