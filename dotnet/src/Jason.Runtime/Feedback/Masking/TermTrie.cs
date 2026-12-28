using System.Globalization;
using System.Numerics;
using System.Text;

namespace Jason.Runtime.Feedback.Masking;

/// <summary>
/// A set of terms found in a text by one walk from each place a term may begin, leftmost first and longest there, never
/// two that overlap. Terms are added to be found in any case and with or without accents, in any case, or only as they
/// are spelled; a space in a term stands for any run of white space in the text, so <c>Mateo Ruiz</c> is found across a
/// line break. A set that reads escapes reads one in the text as the character it stands for (<see cref="JsonEscape"/>):
/// a name quoted in a log line of JSON is the name. A term is given as the walk reads it, a listed value read once where
/// it enters the masking. A walk takes a step into the set for each letter it reads, so it is bounded by the longest
/// term and the cost is the text's length times that, however many terms there are: thousands of contacts' names are
/// one set, not one pattern each. An accent that folds to nothing moves a walk on without a step, so a long run of them
/// in which a term may begin at each place, after an escape or beside an enclosing mark, is read again from each place,
/// at a cost of its length squared.
/// </summary>
/// <typeparam name="T">What a term stands for.</typeparam>
internal sealed class TermTrie<T>
    where T : class
{
    private readonly Node _folded = new();
    private readonly Node _anyCase = new();
    private readonly Node _asSpelled = new();
    private readonly Func<string, int, bool> _mayBegin;
    private readonly Func<string, int, bool> _mayEnd;
    private readonly bool _readsEscapes;

    /// <param name="mayBegin">Whether a term may begin at this index of the text.</param>
    /// <param name="mayEnd">Whether a term may end just before this index of the text.</param>
    /// <param name="readsEscapes">Whether an escape JSON writes is read as the character it stands for.</param>
    public TermTrie(Func<string, int, bool> mayBegin, Func<string, int, bool> mayEnd, bool readsEscapes = true)
    {
        _mayBegin = mayBegin;
        _mayEnd = mayEnd;
        _readsEscapes = readsEscapes;
    }

    public bool IsEmpty => _folded.IsLeaf && _anyCase.IsLeaf && _asSpelled.IsLeaf;

    /// <summary>
    /// Adds a term found in any case and with or without accents, the term and the text folded alike by
    /// <see cref="LetterFold"/>. The first value given for a spelling is kept.
    /// </summary>
    public void AddFolded(string term, T value) => Add(_folded, term, value, Folding.Letters);

    /// <summary>Adds a term found in any case, with the accents it has. The first value given for a spelling is kept.</summary>
    public void AddAnyCase(string term, T value) => Add(_anyCase, term, value, Folding.Case);

    /// <summary>Adds a term found only as it is spelled here. The first value given for a spelling is kept.</summary>
    public void AddAsSpelled(string term, T value) => Add(_asSpelled, term, value, Folding.None);

    /// <summary>Every term in the text: leftmost first, the longest of those that begin at one place, none overlapping.</summary>
    public IEnumerable<(int Start, int Length, T Value)> Find(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            if (_mayBegin(text, index))
            {
                var best = Walk(_folded, text, index, Folding.Letters);
                var anyCase = Walk(_anyCase, text, index, Folding.Case);
                if (anyCase.End > best.End)
                {
                    best = anyCase;
                }

                var asSpelled = Walk(_asSpelled, text, index, Folding.None);
                if (asSpelled.End > best.End)
                {
                    best = asSpelled;
                }

                if (best.Value is not null)
                {
                    yield return (index, best.End - index, best.Value);
                    index = best.End;
                    continue;
                }
            }

            index++;
        }
    }

    private (int End, T? Value) Walk(Node root, string text, int start, Folding folding)
    {
        (int End, T? Value) found = (-1, null);
        if (root.IsLeaf)
        {
            return found;
        }

        Span<char> folded = stackalloc char[LetterFold.Longest];
        Node? node = root;
        var at = start;
        while (true)
        {
            if (node.Value is not null && at > start && _mayEnd(text, at))
            {
                found = (at, node.Value);
            }

            if (at >= text.Length)
            {
                return found;
            }

            var (next, width) = Read(text, at);
            if (char.IsWhiteSpace(next))
            {
                if (node.Next(' ') is not { } spaced)
                {
                    return found;
                }

                while (at < text.Length && Read(text, at) is var (space, wide) && char.IsWhiteSpace(space))
                {
                    at += wide;
                }

                node = spaced;
                continue;
            }

            // One letter of the text may be none of the term's, an accent standing alone, or two, ß; the walk moves on
            // by the text's letters, so what it finds ends where a letter of the text ends.
            var count = Fold(next, folding, folded);
            for (var index = 0; index < count && node is not null; index++)
            {
                node = node.Next(folded[index]);
            }

            if (node is null)
            {
                return found;
            }

            at += width;
        }
    }

    /// <summary>The character at this index of the text, in a set that reads escapes an escape read as the one it stands for, and how many characters spell it.</summary>
    private (char Character, int Width) Read(string text, int at) => _readsEscapes ? JsonEscape.Read(text, at) : (text[at], 1);

    private static void Add(Node root, string term, T value, Folding folding)
    {
        Span<char> folded = stackalloc char[LetterFold.Longest];
        var node = root;
        var spaced = false;
        foreach (var character in term.Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                spaced = true;
                continue;
            }

            var count = Fold(character, folding, folded);
            if (count > 0 && spaced)
            {
                node = Child(node, ' ');
                spaced = false;
            }

            foreach (var letter in folded[..count])
            {
                node = Child(node, letter);
            }
        }

        if (!ReferenceEquals(node, root))
        {
            node.Value ??= value;
        }
    }

    private static Node Child(Node node, char character) => node.Next(character) ?? node.Add(character);

    private static int Fold(char character, Folding folding, Span<char> folded)
    {
        switch (folding)
        {
            case Folding.Letters:
                return LetterFold.Fold(character, folded);
            case Folding.Case:
                folded[0] = char.ToLowerInvariant(character);
                return 1;
            default:
                folded[0] = character;
                return 1;
        }
    }

    private enum Folding
    {
        None,
        Case,
        Letters,
    }

    /// <summary>
    /// A node keeps its one child in two fields and a dictionary only from its second, since the trie holds every
    /// contact's every name and nearly all of its nodes have one child or none.
    /// </summary>
    private sealed class Node
    {
        private char _onlyKey;
        private Node? _only;
        private Dictionary<char, Node>? _many;

        public bool IsLeaf => _only is null && _many is null;

        public T? Value { get; set; }

        public Node? Next(char key) =>
            _many is not null ? _many.GetValueOrDefault(key) : _only is not null && _onlyKey == key ? _only : null;

        public Node Add(char key)
        {
            var child = new Node();
            if (_only is null && _many is null)
            {
                (_onlyKey, _only) = (key, child);
            }
            else
            {
                _many ??= new Dictionary<char, Node> { [_onlyKey] = _only! };
                _only = null;
                _many.Add(key, child);
            }

            return child;
        }
    }
}

