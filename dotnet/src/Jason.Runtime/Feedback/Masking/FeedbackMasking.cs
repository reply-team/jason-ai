using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jason.Contracts.Plugins;

namespace Jason.Runtime.Feedback.Masking;

/// <summary>One of Jason's contacts as the masking reads it: the name, the company and every way to reach them.</summary>
public sealed record MaskedContact(string? FirstName, string? LastName, string? Company, IReadOnlyList<MaskedChannel> Channels);

/// <summary>A way to reach a contact: the channel's name and its value.</summary>
public sealed record MaskedChannel(string Channel, string Value);

/// <summary>What masking took out of a text, by kind.</summary>
public enum MaskKind
{
    /// <summary>A name or a directory of the machine or the account Jason runs as.</summary>
    Machine,

    /// <summary>A contact's name or a way to reach them.</summary>
    Contact,

    /// <summary>A contact's company, or a word of its name.</summary>
    Company,

    /// <summary>An email address of anybody else.</summary>
    Email,

    /// <summary>A phone number of anybody else.</summary>
    Phone,

    /// <summary>A LinkedIn address of anybody else.</summary>
    LinkedIn,

    /// <summary>A key, a token, a password or a private key.</summary>
    Secret,
}

/// <summary>
/// The masking of a feedback item, in the runtime, over whatever text arrives: the machine's names, Jason's contacts,
/// anybody else's ways to be reached, and secrets. Jason's own ids, error codes, commands and versions are kept, since the
/// team needs them to reproduce a problem, unless one holds a value the installation keeps secret or stands in a secret's
/// place, where <see cref="SecretShapes"/> takes it.
/// </summary>
/// <remarks>
/// <para>
/// <b>In order.</b> Secrets first: the values the installation holds for its plugins, under <c>Plugins:Config</c> and in the
/// variables granted to them, wherever they stand, found with the secrets by their shape or name in the same text, so a
/// longer secret that holds such a value is taken whole; then the secrets by their shape or name, so the password of
/// <c>user:password@host</c> is not read as an address, and a user named like the account does not hide the password after
/// it; a secret that overlaps a name or a directory of the machine takes it whole, so no part of the account's name is left
/// beside it. Email addresses and LinkedIn addresses next, each whole by an address's mark, and a name or a directory of the
/// machine that an address holds or crosses goes into that mark whole, as it goes into a secret's: a name's mark inside an
/// address would cut it and the rest of the address would be sent, and an address's mark that stopped inside a name
/// would send the rest of the name. An email address grows the same way over a contact's name, company or other value, a
/// contact's number and anybody's number that it cuts into, since the walk back from its at sign crosses an apostrophe,
/// an ampersand and a backtick. A contact's name, company or other way to be reached that holds or crosses a name or a
/// directory of the machine goes the same way, whole by the contact's or the company's mark. The machine's names then, so a
/// home directory reads <c>~</c> even where a contact shares the account's name, unless the home holds an address or runs
/// into a contact's name; then contacts' numbers by their digits, each grown as an address is, so a number or a handle
/// that a contact's number is read from inside goes into its mark whole; other numbers by shape, and last the contacts'
/// names and companies and any other way to reach them. What one step wrote is never read by the next: a mark is not text.
/// </para>
/// <para>
/// <b>Contacts.</b> A contact's name — first, last and both — becomes <c>Contact-N</c>, their company <c>Company-N</c>, an
/// address or a number of theirs <c>[Contact-N email]</c>, <c>[Contact-N phone]</c> or <c>[Contact-N linkedin]</c>,
/// numbered within one item in the order met, so the same person reads the same throughout it. A name is found in any case
/// and across a line break, as a whole word: digits and underscores separate words, a letter does not. A name alone that is
/// also an everyday word — Grant, Will, Long — or of two letters — To, An, HP — is found only as the contact list spells it
/// and capitalised, so "grant access" and "how to" stay. Each word of a company's name of three letters or more is found
/// on its own too, unless it only says what kind of company it is, and only so spelled: <c>jason campaign list</c> stays
/// beside a contact at Campaign Monitor. A name of several words is found in any case, a company's whole name among them;
/// a company of one word is a name alone, and so is a company's one part beside parts that give only its legal form —
/// Google of Google LLC, Stripe of Stripe, Inc., Coca-Cola of Coca-Cola Ltd, a part being what stands between spaces and
/// commas. A word that says what kind of company it is still counts as a part of the name, so <c>acme</c> stays beside a
/// contact at Acme Labs, and is never that one part, so <c>the group said</c> stays beside a contact at Group Inc. The
/// words Jason, Claude and Reply, however capitalised, are never found alone,
/// since an item is about them: a contact Jason Pike is found as Jason Pike or Pike, and a company called Reply not at all.
/// A name, a company's whole name among them, that has a word of three letters or more is found in any case and with or
/// without accents, the name and the text folded alike by <see cref="LetterFold"/>, so either may hold them:
/// <c>Jose Garcia</c> and José García, <c>LUKASZ</c> and Łukasz, <c>Strauss</c> and Strauß are one name; a name whose
/// every word is under three letters, only with the accents it is listed with. It is also found, in the cases it is found
/// in, as JSON writes it, the walk reading an escape as the letter it stands for: <c>In\u00e9s</c> for Inés, and
/// <c>Jos\u00E9</c> for a contact listed as Jose; with any of an apostrophe's spellings, <c>O’Brien</c> for O'Brien; and
/// decomposed, as a file listing writes it, since a text is compared composed. A word of a company's name alone is
/// found as JSON writes it and decomposed, but only with its own accents. A name that is an everyday word or Jason,
/// Claude or Reply only without its accents, Saïd or Jasón, is found only with them, and an everyday word's plain
/// spelling only as the everyday word is: beside a contact Saïd, <c>Said</c> is the name and <c>said</c> a word.
/// A name in a script written without spaces — Chinese, Japanese, Korean — is also found joined, family name first or
/// last, wherever it stands, since the words around it touch it. A name spelled otherwise — inflected, misspelled, glued
/// into a file's name — is not found: no list holds every spelling.
/// </para>
/// <para>
/// <b>The check.</b> <see cref="StillFound"/> reads a masked text again with the same finders, leaving out only the marks
/// that masking wrote, and says what it finds: it is the preview's, and a preview gives no mark while anything is.
/// </para>
/// </remarks>
public sealed partial class FeedbackMasking
{
    private static readonly HashSet<string> EverydayWords = new(
        ("will mark grant long young rose may june april august bill frank hope joy art gene sky summer winter dawn faith "
            + "grace rich said page case park lane king little white black brown green gray grey hall wood ward bell cook "
            + "hunt new best love chase hunter cash jay ray sun star stone fox rob sue pat don ben max joe hill field pearl "
            + "amber sage miles dean wade heath glen bird pine can more free great fair frost")
            .Split(' '),
        StringComparer.Ordinal);

