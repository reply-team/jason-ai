using Jason.Contracts.Time;

namespace Jason.Contracts.Tests;

/// <summary>
/// Guards a platform decision: the build keeps ICU-based globalization. Contact time zones are first-class in
/// the domain and are expressed as IANA ids, and on Windows <see cref="TimeZoneInfo.FindSystemTimeZoneById"/>
/// can map an IANA id only through ICU. Globalization-invariant mode would make these lookups throw.
/// </summary>
public class PlatformTests
{
    // The zones are chosen for standard offsets that no daylight rule or pending law moves: a legislature moved one
    // row once.
    [Theory]
    [InlineData("Europe/Kyiv", 2)]
    [InlineData("Pacific/Honolulu", -10)]
    public void Iana_time_zone_ids_resolve_on_every_platform(string ianaId, int baseUtcOffsetHours)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ianaId);

        Assert.Equal(TimeSpan.FromHours(baseUtcOffsetHours), zone.BaseUtcOffset);
    }

    /// <summary>A renamed zone and its older id are one zone: where the system knows both, their clocks agree all year.</summary>
    [Theory]
    [InlineData("Europe/Kyiv", "Europe/Kiev")]
    [InlineData("America/Nuuk", "America/Godthab")]
    [InlineData("Pacific/Kanton", "Pacific/Enderbury")]
    public void A_renamed_zone_is_the_zone_of_its_older_id(string id, string older)
    {
        Assert.Equal(older, IanaZones.Renamed.GetValueOrDefault(id));
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var now) || !TimeZoneInfo.TryFindSystemTimeZoneById(older, out var then))
        {
            Assert.Skip($"This system does not know both {id} and {older}.");
            return;
        }

        for (var month = 1; month <= 12; month++)
        {
            var moment = new DateTime(2026, month, 15, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(then.GetUtcOffset(moment), now.GetUtcOffset(moment));
        }
    }

    /// <summary>The system is asked by the id given first, and by the zone's other one, the older or the newer, only where it does not know that.</summary>
    [Fact]
    public void An_id_the_system_knows_is_never_looked_up_by_another()
    {
        var asked = new List<string>();
        var zones = new IanaZones(id =>
        {
            asked.Add(id);
            return id == "Europe/Kyiv" ? TimeZoneInfo.Utc : null;
        });

        Assert.NotNull(zones.Find("Europe/Kyiv"));
        Assert.Null(zones.Find("Mars/Olympus"));
        Assert.Null(zones.Find("Pacific/Kanton"));

        Assert.Equal(["Europe/Kyiv", "Mars/Olympus", "Pacific/Kanton", "Pacific/Enderbury"], asked);

        asked.Clear();
        Assert.NotNull(zones.Find("Europe/Kiev"));
        Assert.Null(zones.Find("Pacific/Enderbury"));

        Assert.Equal(["Europe/Kiev", "Europe/Kyiv", "Pacific/Enderbury", "Pacific/Kanton"], asked);
    }
}