/// <summary>
/// An escape as JSON writes it, <c>\u00E9</c>, and as JSON inside JSON writes it with its backslash doubled,
/// <c>\\u00E9</c>: the character it stands for, however deep the JSON is nested, up to four.
/// </summary>
internal static class JsonEscape
{
    /// <summary>The most backslashes before an escape's <c>u</c>: JSON nested four deep.</summary>
    public const int Backslashes = 8;

    /// <summary>The character at this index of the text, an escape read as the one it stands for, and how many characters spell it.</summary>
    public static (char Character, int Width) Read(string text, int at)
    {
        if (text[at] != '\\')
        {
            return (text[at], 1);
        }

        var u = at + 1;
        while (u < text.Length && u - at < Backslashes && text[u] == '\\')
        {
            u++;
        }

        var before = 0;
        while (before < at && before < Backslashes && text[at - before - 1] == '\\')
        {
            before++;
        }

        // An escape in JSON nested n deep is 2^(n-1) backslashes, and a backslash JSON wrote before it 2^n, so the
        // backslashes before an escape's own in a run are a multiple of them: \\\u00C9 is a backslash and É, never a
        // backslash's second half and an escape nested once.
        var run = u - at;
        return BitOperations.IsPow2(run) && before % run == 0 && u + 4 < text.Length && text[u] == 'u' && ushort.TryParse(text.AsSpan(u + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code)
            ? ((char)code, u + 5 - at)
            : (text[at], 1);
    }

    /// <summary>A whole text as the walk reads it, each escape the character it stands for.</summary>
    public static string Unescaped(string text)
    {
        if (!text.Contains('\\', StringComparison.Ordinal))
        {
            return text;
        }

        var read = new StringBuilder(text.Length);
        for (var at = 0; at < text.Length;)
        {
            var (character, width) = Read(text, at);
            read.Append(character);
            at += width;
        }

        return read.ToString();
    }
}

/// <summary>Where a term may begin and end, for the names of people, companies and the machine.</summary>
internal static class TermBounds
{
    /// <summary>
    /// A contact's name or company may begin where no letter touches it: digits and underscores are separators, as in
    /// <c>Mateo_Ruiz_resume.pdf</c> or <c>mateo2</c>. So is the end of a JSON escape — the <c>n</c> of <c>\n</c>, the last
    /// digit of <c>é</c> — since a name pasted from a command's JSON output often follows one.
    /// </summary>
    public static bool NoLetterBefore(string text, int index) =>
        index == 0 || !IsLetter(text[index - 1]) || AfterEscape(text, index, "nrtbf");

