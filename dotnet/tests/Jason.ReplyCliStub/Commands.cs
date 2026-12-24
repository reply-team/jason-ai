// Deliberately in the global namespace with the rest of this program.

/// <summary>
/// The grammar reply-cli documents, as of the release <see cref="Jason.ReplyCliStub.ReplyCliRelease"/> names, for the
/// forty-two work commands the official package runs, for <c>auth whoami</c>, the one command it runs that is not
/// a work command, and for <c>api</c>, the raw call, which it runs for <see cref="FeedbackRoute"/> alone: how many ids
/// each takes, which options take a value, and which are switches. An option outside a command's own list is commander's
/// usage error, exit 2. <c>contact update</c> takes its id as an optional argument, or the contact by the contact options
/// instead.
/// </summary>
internal static class Commands
{
    /// <summary>The one route of Reply's the official package names: where Reply makes a request of a person's feedback.</summary>
    public const string FeedbackRoute = "/v3/support/jason-feedback";

    private static readonly string[] ContactOptions =
        ["--contact-id", "--email", "--first-name", "--last-name", "--company", "--title", "--contact"];

    /// <summary>
    /// What every direct send takes beside the person, the account and the text: the moment it goes out after, the sending
    /// schedule Reply times it by, and its key.
    /// </summary>
    private static readonly string[] SendOptions = ["--send-after", "--schedule-id", "--idempotency-key"];

    /// <summary>The count of a command whose one id may be left out: <c>contact update [contact-id]</c>.</summary>
    private const int OptionalId = -1;

    private static readonly Dictionary<string, (int Operands, string[] Values, string[] Switches)> Grammar =
        new(StringComparer.Ordinal)
        {
            ["sequence list"] = (0, ["--name"], []),
            ["sequence create"] = (0, ["--name"], []),
            ["sequence get"] = (1, [], []),
            ["sequence contacts"] = (1, ["--limit", "--offset"], []),
            ["sequence stats"] = (1, ["--preset", "--from", "--to"], []),
            ["sequence add-contact"] = (1, [.. ContactOptions, "--start-step"], ["--ignore-step-delay"]),
            ["sequence remove-contact"] = (1, ContactOptions, []),
            ["sequence pause"] = (1, [], []),
            ["sequence start"] = (1, ["--expect-contacts"], []),
            ["contact-list add-contact"] = (1, ContactOptions, ["--refuse-opted-out"]),
            ["contact-list create"] = (0, ["--name"], ["--shared"]),
            ["contact-list get"] = (1, [], []),
            ["contact-list delete"] = (1, [], []),
            ["contact-list contacts"] = (1, ["--limit", "--offset"], ["--live-data-only"]),
            ["contact find"] = (0, ["--contact"], []),
            ["contact get"] = (1, [], []),
            ["contact update"] = (OptionalId, [.. ContactOptions, "--fields"], []),
            ["contact delete"] = (1, [], []),
            ["contact opt-out"] = (0, ContactOptions, []),
            ["inbox list"] = (0, ["--contact-id", "--sequence-id", "--source", "--channel", "--category-id", "--since", "--limit", "--offset"], []),
            ["inbox get"] = (1, ["--limit", "--offset"], []),
            ["inbox changes"] = (0, ["--cursor", "--since", "--top"], []),
            ["inbox reply"] = (1, ["--message"], []),
            ["inbox categories"] = (0, [], []),
            ["inbox categorize"] = (1, ["--category-id"], ["--clear"]),
            ["inbox mark-read"] = (1, [], []),
            ["inbox mark-unread"] = (1, [], []),
            ["contact linkedin-connect"] = (0, [.. ContactOptions, "--linkedin-account-id", "--message", .. SendOptions], []),
            ["contact send-email"] = (0, [.. ContactOptions, "--email-account-id", "--message", "--follows", .. SendOptions], []),
            ["contact linkedin-message"] = (0, [.. ContactOptions, "--linkedin-account-id", "--message", .. SendOptions], []),
            ["contact linkedin-inmail"] = (0, [.. ContactOptions, "--linkedin-account-id", "--message", .. SendOptions], []),
            ["contact linkedin-voice"] = (0, [.. ContactOptions, "--linkedin-account-id", "--message", .. SendOptions], []),
            ["direct-send get"] = (1, [], []),
            ["direct-send cancel"] = (1, [], []),
            ["account list"] = (0, ["--channel"], []),
            ["schedule list"] = (0, [], []),
            ["live-data preview"] = (0, ["--filters", "--job-id", "--max-per-company", "--wait-seconds"], []),
            ["live-data start"] = (0, ["--filters", "--count", "--list-id", "--max-per-company"], ["--with-phones"]),
            ["live-data get"] = (1, [], []),
            ["live-data list"] = (0, ["--limit", "--offset"], []),
            ["live-data delete"] = (1, [], []),
            ["live-data filter-values"] = (1, ["--search", "--limit", "--offset"], []),
            ["auth whoami"] = (0, [], []),
            ["api"] = (1, ["--method", "--body", "--form", "--header"], []),
        };

