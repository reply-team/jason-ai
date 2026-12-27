using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Jason.Contracts.Json;

/// <summary>
/// The one reader of a moment somebody hands to Jason: a field of a request, an option of a command, a member of what a
/// plugin answered.
/// </summary>
/// <remarks>
/// The framework's own parser is not asked first, because it guesses: <c>01/02/2027</c> is January 2 to it whatever the
/// person meant, <c>10:00</c> is today, and <c>2 Jan</c> is a day of 2002. The shape is held first, and only a text of
/// that shape reaches the parser, which then has nothing left to guess. The shape is ISO-8601 as people and programs
/// write it: a date, or a date and a time to the minute, the second or a fraction of it, divided by a <c>T</c> or a
/// space, with <c>Z</c>, an offset (<c>+02:00</c>, <c>+0200</c> or <c>+02</c>) or neither. It covers everything a
/// contract's <c>date-time</c> lets through but the leap second, which no clock here has.
/// </remarks>
public static partial class IsoMoment
{
    /// <summary>A moment written as it is taken, for a refusal or a help text to show.</summary>
    public const string Example = "2027-01-02T10:00:00Z";

    /// <summary>What a refusal says a value should have been, after the name of what was refused and "an".</summary>
    public const string Expected = "ISO-8601 timestamp, such as " + Example;

    /// <summary>The moment a text names, one with no offset read as UTC; false where the text is not of the shape or names no real moment.</summary>
    public static bool TryRead(string? text, out DateTimeOffset moment)
    {
        moment = default;
        return text is not null
            && Shape().IsMatch(text)
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out moment);
    }

    /// <summary>
    /// Whether a text is written as a moment, whatever it names: the shape alone, so a leap second, which a contract's
    /// <c>date-time</c> lets through and no clock here has, is one too.
    /// </summary>
    public static bool IsWritten([NotNullWhen(true)] string? text) => text is not null && Shape().IsMatch(text);

    /// <summary>The same reading where a moment has to say its own offset, <c>Z</c> or one in hours and minutes: one with none is refused.</summary>
    public static bool TryReadWithOffset(string? text, out DateTimeOffset moment)
    {
        moment = default;
        return text is not null && Offset().IsMatch(text) && TryRead(text, out moment);
    }

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}([Tt ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?([Zz]|[+-][0-9]{2}(:?[0-9]{2})?)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    // An offset stands after a time: the day a bare date ends with, -02, is none.
    [GeneratedRegex(@":[0-9]{2}(\.[0-9]+)?([Zz]|[+-][0-9]{2}(:?[0-9]{2})?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Offset();
}
