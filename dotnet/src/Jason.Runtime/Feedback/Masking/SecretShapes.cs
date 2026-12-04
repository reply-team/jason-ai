using System.Text.RegularExpressions;

namespace Jason.Runtime.Feedback.Masking;

/// <summary>
/// Secrets in a text: keys, tokens, passwords and private keys, found by their shape or by the name they are given. One
/// finder serves the masking and the preview's check, so what one replaces is exactly what the other refuses.
/// </summary>
/// <remarks>
/// <para>
/// <b>By shape.</b> A value that announces itself by its first characters: a GitHub token, fine-grained or classic, a
/// GitLab one, an <c>sk-</c> key, a Stripe key, a Slack token, an AWS access key id, a Google API key, a JSON web token,
/// a Telegram bot's token — the bot's number of eight to ten digits, a colon and exactly 35 letters, digits, hyphens and
/// underscores — alone or in the Bot API's address after <c>/bot</c>, and a private key's PEM block, whole or cut short. A
/// longer or shorter run after digits and a colon is not a token: Jason's ids, cursors and hashes are written so too.
/// </para>
/// <para>
/// <b>By name.</b> A value given a name that says it is secret — anything ending in <c>token</c>, <c>secret</c>,
/// <c>password</c>, <c>pwd</c>, <c>credential</c>, <c>auth</c>, an <c>apikey</c>, <c>accesskey</c> and their kin, written
/// as one word or two (<c>API key</c>, <c>Secret key</c>), or a
/// <c>key</c> or <c>pass</c> after a separator (<c>X_API_KEY</c>, <c>DB_PASS</c>) — quoted in JSON, assigned, after a colon,
/// after an option, or after <c>Bearer</c> and the like, and a password in an address before its <c>@</c>. A value
/// quoted or assigned is a secret whatever it looks like; one after a colon, an option or a word is one only where it
/// looks like a key, so prose such as "the token: expired" stays. Where the value after a colon or an option does not,
/// the word after it on the same line is the secret if it looks like one — a user's name or an address, then the
/// password: <c>auth: jane Winter2024!</c> — and no word further; a version or a moment there goes too, the price of it.
/// A value that is a reference, below, stops it. A quote may be escaped, once or more, with a backslash or
/// as <c>\u0022</c>, which is how Jason's own answers write one inside a string, so JSON inside JSON is read too.
/// </para>
/// <para>
/// <b>Never.</b> A reference to a secret or a stand-in for one — <c>$TOKEN</c>, <c>${TOKEN}</c>, <c>%TOKEN%</c>,
/// <c>&lt;token&gt;</c>, <c>xxxxxxxx</c>, <c>value</c>, <c>changeme</c> — nor every long random-looking string: Jason's
/// ids, commit hashes and versions look random too, and the team needs them to reproduce a problem.
/// </para>
/// </remarks>
internal static partial class SecretShapes
{
    public const string Mark = "[secret]";

    private static readonly HashSet<string> StandIns = new(
        "null none true false undefined value example placeholder redacted secret password token string your-key your_key yourkey changeme"
            .Split(' '),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The fewest characters a value after a colon or an option has to be a secret by its look.</summary>
    private const int MinimumUnquoted = 6;

    private const string PemBody = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/=:,- \t\r\n\\";

    /// <summary>Every secret value in the text, sorted, none overlapping another.</summary>
    public static IReadOnlyList<(int Start, int End)> Spans(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var found = new List<(int Start, int End)>(PemSpans(text));
        foreach (Match match in Known().Matches(text))
        {
            found.Add((match.Index, match.Index + match.Length));
        }

        foreach (var (pattern, always) in new[] { (Quoted(), true), (AssignedQuoted(), true), (Assigned(), true), (Colon(), false), (Flag(), false), (ColonFirst(), false), (FlagFirst(), false), (Spaced(), false) })
        {
            foreach (Match match in pattern.Matches(text))
            {
                var value = match.Groups["v"];
                if (IsReference(value.Value) || value.Value.StartsWith('-'))
                {
                    continue;
                }

                if (always || value.Length >= MinimumUnquoted && LooksSecret(value.Value))
                {
                    found.Add((value.Index, value.Index + value.Length));
                }
                else if (match.Groups["next"] is { Success: true } next && !IsReference(next.Value) && !next.Value.StartsWith('-') && LooksSecret(next.Value))
                {
                    // A user's name or an address, then the password: auth: jane Winter2024!. One word further, on the
                    // same line, and no more.
                    found.Add((next.Index, next.Index + next.Length));
                }
            }
        }

        foreach (Match match in UrlPassword().Matches(text))
        {
            var password = match.Groups["v"];
            if (!IsReference(password.Value))
            {
                found.Add((password.Index, password.Index + password.Length));
            }
        }

        found.Sort();
        var merged = new List<(int Start, int End)>();
        foreach (var (start, end) in found)
        {
            if (merged.Count > 0 && start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, end));
            }
            else
            {
                merged.Add((start, end));
            }
        }

