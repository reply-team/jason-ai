using System.Globalization;

namespace Jason.Runtime.Feedback.Masking;

/// <summary>
/// A set of terms found in a text by one walk from each place a term may begin, leftmost first and longest there, never
/// two that overlap. Terms are added either to be found in any case or only as they are spelled; a space in a term stands
/// for any run of white space in the text, so <c>Mateo Ruiz</c> is found across a line break. A walk is bounded by the
/// longest term, so the cost is the text's length times that, however many terms there are: thousands of contacts' names
/// are one set, not one pattern each.
/// </summary>
/// <typeparam name="T">What a term stands for.</typeparam>
internal sealed class TermTrie<T>
    where T : class
{
    private readonly Node _anyCase = new();
    private readonly Node _asSpelled = new();
    private readonly Func<string, int, bool> _mayBegin;
    private readonly Func<string, int, bool> _mayEnd;

    /// <param name="mayBegin">Whether a term may begin at this index of the text.</param>
    /// <param name="mayEnd">Whether a term may end just before this index of the text.</param>
    public TermTrie(Func<string, int, bool> mayBegin, Func<string, int, bool> mayEnd)
    {
        _mayBegin = mayBegin;
        _mayEnd = mayEnd;
    }

    public bool IsEmpty => _anyCase.IsLeaf && _asSpelled.IsLeaf;

    /// <summary>Adds a term found in any case. The first value given for a spelling is kept.</summary>
    public void AddAnyCase(string term, T value) => Add(_anyCase, term.ToLowerInvariant(), value);

    /// <summary>Adds a term found only as it is spelled here. The first value given for a spelling is kept.</summary>
    public void AddAsSpelled(string term, T value) => Add(_asSpelled, term, value);

    /// <summary>Every term in the text: leftmost first, the longest of those that begin at one place, none overlapping.</summary>
    public IEnumerable<(int Start, int Length, T Value)> Find(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            if (_mayBegin(text, index))
            {
                var anyCase = Walk(_anyCase, text, index, fold: true);
                var asSpelled = Walk(_asSpelled, text, index, fold: false);
                var best = anyCase.End >= asSpelled.End ? anyCase : asSpelled;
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

    private (int End, T? Value) Walk(Node root, string text, int start, bool fold)
    {
        var node = root;
        var at = start;
        (int End, T? Value) found = (-1, null);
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

            var next = text[at];
            if (char.IsWhiteSpace(next))
            {
                if (node.Next(' ') is not { } spaced)
                {
                    return found;
                }

                while (at < text.Length && char.IsWhiteSpace(text[at]))
                {
                    at++;
                }

                node = spaced;
                continue;
            }

            if (node.Next(fold ? char.ToLowerInvariant(next) : next) is not { } child)
            {
                return found;
            }

            node = child;
            at++;
        }
    }

    private static void Add(Node root, string term, T value)
    {
        var node = root;
        var spaced = false;
        foreach (var character in term.Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                spaced = true;
                continue;
            }

            if (spaced)
            {
                node = Child(node, ' ');
                spaced = false;
            }

            node = Child(node, character);
        }

        if (!ReferenceEquals(node, root))
        {
            node.Value ??= value;
        }
    }

    private static Node Child(Node node, char character) => node.Next(character) ?? node.Add(character);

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
