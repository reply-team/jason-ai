using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>The pieces every card is made of: the waiting lists and their rows, counts and rates, as Jason Desktop counts them.</summary>
internal static class CardFacts
{
    /// <summary>One page of a waiting list is read, as large as the runtime gives; a further page makes the count "more".</summary>
    public const int ListLimit = 1000;

    /// <summary>The reply categories the Interested and Meetings booked tiles count, compared exactly as the skills write them.</summary>
    public const string Interested = "interested";

    public const string MeetingBooked = "meeting_booked";

    /// <summary>Desktop's words for an operation that waits for approval; any other is shown as its code.</summary>
    private static readonly Dictionary<string, string> OperationWords = new(StringComparer.Ordinal)
    {
        ["message.send"] = "Message",
        ["conversation.reply"] = "Reply",
        ["social_invitation.send"] = "LinkedIn invite",
        ["campaign.activate"] = "Start sequence",
        ["campaign.enroll"] = "Add to sequence",
        ["enrollment.stop"] = "Stop sequence",
        ["audience.search"] = "Find people",
    };

    public static string Words(string operation) => OperationWords.GetValueOrDefault(operation, operation);

    public static int? Int(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<int>(out var number) ? number : null;

    public static string? Text(JsonNode? node) => McpServer.Text(node);

    /// <summary>The pending approvals and questions, in every campaign or in one: both lists, read side by side.</summary>
    public static async Task<(CardRead Approvals, CardRead Questions)> WaitingAsync(CardReads reads, string? campaignId, CancellationToken cancellationToken)
    {
        var body = RequestBody.Empty().Set("status", "pending").Set("campaign_id", campaignId).Set("limit", ListLimit);
        var approvals = reads.ReadAsync(Operations.ApprovalList, body, cancellationToken);
        var questions = reads.ReadAsync(Operations.DecisionList, (JsonObject)body.DeepClone(), cancellationToken);
        return (await approvals.ConfigureAwait(false), await questions.ConfigureAwait(false));
    }

    public static JsonArray Items(CardRead page) => page.Body?["items"] as JsonArray ?? [];

    public static bool More(CardRead page) => page.Body?["next_cursor"] is JsonValue;

    /// <summary>The rows of what waits, questions first, each list in the runtime's order: what each is, to whom, where, since when. Never a body.</summary>
    public static List<JsonObject> Rows(CardRead approvals, CardRead questions)
    {
        var rows = new List<JsonObject>();
        foreach (var question in Items(questions).OfType<JsonObject>())
        {
            rows.Add(new JsonObject
            {
                ["kind"] = "question",
                ["id"] = Text(question["id"]),
                ["title"] = Text(question["question"]),
                ["to"] = Text(question["contact_name"]),
                ["campaign"] = Campaign(question),
                ["since"] = Text(question["raised_at"]),
            });
        }

        foreach (var approval in Items(approvals).OfType<JsonObject>())
        {
            var operation = Text(approval["operation"]) ?? string.Empty;
            rows.Add(new JsonObject
            {
                ["kind"] = "approval",
                ["id"] = Text(approval["id"]),
                ["operation"] = operation,
                ["title"] = Words(operation),
                ["to"] = Text(approval["contact_name"]),
                ["campaign"] = Campaign(approval),
                ["since"] = Text(approval["requested_at"]),
            });
        }

        return rows;
    }

    /// <summary>The rows shown, at most <paramref name="shown"/>, and how many waiting items are not among them.</summary>
    public static JsonObject Waiting(CardRead approvals, CardRead questions, int shown)
    {
        var rows = Rows(approvals, questions);
        return new JsonObject
        {
            ["rows"] = new JsonArray(rows.Take(shown).Select(row => (JsonNode)row).ToArray()),
            ["not_shown"] = Math.Max(0, rows.Count - shown),
        };
    }

    private static JsonObject Campaign(JsonObject row) => new()
    {
        ["id"] = Text(row["campaign_id"]),
        ["name"] = Text(row["campaign_name"]),
    };

    /// <summary>One count over contacted as a percentage to one decimal, Desktop's rate; null when nobody was contacted.</summary>
    public static double? Rate(int? count, int? contacted) =>
        count is { } part && contacted is > 0 ? Math.Round(part * 1000.0 / contacted.Value, MidpointRounding.AwayFromZero) / 10 : null;

    /// <summary>The conversations judged to be in one category; none where the read holds no entry for it, null where the read failed.</summary>
    public static int? Threads(CardRead replies, string category)
    {
        if (replies.Body?["total"] is not JsonObject total)
        {
            return null;
        }

        var entry = (total["categories"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(each => Text(each["category"]) == category);
        return entry is null ? 0 : Int(entry["threads"]);
    }

    /// <summary>The last 24 hours against the 24 before; null while either window is unknown.</summary>
    public static JsonObject? Trend(int? last, int? prior) =>
        last is { } now && prior is { } before ? new JsonObject { ["last_24h"] = now, ["prior_24h"] = before } : null;

    public static string Count(int n, string one, string many) =>
        string.Create(CultureInfo.InvariantCulture, $"{n} {(n == 1 ? one : many)}");

    /// <summary>
    /// What waits, in a sentence: "2 approvals and 1 question wait for your decision.", with "+" after a count that has a
    /// further page; null when either list could not be read.
    /// </summary>
    public static string? NeedsSentence(CardRead approvals, CardRead questions, string where = "")
    {
        if (approvals.Body is null || questions.Body is null)
        {
            return null;
        }

        var a = Items(approvals).Count;
        var q = Items(questions).Count;
        if (a == 0 && q == 0)
        {
            return $"Nothing waits for your decision{where}.";
        }

        var parts = new List<string>();
        if (a > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{a}{(More(approvals) ? "+" : string.Empty)} {(a == 1 && !More(approvals) ? "approval" : "approvals")}"));
        }

        if (q > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{q}{(More(questions) ? "+" : string.Empty)} {(q == 1 && !More(questions) ? "question" : "questions")}"));
        }

        var verb = a + q == 1 && !More(approvals) && !More(questions) ? "waits" : "wait";
        return $"{string.Join(" and ", parts)} {verb} for your decision{where}.";
    }
}

/// <summary>
/// The mark of an item a card showed whole: what the person read, held so that a later press decides only that text.
/// </summary>
/// <remarks>
/// Algorithm "m1": each field the card served, in a fixed order, is written as its length in UTF-16 code units, a colon
/// and the field itself, or as "~" when it is absent; the fields are joined by a line feed; the mark is "m1-" and the
/// first 16 lowercase hexadecimal digits of the SHA-256 of that text's UTF-8 bytes. JavaScript's <c>String.length</c>
/// counts the same code units, so a reader in Node reproduces it from the same read. Not a secret and not a signature: a
/// short fingerprint that changes when the text does.
/// </remarks>
internal static class ItemMark
{
    public const string Algorithm = "m1";

    public static string Of(params string?[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var text = string.Join('\n', fields.Select(field => field is null ? "~" : string.Create(CultureInfo.InvariantCulture, $"{field.Length}:{field}")));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Algorithm + "-" + Convert.ToHexStringLower(hash)[..16];
    }
}
