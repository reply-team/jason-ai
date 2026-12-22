using Jason.Contracts.Time;
using Jason.Runtime.Domain;

namespace Jason.Runtime.Contacts;

/// <summary>
/// A contact's time zone decides when it is civil to reach them, so only an IANA id is stored: a Windows id
/// names a different vocabulary on every machine, and a contact database has to survive being copied to one.
/// </summary>
public static class TimeZoneRules
{
    /// <summary>
    /// Trimmed id when it names an IANA zone, null when absent, null plus a recorded error when it does not. The id is kept
    /// as given, also where the system knows the zone by its other id alone (<see cref="IanaZones"/>).
    /// </summary>
    public static string? Normalize(string? raw, string field, ValidationErrors errors, IanaZones? zones = null)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var id = raw.Trim();
        if (IsUtc(id))
        {
            return id;
        }

        // The IANA-to-Windows mapping table is deliberately not the test: it is incomplete on some platforms
        // and would reject a perfectly good id there. What settles it is whether the zone the id resolves to
        // reports an IANA id of its own, which a Windows id such as "Pacific Standard Time" never does.
        if ((zones ?? IanaZones.Machine).Find(id) is not { HasIanaId: true })
        {
            errors.Add(field, "invalid", $"{field} must be an IANA time zone id such as Europe/London.");
            return null;
        }

        return id;
    }

    /// <summary>
    /// Both names a browser or a person gives UTC, the same zone on every system: Windows resolves "UTC" to a zone with no
    /// IANA id, and would refuse it.
    /// </summary>
    public static bool IsUtc(string? id) => id?.Trim() is "UTC" or "Etc/UTC";

    /// <summary>The zone an id <see cref="Normalize"/> accepted names, UTC when it names none.</summary>
    public static TimeZoneInfo Find(string? id, IanaZones? zones = null) =>
        id is null || IsUtc(id)
            ? TimeZoneInfo.Utc
            : (zones ?? IanaZones.Machine).Find(id) ?? throw new TimeZoneNotFoundException($"This system knows no time zone '{id}'.");
}
