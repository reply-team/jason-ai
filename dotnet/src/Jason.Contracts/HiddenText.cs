using System.Globalization;
using System.Text;

namespace Jason.Contracts;

/// <summary>
/// The characters a person does not see in a text, in one place: what a name may not hold, and when a name shows nothing
/// at all. Read in whole characters, not UTF-16 units, so one outside the Basic Multilingual Plane counts too.
/// </summary>
/// <remarks>
/// The zero-width joiner and non-joiner are the exception, since Persian, the Indic scripts and emoji write one word with
/// them. Alone they show nothing.
/// </remarks>
public static class HiddenText
{
    private const int NonJoiner = 0x200C;
    private const int Joiner = 0x200D;

    /// <summary>
    /// Whether a text holds a character a page would not show as itself: a control character, or a format character, which
    /// could reverse, isolate or hide the text beside it. A joiner is not one.
    /// </summary>
    public static bool IsIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.EnumerateRunes().Any(rune => Rune.IsControl(rune) || (IsFormat(rune) && !IsJoiner(rune)));
    }

    /// <summary>
    /// Whether nothing in a text shows: it is empty, or all of it is white space, control and format characters, joiners
    /// among them, and the few letters and marks that are drawn as nothing.
    /// </summary>
    public static bool IsAllOf(string? text) =>
        text is null || text.EnumerateRunes().All(rune => Rune.IsWhiteSpace(rune) || Rune.IsControl(rune) || IsFormat(rune) || IsDrawnAsNothing(rune));

    private static bool IsFormat(Rune rune) => Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format;

    private static bool IsJoiner(Rune rune) => rune.Value is NonJoiner or Joiner;

    /// <summary>
    /// The characters Unicode files as letters, marks or signs and that are drawn as nothing or as a blank: the grapheme
    /// joiner, the Hangul fillers, the two Khmer inherent vowels, the variation selectors and the blank Braille pattern.
    /// </summary>
    private static bool IsDrawnAsNothing(Rune rune) => rune.Value is
        0x034F
        or 0x115F or 0x1160 or 0x3164 or 0xFFA0
        or 0x17B4 or 0x17B5
        or (>= 0x180B and <= 0x180F)
        or (>= 0xFE00 and <= 0xFE0F)
        or (>= 0xE0100 and <= 0xE01EF)
        or 0x2800;
}
