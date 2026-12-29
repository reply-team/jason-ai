using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// curl as the Gmail plugin runs it: <c>--version</c>, or one configuration on standard input, of one transfer or of several with
/// <c>next</c> between them, read by curl's own rule (https://curl.se/docs/manpage.html, <c>--config</c>), against a mailbox kept in files
/// beside the program. It prints what curl 8.7.1, 8.16.0 and 8.18.0 were seen to print of a loopback server's answers: with
/// <c>dump-header = "-"</c> every line of the server, the command's own twice; a letter asked for by its URL byte for byte; the
/// <c>write-out</c> text behind a transfer that failed too; nothing of a line over 64 kB, which is exit 100; and of a letter asked for by a
/// command, either the first alone with exit 0 or its text line by line as if the server had said it.
/// <para>
/// <c>curl.json</c> holds <c>version</c>, the <c>validity</c> of the one folder's numbering, the <c>folders</c> LIST answers with, the longest
/// <c>line</c>, <c>lost</c>, the transfer before which the connection is lost and opened anew, <c>chatty</c> where the server says something unasked behind
/// its answer to every EXAMINE, on which curl 8.7.1 and 8.16.0 give the connection up, <c>literals</c> (<c>first</c> or <c>protocol</c>), the <c>login</c> answer where it is not OK, and under <c>smtp</c> or
/// <c>imap</c> an answer in place of the usual one: <c>exit</c>, <c>stdout</c>, <c>stderr</c>, <c>sleep_ms</c>, for a letter kept all the same
/// <c>keeps</c>, and <c>on</c>, the beginning of the only commands it stands for. Every run is a line of <c>curl.calls</c>, its arguments
/// and its options in order; every letter a line of <c>curl.letters</c>: <c>source</c>, <c>came</c>, <c>seen</c>, <c>draft</c>, <c>thread</c> and
/// <c>uid</c>, which is the line's number where it is left out. A draft is known by its label alone, as at Gmail: no flag says it; and the UID of every unread letter that a read marked as read, and nothing marked unread again, a line of
/// <c>curl.marked</c>. A letter with no <c>thread</c> is in that of a letter it names, unless its subject is another, or in one of its own.
/// </para>
/// </summary>
internal static partial class CurlCli
{
    private const string Greeting = "220 stand-in ready\r\n250-stand-in\r\n250 AUTH LOGIN PLAIN\r\n235 2.7.0 Accepted\r\n";

    private sealed record Letter(int Uid, string Source, DateTimeOffset Came, bool Seen, bool Draft, string Thread)
    {
        public string Head => Source[..(Source.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 2)];

        public string? Id => Field("Message-ID") is { } id ? id.Split(' ')[0] : null;

        /// <summary>The subject without what an answer puts before it: under another one Gmail begins a new conversation.</summary>
        public string? About => Field("Subject") is { } subject ? Regex.Replace(subject, "^((re|fwd?):\\s*)+", string.Empty, RegexOptions.IgnoreCase) : null;

        public string? Field(string name) =>
            Regex.Match(Head, "^" + name + ": (.*\r\n(?:[ \t].*\r\n)*)", RegexOptions.Multiline | RegexOptions.IgnoreCase) is { Success: true } field ? field.Groups[1].Value.TrimEnd() : null;
    }

    /// <summary>One connection: whether the folder is open, and whether only to read.</summary>
    private sealed class Connection
    {
        public int Tag { get; set; }

        public int Transfers { get; set; }

        public int Opened { get; set; }

        public bool Waiting { get; set; }

        public bool Open { get; set; }

        public bool ReadOnly { get; set; }

        /// <summary>curl's letter for the connection: a new one has the next.</summary>
        public char Letter { get; set; } = 'A';

        public string Next() => string.Create(CultureInfo.InvariantCulture, $"{Letter}{++Tag:D3}");
    }

