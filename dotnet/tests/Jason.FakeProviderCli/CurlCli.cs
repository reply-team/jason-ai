using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// curl as the Gmail plugin runs it: <c>--version</c>, or one configuration on standard input, of one transfer or of several with <c>next</c> between them, read by curl's own rule
/// (https://curl.se/docs/manpage.html, <c>--config</c>), against a mailbox kept in files beside the program. What it prints has
/// the form curl 8.16.0 gives, and with <c>dump-header = "-"</c> every line of the server, a FETCH answer's twice.
/// <c>curl.json</c> holds <c>version</c>, the <c>validity</c> of the one folder's numbering, the <c>folders</c> LIST answers with, and
/// under <c>smtp</c> or <c>imap</c> an answer in place of the usual one: <c>exit</c>, <c>stdout</c>, <c>stderr</c>, <c>sleep_ms</c>,
/// for a letter kept all the same <c>keeps</c>, and <c>on</c>, the beginning of the only commands it stands for. Every run is a line
/// of <c>curl.calls</c>, its arguments and its options in order, and every letter a line of <c>curl.letters</c>, its UID the line's number:
/// <c>source</c>, <c>came</c>, <c>seen</c> and <c>thread</c>. A test adds a letter by adding a line; one with no <c>thread</c> is in that of
/// a letter it names, or in one of its own.
/// </summary>
internal static partial class CurlCli
{
    private const string Greeting = "220 stand-in ready\r\n250-stand-in\r\n250 AUTH LOGIN PLAIN\r\n235 2.7.0 Accepted\r\n";

    private sealed record Letter(int Uid, string Source, DateTimeOffset Came, bool Seen, string Thread)
    {
        public string Head => Source[..(Source.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 2)];

        public string? Id => Regex.Match(Head, "^Message-ID: (\\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase) is { Success: true } id ? id.Groups[1].Value : null;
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
        for (var (at, transfer) = (0, 0); at <= options.Count; transfer++)
        {
            var next = options.FindIndex(at, option => option[0] == "next");
            next = next < 0 ? options.Count : next;
            var exit = await TransferAsync(home, set, options[at..next], transfer);
            if (exit != 0)
            {
                return exit;
            }

            at = next + 1;
        }

        return 0;
    }

    private static async Task<int> TransferAsync(string home, JsonNode set, List<string[]> options, int transfer)
    {
        var smtp = options.First(option => option[0] == "url")[1].StartsWith("smtps://", StringComparison.Ordinal);
        var request = options.FirstOrDefault(option => option[0] == "request")?[1] ?? string.Empty;
        var answer = set[smtp ? "smtp" : "imap"];
        if (answer?["on"]?.GetValue<string>() is { } on && !request.StartsWith(on, StringComparison.Ordinal))
        {
            answer = null;
        }

        var letters = Path.Combine(home, "curl.letters");
        if (smtp && (answer is null || answer["keeps"]?.GetValue<bool>() == true))
        {
            var source = string.Concat(options.Where(option => option[0] == "header").Select(option => option[1] + "\r\n"))
                + "Content-Type: multipart/mixed; boundary=stand-in\r\n\r\n--stand-in\r\nContent-Type: text/plain; charset=utf-8\r\n"
                + "Content-Transfer-Encoding: base64\r\n\r\n" + options.First(option => option[0] == "form")[1][1..].Split(';')[0] + "\r\n--stand-in--\r\n";
            await File.AppendAllTextAsync(letters, JsonSerializer.Serialize(new { source, came = DateTimeOffset.UtcNow, seen = true }) + "\n");
        }

        if (answer is not null)
        {
            await Task.Delay(answer["sleep_ms"]?.GetValue<int>() ?? 0);
            await Console.Error.WriteAsync(answer["stderr"]?.GetValue<string>() ?? string.Empty);
            await Console.Out.WriteAsync(answer["stdout"]?.GetValue<string>() ?? string.Empty);
            return answer["exit"]?.GetValue<int>() ?? 0;
        }

        if (smtp)
        {
            await Console.Out.WriteAsync(Greeting + "250 2.1.0 OK\r\n250 2.1.5 OK\r\n354 Go ahead\r\n250 2.0.0 OK - gsmtp\r\n\n250");
            return 0;
        }

        var whole = options.Any(option => option[0] == "dump-header");
        await Console.Out.WriteAsync(
            (whole ? (transfer == 0 ? "* OK stand-in ready\r\nA001 OK done\r\nA002 OK authed\r\n* 3 EXISTS\r\nA003 OK [READ-WRITE] selected\r\n" : string.Empty) : string.Empty)
            + Read(request, set, Letters(letters), whole)
            + (whole ? string.Create(CultureInfo.InvariantCulture, $"A{transfer + 4:D3} OK Success\r\n") : string.Empty)
            + options.FirstOrDefault(option => option[0] == "write-out")?[1]);
        return 0;
    }

