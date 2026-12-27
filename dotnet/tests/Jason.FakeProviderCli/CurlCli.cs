using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// curl as the Gmail plugin runs it: <c>--version</c>, or one configuration on standard input, read by curl's own rule
/// (https://curl.se/docs/manpage.html, <c>--config</c>), against a mailbox kept in files beside the program. What it answers has
/// the form curl 8.16.0 gives with <c>dump-header = "-"</c>. <c>curl.json</c> holds <c>version</c>, the <c>folders</c> LIST
/// answers with, and under <c>smtp</c> or <c>imap</c> an answer in place of the usual one: <c>exit</c>, <c>stdout</c>,
/// <c>stderr</c>, <c>sleep_ms</c> and, for a letter kept all the same, <c>keeps</c>. Every run is a line of
/// <c>curl.calls</c>, its arguments and its options in order, and every letter kept a line of <c>curl.letters</c>, its headers.
/// </summary>
internal static class CurlCli
{
    private const string Greeting = "220 stand-in ready\r\n250-stand-in\r\n250 AUTH LOGIN PLAIN\r\n235 2.7.0 Accepted\r\n";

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
        var url = options.First(option => option[0] == "url")[1];
        var smtp = url.StartsWith("smtps://", StringComparison.Ordinal);
        var answer = set[smtp ? "smtp" : "imap"];
        var letters = Path.Combine(home, "curl.letters");
        if (smtp && (answer is null || answer["keeps"]?.GetValue<bool>() == true))
        {
            var headers = string.Concat(options.Where(option => option[0] == "header").Select(option => option[1] + "\r\n"));
            await File.AppendAllTextAsync(letters, JsonSerializer.Serialize(headers) + "\n");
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

        var kept = File.Exists(letters)
            ? (await File.ReadAllLinesAsync(letters)).Select(line => JsonSerializer.Deserialize<string>(line)!).ToArray()
            : [];
        await Console.Out.WriteAsync(Read(url, options.FirstOrDefault(option => option[0] == "request")?[1], set, kept));
        return 0;
    }

    private static string Read(string url, string? request, JsonNode set, string[] kept)
    {
        if (request is null)
        {
            var uid = int.Parse(Regex.Match(url, ";UID=([0-9]+)").Groups[1].Value, CultureInfo.InvariantCulture);
            var fields = Regex.Match(Uri.UnescapeDataString(url), @"HEADER\.FIELDS \(([^)]*)\)").Groups[1].Value.Split(' ');
            var held = Regex.Matches(kept[uid - 1], @"^([A-Za-z-]+): .*\r\n(?:[ \t].*\r\n)*", RegexOptions.Multiline);
            return string.Concat(held.Where(field => fields.Contains(field.Groups[1].Value, StringComparer.OrdinalIgnoreCase)).Select(field => field.Value)) + "\r\n";
        }

        if (request.StartsWith("LIST", StringComparison.Ordinal))
        {
            return string.Concat(set["folders"]!.AsArray().Select(folder => "* LIST " + folder + "\r\n"));
        }

        var id = Regex.Match(request, "^UID SEARCH HEADER Message-ID \"(<[^\"]+>)\"$");
        return id.Success
            ? "* SEARCH" + string.Concat(kept.Select((letter, at) =>
                letter.Contains("\r\nMessage-ID: " + id.Groups[1].Value + "\r\n", StringComparison.Ordinal) ? string.Create(CultureInfo.InvariantCulture, $" {at + 1}") : string.Empty)) + "\r\n"
            : string.Empty;
    }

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