    /// <summary>The options that name stdin as their value, which are the only things a command ever reads from there.</summary>
    private static readonly string[] StdinOptions = ["--contact", "--message", "--name", "--fields", "--filters", "--body"];

    public static bool IsKnown(string command) => Grammar.ContainsKey(command);

    /// <summary>
    /// Whether a raw call is one this stand-in answers, as a <c>POST</c>, which reply-cli also makes of a call with a body
    /// or a form and no method: <see cref="FeedbackRoute"/> with a body, or a form adding a file to one of its requests
    /// (<see cref="AttachmentsOf"/>). Anything else of the raw call is refused before it is recorded.
    /// </summary>
    public static bool IsFeedbackCall(IReadOnlyList<string> rest)
    {
        var line = Parse("api", rest);
        if (line.UsageError is not null)
        {
            return false;
        }

        var method = line.Option("--method");
        var posted = method is null
            ? line.Option("--body") is not null || line.Option("--form") is not null
            : string.Equals(method.Trim(), "POST", StringComparison.OrdinalIgnoreCase);
        return posted && (line.Operands[0] == FeedbackRoute
            ? line.Option("--body") is not null && line.Option("--form") is null
            : AttachmentsOf(line.Operands[0]) is not null && line.Option("--form") is not null && line.Option("--body") is null);
    }

    /// <summary>The request a path adds a file to, <c>/v3/support/jason-feedback/&lt;id&gt;/attachments</c>, or null for any other path.</summary>
    public static string? AttachmentsOf(string path)
    {
        const string Tail = "/attachments";
        var head = FeedbackRoute + "/";
        if (!path.StartsWith(head, StringComparison.Ordinal) || !path.EndsWith(Tail, StringComparison.Ordinal))
        {
            return null;
        }

        var id = Uri.UnescapeDataString(path[head.Length..^Tail.Length]);
        return id.Length == 0 || id.Contains('/', StringComparison.Ordinal) ? null : id;
    }

    /// <summary>Whether the command line names stdin as the contact, the message, the name, the fields, the filters or a raw call's body, the six things ever read from there.</summary>
    public static bool ReadsStdin(IReadOnlyList<string> rest)
    {
        for (var at = 0; at < rest.Count - 1; at++)
        {
            if (StdinOptions.Contains(rest[at]) && rest[at + 1] == "-")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The ids and options of one command line, or the usage error commander would print for it.</summary>
    public static Parsed Parse(string command, IReadOnlyList<string> rest)
    {
        var (count, values, switches) = Grammar[command];
        var operands = new List<string>();
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var on = new HashSet<string>(StringComparer.Ordinal);

        for (var at = 0; at < rest.Count; at++)
        {
            var token = rest[at];
            if (!token.StartsWith("--", StringComparison.Ordinal))
            {
                operands.Add(token);
                continue;
            }

            if (switches.Contains(token))
            {
                on.Add(token);
                continue;
            }

            if (!values.Contains(token))
            {
                return Parsed.Usage($"unknown option '{token}'");
            }

            if (at + 1 >= rest.Count)
            {
                return Parsed.Usage($"option '{token}' argument missing");
            }

            options[token] = rest[++at];
        }

        if (count == OptionalId ? operands.Count > 1 : operands.Count != count)
        {
            return Parsed.Usage(operands.Count < count ? "missing required argument" : $"too many arguments for '{command}'");
        }

        return new Parsed(operands, options, on, null);
    }
}

/// <summary>One parsed command line: its ids, its options, its switches — or the usage error instead.</summary>
internal sealed record Parsed(
    IReadOnlyList<string> Operands,
    IReadOnlyDictionary<string, string> Options,
    IReadOnlySet<string> Switches,
    string? UsageError)
{
    public static Parsed Usage(string message) =>
        new([], new Dictionary<string, string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal), message);

    public string? Option(string name) => Options.TryGetValue(name, out var value) ? value : null;

    public bool Has(string name) => Switches.Contains(name);
}
