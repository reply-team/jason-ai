using System.Security.Cryptography;
using System.Text;
using Jason.Cli.Tests.Documentation;

namespace Jason.App.Tests.Skills;

/// <summary>One skill of the pack as it sits on disk.</summary>
/// <param name="IsRole">
/// A launched role's skill rather than an interactive one. They are different texts for different readers —
/// one may ask a person questions, the other cannot ask anybody anything — so the guards that hold them
/// differ, and the directory is what says which is which.
/// </param>
internal sealed record PackSkill(string Name, string Directory, string File, bool IsRole);

/// <summary>
/// One entry of a role as it sits on disk: the file <c>entries/&lt;name&gt;.md</c> of the role's folder, whose text the
/// launch hands the host in the envelope when a work item carries that entry. It is no skill of its own: the role's
/// <c>SKILL.md</c>, its head, is what a host loads, and the entry is read beside it.
/// </summary>
internal sealed record PackEntry(string Role, string Name, string File)
{
    /// <summary>The first cell of the entry's row in the catalog's table of readings.</summary>
    public string Row => $"{Role}/{Name}";
}

/// <summary>
/// One command a page prints: the line as typed, the here-document's body it hands the program on standard input, or
/// the file it hands it there by name. At most one of the two is set. <paramref name="Number"/> is the line's own, from
/// one, so a guard names where the page prints it.
/// </summary>
internal sealed record PrintedCommand(string Line, string? Body, string? InputFile, int Number);

/// <summary>
/// Every skill this repository ships, found the way the guards need them: from the repository rather than
/// from the copy beside the tests, so a guard reports the file somebody would edit.
/// </summary>
internal static class SkillPack
{
    public const string SkillFile = "SKILL.md";

    public static string Root() => Path.Combine(RepositoryRoot(), "skills", "runtime");

    /// <summary>
    /// The second pack: the SDR profession's own knowledge, which a person's session reads and no launch ever
    /// does. Nothing here is a role, so the directory that tells one from the other in the runtime pack has no
    /// counterpart — and the walk is told so rather than inferring it from a path that happens not to begin
    /// with <c>roles/</c>.
    /// </summary>
    public static string BusinessRoot() => Path.Combine(RepositoryRoot(), "skills", "business");

    public static string Catalog() => Path.Combine(Root(), "README.md");

    public static string BusinessCatalog() => Path.Combine(BusinessRoot(), "README.md");

    public static IReadOnlyList<PackSkill> All() => Walk(Root(), rolesLive: true);

    public static IReadOnlyList<PackSkill> Business() => Walk(BusinessRoot(), rolesLive: false);

    private static IReadOnlyList<PackSkill> Walk(string root, bool rolesLive)
    {
        var skills = new List<PackSkill>();
        foreach (var file in Directory.EnumerateFiles(root, SkillFile, SearchOption.AllDirectories))
        {
            var directory = Path.GetDirectoryName(file)!;
            var relative = Path.GetRelativePath(root, directory).Replace('\\', '/');
            skills.Add(new PackSkill(
                Path.GetFileName(directory),
                directory,
                file,
                rolesLive && relative.StartsWith("roles/", StringComparison.Ordinal)));
        }

        skills.Sort((left, right) => string.CompareOrdinal(left.File, right.File));
        return skills;
    }

    public static PackSkill Find(string name) => Assert.Single(All(), skill => skill.Name == name);

    /// <summary>
    /// The entries a role's folder holds, as the files <c>entries/*.md</c> beside its head, in the order of their names;
    /// none where the folder has no <c>entries</c>.
    /// </summary>
    public static IReadOnlyList<PackEntry> Entries(string role)
    {
        var folder = Path.Combine(Root(), "roles", role, Jason.Contracts.Execution.RoleEntries.Folder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateFiles(folder, "*.md", SearchOption.TopDirectoryOnly)
                .Select(file => new PackEntry(role, Path.GetFileNameWithoutExtension(file), file))
                .OrderBy(entry => entry.Name, StringComparer.Ordinal),
        ];
    }

    /// <summary>Every entry of every role this pack ships, found by the folders, never by a list.</summary>
    public static IReadOnlyList<PackEntry> AllEntries() =>
    [
        .. Directory.EnumerateDirectories(Path.Combine(Root(), "roles"))
            .Select(directory => Path.GetFileName(directory))
            .Order(StringComparer.Ordinal)
            .SelectMany(Entries),
    ];

