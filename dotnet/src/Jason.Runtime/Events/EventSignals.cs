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

    /// <summary>What a signal that could not be written is logged by: the database's own number, or <c>write_refused</c>; never what the failure says.</summary>
    public static string Code(Exception failure) =>
        failure is SqliteException refused ? string.Create(CultureInfo.InvariantCulture, $"sqlite_{refused.SqliteErrorCode}") : "write_refused";
}
