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
    /// The text without the characters nobody sees in it, for a value that is compared: two spellings that look alike are
    /// then one. Taken out are the format characters, the letters, marks and signs drawn as nothing, and the control
    /// characters from U+0080 to U+009F. A joiner alone may stay, between two characters outside ASCII, where a script may
    /// spell with it; anywhere else it goes, white space beside it included. What stands beside a joiner is read once the
    /// rest is gone, so a mark next to one changes nothing, and of several in a row the last stays. ASCII's own control
    /// characters are not taken out: a line break between two values is no mark inside one. What is left is unchanged by a
    /// second pass, and by one after its edges are trimmed.
    /// </summary>
    /// <remarks>
    /// One spelling is lost: a joiner after a virama at the end of a word, before the at sign or a dot, as older Malayalam and
    /// Bengali text writes a final consonant and as a domain may lawfully end a label. It says something there, and it goes all
    /// the same, so an address with it is the address without it. No mailbox is known to be told from another by it, and
    /// kept it would look like nothing beside the at sign, which is what the rule is against.
    /// </remarks>
    public static string TakenOutOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Ascii.IsValid(text))
        {
            return text;
        }

        var given = text.EnumerateRunes().ToList();
        var runes = given.FindAll(rune => !IsUnseen(rune));
        var kept = new List<Rune>(runes.Count);
        for (var at = 0; at < runes.Count; at++)
        {
            var rune = runes[at];
            if (!IsJoiner(rune) || (Spells(kept.LastOrDefault()) && at + 1 < runes.Count && Spells(runes[at + 1])))
            {
                kept.Add(rune);
            }
        }

        return kept.Count == given.Count ? text : string.Concat(kept);
    }

    /// <summary>
    /// The text without them again, joiners among them, with where in <paramref name="text"/> each character left stands: to
    /// find in a text what holds none itself, an address in ASCII say, and point at it where it was written.
    /// </summary>
    public static (string Seen, IReadOnlyList<int> At) SeenIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var seen = new StringBuilder(text.Length);
        var at = new List<int>(text.Length);
        var from = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            for (var unit = 0; unit < rune.Utf16SequenceLength; unit++, from++)
            {
                if (!IsUnseen(rune) && !IsJoiner(rune))
                {
                    seen.Append(text[from]);
                    at.Add(from);
                }
            }
        }

        return (seen.ToString(), at);
    }

    /// <summary>A character nobody sees wherever it stands: a joiner, which a script may spell with, is not one.</summary>
    private static bool IsUnseen(Rune rune) =>
        (IsFormat(rune) && !IsJoiner(rune)) || IsDrawnAsNothing(rune) || rune.Value is >= 0x80 and <= 0x9F;

    /// <summary>
    /// A character a joiner may stand between: one outside ASCII that is no joiner itself and no white space, which the edges
    /// of an address are trimmed of after this, so a joiner kept beside one would be the address's first or last character.
    /// </summary>
    private static bool Spells(Rune rune) => !rune.IsAscii && !IsJoiner(rune) && !Rune.IsWhiteSpace(rune);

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