    /// <summary>
    /// The text a host reads when it is launched with an entry: the head's reading, which it loaded as the role's skill,
    /// a line break, and the entry's body, which the envelope handed it. A verified entry's row records the digest of
    /// both, so an edit to the head turns the entries' rows stale as an edit to the entry does. The entry's front matter
    /// is left out for the reason a skill's status is: promoting it would change the text it records.
    /// </summary>
    public static string EntryReading(PackEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Reading(Path.Combine(Root(), "roles", entry.Role, SkillFile)) + "\n" + Body(entry.File);
    }

    /// <summary>The digest a verified entry's row records: of <see cref="EntryReading"/>.</summary>
    public static string EntryReadingDigest(PackEntry entry) =>
        "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(EntryReading(entry))));

    /// <summary>Every <c>jason …</c> line a skill prints, read from the file.</summary>
    public static IReadOnlyList<string> PrintedCommands(string file) =>
        [.. Printed(file).Select(command => command.Line)];

    /// <summary>Every command a skill prints, read from the file, with what each hands the program on standard input.</summary>
    public static IReadOnlyList<PrintedCommand> Printed(string file) =>
        Printed(System.IO.File.ReadAllLines(file), file);

    /// <summary>
    /// Every <c>jason …</c> line inside a fenced block, with the body it hands the program on standard input. A line that
    /// ends <c>&lt;&lt;'EOF'</c> carries the fence's lines after it, up to the delimiter, as its body — which is never read
    /// as a command, whatever its lines begin with; a line that ends <c>&lt; file</c> names the file; and a line
    /// <c>printf '%s' '…' | jason …</c> is the command after the pipe, the printf's argument its body.
    /// </summary>
    /// <remarks>
    /// Two pages are refused rather than read, naming <paramref name="source"/> and the line: a here-document the fence
    /// closes before its delimiter, which prints half a command, and a file on standard input the page names nowhere
    /// else, which tells a reader to type a file nobody described.
    /// </remarks>
    public static IReadOnlyList<PrintedCommand> Printed(IReadOnlyList<string> lines, string source = "the page")
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(source);

        var commands = new List<PrintedCommand>();
        string? fence = null;
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var marker = FenceMarker(line);
            if (marker is not null && (fence is null || fence == marker))
            {
                fence = fence is null ? marker : null;
                continue;
            }

            var text = line.Trim();
            string? piped = null;
            if (fence is not null && text.StartsWith("printf ", StringComparison.Ordinal) && text.LastIndexOf(" | jason ", StringComparison.Ordinal) is var bar and > 0)
            {
                piped = PrintfArgument(text[..bar], source, index + 1);
                text = text[(bar + 3)..];
            }

            if (fence is null || !text.StartsWith("jason ", StringComparison.Ordinal))
            {
                continue;
            }

            ShellCommand parsed;
            try
            {
                parsed = ShellWords.Parse(text);
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException($"{source}:{index + 1}: {ex.Message}", ex);
            }

            if (piped is not null)
            {
                if (parsed.Input is not null)
                {
                    throw new InvalidDataException($"{source}:{index + 1}: '{line.Trim()}' pipes into jason and redirects its standard input too.");
                }

                commands.Add(new PrintedCommand(text, piped, null, index + 1));
                continue;
            }