    /// <summary>A contact's name or company ends where the next character is not a letter.</summary>
    public static bool NoLetterAfter(string text, int index) => index >= text.Length || !IsLetter(text[index]);

    /// <summary>A name joined in a script written without spaces begins and ends anywhere: the words around it touch it.</summary>
    public static bool Anywhere(string text, int index) => true;

    /// <summary>
    /// The machine's or the account's name begins where no letter or digit touches it, or after a JSON escape, a quote's
    /// and a slash's included; an underscore separates.
    /// </summary>
    public static bool NoLetterOrDigitBefore(string text, int index) =>
        index == 0 || !char.IsLetterOrDigit(text[index - 1]) || AfterEscape(text, index, "nrtbf\"\\/");

    /// <summary>The machine's or the account's name ends where the next character is not a letter or a digit.</summary>
    public static bool NoLetterOrDigitAfter(string text, int index) => index >= text.Length || !char.IsLetterOrDigit(text[index]);

    private static bool IsLetter(char character) =>
        char.IsLetter(character) || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static bool AfterEscape(string text, int index, string letters)
    {
        if (index >= 2 && text[index - 2] == '\\' && letters.Contains(text[index - 1], StringComparison.Ordinal))
        {
            return true;
        }

        return index >= 6 && text[index - 6] == '\\' && text[index - 5] == 'u' && text.AsSpan(index - 4, 4).ContainsOnlyHex();
    }