        return merged;
    }

    /// <summary>
    /// Whether an unquoted value after a name that sounds secret is a key rather than a word: it mixes letters and digits,
    /// or it is long and mixes upper and lower case.
    /// </summary>
    private static bool LooksSecret(string value)
    {
        var digit = value.Any(char.IsDigit);
        var letter = value.Any(char.IsLetter);
        if (digit && letter)
        {
            return true;
        }

        return value.Length >= 20 && value.Any(char.IsUpper) && value.Any(char.IsLower);
    }

    /// <summary>A name for a secret, a stand-in for one or a mark of ours: <c>$X</c>, <c>%X%</c>, <c>&lt;x&gt;</c>, <c>[secret]</c>, <c>value</c>, <c>xxxx</c>.</summary>
    private static bool IsReference(string value) =>
        value.Length == 0
        || "$%<[*".Contains(value[0], StringComparison.Ordinal)
        || StandIns.Contains(value)
        || value.All(character => char.ToLowerInvariant(character) == char.ToLowerInvariant(value[0]));

    private static IEnumerable<(int Start, int End)> PemSpans(string text)
    {
        var lastEnd = -1;
        foreach (Match match in PemBegin().Matches(text))
        {
            if (match.Index < lastEnd)
            {
                continue;
            }

            var endMarker = "-----END " + match.Groups["kind"].Value + "-----";
            var end = text.IndexOf(endMarker, match.Index + match.Length, StringComparison.Ordinal);
            if (end >= 0)
            {
                lastEnd = end + endMarker.Length;
            }
            else
            {
                // Cut short: the key runs as long as its base64 does.
                lastEnd = match.Index + match.Length;
                while (lastEnd < text.Length && PemBody.Contains(text[lastEnd], StringComparison.Ordinal))
                {
                    lastEnd++;
                }
            }

            yield return (match.Index, lastEnd);
        }
    }

    [GeneratedRegex(@"(?:(?<![A-Za-z0-9_])|(?<=\\[nrtbf])|(?<=\\u002[27])|(?<=/bot))(?:github_pat_[A-Za-z0-9_]{20,}|gh[pousr]_[A-Za-z0-9]{20,}|glpat-[A-Za-z0-9_-]{20,}|sk-[A-Za-z0-9_-]{16,}|(?:sk|rk|pk)_(?:live|test)_[A-Za-z0-9]{10,}|xox[abprs]-[A-Za-z0-9-]{10,}|xapp-[A-Za-z0-9-]{10,}|(?:AKIA|ASIA)[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{35}|eyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}|[0-9]{8,10}:[A-Za-z0-9_-]{35}(?![A-Za-z0-9_-]))", RegexOptions.CultureInvariant)]
    private static partial Regex Known();

    [GeneratedRegex(@"(?:\\*[""']|\\+u002[27])(?:(?<![A-Za-z0-9_.-])|(?<=\\[nrtbf])|(?<=\\u002[27]))[A-Za-z0-9_.-]*?(?:[A-Za-z0-9][_.-](?:key|pass)|(?:api|access|secret|private|client|signing|master|license|session) ?key|token|secret|passw(?:or)?d|pwd|credentials?|auth)(?:\\*[""']|\\+u002[27])\s*:\s*(?:\\*[""']|\\+u002[27])(?<v>[^""'\\\s]{4,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();

    [GeneratedRegex(@"(?:(?<![A-Za-z0-9_.-])|(?<=\\[nrtbf])|(?<=\\u002[27]))[A-Za-z0-9_.-]*?(?:[A-Za-z0-9][_.-](?:key|pass)|(?:api|access|secret|private|client|signing|master|license|session) ?key|token|secret|passw(?:or)?d|pwd|credentials?|auth)\s*=\s*(?:(?<!\\)""(?<v>[^""]{4,300}?)""|(?<!\\)'(?<v>[^']{4,300}?)'|\\+""(?<v>(?:(?!\\+"").){4,300}?)(?=\\+"")|\\+'(?<v>(?:(?!\\+').){4,300}?)(?=\\+')|\\+u0022(?<v>(?:(?!\\+u0022).){4,300}?)(?=\\+u0022)|\\+u0027(?<v>(?:(?!\\+u0027).){4,300}?)(?=\\+u0027))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AssignedQuoted();

    [GeneratedRegex(@"(?:(?<![A-Za-z0-9_.-])|(?<=\\[nrtbf])|(?<=\\u002[27]))[A-Za-z0-9_.-]*?(?:[A-Za-z0-9][_.-](?:key|pass)|(?:api|access|secret|private|client|signing|master|license|session) ?key|token|secret|passw(?:or)?d|pwd|credentials?|auth)\s*=\s*(?<v>[^\s""'\\&;,|<>(){}\[\]`]{4,})(?![(\w])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Assigned();

    [GeneratedRegex(@"(?:(?<![A-Za-z0-9_.-])|(?<=\\[nrtbf])|(?<=\\u002[27]))[A-Za-z0-9_.-]*?(?:[A-Za-z0-9][_.-](?:key|pass)|(?:api|access|secret|private|client|signing|master|license|session) ?key|token|secret|passw(?:or)?d|pwd|credentials?|auth)\s*:\s*(?:(?:\\*[""']|\\+u002[27]))?(?<v>[^\s""'\\,;)}\]]+)(?=(?:,?[ \t]+(?<next>[^\s""'\\,;)}\]]{6,}))?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Colon();

    [GeneratedRegex(@"(?<![A-Za-z0-9_.-])--?[A-Za-z0-9_.-]*?(?:[A-Za-z0-9][_.-](?:key|pass)|(?:api|access|secret|private|client|signing|master|license|session) ?key|token|secret|passw(?:or)?d|pwd|credentials?|auth)\s+(?:(?:\\*[""']|\\+u002[27]))?(?<v>[^\s""'\\]+)(?=(?:,?[ \t]+(?<next>[^\s""'\\]{6,}))?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Flag();

    /// <summary>
    /// <see cref="Colon"/> and <see cref="Flag"/> as they read before they took the word after a value: a value of six
    /// characters or more. Theirs is short and ends where the value does, so it may be the name of the slot inside, which
    /// they then pass over — <c>pwd:</c> in <c>auth: pwd: "Hunter2pass99"</c>, <c>--pwd</c> after <c>--auth</c> — and
    /// these, failing there, read that slot's own value.
    /// </summary>
    [GeneratedRegex(@"(?:(?<![A-Za-z0-9_.-])|(?<=\\[nrtbf])|(?<=\\u002[27]))[A-Za-z0-9_.-]*?(?:[A-Za-z0-9][_.-](?:key|pass)|(?:api|access|secret|private|client|signing|master|license|session) ?key|token|secret|passw(?:or)?d|pwd|credentials?|auth)\s*:\s*(?:(?:\\*[""']|\\+u002[27]))?(?<v>[^\s""'\\,;)}\]]{6,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ColonFirst();

    [GeneratedRegex(@"(?<![A-Za-z0-9_.-])--?[A-Za-z0-9_.-]*?(?:[A-Za-z0-9][_.-](?:key|pass)|(?:api|access|secret|private|client|signing|master|license|session) ?key|token|secret|passw(?:or)?d|pwd|credentials?|auth)\s+(?:(?:\\*[""']|\\+u002[27]))?(?<v>[^\s""'\\]{6,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FlagFirst();

    [GeneratedRegex(@"(?<![A-Za-z0-9_])(?:bearer|basic|token|secret|password|api[_ -]?key)\s+(?<v>[A-Za-z0-9._~+/=-]{12,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Spaced();

    [GeneratedRegex(@"(?<=://)[^\s/:@""'<>]+:(?<v>[^\s/@""'<>]+)(?=@)", RegexOptions.CultureInvariant)]
    private static partial Regex UrlPassword();

    [GeneratedRegex("-----BEGIN (?<kind>[A-Z0-9 ]*PRIVATE KEY)-----", RegexOptions.CultureInvariant)]
    private static partial Regex PemBegin();
}
