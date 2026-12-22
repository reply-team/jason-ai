namespace Jason.Contracts.Time;

/// <summary>
/// The one place that asks the system for the zone an IANA id names. IANA renames a zone now and then and keeps the older
/// id working, while a system's own zone data is as old as its last update: Windows 10 knows <c>Europe/Kiev</c> and not
/// <c>Europe/Kyiv</c>. An id of <see cref="Renamed"/> the system does not know is therefore looked up by its older one.
/// The zone answered then carries the older id, so a caller keeps and answers the id it was given, never the zone's.
/// </summary>
public sealed class IanaZones(Func<string, TimeZoneInfo?> system)
{
    /// <summary>
    /// The zones IANA renamed from 2020 on, each with its older id: America/Nuuk in release 2020a, Pacific/Kanton in 2021b,
    /// Europe/Kyiv in 2022b. A zone that is new, as America/Ciudad_Juarez is, has no older id with the same clock and is
    /// not here.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Renamed { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["America/Nuuk"] = "America/Godthab",
        ["Pacific/Kanton"] = "Pacific/Enderbury",
        ["Europe/Kyiv"] = "Europe/Kiev",
    };

    /// <summary>The zones this machine's system knows.</summary>
    public static IanaZones Machine { get; } = new(id => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : null);

    /// <summary>The zone <paramref name="id"/> names, by its older id where the system knows only that; null where it knows neither.</summary>
    public TimeZoneInfo? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return system(id) ?? (Renamed.TryGetValue(id, out var older) ? system(older) : null);
    }
}