    /// <summary>The names a feedback item is about, Jason's, the agent's and the provider's: never a term alone.</summary>
    private static readonly HashSet<string> ProductNames = new("jason claude reply".Split(' '), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The legal forms that are kind words too, never found alone. The rarer ones are not, since one may be a company's
    /// own word, found alone as any word of a company is: SAS of SAS Institute.
    /// </summary>
    private static readonly string[] KindLegalForms = "inc llc ltd corp corporation company gmbh plc limited".Split(' ');

    /// <summary>The words of a company's name that give only its legal form, compared without their dots (L.L.C., S.A.).</summary>
    private static readonly HashSet<string> LegalForms = new(
        KindLegalForms.Concat("co llp lp ag sa pty bv nv srl sarl sas spa oy ab aps kk pte".Split(' ')),
        StringComparer.Ordinal);

    /// <summary>The words of a company's name that only say what kind of company it is, never found alone.</summary>
    private static readonly HashSet<string> CompanyKindWords = new(
        ("the and for group holdings partners solutions services labs global international digital media agency consulting "
            + "technologies technology tech systems software studio studios capital ventures management marketing sales "
            + "growth consultants associates enterprises")
            .Split(' ')
            .Concat(KindLegalForms),
        StringComparer.Ordinal);

    /// <summary>An apostrophe as a keyboard, a word processor, a phone and a linguist type it.</summary>
    private static readonly char[] Apostrophes = ['\'', '\u2019', '\u2018', '\u02BC'];

    private static readonly JavaScriptEncoder JsonEscapes = JavaScriptEncoder.Default;

    private static readonly JsonSerializerOptions RelaxedJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The ways JSON writes a text that reaches an item: as the runtime's output escapes it, everything outside ASCII and
    /// the characters HTML minds, <c>'</c> and <c>+</c> among them; and with only what JSON requires and everything above
    /// <c>~</c> escaped, as <c>jason logs</c> writes it. The two write an escape's digits in either case. The machine's
    /// directories are found in each; a name is found in both because the walk reads an escape as the character it stands
    /// for (<see cref="TermTrie{T}"/>).
    /// </summary>
    internal static readonly Func<string, string>[] JsonWriters = [JsonEscapes.Encode, AsciiEscaped];

    private readonly MachineNameFinder _machine;

    /// <summary>
    /// The installation's own secret values, found exactly, as written and as JSON writes them, wherever they stand. The walk
    /// reads no escape here, since a value's own backslash is a character of it.
    /// </summary>
    private readonly TermTrie<Mark> _secrets = new(TermBounds.Anywhere, TermBounds.Anywhere, readsEscapes: false);
    private readonly TermTrie<Mark> _terms = new(TermBounds.NoLetterBefore, TermBounds.NoLetterAfter);

    /// <summary>Names in a script written without spaces, joined, found wherever they stand: the next word touches them.</summary>
    private readonly TermTrie<Mark> _joined = new(TermBounds.Anywhere, TermBounds.Anywhere);
    private readonly Dictionary<string, int> _emails = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _linkedIns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _phones = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _phoneTails = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(string Digits, int Contact)>> _phoneEnds = new(StringComparer.Ordinal);

    /// <summary>
    /// The fewest digits a number written nationally has once its trunk 0 is dropped: Singapore's and Denmark's eight.
    /// Fewer would take a year, a short id or a time for a contact's number.
    /// </summary>
    private const int NationalDigits = 8;

    /// <param name="machine">The machine's and the account's names and directories.</param>
    /// <param name="contacts">Every contact the installation holds.</param>
    /// <param name="secrets">
    /// The secret values the installation holds for its plugins, found composed and as given; one shorter than <see cref="Redactor.MinimumSecretLength"/>
    /// would match ordinary text, so it masks nothing, as it redacts nothing.
    /// </param>
    public FeedbackMasking(MachineNames machine, IReadOnlyList<MaskedContact> contacts, IEnumerable<string?>? secrets = null)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(contacts);

        _machine = new MachineNameFinder(machine);
        var secret = Mark.Fixed(MaskKind.Secret, SecretShapes.Mark);
        foreach (var value in secrets ?? [])
        {
            if (!string.IsNullOrWhiteSpace(value) && value.Length >= Redactor.MinimumSecretLength)
            {
                foreach (var spelling in new[] { Composed(value), value }.SelectMany(SecretSpellings).Distinct(StringComparer.Ordinal))
                {
                    _secrets.AddAsSpelled(spelling, secret);
                }
            }
        }

        var companies = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var contact = 0; contact < contacts.Count; contact++)
        {
            var person = new Mark(MaskKind.Contact, contact, null);
            var first = Squash(contacts[contact].FirstName);
            var last = Squash(contacts[contact].LastName);
            var whole = first.Length == 0 || last.Length == 0 ? first + last : first + " " + last;
            if (first.Length > 0 && last.Length > 0 && WrittenWithoutSpaces().IsMatch(first) && WrittenWithoutSpaces().IsMatch(last))
            {
                _joined.AddAnyCase(last + first, person);
                _joined.AddAnyCase(first + last, person);
            }

            foreach (var name in (ReadOnlySpan<string>)[whole, first, last])
            {
                if (name.Length >= 2)
                {
                    foreach (var spelling in Spellings(name))
                    {
                        AddTerm(spelling, person, AsSpelled(spelling));
                    }
                }
            }

            var company = Squash(contacts[contact].Company);
            if (company.Length >= 2)
            {
                var key = company.ToLowerInvariant();
                if (!companies.TryGetValue(key, out var number))
                {
                    number = companies.Count;
                    companies.Add(key, number);
                }

                var term = new Mark(MaskKind.Company, number, null);
                foreach (var spelling in Spellings(company))
                {
                    AddTerm(spelling, term, AsSpelled(spelling));
                }

                // Beside a legal form a company's parts are what stands between spaces and commas, so Coca-Cola of
                // Coca-Cola Ltd is one; the & of McKinsey & Company, with no letter or digit, is none.
                var parts = company.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
                    .Select(part => part.TrimEnd('.'))
                    .Where(part => part.Any(char.IsLetterOrDigit))
                    .ToList();
                var named = parts.Where(part => !LegalForms.Contains(part.Replace(".", string.Empty).ToLowerInvariant())).ToList();
                var alone = parts.Count > 1 && named is [var only] && only.Length >= 2 && !CompanyKindWords.Contains(only.ToLowerInvariant())
                    ? only
                    : null;
                if (alone is not null)
                {
                    // The company's one part beside its legal form, Google of Google LLC, is its whole name.
                    foreach (var spelling in Spellings(alone))
                    {
                        AddTerm(spelling, term, AsSpelled(spelling));
                    }
                }

                foreach (var word in Word().Matches(company).Select(found => found.Value))
                {
                    if (word == alone || word.Length < 3 || word.Length == company.Length)
                    {
                        continue;
                    }

                    // A word alone is every such word a text holds, a command of Jason's among them (campaign for Campaign
                    // Monitor), so it is found only as written here; the whole name above is found in any case.
                    if (!CompanyKindWords.Contains(word.ToLowerInvariant()))
                    {
                        AddTerm(word, term, asSpelled: true);
                    }
                }
            }

            foreach (var channel in contacts[contact].Channels)
            {
                AddChannel(contact, channel.Channel, channel.Value?.Trim() ?? string.Empty);
            }
        }
    }

    /// <summary>
    /// A copy of the text with everything this masking finds replaced by its mark, numbering contacts and companies within
    /// <paramref name="scope"/>, which also counts what was masked and remembers the marks written.
    /// </summary>
    public string Mask(string text, MaskingScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        var pieces = new Pieces(Composed(text));
        if (!_secrets.IsEmpty)
        {
            pieces.Replace(piece => Secrets(piece, _secrets.Find(piece).Select(found => (found.Start, found.Start + found.Length)).Concat(SecretShapes.Spans(piece))));
        }

        pieces.Replace(piece => Secrets(piece, SecretShapes.Spans(piece)));
        pieces.Replace(piece => OverMachineNames(piece, ContactShapes.Emails(piece).Select(span => (span.Start, span.End, EmailMark(piece[span.Start..span.End]))), Values));
        pieces.Replace(piece => OverMachineNames(piece, LinkedIns(piece)));
        pieces.Replace(ContactsOverMachineNames);
        pieces.Replace(piece => _machine.Find(piece).Select(found => (found.Start, found.Length, Mark.Fixed(MaskKind.Machine, found.Mark))));
        pieces.Replace(piece => OverMachineNames(piece, ContactPhones(piece).Select(found => (found.Item1, found.Item1 + found.Item2, found.Item3)), Values));
        pieces.Replace(piece => ContactShapes.Phone().Matches(piece).Select(match => (match.Index, match.Length, Mark.Fixed(MaskKind.Phone, "[phone]"))));
        pieces.Replace(piece => ContactShapes.PlainPhone().Matches(piece).Select(match => (match.Index, match.Length, Mark.Fixed(MaskKind.Phone, "[phone]"))));
        if (!_joined.IsEmpty)
        {
            pieces.Replace(piece => _joined.Find(piece).Select(found => (found.Start, found.Length, found.Value)));
        }

        if (!_terms.IsEmpty)
        {
            pieces.Replace(piece => _terms.Find(piece).Select(found => (found.Start, found.Length, found.Value)));
        }

        return pieces.Render(scope);
    }

    /// <summary>
    /// What this masking would still take out of a text it already masked, by kind: the marks the scope wrote are left out
    /// first, and nothing else is. A contact's or a company's name leaves a space, so another contact's name it cut in two
    /// is read across it; every other mark leaves a <c>[</c>, which no secret finder takes as a value's start, so what
    /// follows a mark is not read as the value of a secret's name before it. Empty when the text may be sent.
    /// </summary>
    public IReadOnlyDictionary<MaskKind, int> StillFound(string text, IReadOnlySet<string> written) => StillFound([text], written);

    /// <summary><see cref="StillFound(string, IReadOnlySet{string})"/> over each of several texts, added up by kind.</summary>
    public IReadOnlyDictionary<MaskKind, int> StillFound(IEnumerable<string?> texts, IReadOnlySet<string> written)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(written);
        var check = new MaskingScope();
        foreach (var text in texts)
        {
            Mask(Label().Replace(text ?? string.Empty, match => !written.Contains(match.Value) ? match.Value : match.Groups["name"].Success ? " " : "["), check);
        }

        return check.Counts;
    }

    /// <summary>
    /// The secrets in a piece, each grown over a name or a directory of the machine it overlaps, so a value that stops at
    /// a space inside the home's path takes the whole path rather than leave the rest of the account's name after it.
    /// </summary>
    private IEnumerable<(int, int, Mark)> Secrets(string piece, IEnumerable<(int Start, int End)> spans) =>
        OverMachineNames(piece, spans.Select(span => (span.Start, span.End, Mark.Fixed(MaskKind.Secret, SecretShapes.Mark))));

    /// <summary>
    /// What a step found in a piece, each span grown over every name or directory of the machine it overlaps, and over
    /// every value it overlaps of those given, again until it overlaps none it does not hold, and the spans that then
    /// overlap or touch made one, written as the first one's mark. A name that crosses a span's edge goes into its mark
    /// whole, since the rest of it, left beside the mark, is no longer the name the machine's step finds.
    /// </summary>
    private IEnumerable<(int, int, Mark)> OverMachineNames(string piece, IEnumerable<(int Start, int End, Mark Mark)> spans, Func<string, IEnumerable<(int Start, int End)>>? values = null)
    {
        var found = spans.OrderBy(span => span.Start).ToList();
        if (found.Count == 0)
        {
            return [];
        }

        var names = _machine.Find(piece).Select(name => (Start: name.Start, End: name.Start + name.Length)).Concat(values?.Invoke(piece) ?? []).ToList();
        var grown = new List<(int Start, int End, Mark Mark)>();
        foreach (var (start, end, mark) in found)
        {
            var (from, to) = (start, end);
            for (var grew = true; grew;)
            {
                grew = false;
                foreach (var name in names)
                {
                    if (name.Start < to && name.End > from && (name.Start < from || name.End > to))
                    {
                        (from, to) = (Math.Min(from, name.Start), Math.Max(to, name.End));
                        grew = true;
                    }
                }
            }

            if (grown.Count > 0 && from <= grown[^1].End)
            {
                grown[^1] = (grown[^1].Start, Math.Max(grown[^1].End, to), grown[^1].Mark);
            }
            else
            {
                grown.Add((from, to, mark));
            }
        }

        return grown.Select(span => (span.Start, span.End - span.Start, span.Mark));
    }

    /// <summary>
    /// Where a contact's name, company or other value, a contact's number or anybody's number stands in a piece, as the
    /// steps after the addresses find it, for an address or a contact's number to grow over: the walk back from an at
    /// sign crosses an apostrophe, an ampersand and a backtick, so it may take the end of one written right before the
    /// address, and a run of digits joins two values a slash, a dash or a space parts, so a contact's number may be read
    /// from a digit inside the one before it.
    /// </summary>
    private IEnumerable<(int Start, int End)> Values(string piece) =>
        _terms.Find(piece).Select(found => (found.Start, found.Start + found.Length))
            .Concat(ContactPhones(piece).Select(found => (found.Item1, found.Item1 + found.Item2)))
            .Concat(ContactShapes.Phone().Matches(piece).Concat(ContactShapes.PlainPhone().Matches(piece)).Select(match => (match.Index, match.Index + match.Length)));

    /// <summary>
    /// A contact's name, company or other way to be reached, as the contacts' terms find it, that a name or a directory
    /// of the machine lies in or crosses the edge of, each grown over it as an address is, and over every term it
    /// overlaps of those the last step would find between the machine's names, looked for before the numbers: a longer
    /// name that begins inside it would otherwise be cut, and the rest of it sent. So two people, or a person and a
    /// company, whose names or ways to be reached overlap in the text read as the first one's mark where the machine's
    /// name is in the first. Those the machine's names hold whole, and those no name overlaps, are left to the steps
    /// that took them before: the machine's names, and the contacts' terms last.
    /// </summary>
    private IEnumerable<(int, int, Mark)> ContactsOverMachineNames(string piece)
    {
        if (_terms.IsEmpty)
        {
            return [];
        }

        var names = _machine.Find(piece).Select(name => (Start: name.Start, End: name.Start + name.Length)).ToList();
        if (names.Count == 0)
        {
            return [];
        }

        var kept = _terms.Find(piece)
            .Select(found => (Start: found.Start, End: found.Start + found.Length, Mark: found.Value))
            .Where(span => names.Any(name => name.Start < span.End && name.End > span.Start)
                && !names.Any(name => name.Start <= span.Start && name.End >= span.End))
            .ToList();
        if (kept.Count == 0)
        {
            return [];
        }

        var between = new List<(int Start, int End, Mark Mark)>();
        var from = 0;
        foreach (var name in names.OrderBy(name => name.Start).Append((Start: piece.Length, End: piece.Length)))
        {
            if (name.Start > from)
            {
                var start = from;
                between.AddRange(_terms.Find(piece[start..name.Start]).Select(found => (start + found.Start, start + found.Start + found.Length, found.Value)));
            }

            from = Math.Max(from, name.End);
        }

        return OverMachineNames(piece, kept.Concat(between.Where(term => kept.Any(span => term.Start < span.End && term.End > span.Start))));
    }

    private Mark EmailMark(string address) =>
        _emails.TryGetValue(ContactShapes.OneSpelling(address), out var contact) ? new Mark(MaskKind.Contact, contact, "email") : Mark.Fixed(MaskKind.Email, "[email]");

    private IEnumerable<(int Start, int End, Mark Mark)> LinkedIns(string piece)
    {
        foreach (Match match in ContactShapes.LinkedIn().Matches(piece))
        {
            var (core, _) = ContactShapes.SplitTail(match.Value);
            var mark = _linkedIns.TryGetValue(ContactShapes.LinkedInKey(core), out var contact)
                ? new Mark(MaskKind.Contact, contact, "linkedin")
                : Mark.Fixed(MaskKind.LinkedIn, "[linkedin]");
            yield return (match.Index, match.Index + core.Length, mark);
        }
    }

    /// <summary>
    /// Each contact's number in a run of digits, found by its digits however it is spelled, a digit of another script read
    /// as its value (<see cref="ContactShapes.PhoneRun"/>): every stretch of seven to fifteen digits is tried from each digit
    /// in turn, so a run that holds two numbers gives both, and a number of ten digits or more is also known by its last
    /// ten, so the national and the international spelling are one number. A stretch that is whole groups of the run — it
    /// starts and ends where a separator or the run's end parts the digits — is also a contact's number written nationally
    /// where, with a leading 0 dropped, it has eight digits or more and the contact's number ends with it, or it ends with
    /// the contact's: <c>0412 345 678</c> for <c>+61 412 345 678</c>, and the other way round.
    /// </summary>
    private IEnumerable<(int, int, Mark)> ContactPhones(string piece)
    {
        if (_phones.Count == 0)
        {
            yield break;
        }

        foreach (Match run in ContactShapes.PhoneRun().Matches(piece))
        {
            var positions = new List<int>();
            for (var index = 0; index < run.Length; index++)
            {
                if (char.IsDigit(run.Value[index]))
                {
                    positions.Add(index);
                }
            }

            var first = 0;
            while (first < positions.Count)
            {
                var digits = new StringBuilder();
                (int Last, int Contact)? hit = null;
                for (var last = first; last < Math.Min(first + 15, positions.Count); last++)
                {
                    digits.Append(ContactShapes.AsciiDigit(run.Value[positions[last]]));
                    if (digits.Length < 7)
                    {
                        continue;
                    }

                    var wholeGroups = (first == 0 || positions[first - 1] != positions[first] - 1)
                        && (last == positions.Count - 1 || positions[last + 1] != positions[last] + 1);
                    if ((PhoneOwner(digits.ToString()) ?? (wholeGroups ? NationalOwner(digits.ToString()) : null)) is { } owner)
                    {
                        hit = (last, owner);
                        break;
                    }
                }

                if (hit is not { } found)
                {
                    first++;
                    continue;
                }

                var start = first == 0 ? 0 : positions[first];
                yield return (run.Index + start, positions[found.Last] + 1 - start, new Mark(MaskKind.Contact, found.Contact, "phone"));
                first = found.Last + 1;
            }
        }
    }

    private int? PhoneOwner(string digits)
    {
        if (_phones.TryGetValue(digits, out var contact))
        {
            return contact;
        }

        return digits.Length >= 10 && _phoneTails.TryGetValue(digits[^10..], out var tail) ? tail : null;
    }

    private int? NationalOwner(string digits)
    {
        var national = Trunkless(digits);
        if (national.Length < NationalDigits || !_phoneEnds.TryGetValue(national[^NationalDigits..], out var numbers))
        {
            return null;
        }

        foreach (var (number, contact) in numbers)
        {
            if (number.EndsWith(national, StringComparison.Ordinal) || national.EndsWith(number, StringComparison.Ordinal))
            {
                return contact;
            }
        }

        return null;
    }

    /// <summary>The digits without the one 0 a national number begins with, its trunk prefix.</summary>
    private static string Trunkless(string digits) => digits.StartsWith('0') ? digits[1..] : digits;

    private void AddChannel(int contact, string channel, string value)
    {
        if (value.Length == 0)
        {
            return;
        }

        if (ContactShapes.IsEmail(value))
        {
            _emails.TryAdd(ContactShapes.OneSpelling(value), contact);
        }
        else if (ContactShapes.WholeLinkedIn().IsMatch(value))
        {
            _linkedIns.TryAdd(ContactShapes.LinkedInKey(value), contact);
        }
        else if (ContactShapes.WholePhone().IsMatch(value) && ContactShapes.Digits(value) is { Length: >= 7 } digits)
        {
            _phones.TryAdd(digits, contact);
            if (digits.Length >= 10)
            {
                _phoneTails.TryAdd(digits[^10..], contact);
            }

            if (Trunkless(digits) is { Length: >= NationalDigits } national)
            {
                if (!_phoneEnds.TryGetValue(national[^NationalDigits..], out var numbers))
                {
                    _phoneEnds.Add(national[^NationalDigits..], numbers = []);
                }

                numbers.Add((national, contact));
            }
        }
        else if (JsonEscape.Unescaped(value).Length >= 4)
        {
            var name = string.IsNullOrWhiteSpace(channel) ? "channel" : channel.Trim();
            AddTerm(Squash(value), new Mark(MaskKind.Contact, contact, name), asSpelled: false);
        }
    }

    /// <summary>
    /// Whether a name alone is found only as the contact list spells it and capitalised: an everyday word, Grant or Will,
    /// and a name of two letters, To or HP, which is every "to" and "hp" a text holds. A name of several words is found in
    /// any case.
    /// </summary>
    private static bool AsSpelled(string name) =>
        !name.Contains(' ', StringComparison.Ordinal) && (name.Length == 2 || EverydayWords.Contains(name.ToLowerInvariant()));

    /// <param name="text">The term.</param>
    /// <param name="term">What it is written as.</param>
    /// <param name="asSpelled">
    /// Whether it is found only as spelled here and capitalised, as a sentence's first word or a title writes it, in each
    /// of its spellings; otherwise in any case, and with or without accents where a word of it has three letters or more
    /// and it is no everyday word or Jason, Claude or Reply once folded.
    /// </param>
    private void AddTerm(string text, Mark term, bool asSpelled)
    {
        if (ProductNames.Contains(text))
        {
            return;
        }

        // A name that is an everyday word or Jason, Claude or Reply only once folded, Saïd or Jasón, is found with its
        // accents and not folded, which would make it every "said" or every Jason; an everyday word's plain spelling,
        // Said, is found as that word is, as spelled and capitalised.
        var fold = LetterFold.Fold(text);
        var foldsToWord = !asSpelled && !text.Contains(' ', StringComparison.Ordinal) && (EverydayWords.Contains(fold) || ProductNames.Contains(fold));
        if (foldsToWord && EverydayWords.Contains(fold))
        {
            AddTerm(LetterFold.Plain(text), term, asSpelled: true);
        }

        // A name whose every word is under three letters keeps its accents: Tô folded is every "to", and Tô Ân every
        // "to an".
        var folded = !asSpelled && !foldsToWord && text.Split(' ').Any(word => word.Length >= 3);

        string[] spellings = asSpelled
            ? [.. new[] { text, char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant() }.Distinct(StringComparer.Ordinal)]
            : [text];
        foreach (var spelling in spellings)
        {
            Add(spelling);
        }

        // JSON writes a quote and a backslash as \" and \\, which the walk reads as they stand; every other character it
        // escapes, \u and four digits, the walk reads as the character.
        if (text.AsSpan().IndexOfAny('"', '\\') >= 0)
        {
            foreach (var spelling in spellings)
            {
                Add(spelling.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal));
            }
        }

        void Add(string spelling)
        {
            if (asSpelled)
            {
                _terms.AddAsSpelled(spelling, term);
            }
            else if (folded)
            {
                _terms.AddFolded(spelling, term);
            }
            else
            {
                _terms.AddAnyCase(spelling, term);
            }
        }
    }

    /// <summary>A text as JSON writes it with only what JSON requires and everything outside ASCII escaped.</summary>
    private static string AsciiEscaped(string text)
    {
        var written = JsonSerializer.Serialize(text, RelaxedJson);
        var builder = new StringBuilder(written.Length);
        foreach (var character in written.AsSpan(1, written.Length - 2))
        {
            if (character > 0x7E)
            {
                builder.Append(@"\u").Append(((int)character).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>A name as the contact list spells it and with each of an apostrophe's spellings, <c>O’Brien</c> for <c>O'Brien</c>.</summary>
    private static IEnumerable<string> Spellings(string name) =>
        name.IndexOfAny(Apostrophes) < 0
            ? [name]
            : Apostrophes.Select(apostrophe => string.Concat(name.Select(character => Apostrophes.Contains(character) ? apostrophe : character))).Distinct(StringComparer.Ordinal);

    /// <summary>A secret value as it is and as JSON writes it, escaped as the runtime writes it and with only what JSON requires.</summary>
    private static IEnumerable<string> SecretSpellings(string value)
    {
        string[] spellings;
        try
        {
            spellings = [value, JsonEncodedText.Encode(value).ToString(), JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString()];
        }
        catch (ArgumentException)
        {
            // A value that is no valid UTF-16 has no JSON spelling.
            spellings = [value];
        }

        return spellings.Distinct(StringComparer.Ordinal);
    }

    /// <summary>
    /// A listed value as the walk reads a text, each escape the character it stands for, so a name a JSON export left in
    /// the list as <c>M\u00FCller</c> is the name every rule here judges; trimmed, with every run of white space one
    /// space, so <c>Mateo\nRuiz</c> is the name <c>Mateo Ruiz</c>; and composed as a text is before it is masked.
    /// </summary>
    private static string Squash(string? text) =>
        Composed(string.Join(' ', JsonEscape.Unescaped(text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    /// <summary>
    /// The text in its composed form, so a name a file listing wrote decomposed, an <c>e</c> and its accent apart, is the
    /// name the contact list holds; a text no normal form can hold, a lone surrogate in it, as it is. What a text is compared
    /// with — names, the machine's paths, secret values — is composed too.
    /// </summary>
    internal static string Composed(string text)
    {
        try
        {
            return text.IsNormalized(NormalizationForm.FormC) ? text : text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    /// <summary>A name in a script that is written without spaces between words: Chinese, Japanese, Korean.</summary>
    [GeneratedRegex(@"\A[\p{IsCJKUnifiedIdeographs}\p{IsCJKUnifiedIdeographsExtensionA}\p{IsCJKCompatibilityIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}\p{IsHangulJamo}\p{IsHangulCompatibilityJamo}]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex WrittenWithoutSpaces();

    /// <summary>A word of a company's name: letters and digits, never an underscore.</summary>
    [GeneratedRegex(@"[^\W_]+", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    /// <summary>
    /// The shape of every mark this masking writes: for contacts, companies and anybody else, and the machine's marks of
    /// <see cref="MachineNames"/>, whose words — <c>root</c> in <c>&lt;harness_root&gt;</c> — an account may be named. A
    /// contact's or a company's name alone, <c>Contact-N</c> or <c>Company-N</c>, is the group <c>name</c>.
    /// </summary>
    [GeneratedRegex(@"\[(?:Contact|Company)-[0-9]+[^\]\n]*\]|(?<name>(?:Contact|Company)-[0-9]+)|\[(?:email|linkedin|phone|secret)\]|<(?:data|harness_root|install_dir|user|machine|domain)>|~", RegexOptions.CultureInvariant)]
    private static partial Regex Label();

    /// <summary>
    /// What found text is written as: a fixed mark, or a contact's or a company's, numbered only when the text is put
    /// together, in reading order. <see cref="Number"/> is the contact's or company's place in what this masking was given,
    /// and <see cref="Channel"/> the way to reach a contact that was found, or null for their name.
    /// </summary>
    private sealed record Mark(MaskKind Kind, int Number, string? Channel, string? Text = null)
    {
        public static Mark Fixed(MaskKind kind, string text) => new(kind, -1, null, text);

        public string Render(MaskingScope scope) =>
            Text is not null ? scope.Count(Kind, Text)
            : Kind == MaskKind.Company ? scope.Count(Kind, scope.CompanyLabel(Number))
            : Channel is not null ? scope.Count(Kind, $"[{scope.ContactLabel(Number)} {Channel}]")
            : scope.Count(Kind, scope.ContactLabel(Number));
    }

    /// <summary>
    /// A text as pieces, each either still text or a mark one step found. A step reads only the text pieces, so no mark is
    /// read again and no step sees across one.
    /// </summary>
    private sealed class Pieces(string text)
    {
        private List<(string Text, Mark? Mark)> _pieces = [(text, null)];

        public void Replace(Func<string, IEnumerable<(int Start, int Length, Mark Mark)>> find)
        {
            var next = new List<(string Text, Mark? Mark)>(_pieces.Count);
            foreach (var piece in _pieces)
            {
                if (piece.Mark is not null)
                {
                    next.Add(piece);
                    continue;
                }

                var at = 0;
                foreach (var (start, length, mark) in find(piece.Text).OrderBy(found => found.Start).ToList())
                {
                    if (start < at || length <= 0)
                    {
                        continue;
                    }

                    if (start > at)
                    {
                        next.Add((piece.Text[at..start], null));
                    }

                    next.Add((piece.Text.Substring(start, length), mark));
                    at = start + length;
                }

                if (at < piece.Text.Length)
                {
                    next.Add((piece.Text[at..], null));
                }
            }

            _pieces = next;
        }

        /// <summary>The text with each mark in its place, numbered and counted in reading order.</summary>
        public string Render(MaskingScope scope) => string.Concat(_pieces.Select(piece => piece.Mark?.Render(scope) ?? piece.Text));
    }
}

/// <summary>
/// One item's masking: the numbers given to contacts and companies in the order met, so the same person reads the same
/// throughout the item's title, text and quote; how much was masked of each kind; and every mark written, which is what
/// the preview's check leaves out.
/// </summary>
public sealed class MaskingScope
{
    private readonly Dictionary<int, int> _contacts = [];
    private readonly Dictionary<int, int> _companies = [];
    private readonly Dictionary<MaskKind, int> _counts = [];
    private readonly HashSet<string> _written = new(StringComparer.Ordinal);

    /// <summary>How many of each kind were masked; a kind not met is absent.</summary>
    public IReadOnlyDictionary<MaskKind, int> Counts => _counts;

    /// <summary>Every mark written.</summary>
    public IReadOnlySet<string> Written => _written;

    internal string ContactLabel(int contact) => "Contact-" + Number(_contacts, contact);

    internal string CompanyLabel(int company) => "Company-" + Number(_companies, company);

    internal string Count(MaskKind kind, string mark)
    {
        _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
        _written.Add(mark);
        return mark;
    }

    private static int Number(Dictionary<int, int> numbers, int key)
    {
        if (!numbers.TryGetValue(key, out var number))
        {
            number = numbers.Count + 1;
            numbers.Add(key, number);
        }

        return number;
    }
}
