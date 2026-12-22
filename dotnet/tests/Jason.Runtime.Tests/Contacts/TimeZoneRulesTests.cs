using Jason.Contracts.Time;
using Jason.Runtime.Contacts;
using Jason.Runtime.Domain;

namespace Jason.Runtime.Tests.Contacts;

public class TimeZoneRulesTests
{
    [Theory]
    [InlineData("Europe/Kyiv", "Europe/Kyiv")]
    [InlineData("America/Vancouver", "America/Vancouver")]
    [InlineData("Etc/UTC", "Etc/UTC")]
    [InlineData("UTC", "UTC")] // Windows resolves "UTC" to a zone with no IANA id; it is UTC on every system.
    [InlineData("  Asia/Tokyo  ", "Asia/Tokyo")]
    public void An_iana_id_is_accepted_and_stored_as_given(string raw, string expected)
    {
        var errors = new ValidationErrors();

        Assert.Equal(expected, TimeZoneRules.Normalize(raw, "time_zone", errors));
        Assert.False(errors.Any);
    }

    [Theory]
    // Critical: IANA only, on every OS.
    [InlineData("Pacific Standard Time", Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.F3)])]
    [InlineData("FLE Standard Time")]
    [InlineData("Mars/Olympus")]
    [InlineData("+02:00")]
    public void A_windows_id_or_an_unknown_id_is_refused(string raw)
    {
        var errors = new ValidationErrors();

        Assert.Null(TimeZoneRules.Normalize(raw, "time_zone", errors));

        var detail = Assert.Single(Assert.Throws<ValidationException>(errors.ThrowIfAny).Details!);
        Assert.Equal("time_zone", detail.Field);
        Assert.Equal("invalid", detail.Code);
        Assert.DoesNotContain(raw, detail.Message, StringComparison.Ordinal);
    }

    /// <summary>The refusal's own example is taken, on this system and on one with older zone data.</summary>
    [Fact]
    public void The_example_the_refusal_gives_is_accepted()
    {
        var errors = new ValidationErrors();
        TimeZoneRules.Normalize("Mars/Olympus", "time_zone", errors);
        var message = Assert.Single(Assert.Throws<ValidationException>(errors.ThrowIfAny).Details!).Message;
        Assert.Equal("time_zone must be an IANA time zone id such as Europe/London.", message);

        var none = new ValidationErrors();
        Assert.Equal("Europe/London", TimeZoneRules.Normalize("Europe/London", "time_zone", none));
        Assert.Equal("Europe/London", TimeZoneRules.Normalize("Europe/London", "time_zone", none, OlderSystem.Zones));
        Assert.False(none.Any);
    }

    /// <summary>A zone renamed since the system's data was made is taken by its new id, kept as given, and found again by it.</summary>
    [Theory]
    [InlineData("Europe/Kyiv", "Europe/Kiev")]
    [InlineData("America/Nuuk", "America/Godthab")]
    [InlineData("Pacific/Kanton", "Pacific/Enderbury")]
    public void A_renamed_zone_is_accepted_where_the_system_knows_only_its_older_id(string id, string older)
    {
        var errors = new ValidationErrors();

        Assert.Equal(id, TimeZoneRules.Normalize($" {id} ", "time_zone", errors, OlderSystem.Zones));
        Assert.False(errors.Any);
        Assert.Equal(older, TimeZoneRules.Find(id, OlderSystem.Zones).Id);
    }

    /// <summary>An older id is taken where the system dropped it for the new one, kept as given, and found again by it.</summary>
    [Theory]
    [InlineData("Europe/Kiev", "Europe/Kyiv")]
    [InlineData("America/Godthab", "America/Nuuk")]
    [InlineData("Pacific/Enderbury", "Pacific/Kanton")]
    public void An_older_id_is_accepted_where_the_system_knows_the_zone_only_by_its_new_one(string older, string id)
    {
        var errors = new ValidationErrors();

        Assert.Equal(older, TimeZoneRules.Normalize(older, "time_zone", errors, NewerSystem.Zones));
        Assert.False(errors.Any);
        Assert.Equal(id, TimeZoneRules.Find(older, NewerSystem.Zones).Id);
    }

    /// <summary>A zone in the table the system knows under neither id is refused, as a new zone with no older id is.</summary>
    [Theory]
    [InlineData("Europe/Kyiv")]
    [InlineData("Europe/Kiev")]
    [InlineData("America/Ciudad_Juarez")]
    public void A_zone_the_system_knows_under_no_id_is_refused(string id)
    {
        var errors = new ValidationErrors();

        Assert.Null(TimeZoneRules.Normalize(id, "time_zone", errors, new IanaZones(_ => null)));

        Assert.Equal("invalid", Assert.Single(Assert.Throws<ValidationException>(errors.ThrowIfAny).Details!).Code);
        Assert.Throws<TimeZoneNotFoundException>(() => TimeZoneRules.Find(id, new IanaZones(_ => null)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_absent_time_zone_is_simply_absent(string? raw)
    {
        var errors = new ValidationErrors();

        Assert.Null(TimeZoneRules.Normalize(raw, "time_zone", errors));
        Assert.False(errors.Any);
    }
}

/// <summary>
/// A system whose zone data is older than IANA's last renames, as Windows 10's is: it knows no renamed zone by its new id.
/// The older id is the system's own zone where this one still knows it, and a stand-in under that id where it does not.
/// </summary>
internal static class OlderSystem
{
    public static IanaZones Zones { get; } = new(id =>
        IanaZones.Renamed.ContainsKey(id) || RenamedZoneSpelling.IsAnother(id) ? null
        : TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone
        : IanaZones.Renamed.Values.Contains(id) ? TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromHours(2), id, id)
        : null);
}

/// <summary>
/// A system that dropped the older ids, as current Debian and Ubuntu do, which keep them in a package of their own: it
/// knows each renamed zone by its new id alone, a stand-in under that id where this one does not know it.
/// </summary>
internal static class NewerSystem
{
    public static IanaZones Zones { get; } = new(id =>
        IanaZones.Renamed.Values.Contains(id) || RenamedZoneSpelling.IsAnother(id) ? null
        : TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone
        : IanaZones.Renamed.ContainsKey(id) ? TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromHours(2), id, id)
        : null);
}

/// <summary>
/// A renamed zone's id written in other letter case. The two stand-ins know none, whatever this system does: macOS finds
/// <c>europe/kyiv</c> by its file and then keeps the zone under that spelling for the whole process, so asking it would
/// answer for a system it is not and change what a later test is told of <c>Europe/Kyiv</c>.
/// </summary>
internal static class RenamedZoneSpelling
{
    public static bool IsAnother(string id) =>
        IanaZones.Renamed.Keys.Concat(IanaZones.Renamed.Values)
            .Any(known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase) && !string.Equals(known, id, StringComparison.Ordinal));
}