            switch (parsed.Input)
            {
                case { Kind: ShellRedirectionKind.HereDocument, Target: var delimiter }:
                    var indentation = line[..(line.Length - line.TrimStart().Length)];
                    var body = new List<string>();
                    var end = index + 1;
                    while (end < lines.Count && FenceMarker(lines[end]) != fence && lines[end].Trim() != delimiter)
                    {
                        body.Add(lines[end].StartsWith(indentation, StringComparison.Ordinal) ? lines[end][indentation.Length..] : lines[end].TrimStart());
                        end++;
                    }

                    if (end == lines.Count || lines[end].Trim() != delimiter)
                    {
                        throw new InvalidDataException(
                            $"{source}:{index + 1}: '{text}' opens a here-document that its fence closes before the line "
                            + $"'{delimiter}' ends it, so the page prints half a command.");
                    }

                    commands.Add(new PrintedCommand(text, string.Join('\n', body), null, index + 1));
                    index = end;
                    break;

                case { Kind: ShellRedirectionKind.File, Target: var file }:
                    var at = index;
                    if (!lines.Where((other, number) => number != at).Any(other => other.Contains(file, StringComparison.Ordinal)))
                    {
                        throw new InvalidDataException(
                            $"{source}:{index + 1}: '{text}' reads '{file}' on standard input, and the page says nowhere "
                            + "else what that file is.");
                    }

                    commands.Add(new PrintedCommand(text, null, file, index + 1));
                    break;

                default:
                    commands.Add(new PrintedCommand(text, null, null, index + 1));
                    break;
            }
        }

        return commands;
    }

    /// <summary>
    /// What <c>printf '%s' '…'</c> (or <c>'%s\n'</c>) writes, the one argument after the format, read as a shell reads it.
    /// Any other printf is refused: with more arguments, or another format, what reaches jason is not that argument.
    /// </summary>
    private static string PrintfArgument(string printf, string source, int number)
    {
        IReadOnlyList<string> words;
        try
        {
            words = ShellWords.Split(printf);
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException($"{source}:{number}: {ex.Message}", ex);
        }

        return words is [@"%s" or @"%s\n", var argument]
            ? argument
            : throw new InvalidDataException($"{source}:{number}: '{printf}' is not printf '%s' with one argument, so what it pipes is not read.");
    }

    /// <summary>
    /// Every <c>jason …</c> line inside a fenced block, which is where a page prints what to type, and as
    /// <em>whole lines</em>: a guard that searched the text for a substring would let a printed command grow
    /// an option that nothing ever runs, which is the one thing these guards exist to prevent.
    /// </summary>
    /// <remarks>
    /// A fence is opened by three backticks or by three tildes and closed only by the marker that opened it, as
    /// Markdown has it. A reader that knew only the backticks let a command printed between tildes go unread by every
    /// guard that asks what a page prints.
    /// </remarks>
    public static IReadOnlyList<string> PrintedCommands(IReadOnlyList<string> lines) =>
        [.. Printed(lines).Select(command => command.Line)];

    /// <summary>The marker a line opens or closes a fenced block with — three backticks or three tildes — or null.</summary>
    public static string? FenceMarker(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var start = line.TrimStart();
        return start.StartsWith("```", StringComparison.Ordinal) ? "```"
            : start.StartsWith("~~~", StringComparison.Ordinal) ? "~~~"
            : null;
    }

    /// <summary>
    /// Every line that is not a fence marker, with whether it sits inside a fenced block. The one place the fence rule is
    /// written: a fence is opened by either marker and closed only by the one that opened it.
    /// </summary>
    public static IEnumerable<(string Text, bool Fenced)> Fenced(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        string? fence = null;
        foreach (var line in lines)
        {
            var marker = FenceMarker(line);
            if (marker is not null && (fence is null || fence == marker))
            {
                fence = fence is null ? marker : null;
                continue;
            }

            yield return (line, fence is not null);
        }
    }

    /// <summary>
    /// The text a host reads, digested: what a <c>verified</c> row records. A changed description is a changed
    /// reading, because the description is what a host reads to decide whether to load the skill at all.
    /// </summary>
    /// <remarks>
    /// Line endings are normalised although this repository is <c>eol=lf</c> in every working tree: that is
    /// belt and braces against an editor that writes CRLF, not a platform difference.
    /// </remarks>
    public static string ReadingDigest(string file) =>
        "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Reading(file))));

    /// <summary>
    /// The text a host reads: the front matter's description, which it chose the skill by, a line break, and the
    /// body it then followed. The rest of the front matter is deliberately not part of it: promoting a skill from
    /// draft to verified edits its status, so a text that held the status could never be recorded — the act of
    /// recording it would change it.
    /// </summary>
    public static string Reading(string file)
    {
        var description = SkillFrontMatter.Read(file).Top.GetValueOrDefault("description");
        Assert.False(
            string.IsNullOrWhiteSpace(description),
            $"'{file}' has no description, so no host could have chosen it and there is no reading to digest.");

        return description + "\n" + Body(file);
    }

    /// <summary>
    /// The text a host reads: everything below the front matter, line endings normalised and trailing space
    /// trimmed. Where the front matter ends is asked of the reader that parses it, rather than worked out a
    /// second time here — a file whose front matter is malformed has no body at all, and taking the first
    /// <c>---</c> line instead would digest whatever happened to follow the next rule in the text.
    /// </summary>
    public static string Body(string file)
    {
        var front = SkillFrontMatter.Read(file);
        Assert.True(
            front.Close >= 0 && front.Problems.Count == 0,
            $"'{file}' does not read as front matter, so it has no body to digest: "
            + (front.Problems.Count > 0 ? string.Join("; ", front.Problems) : "it never closes"));

        var lines = System.IO.File.ReadAllText(file)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        return string.Join('\n', lines.Skip(front.Close + 1)).TrimEnd();
    }

    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
