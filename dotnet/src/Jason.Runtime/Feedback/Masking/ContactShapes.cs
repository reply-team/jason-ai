using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jason.Contracts;

namespace Jason.Runtime.Feedback.Masking;

/// <summary>
/// The shapes of a way to reach somebody: an email address, a LinkedIn address and a phone number, whether the person is
/// one of Jason's contacts or anybody else.
/// </summary>
internal static partial class ContactShapes
{
    private const string LocalCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._%+-";

    private const string EncodedAt = "%40";

    /// <summary>A plus sign as JSON's default encoder writes it, which a local part may hold.</summary>
    private const string EscapedPlus = @"\u002B";

    /// <summary>
    /// What a local part holds only between its other characters, and JSON's default encoder escapes: an apostrophe, an
    /// ampersand and a backtick. Before an address's first character one is the text's own, a quote or a code span.
    /// </summary>
    private const string InnerCharacters = "'&`";

    /// <summary>The inner characters as JSON's default encoder writes them, each standing for the one of <see cref="InnerCharacters"/> at its place.</summary>
    private static readonly string[] InnerEscapes = [@"\u0027", @"\u0026", @"\u0060"];

    /// <summary>
    /// A quote and an opening angle bracket as JSON's default encoder writes them: what JSON inside JSON writes before
    /// a value, and what the runtime's own JSON writes before an address in angle brackets.
    /// </summary>
    private static readonly string[] OpeningEscapes = [@"\u0022", @"\u003C"];

    /// <summary>An escape's length: a backslash, <c>u</c> and four digits.</summary>
    private const int EscapeLength = 6;

    /// <summary>Where a LinkedIn address picked up the end of a sentence.</summary>
    private const string Trailing = ".,;:!?";

    /// <summary>
    /// Each email address in the text. An address is found from its <c>@</c> outwards rather than by a pattern tried at
    /// every place, and a local part is read back no further than the last at sign, found or not, so the stretches read
    /// are disjoint and the cost is linear in the text's length however long a run of letters without one is, and however
    /// many <c>%40</c> stand in a row, whose characters a local part may hold. An underscore before the local part is not
    /// part of it, so <c>Soluna_ines@x.example</c> is caught; a letter right after the domain does not end it early. The
    /// at sign may be percent-encoded, <c>%40</c>, as a link's query writes it, and a plus sign in the local part
    /// written <c>\u002B</c>, as JSON's default encoder writes it. An apostrophe, an ampersand or a backtick, as it
    /// stands or as that encoder writes it, JSON inside JSON too, is part of a local part after its first character:
    /// <c>jane.o'neil@example.com</c> is one address, and <c>'jane@example.com'</c> a quoted one; one that JSON writes
    /// after a quote or an opening angle bracket (<see cref="OpeningEscapes"/>) begins after that escape. An address
    /// pasted with characters nobody sees reads as the address, so it is found with them (<see cref="HiddenText"/>).
    /// The text is read as it stands too, since such a character may be all that parts two addresses, which run into
    /// one without it; what the two readings find over one another is one stretch, so neither leaves a part of an
    /// address behind.
    /// </summary>
    public static IReadOnlyList<(int Start, int End)> Emails(string text)
    {
        if (Ascii.IsValid(text))
        {
            return Addresses(text);
        }

        var (seen, at) = HiddenText.SeenIn(text);
        return Joined(Addresses(text).Concat(Addresses(seen).Select(span => (Start: at[span.Start], End: at[span.End - 1] + 1))));
    }

    /// <summary>The stretches in order, those that overlap as one.</summary>
    private static List<(int Start, int End)> Joined(IEnumerable<(int Start, int End)> spans)
    {
        var joined = new List<(int Start, int End)>();
        foreach (var span in spans.OrderBy(span => span.Start))
        {
            if (joined.Count > 0 && span.Start < joined[^1].End)
            {
                joined[^1] = (joined[^1].Start, Math.Max(joined[^1].End, span.End));
            }
            else
            {
                joined.Add(span);
            }
        }

        return joined;
    }