    public static async Task<int> RunAsync(string[] args)
    {
        var home = Path.GetDirectoryName(Environment.ProcessPath)!;
        var set = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(home, "curl.json")))!;
        if (args is ["--version"])
        {
            await Console.Out.WriteLineAsync($"curl {set["version"]} (stand-in) libcurl/{set["version"]}");
            return 0;
        }

        var options = Options(await Console.In.ReadToEndAsync());
        await File.AppendAllTextAsync(Path.Combine(home, "curl.calls"), JsonSerializer.Serialize(new { args, options }) + "\n");

        // Each transfer has the options since the last "next" and none of those before it, and the first that fails ends the run.
        var connection = new Connection();
        for (var at = 0; at <= options.Count;)
        {
            var next = options.FindIndex(at, option => option[0] == "next");
            next = next < 0 ? options.Count : next;
            var exit = await TransferAsync(home, set, options[at..next], connection);
            if (exit != 0)
            {
                return exit;
            }

            at = next + 1;
        }

        return 0;
    }

    private static async Task<int> TransferAsync(string home, JsonNode set, List<string[]> options, Connection connection)
    {
        var url = options.First(option => option[0] == "url")[1];
        var smtp = url.StartsWith("smtps://", StringComparison.Ordinal);
        var request = options.FirstOrDefault(option => option[0] == "request")?[1];
        var answer = set[smtp ? "smtp" : "imap"];
        if (answer?["on"]?.GetValue<string>() is { } on && !(request ?? url).Contains(on, StringComparison.Ordinal))
        {
            answer = null;
        }

        var file = Path.Combine(home, "curl.letters");
        if (smtp && (answer is null || answer["keeps"]?.GetValue<bool>() == true))
        {
            var source = string.Concat(options.Where(option => option[0] == "header").Select(option => option[1] + "\r\n"))
                + "Content-Type: multipart/mixed; boundary=stand-in\r\n\r\n--stand-in\r\nContent-Type: text/plain; charset=utf-8\r\n"
                + "Content-Transfer-Encoding: base64\r\n\r\n" + options.First(option => option[0] == "form")[1][1..].Split(';')[0] + "\r\n--stand-in--\r\n";
            await File.AppendAllTextAsync(file, JsonSerializer.Serialize(new { source, came = DateTimeOffset.UtcNow, seen = true }) + "\n");
        }

        connection.Opened = connection.Transfers == 0 ? 1 : 0;
        if (connection.Transfers++ == set["lost"]?.GetValue<int>() || connection.Waiting)
        {
            (connection.Tag, connection.Open, connection.ReadOnly, connection.Opened, connection.Waiting) = (0, false, false, 1, false);
            connection.Letter++;
        }

        var behind = smtp
            ? string.Empty
            : (options.FirstOrDefault(option => option[0] == "write-out")?[1] ?? string.Empty).Replace("%{num_connects}", connection.Opened.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        if (answer is not null)
        {
            await Task.Delay(answer["sleep_ms"]?.GetValue<int>() ?? 0);
            await Console.Error.WriteAsync(answer["stderr"]?.GetValue<string>() ?? string.Empty);
            await Console.Out.WriteAsync((answer["stdout"]?.GetValue<string>() ?? string.Empty) + behind);
            return answer["exit"]?.GetValue<int>() ?? 0;
        }

        if (smtp)
        {
            await Console.Out.WriteAsync(Greeting + "250 2.1.0 OK\r\n250 2.1.5 OK\r\n354 Go ahead\r\n250 2.0.0 OK - gsmtp\r\n\n250");
            return 0;
        }

        var (exit, said) = Imap(home, set, url, request, options.Any(option => option[0] == "dump-header"), Letters(file), connection);
        await Console.Out.WriteAsync(said + behind);
        return exit;
    }

    /// <summary>What one IMAP transfer ends with and prints, before the text of its <c>write-out</c>.</summary>
    private static (int Exit, string Said) Imap(string home, JsonNode set, string url, string? request, bool dump, List<Letter> kept, Connection connection)
    {
        var said = new StringBuilder();
        void Server(string line)
        {
            if (dump)
            {
                said.Append(line);
            }
        }

        if (connection.Tag == 0)
        {
            Server("* OK stand-in ready\r\n* CAPABILITY IMAP4rev1 AUTH=PLAIN SASL-IR X-GM-EXT-1\r\n" + connection.Next() + " OK done\r\n");
            var login = set["login"]?.GetValue<string>();
            Server(connection.Next() + " " + (login ?? "OK authed") + "\r\n");
            if (login is not null)
            {
                return (67, said.ToString());
            }
        }

        var path = Regex.Match(url, "^imaps://imap\\.gmail\\.com/([^/;]*)(?:/;UID=([0-9]+)(?:/;SECTION=([^/;]*))?/;PARTIAL=0\\.([0-9]+))?$");
        if (!path.Success)
        {
            return (3, said.ToString());
        }

        if (path.Groups[1].Length > 0 && !connection.Open)
        {
            connection.Open = true;
            Server(string.Create(CultureInfo.InvariantCulture, $"* {kept.Count} EXISTS\r\n{connection.Next()} OK [READ-WRITE] selected\r\n"));
        }

        var tag = connection.Next();
        if (request is null)
        {
            // By the letter's URL: its bytes and nothing else, and a letter that is not there is exit 78.
            if (kept.FirstOrDefault(letter => letter.Uid == int.Parse(path.Groups[2].Value, CultureInfo.InvariantCulture)) is not { } asked)
            {
                return (78, said.ToString());
            }

            if (!connection.ReadOnly && !asked.Seen)
            {
                File.AppendAllText(Path.Combine(home, "curl.marked"), string.Create(CultureInfo.InvariantCulture, $"{asked.Uid}\n"));
            }

            return (0, said.Append(Part(asked, Uri.UnescapeDataString(path.Groups[3].Value), int.Parse(path.Groups[4].Value, CultureInfo.InvariantCulture))).ToString());
        }

        if (request.StartsWith("EXAMINE ", StringComparison.Ordinal))
        {
            connection.ReadOnly = true;
        }

        if (Regex.Match(request, "^UID STORE ([0-9,]+) -FLAGS\\.SILENT \\(\\\\Seen\\)$") is { Success: true } unread)
        {
            var marked = Path.Combine(home, "curl.marked");
            File.WriteAllLines(marked, (File.Exists(marked) ? File.ReadAllLines(marked) : []).Where(uid => !Holds(unread.Groups[1].Value, int.Parse(uid, CultureInfo.InvariantCulture))));
        }

        var literal = Regex.Match(request, "^UID FETCH ([0-9,:]+) .*BODY\\.PEEK\\[([^\\]]*)\\](?:<0\\.([0-9]+)>)?");
        if (literal.Success)
        {
            return ByCommand(set, kept.Where(letter => Holds(literal.Groups[1].Value, letter.Uid)), literal, tag, said);
        }

        var longest = set["line"]?.GetValue<int>() ?? 65_536;
        foreach (var line in Answer(request, set, kept))
        {
            if (line.Length > longest)
            {
                return (100, said.ToString());
            }

            // The command's own line comes once as the server's and once as the answer.
            Server(line);
            said.Append(line);
        }

        Server(tag + " OK Success\r\n");
        if (set["chatty"]?.GetValue<bool>() == true && request.StartsWith("EXAMINE ", StringComparison.Ordinal))
        {
            connection.Waiting = true;
            Server(string.Create(CultureInfo.InvariantCulture, $"* {kept.Count} EXISTS\r\n"));
        }

        return (0, said.ToString());
    }

    /// <summary>The lines the server answers a command with, but for its last.</summary>
    private static IEnumerable<string> Answer(string request, JsonNode set, List<Letter> kept)
    {
        if (request.StartsWith("LIST ", StringComparison.Ordinal))
        {
            return set["folders"]!.AsArray().Select(folder => "* LIST " + folder + "\r\n");
        }

        if (request.StartsWith("STATUS ", StringComparison.Ordinal))
        {
            var next = kept.Count == 0 ? 1 : kept.Max(letter => letter.Uid) + 1;
            return [string.Create(CultureInfo.InvariantCulture, $"* STATUS {request["STATUS ".Length..request.IndexOf(" (", StringComparison.Ordinal)]} (UIDNEXT {next} UIDVALIDITY {set["validity"]})\r\n")];
        }

        if (request.StartsWith("UID SEARCH ", StringComparison.Ordinal))
        {
            var keys = Regex.Matches(request["UID SEARCH ".Length..], "\"((?:[^\"\\\\]|\\\\.)*)\"|(\\S+)").Select(key => key.Groups[1].Success ? key.Groups[1].Value : key.Value).ToList();
            var last = kept.Count == 0 ? 0 : kept.Max(letter => letter.Uid);
            var found = kept.Where(letter =>
            {
                var left = new Queue<string>(keys);
                var meets = true;
                while (left.Count > 0)
                {
                    meets &= Meets(left, letter, last);
                }

                return meets;
            });
            return ["* SEARCH" + string.Concat(found.Select(letter => string.Create(CultureInfo.InvariantCulture, $" {letter.Uid}"))) + "\r\n"];
        }

        return Regex.Match(request, "^UID FETCH ([0-9,:]+) \\(UID FLAGS INTERNALDATE RFC822\\.SIZE X-GM-THRID\\)$") is { Success: true } asked
            ? kept.Where(letter => Holds(asked.Groups[1].Value, letter.Uid)).Select(letter => "* " + Facts(letter) + ")\r\n")
            : [];
    }

    private static string Facts(Letter letter) => string.Create(
        CultureInfo.InvariantCulture,
        $"{letter.Uid} FETCH (X-GM-THRID {letter.Thread} UID {letter.Uid} RFC822.SIZE {Encoding.UTF8.GetByteCount(letter.Source)} INTERNALDATE \"{letter.Came.UtcDateTime:dd-MMM-yyyy HH:mm:ss} +0000\" FLAGS ({(letter.Seen ? "\\Seen" : string.Empty)})");

    /// <summary>Takes one key of a search and answers whether the letter meets it.</summary>
    private static bool Meets(Queue<string> keys, Letter letter, int last)
    {
        switch (keys.Dequeue())
        {
            case "OR":
                var one = Meets(keys, letter, last);
                var two = Meets(keys, letter, last);
                return one || two;
            case "UID":
                // A range that ends in "*" holds the last letter, wherever it begins.
                var range = keys.Dequeue();
                return range.EndsWith(":*", StringComparison.Ordinal)
                    ? letter.Uid == last || letter.Uid >= long.Parse(range[..^2], CultureInfo.InvariantCulture)
                    : Holds(range, letter.Uid);
            case "HEADER":
                var name = keys.Dequeue();
                var text = keys.Dequeue();
                return name.ToUpperInvariant() switch
                {
                    // As Gmail was seen to answer: a part of In-Reply-To, a whole Message-ID, and never References.
                    "IN-REPLY-TO" => letter.Field(name)?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false,
                    "MESSAGE-ID" => letter.Id is { } id && (id == text || id == "<" + text + ">"),
                    "REFERENCES" => false,
                    _ => throw new InvalidOperationException("The stand-in does not know how Gmail searches " + name),
                };
            case "TO":
                var to = keys.Dequeue();
                return letter.Field("To")?.Contains(to, StringComparison.OrdinalIgnoreCase) ?? false;
            case "SINCE":
                return letter.Came.UtcDateTime.Date >= Day(keys.Dequeue());
            case "BEFORE":
                return letter.Came.UtcDateTime.Date < Day(keys.Dequeue());
            case "X-GM-THRID":
                return letter.Thread == keys.Dequeue();
            case "X-GM-RAW":
                return keys.Dequeue() is "-in:drafts" ? !letter.Draft : throw new InvalidOperationException("The stand-in knows no such search of Gmail's");
            case var other:
                throw new InvalidOperationException("The stand-in knows no search key " + other);
        }
    }

    /// <summary>
    /// Letters asked for by a command, as real curls hand them over: 8.18.0 stops after the first and says nothing is wrong; 8.7.1 and 8.16.0
    /// read on line by line, so a line that looks like the server's is one.
    /// </summary>
    private static (int Exit, string Said) ByCommand(JsonNode set, IEnumerable<Letter> asked, Match request, string tag, StringBuilder said)
    {
        foreach (var letter in asked)
        {
            var part = Part(letter, request.Groups[2].Value, request.Groups[3].Success ? int.Parse(request.Groups[3].Value, CultureInfo.InvariantCulture) : int.MaxValue);
            var line = string.Create(CultureInfo.InvariantCulture, $"* {Facts(letter)} BODY[{request.Groups[2].Value}] {{{Encoding.UTF8.GetByteCount(part)}}}\r\n");
            said.Append(line).Append(line);
            if (set["literals"]?.GetValue<string>() != "protocol")
            {
                return (0, said.Append(part).ToString());
            }

            foreach (var each in (part + ")").Split("\r\n"))
            {
                said.Append(each).Append("\r\n");
                if (each.StartsWith("* ", StringComparison.Ordinal))
                {
                    said.Append(each).Append("\r\n");
                }
                else if (each.StartsWith(tag + " ", StringComparison.Ordinal))
                {
                    return (each.StartsWith(tag + " OK", StringComparison.Ordinal) ? 0 : 21, said.ToString());
                }
                else if (each.Length > 65_536)
                {
                    return (100, said.ToString());
                }
            }
        }

        return (0, said.Append(tag).Append(" OK Success\r\n").ToString());
    }

    /// <summary>A letter, or the named fields of its head and the empty line behind them, to so many bytes.</summary>
    private static string Part(Letter letter, string section, int most)
    {
        var part = letter.Source;
        if (Regex.Match(section, "^HEADER\\.FIELDS \\(([^)]*)\\)$") is { Success: true } fields)
        {
            var names = fields.Groups[1].Value.Split(' ');
            part = string.Concat(
                Regex.Matches(letter.Head, "^([!-9;-~]+):.*\r\n(?:[ \t].*\r\n)*", RegexOptions.Multiline)
                    .Where(field => names.Contains(field.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
                    .Select(field => field.Value)) + "\r\n";
        }

        return part.Length > most ? part[..most] : part;
    }

    private static List<Letter> Letters(string file)
    {
        var kept = new List<Letter>();
        foreach (var line in File.Exists(file) ? File.ReadAllLines(file) : [])
        {
            var node = JsonNode.Parse(line)!;
            var source = node["source"]!.GetValue<string>();
            var named = Ids().Matches(source[..(source.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 2)]).Select(id => id.Value).ToHashSet();
            var read = new Letter(
                node["uid"]?.GetValue<int>() ?? kept.Count + 1,
                source,
                node["came"]!.GetValue<DateTimeOffset>(),
                node["seen"]?.GetValue<bool>() ?? false,
                node["draft"]?.GetValue<bool>() ?? false,
                node["thread"]?.GetValue<string>() ?? string.Create(CultureInfo.InvariantCulture, $"18512345678901{kept.Count + 1:D5}"));
            var above = kept.FirstOrDefault(letter => letter.Id is { } id && named.Contains(id) && (read.About is null || letter.About is null || read.About == letter.About));
            kept.Add(node["thread"] is null && above is not null ? read with { Thread = above.Thread } : read);
        }

        return kept;
    }

    /// <summary>Whether a set of UIDs, numbers and ranges of two, holds this one.</summary>
    private static bool Holds(string set, int uid) => set.Split(',').Any(each =>
    {
        var ends = each.Split(':').Select(end => long.Parse(end, CultureInfo.InvariantCulture)).ToArray();
        return uid >= ends[0] && uid <= ends[^1];
    });

    private static DateTime Day(string text) => DateTime.ParseExact(text, "d-MMM-yyyy", CultureInfo.InvariantCulture);

    [GeneratedRegex("<[^<>\\s]+>")]
    private static partial Regex Ids();

    /// <summary>One option a physical line, its value bare to the next space or in quotes with curl's five escapes.</summary>
    private static List<string[]> Options(string text)
    {
        var options = new List<string[]>();
        foreach (var line in text.Split('\n').Select(each => each.Trim(' ', '\t', '\r')).Where(each => each.Length > 0 && each[0] != '#'))
        {
            var end = line.IndexOfAny([' ', '\t', '=', ':']);
            if (end < 0)
            {
                options.Add([line]);
                continue;
            }

            var rest = line[end..].TrimStart(' ', '\t', '=', ':');
            if (!rest.StartsWith('"'))
            {
                options.Add([line[..end], rest.Split(' ', '\t')[0]]);
                continue;
            }

            var value = new StringBuilder();
            for (var at = 1; at < rest.Length && rest[at] != '"'; at++)
            {
                if (rest[at] != '\\' || at + 1 == rest.Length)
                {
                    value.Append(rest[at]);
                    continue;
                }

                at++;
                value.Append(rest[at] switch { 't' => '\t', 'n' => '\n', 'r' => '\r', 'v' => '\v', var other => other });
            }

            options.Add([line[..end], value.ToString()]);
        }

        return options;
    }
}
