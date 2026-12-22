using System.Globalization;
using System.Text;

namespace Jason.Contracts;

/// <summary>
/// The characters a person does not see in a text, in one place: what a name may not hold, when a name shows nothing at
/// all, and what an address is compared without. Read in whole characters, not UTF-16 units, so one outside the Basic
/// Multilingual Plane counts too.
/// </summary>
/// <remarks>
/// The zero-width joiner and non-joiner are the exception every rule here makes room for, since Persian, the Indic scripts
/// and emoji write one word with them. Alone they show nothing, and between letters that are not joined by them they say
/// nothing either.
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

    /// <summary>
    /// The text without its format characters, for a value that is compared: two spellings that look alike are then one. A
    /// joiner stays only between two characters outside ASCII, where a script may spell with it; beside a Latin letter, a
    /// digit or a sign of an address it says nothing. A control character is not taken out: a line break between two
    /// values is no mark inside one. What is left is unchanged by a second pass.
    /// </summary>
    public static string TakenOutOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var runes = text.EnumerateRunes().ToList();
        if (!runes.Exists(IsFormat))
        {
            return text;
        }

        var kept = new List<Rune>(runes.Count);
        for (var at = 0; at < runes.Count; at++)
        {
            var rune = runes[at];
            if (!IsFormat(rune) || (IsJoiner(rune) && Spells(kept.LastOrDefault()) && at + 1 < runes.Count && Spells(runes[at + 1])))
            {
                kept.Add(rune);
            }
        }

        return string.Concat(kept);
    }

    /// <summary>A character a joiner may stand beside: one outside ASCII that is itself seen.</summary>
    private static bool Spells(Rune rune) => !rune.IsAscii && !IsFormat(rune);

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