    private static List<Letter> Letters(string file)
    {
        var kept = new List<Letter>();
        foreach (var line in File.Exists(file) ? File.ReadAllLines(file) : [])
        {
            var node = JsonNode.Parse(line)!;
            var source = node["source"]!.GetValue<string>();
            var named = Ids().Matches(source[..(source.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 2)]).Select(id => id.Value).ToHashSet();
            var above = kept.FirstOrDefault(letter => letter.Id is { } id && named.Contains(id));
            kept.Add(new Letter(
                kept.Count + 1,
                source,
                node["came"]!.GetValue<DateTimeOffset>(),
                node["seen"]?.GetValue<bool>() ?? false,
                node["thread"]?.GetValue<string>() ?? above?.Thread ?? string.Create(CultureInfo.InvariantCulture, $"18512345678901{kept.Count + 1:D5}")));
        }

        return kept;
    }

    private static string Read(string request, JsonNode set, List<Letter> kept, bool whole)
    {
        if (request.StartsWith("LIST", StringComparison.Ordinal))
        {
            return string.Concat(set["folders"]!.AsArray().Select(folder => "* LIST " + folder + "\r\n"));
        }

        if (request.StartsWith("STATUS", StringComparison.Ordinal))
        {
            return string.Create(CultureInfo.InvariantCulture, $"* STATUS {request["STATUS ".Length..request.IndexOf(" (", StringComparison.Ordinal)]} (UIDNEXT {kept.Count + 1} UIDVALIDITY {set["validity"]})\r\n");
        }

        if (request.StartsWith("UID SEARCH", StringComparison.Ordinal))
        {
            return "* SEARCH" + string.Concat(kept.Where(letter => Found(request, letter)).Select(letter => string.Create(CultureInfo.InvariantCulture, $" {letter.Uid}"))) + "\r\n";
        }

        var asked = Regex.Match(request, @"^UID FETCH ([0-9,:]+) \(.*BODY\.PEEK\[(?:HEADER\.FIELDS \((?<fields>[^)]*)\))?\](?:<0\.(?<most>[0-9]+)>)?\)$");
        if (!asked.Success)
        {
            return string.Empty;
        }

        var fetched = new StringBuilder();
        foreach (var letter in kept.Where(letter => asked.Groups[1].Value.Split(',').Any(each => Holds(each, letter.Uid))))
        {
            var fields = asked.Groups["fields"];
            var literal = fields.Success ? Fields(letter.Head, fields.Value.Split(' ')) + "\r\n" : letter.Source;
            if (asked.Groups["most"].Success)
            {
                var most = int.Parse(asked.Groups["most"].Value, CultureInfo.InvariantCulture);
                literal = literal.Length > most ? literal[..most] : literal;
            }

            var facts = fields.Success
                ? string.Create(CultureInfo.InvariantCulture, $"X-GM-THRID {letter.Thread} UID {letter.Uid} RFC822.SIZE {Encoding.UTF8.GetByteCount(letter.Source)} INTERNALDATE \"{letter.Came.UtcDateTime:dd-MMM-yyyy HH:mm:ss} +0000\" FLAGS ({(letter.Seen ? "\\Seen" : string.Empty)}) BODY[HEADER.FIELDS ({fields.Value})]<0>")
                : string.Create(CultureInfo.InvariantCulture, $"UID {letter.Uid} BODY[]<0>");
            var line = string.Create(CultureInfo.InvariantCulture, $"* {letter.Uid} FETCH ({facts} {{{Encoding.UTF8.GetByteCount(literal)}}}\r\n");
            fetched.Append(line).Append(whole ? line + literal + ")\r\n" : string.Empty);
        }

        return fetched.ToString();
    }

    private static bool Found(string request, Letter letter)
    {
        if (Regex.Match(request, "HEADER Message-ID \"(<[^\"]+>)\"$") is { Success: true } id)
        {
            return letter.Id == id.Groups[1].Value;
        }

        if (Regex.Match(request, "X-GM-THRID ([0-9]+)$") is { Success: true } thread)
        {
            return letter.Thread == thread.Groups[1].Value;
        }

        return Regex.Match(request, @"^UID SEARCH SINCE (?<since>\S+)(?: BEFORE (?<before>\S+))?$") is { Success: true } range
            && letter.Came.UtcDateTime.Date >= Day(range.Groups["since"].Value)
            && (!range.Groups["before"].Success || letter.Came.UtcDateTime.Date < Day(range.Groups["before"].Value));
    }

    /// <summary>Whether one member of a set of UIDs, a number or a range of two, holds this one.</summary>
    private static bool Holds(string each, int uid)
    {
        var ends = each.Split(':').Select(end => long.Parse(end, CultureInfo.InvariantCulture)).ToArray();
        return uid >= ends[0] && uid <= ends[^1];
    }

    private static DateTime Day(string text) => DateTime.ParseExact(text, "d-MMM-yyyy", CultureInfo.InvariantCulture);

    private static string Fields(string head, string[] names) => string.Concat(
        Regex.Matches(head, @"^([!-9;-~]+):.*\r\n(?:[ \t].*\r\n)*", RegexOptions.Multiline)
            .Where(field => names.Contains(field.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
            .Select(field => field.Value));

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
