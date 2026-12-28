using System.Globalization;
using Jason.Runtime.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Events;

/// <summary>
/// The runtime's own signals of an account: something here may have mended what its last read failed on, so its next read is
/// brought forward as a person's or a program's signal brings it, by <see cref="EventSource.SignalAt"/> and
/// <see cref="EventSchedule.DueAt"/>, whose floor holds these too.
/// </summary>
public static class EventSignals
{
    /// <summary>
    /// Signals a plugin's accounts at <paramref name="now"/>, whatever state their sources are in: a read under way with what was
    /// in force before has not failed yet. An account with no source yet needs none, since it is read at once.
    /// </summary>
    public static Task ChangedAsync(JasonDbContext db, string pluginId, IReadOnlyList<string> bindingIdentities, DateTime now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.EventSources
            .Where(source => source.PluginId == pluginId && bindingIdentities.Contains(source.BindingIdentity))
            .ExecuteUpdateAsync(set => set.SetProperty(source => source.SignalAt, now), ct);
    }

    /// <summary>
    /// The source a call of the account that succeeded says to read again, as a query of one row or none: the account's, where
    /// its last read was refused as <see cref="EventReader.Unauthorized"/> — the provider most likely takes the credential
    /// now, though a call may succeed without it — and no read is asked for already as soon as this one would be. Any other
    /// failure says nothing a call can answer.
    /// </summary>
    public static IQueryable<EventSource> Refused(JasonDbContext db, string pluginId, string bindingIdentity, DateTime now, int cadenceSeconds)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.EventSources.Where(source => source.PluginId == pluginId
            && source.BindingIdentity == bindingIdentity
            && source.LastCode == EventReader.Unauthorized
            && (source.SignalAt == null
                || source.SignalAt <= source.ReadStartedAt
                || source.SignalAt > (source.ReadStartedAt!.Value.AddSeconds(cadenceSeconds) > now ? source.ReadStartedAt.Value.AddSeconds(cadenceSeconds) : now)));
    }

    /// <summary>
    /// Signals that source for now, or for a cadence after its last read started where that is later: a key that may send and
    /// not read is refused again after every send, and one read a cadence is what that may cost; and a call that succeeded
    /// inside the cadence, which may be the only one, is kept until then. One guarded UPDATE of the signal alone, which no read
    /// of the account writes, so neither undoes the other whichever comes first.
    /// </summary>
    public static Task SucceededAsync(JasonDbContext db, string pluginId, string bindingIdentity, DateTime now, int cadenceSeconds, CancellationToken ct) =>
        Refused(db, pluginId, bindingIdentity, now, cadenceSeconds).ExecuteUpdateAsync(
            set => set.SetProperty(
                source => source.SignalAt,
                source => source.ReadStartedAt!.Value.AddSeconds(cadenceSeconds) > now ? source.ReadStartedAt.Value.AddSeconds(cadenceSeconds) : now),
            ct);

    /// <summary>What a signal that could not be written is logged by: the database's own number, or <c>write_refused</c>; never what the failure says.</summary>
    public static string Code(Exception failure) =>
        failure is SqliteException refused ? string.Create(CultureInfo.InvariantCulture, $"sqlite_{refused.SqliteErrorCode}") : "write_refused";
}