    private static List<(int Start, int End)> Addresses(string text)
    {
        var spans = new List<(int Start, int End)>();
        var floor = 0;
        for (var at = 0; at < text.Length; at++)
        {
            var width = text[at] == '@' ? 1 : string.CompareOrdinal(text, at, EncodedAt, 0, EncodedAt.Length) == 0 ? EncodedAt.Length : 0;
            if (width == 0)
            {
                continue;
            }

            var start = at;
            while (start > floor && (LocalCharacters.Contains(text[start - 1], StringComparison.Ordinal)
                || InnerCharacters.Contains(text[start - 1], StringComparison.Ordinal)
                || (text[start - 1] == '\\' && (Spells(text, start - 1, EscapedPlus) || InnerEscapes.Any(escape => Spells(text, start - 1, escape))))))
            {
                start = text[start - 1] == '\\' ? EscapeStart(text, floor, start - 1) : start - 1;
            }

            // Taking the inner characters off an address's start stops before its at sign, so \u0027@example.com is
            // still an address.
            while (Inner(text, start) is var inner and > 0 && start + inner < at)
            {
                start += inner;
            }

            // The walk stops at the backslash of an opening escape and takes the rest of it, letters and digits, into
            // the local part; the address begins after it, unless that leaves none.
            if (start > floor && start + EscapeLength - 1 < at && OpeningEscapes.Any(escape => Spells(text, start - 1, escape)))
            {
                start += EscapeLength - 1;
            }

            var end = DomainEnd(text, at + width);
            if (start < at && end > 0)
            {
                spans.Add((start, end));
                floor = end;
            }
            else
            {
                floor = at + width;
            }
        }

        return spans;
    }

    /// <summary>
    /// Where the escape whose last backslash is at this index begins, with the backslashes JSON inside JSON doubled before
    /// it, as the names' walk reads them (<see cref="JsonEscape"/>): <c>jane\\u0027</c> is one local part.
    /// </summary>
    private static int EscapeStart(string text, int floor, int last)
    {
        var first = last;
        while (first > floor && last - first + 1 < JsonEscape.Backslashes && text[first - 1] == '\\')
        {
            first--;
        }

        while (first < last && JsonEscape.Read(text, first).Width != last - first + EscapeLength)
        {
            first++;
        }

        return first;
    }

    /// <summary>How many characters at this index are an inner character (<see cref="InnerCharacters"/>), as it stands or escaped, or none.</summary>
    private static int Inner(string text, int index) =>
        InnerCharacters.Contains(text[index], StringComparison.Ordinal) ? 1
        : JsonEscape.Read(text, index) is var (character, width) && width > 1 && InnerCharacters.Contains(character, StringComparison.Ordinal) ? width
        : 0;

    /// <summary>Whether the text holds this escape at this index, its hexadecimal digits in either case.</summary>
    private static bool Spells(string text, int index, string escape) =>
        string.Compare(text, index, escape, 0, escape.Length, StringComparison.OrdinalIgnoreCase) == 0;

    /// <summary>
    /// An address in one spelling: <c>%40</c> read as <c>@</c>, <c>\u002B</c> as <c>+</c>, each of the inner characters'
    /// escapes as the character, and without the characters nobody sees, so every spelling is one address.
    /// </summary>
    public static string OneSpelling(string address)
    {
        var spelled = HiddenText.TakenOutOf(address).Replace(EncodedAt, "@", StringComparison.Ordinal).Replace(EscapedPlus, "+", StringComparison.OrdinalIgnoreCase);
        for (var index = 0; index < InnerEscapes.Length; index++)
        {
            spelled = spelled.Replace(InnerEscapes[index], InnerCharacters[index].ToString(), StringComparison.OrdinalIgnoreCase);
        }

        return spelled;
    }