    private static bool ContainsOnlyHex(this ReadOnlySpan<char> span)
    {
        foreach (var character in span)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// How a term found with or without accents is compared with a text: letter by letter, each folded alike on both sides,
/// so either may hold the accents. A letter is lowered and loses the accents it carries, <c>É</c> and <c>é</c> being
/// <c>e</c>; a Latin letter of its own is spelled as a keyboard without it spells it, as the contact search's fold
/// spells it: <c>ł</c>, <c>ø</c>, <c>đ</c>, <c>ð</c> and <c>ı</c> as <c>l</c>, <c>o</c>, <c>d</c>, <c>d</c> and <c>i</c>,
/// <c>ß</c>, <c>þ</c>, <c>æ</c> and <c>œ</c> as <c>ss</c>, <c>th</c>, <c>ae</c> and <c>oe</c>; Greek's final sigma,
/// <c>ς</c>, as the <c>σ</c> its capital lowers to, so <c>ΠΑΠΑΔΟΠΟΥΛΟΣ</c> is Παπαδόπουλος; an accent no composed letter
/// holds is nothing, so it goes with the letter it is on. An accent is a mark of Unicode's combining diacritical blocks,
/// which Latin, Greek and Cyrillic letters carry, or one of the points Hebrew, Arabic and Syriac write or leave out, or
/// the nukta of Devanagari and Gurmukhi, which ज़ and ਜ਼ carry and everyday Hindi and Punjabi often leave off; a vowel
/// sign of another script, which its word cannot do without, is no accent and stays.
/// <para>
/// It is not <see cref="Jason.Runtime.Persistence.TextFold"/>, which folds a whole string and drops every mark that does
/// not space, so it would take an Indic or Thai vowel sign and make another word of the name: this one folds a character
/// at a time, so a match keeps the text's positions, and drops the accents and points alone.
/// </para>
/// </summary>
internal static class LetterFold
{
    /// <summary>The most characters one character folds into.</summary>
    public const int Longest = 2;

    /// <summary>Writes the character folded into <paramref name="folded"/> and says how many characters that is: none, one or two.</summary>
    public static int Fold(char character, Span<char> folded)
    {
        if (char.IsAscii(character))
        {
            folded[0] = char.ToLowerInvariant(character);
            return 1;
        }

        if (IsAccent(character))
        {
            return 0;
        }

        var letter = char.ToLowerInvariant(WithoutAccents(character));
        var plain = letter switch
        {
            'ł' => "l",
            'ø' => "o",
            'đ' or 'ð' => "d",
            'ı' => "i",
            'ß' => "ss",
            'þ' => "th",
            'æ' => "ae",
            'œ' => "oe",
            'ς' => "σ",
            _ => null,
        };
        if (plain is null)
        {
            folded[0] = letter;
            return 1;
        }

        plain.CopyTo(folded);
        return plain.Length;
    }

    /// <summary>The text folded, one character at a time.</summary>
    public static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        Span<char> folded = stackalloc char[Longest];
        foreach (var character in text)
        {
            builder.Append(folded[..Fold(character, folded)]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text without its accents and with its letters of their own spelled plainly, each in the case it is written in:
    /// <c>Saïd</c> is <c>Said</c>.
    /// </summary>
    public static string Plain(string text)
    {
        var builder = new StringBuilder(text.Length);
        Span<char> folded = stackalloc char[Longest];
        foreach (var character in text)
        {
            var count = Fold(character, folded);
            if (count > 0 && char.IsUpper(character))
            {
                folded[0] = char.ToUpperInvariant(folded[0]);
            }

            builder.Append(folded[..count]);
        }

        return builder.ToString();
    }

    /// <summary>The letter without the accents it carries composed; one no normal form can hold, or that carries more than accents, as it is.</summary>
    private static char WithoutAccents(char character)
    {
        string decomposed;
        try
        {
            decomposed = char.IsSurrogate(character) ? string.Empty : character.ToString().Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            return character;
        }

        if (decomposed.Length == 0)
        {
            return character;
        }

        foreach (var mark in decomposed.AsSpan(1))
        {
            if (!IsAccent(mark))
            {
                return character;
            }
        }

        return decomposed[0];
    }

    /// <summary>
    /// A mark of the combining diacritical blocks (the first, its extension and supplement, and the half marks); a Hebrew
    /// point or cantillation mark, the punctuation between them aside; an Arabic haraka, hamza or madda above or below a
    /// letter, or the superscript alef; a Syriac vowel or point; or the nukta of Devanagari or Gurmukhi.
    /// </summary>
    private static bool IsAccent(char character) =>
        character is (>= '\u0300' and <= '\u036F') or (>= '\u1AB0' and <= '\u1AFF') or (>= '\u1DC0' and <= '\u1DFF') or (>= '\uFE20' and <= '\uFE2F')
            or (>= '\u064B' and <= '\u065F') or '\u0670' or (>= '\u0730' and <= '\u074A') or '\u093C' or '\u0A3C'
        || (character is >= '\u0591' and <= '\u05C7' && CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark);
}
