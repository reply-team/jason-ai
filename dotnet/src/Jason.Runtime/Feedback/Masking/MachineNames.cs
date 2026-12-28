namespace Jason.Runtime.Feedback.Masking;

/// <summary>
/// What names the machine and the person's account on it: the home directory, the data directory, the harness root, the
/// executable's directory, the account's name, the machine's name and, on Windows, the domain. Each is written out of a
/// text with the mark <c>jason doctor</c> uses for it, so an item and a diagnostic file read alike.
/// </summary>
/// <param name="Home">The home directory.</param>
/// <param name="DataDirectory">The directory the runtime keeps its data in.</param>
/// <param name="HarnessRoot">The harness root, or null where none is known.</param>
/// <param name="InstallDirectory">The executable's directory, or null where none is known.</param>
/// <param name="User">The account's name.</param>
/// <param name="Machine">The machine's name.</param>
/// <param name="Domain">The account's domain, or null where it has none other than the machine.</param>
public sealed record MachineNames(
    string Home,
    string DataDirectory,
    string? HarnessRoot,
    string? InstallDirectory,
    string User,
    string Machine,
    string? Domain)
{
    public const string HomeMark = "~";
    public const string DataMark = "<data>";
    public const string HarnessRootMark = "<harness_root>";
    public const string InstallMark = "<install_dir>";
    public const string UserMark = "<user>";
    public const string MachineMark = "<machine>";
    public const string DomainMark = "<domain>";

    /// <summary>The names of the machine and account this runtime runs as, with the home it was given.</summary>
    public static MachineNames Current(string home, string dataDirectory, string? harnessRoot) =>
        new(
            home,
            dataDirectory,
            harnessRoot,
            AppContext.BaseDirectory,
            Environment.UserName,
            Environment.MachineName,
            OperatingSystem.IsWindows() && !string.Equals(Environment.UserDomainName, Environment.MachineName, StringComparison.OrdinalIgnoreCase)
                ? Environment.UserDomainName
                : null);
}

/// <summary>
/// Finds the machine's names in a text. A directory is found as a path wherever it stands, with either separator and any
/// number of them, since a path that went through JSON has its separators doubled, and only where it ends where a name
/// ends: <c>/home/ada</c> is not the home of <c>/home/adam</c>. Of two directories that begin at one place the longer is
/// taken, so a data directory inside home reads as its own mark, and home's default one, <c>~/.jason</c>, as <c>~</c> and
/// a path. The executable's directory inside home reads as a path in home. A directory is also found as an address writes
/// it, each part percent-encoded, the drive's colon as it is or encoded, and its escapes in either case:
/// <c>file:///C:/Users/Ada%20Quist/</c>, <c>file:///c%3A/Users/Ada%20Quist/</c>; and as either of the ways JSON reaches an
/// item writes it (<see cref="FeedbackMasking.JsonWriters"/>), an escape's digits in either case, a part that begins with
/// one too: <c>C:\\Users\\Zo\u00EB</c>, <c>C:\\Users\\\u00C9mile</c>. The account's name percent-encoded is a name of
/// its own, <c>?user=Ada%20Quist</c>. Paths and names are compared composed, as the text is. A name is found as a whole
/// token in any case and, as a contact's name is, as JSON writes it, the walk reading an escape as the character it stands
/// for: <c>"user":"ZO\u00CB"</c> for an account Zoë. One under three characters, or one that is a word Jason's own output
/// needs, is found only inside a path, so an account called <c>jason</c> does not erase every command.
/// </summary>
internal sealed class MachineNameFinder
{
    private static readonly HashSet<string> KeptAsWords = new("jason claude reply gh git user machine data domain".Split(' '), StringComparer.OrdinalIgnoreCase);

    private readonly List<(string[] Parts, bool Rooted, string Mark, bool Encoded)> _paths = [];
    private readonly TermTrie<string> _names = new(TermBounds.NoLetterOrDigitBefore, TermBounds.NoLetterOrDigitAfter);
    private readonly StringComparison _pathCase = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public MachineNameFinder(MachineNames names)
    {
        var home = Trimmed(names.Home);
        var data = Trimmed(names.DataDirectory);
        var homeDefaultData = home.Length > 0 ? home + "/.jason" : null;
        if (data.Length > 0 && !SamePath(data, homeDefaultData) && !SamePath(data, home))
        {
            AddPath(data, MachineNames.DataMark);
        }

        if (Trimmed(names.HarnessRoot) is { Length: > 0 } root)
        {
            AddPath(root, MachineNames.HarnessRootMark);
        }

        if (Trimmed(names.InstallDirectory) is { Length: > 0 } install && (home.Length == 0 || !Inside(install, home)))
        {
            AddPath(install, MachineNames.InstallMark);
        }

        if (home.Length > 1)
        {
            AddPath(home, MachineNames.HomeMark);
        }

        _paths.Sort((left, right) => right.Parts.Sum(part => part.Length + 1).CompareTo(left.Parts.Sum(part => part.Length + 1)));

        AddName(names.Machine, MachineNames.MachineMark);
        if (names.Machine.Split('.', 2)[0] is var shortName && shortName != names.Machine)
        {
            AddName(shortName, MachineNames.MachineMark);
        }

        var parts = Parts(home);
        foreach (var user in (ReadOnlySpan<string?>)[names.User, parts.Length >= 2 && parts[^2].ToLowerInvariant() is "users" or "home" ? parts[^1] : null])
        {
            AddName(user, MachineNames.UserMark);
            if (!string.IsNullOrEmpty(user))
            {
                foreach (var escaped in new[] { FeedbackMasking.Composed(user), user }.Select(Uri.EscapeDataString).Distinct(StringComparer.Ordinal))
                {
                    AddName(escaped, MachineNames.UserMark);
                }
            }
        }

        if (names.Domain is { } domain)
        {
            AddName(domain, MachineNames.DomainMark);
        }
    }

