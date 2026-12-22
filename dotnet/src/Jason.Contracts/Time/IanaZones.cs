namespace Jason.Contracts.Time;

/// <summary>
/// The one place that asks the system for the zone an IANA id names. IANA renames a zone now and then and keeps the older
/// id working, while a system may know one of the two alone: Windows 10, whose zone data is older than the name, knows
/// <c>Europe/Kiev</c> and not <c>Europe/Kyiv</c>, and a current Debian or Ubuntu the other way round, since it keeps the
/// older ids in a package of their own. An id of <see cref="Renamed"/> the system does not know is therefore looked up by
/// the zone's other id, whichever of the two was given. The zone answered then carries that other id, so a caller keeps
/// and answers the id it was given, never the zone's.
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

    /// <summary>The other id of a renamed zone, the older for the new one and the new for the older; null for any other id.</summary>
    public static string? OtherIdOf(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return Renamed.GetValueOrDefault(id) ?? Renamed.FirstOrDefault(pair => pair.Value == id).Key;
    }

    /// <summary>The zone <paramref name="id"/> names, by its other id where the system knows only that; null where it knows neither.</summary>
    public TimeZoneInfo? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return system(id) ?? (OtherIdOf(id) is { } other ? system(other) : null);
    }
}