    /// <summary>Whether the whole value is one email address.</summary>
    public static bool IsEmail(string value) => Emails(value) is [var only] && only.Start == 0 && only.End == value.Length;

    /// <summary>
    /// Where a domain that starts at this index ends, or -1: labels of ASCII letters, digits and hyphens joined by single
    /// dots, the last one two letters or more, not followed by a letter. Of the ends that fit, the furthest.
    /// </summary>
    private static int DomainEnd(string text, int from)
    {
        var to = from;
        while (to < text.Length && (char.IsAsciiLetterOrDigit(text[to]) || text[to] is '-' or '.'))
        {
            to++;
        }

        for (var end = to; end > from; end--)
        {
            if (!char.IsAsciiLetter(text[end - 1]) || (end < text.Length && char.IsAsciiLetter(text[end])))
            {
                continue;
            }

            var lastDot = text.LastIndexOf('.', end - 1, end - from);
            if (lastDot <= from || end - lastDot - 1 < 2 || !text.AsSpan(lastDot + 1, end - lastDot - 1).ContainsOnlyAsciiLetters())
            {
                continue;
            }

            if (!text.AsSpan(from, lastDot - from).Contains("..", StringComparison.Ordinal) && text[from] != '.')
            {
                return end;
            }
        }

        return -1;
    }