    /// <summary>Every path, then every name outside a path, as places in the text and the mark each is written as.</summary>
    public IEnumerable<(int Start, int Length, string Mark)> Find(string text)
    {
        var index = 0;
        var segmentStart = 0;
        while (index < text.Length)
        {
            if (MatchPath(text, index) is { } path)
            {
                foreach (var name in _names.Find(text[segmentStart..index]))
                {
                    yield return (segmentStart + name.Start, name.Length, name.Value);
                }

                yield return (index, path.Length, path.Mark);
                index += path.Length;
                segmentStart = index;
                continue;
            }

            index++;
        }

        foreach (var name in _names.Find(text[segmentStart..]))
        {
            yield return (segmentStart + name.Start, name.Length, name.Value);
        }
    }

    private (int Length, string Mark)? MatchPath(string text, int start)
    {
        foreach (var (parts, rooted, mark, encoded) in _paths)
        {
            var at = start;
            var matched = true;
            for (var index = 0; index < parts.Length && matched; index++)
            {
                var separated = at;
                if ((index > 0 || rooted) && !Separators(text, ref at))
                {
                    matched = false;
                    break;
                }

                // JSON writes a part that begins outside ASCII with an escape, \u00C9mile, whose backslash the separators
                // before it took: a part that begins with one takes it back.
                if (parts[index][0] == '\\' && at - separated >= 2 && text[at - 1] == '\\')
                {
                    at--;
                }

                if (at + parts[index].Length > text.Length || !text.AsSpan(at, parts[index].Length).Equals(parts[index], encoded ? StringComparison.OrdinalIgnoreCase : _pathCase))
                {
                    matched = false;
                    break;
                }

                at += parts[index].Length;
            }

            if (matched && (at >= text.Length || !(char.IsLetterOrDigit(text[at]) || text[at] is '_' or '-')))
            {
                return (at - start, mark);
            }
        }

        return null;
    }

    private static bool Separators(string text, ref int at)
    {
        var start = at;
        while (at < text.Length && text[at] is '/' or '\\')
        {
            at++;
        }

        return at > start;
    }

    private void AddPath(string path, string mark)
    {
        var parts = Parts(FeedbackMasking.Composed(path));
        if (parts.Length == 0)
        {
            return;
        }

        var rooted = path[0] is '/' or '\\';
        _paths.Add((parts, rooted, mark, false));

        // Encoded, a part compares in any case: an escape's hexadecimal digits are written either way. A directory the
        // system named decomposed is encoded as it was given too, since an address of it, and JSON of it, keep its bytes.
        var forms = new[] { parts, Parts(path) };
        var spellings = forms
            .Select(form => form.Select(Uri.EscapeDataString).ToArray())
            .SelectMany(encoded => new[] { encoded.Select(part => part.Replace("%3A", ":", StringComparison.Ordinal)).ToArray(), encoded })
            .Concat(forms.SelectMany(form => FeedbackMasking.JsonWriters.Select(write => form.Select(write).ToArray())));
        foreach (var spelling in spellings.DistinctBy(spelling => string.Join('/', spelling)))
        {
            if (!spelling.SequenceEqual(parts, StringComparer.Ordinal))
            {
                _paths.Add((spelling, rooted, mark, true));
            }
        }
    }

    private void AddName(string? name, string mark)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length < 3 || KeptAsWords.Contains(name))
        {
            return;
        }

        var composed = FeedbackMasking.Composed(name);
        _names.AddAnyCase(composed, mark);

        // A text is composed before it is read, but not what its escapes stand for: a name the system gave decomposed is
        // found as JSON writes it, zoe\u0308, by its own spelling.
        if (composed != name)
        {
            _names.AddAnyCase(name, mark);
        }
    }

    private bool SamePath(string path, string? other) =>
        other is not null && Parts(path).SequenceEqual(Parts(other), _pathCase == StringComparison.Ordinal ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);

    private bool Inside(string path, string folder)
    {
        var inner = Parts(path);
        var outer = Parts(folder);
        return inner.Length > outer.Length && inner.Take(outer.Length).SequenceEqual(outer, _pathCase == StringComparison.Ordinal ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
    }

    private static string Trimmed(string? path) => (path ?? string.Empty).TrimEnd('/', '\\');

    private static string[] Parts(string path) => path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
}