    private static bool ContainsOnlyAsciiLetters(this ReadOnlySpan<char> span)
    {
        foreach (var character in span)
        {
            if (!char.IsAsciiLetter(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A LinkedIn address in one form: lower case, no scheme, no <c>www</c> or country part, no trailing slash.</summary>
    public static string LinkedInKey(string address)
    {
        var key = address.Trim().ToLowerInvariant();
        key = key.StartsWith("https://", StringComparison.Ordinal) ? key[8..] : key.StartsWith("http://", StringComparison.Ordinal) ? key[7..] : key;
        var dot = key.IndexOf('.', StringComparison.Ordinal);
        if (dot is 2 or 3 && key[..dot].All(char.IsAsciiLetterLower) && !key.StartsWith("linkedin.", StringComparison.Ordinal))
        {
            key = key[(dot + 1)..];
        }

        return key.TrimEnd('/');
    }

    /// <summary>A LinkedIn address found in a text, split from the punctuation of a sentence it picked up.</summary>
    public static (string Core, string Tail) SplitTail(string found)
    {
        var core = found.TrimEnd(Trailing.ToCharArray());
        return (core, found[core.Length..]);
    }

    /// <summary>The digits of a text, in order, each as its ASCII digit (<see cref="AsciiDigit"/>).</summary>
    public static string Digits(string text)
    {
        var digits = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (char.IsDigit(character))
            {
                digits.Append(AsciiDigit(character));
            }
        }

        return digits.ToString();
    }

    /// <summary>A digit of any script, full-width and Arabic-Indic among them, as the ASCII digit of its value.</summary>
    public static char AsciiDigit(char digit) => (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(digit));

    /// <summary>
    /// A LinkedIn address of a person, a company or an old public profile, a person's page in Sales Navigator or Recruiter,
    /// or LinkedIn's short address, with or without its scheme. Its last part holds no bracket, so what the preview's check
    /// leaves of a mark after <c>/in/</c> is not read as a page's name.
    /// </summary>
    [GeneratedRegex(@"(?:(?:https?://)?(?:[a-z]{2,3}\.)?linkedin\.com/(?:in|company|pub|sales|talent|recruiter)/|(?:https?://)?lnkd\.in/)[^\s""'<>)\[\]]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex LinkedIn();

    /// <summary>A whole value that is one LinkedIn address.</summary>
    [GeneratedRegex(@"\A(?:(?:https?://)?(?:[a-z]{2,3}\.)?linkedin\.com/(?:in|company|pub|sales|talent|recruiter)/|(?:https?://)?lnkd\.in/)[^\s""'<>)\[\]]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex WholeLinkedIn();

    /// <summary>
    /// An international number, or a North American one with its area code in brackets, in the digits a contact's number
    /// is found in and its groups parted as a contact's number's are (<see cref="PhoneRun"/>): <c>+44 20 7946–0958</c>,
    /// <c>+49 30/1234567</c>. Its plus sign may be written <c>\u002B</c>, as JSON's default encoder writes it, with its
    /// backslash doubled in JSON inside JSON; after the brackets, white space of any kind, a tab or a line break too, a
    /// dot, a slash or a dash parts the groups. It begins where no letter, digit, underscore or plus sign touches it, or
    /// right after an escape JSON writes, as a name does (<see cref="TermBounds"/>): the <c>n</c> of <c>\n</c>, the last
    /// digit of <c>\u003E</c>.
    /// </summary>
    [GeneratedRegex(@"(?:(?<![\w+])|(?<=\\[nrtbf]|\\u[0-9A-Fa-f]{4}))(?:\+|\\{1,8}u002[Bb])\d[\d \u00A0\u202F\u3000()./\u2010-\u2015\u2212\uFF0D-]{6,}\d(?!\w)|\(\d{3}\)[\s./\u2010-\u2015\u2212\uFF0D-]?\d{3}[\s./\u2010-\u2015\u2212\uFF0D-]\d{4}\b", RegexOptions.CultureInvariant)]
    public static partial Regex Phone();

    /// <summary>
    /// A North American number written plainly, its groups parted by any separator of a contact's number but a bracket or
    /// a slash: <c>415-555-0101</c>, <c>415 555 0101</c>, <c>415–555–0101</c>. Without a plus sign or brackets, three, three
    /// and four digits parted by slashes are a path or sizes more often than a number. It begins where a word does, or
    /// right after an escape JSON writes, as <see cref="Phone"/> does.
    /// </summary>
    [GeneratedRegex(@"(?:\b|(?<=\\[nrtbf]|\\u[0-9A-Fa-f]{4}))\d{3}[ \u00A0\u202F\u3000.\u2010-\u2015\u2212\uFF0D-]\d{3}[ \u00A0\u202F\u3000.\u2010-\u2015\u2212\uFF0D-]\d{4}\b", RegexOptions.CultureInvariant)]
    public static partial Regex PlainPhone();

    /// <summary>
    /// A run of digits with spaces and punctuation, in which a contact's number is looked for by its digits: a digit of any
    /// script, full-width and Arabic-Indic among them, and its groups parted by spaces, the no-break ones and the
    /// ideographic one among them, brackets, a dot, a slash, and every dash a keyboard, a word processor or a phone writes,
    /// the minus sign and the full-width hyphen among them, so <c>030/1234567</c> and <c>030–1234567</c> are
    /// <c>030 1234567</c>. Letters, underscores and plus signs do not hide its digits; another digit does.
    /// </summary>
    [GeneratedRegex(@"(?<!\d)\+?\(?\d[\d+ \u00A0\u202F\u3000()./\u2010-\u2015\u2212\uFF0D-]{6,}\d(?!\d)", RegexOptions.CultureInvariant)]
    public static partial Regex PhoneRun();

    /// <summary>
    /// A whole value that is a phone number's shape, in the digits and with the separators of <see cref="PhoneRun"/>. The
    /// separators are written in each pattern that takes them, <see cref="Phone"/> and <see cref="PlainPhone"/> too, since
    /// the runtime's anchor guard reads only a literal; the test of a contact's number's spellings holds each to this set,
    /// and to where it differs.
    /// </summary>
    [GeneratedRegex(@"\A\+?\(?\d[\d \u00A0\u202F\u3000()./\u2010-\u2015\u2212\uFF0D-]*\d\z", RegexOptions.CultureInvariant)]
    public static partial Regex WholePhone();
}
