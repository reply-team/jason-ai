using System.Globalization;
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

    public static int? Int(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<int>(out var number) ? number : null;

    public static string? Text(JsonNode? node) => McpServer.Text(node);

    /// <summary>The pending approvals and questions, in every campaign or in one: both lists, read side by side.</summary>
    public static async Task<(CardRead Approvals, CardRead Questions)> WaitingAsync(CardReads reads, string? campaignId, CancellationToken cancellationToken)
    {
        var body = RequestBody.Empty().Set("status", "pending").Set("campaign_id", campaignId).Set("limit", ListLimit);
        var approvals = reads.ReadAsync(Operations.ApprovalList, body, cancellationToken);
        var questions = reads.ReadAsync(Operations.DecisionList, (JsonObject)body.DeepClone(), cancellationToken);

        // Both awaited together, so one that ends the card leaves the other observed.
        await Task.WhenAll(approvals, questions).ConfigureAwait(false);
        return (await approvals.ConfigureAwait(false), await questions.ConfigureAwait(false));
    }

    public static JsonArray Items(CardRead page) => page.Body?["items"] as JsonArray ?? [];

    public static bool More(CardRead page) => page.Body?["next_cursor"] is JsonValue;

    /// <summary>
    /// The rows of what waits, questions first, each list in the runtime's order: what each is, to whom, where, since when.
    /// Never a body. An approval carries its operation and no title: the page names it in Desktop's own words, which stay
    /// in one place.
    /// </summary>
    public static List<JsonObject> Rows(CardRead approvals, CardRead questions)
    {
        var rows = new List<JsonObject>();
        foreach (var question in Items(questions).OfType<JsonObject>())
        {
            rows.Add(new JsonObject
            {
                ["kind"] = "question",
                ["id"] = Text(question["id"]),
                ["title"] = Cut(Text(question["question"])),
                ["to"] = Text(question["contact_name"]),
                ["campaign"] = Campaign(question),
                ["since"] = Text(question["raised_at"]),
            });
        }

        foreach (var approval in Items(approvals).OfType<JsonObject>())
        {
            rows.Add(new JsonObject
            {
                ["kind"] = "approval",
                ["id"] = Text(approval["id"]),
                ["operation"] = Text(approval["operation"]),
                ["to"] = Text(approval["contact_name"]),
                ["campaign"] = Campaign(approval),
                ["since"] = Text(approval["requested_at"]),
            });
        }

        return rows;
    }

    /// <summary>How long a row's title may be: a row is never an item's body, and the opened question alone carries its sentence whole.</summary>
    public const int TitleLength = 160;

    /// <summary>A row's title, cut to <see cref="TitleLength"/> characters with an ellipsis where it was cut.</summary>
    /// <remarks>The cut never ends inside a character of two units: half of one would ride as a replacement character.</remarks>
    public static string? Cut(string? title) => Cut(title, TitleLength);

    /// <summary>A text cut to <paramref name="length"/> characters by the same rule.</summary>
    public static string? Cut(string? title, int length)
    {
        if (title is null || title.Length <= length)
        {
            return title;
        }

        var kept = length - 3;
        if (char.IsHighSurrogate(title[kept - 1]))
        {
            kept--;
        }

        return string.Concat(title.AsSpan(0, kept), "...");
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

    /// <summary>
    /// One count over contacted as a percentage to one decimal; null when nobody was contacted. Desktop's <c>rateOf</c>
    /// operation for operation (<c>Math.round((count / contacted) * 1000) / 10</c>), so the doubles agree at a midpoint:
    /// 201 of 400 is 50.2 in both.
    /// </summary>
    public static double? Rate(int? count, int? contacted) =>
        count is { } part && contacted is > 0 ? Math.Round(part / (double)contacted.Value * 1000, MidpointRounding.AwayFromZero) / 10 : null;

    /// <summary>
    /// The conversations judged to be in one category; null where the read failed. A category the read holds no entry of
    /// is <paramref name="absent"/>: null where Desktop's Dashboard draws a dash for it, 0 where its trend and the agent's
    /// Results tab count it as none.
    /// </summary>
    public static int? Threads(CardRead replies, string category, int? absent)
    {
        if (replies.Body?["total"] is not JsonObject total)
        {
            return null;
        }

        var entry = (total["categories"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(each => Text(each["category"]) == category);
        return entry is null ? absent : Int(entry["threads"]);
    }

    /// <summary>A day's start and its count, for each day of the window; null where the read failed.</summary>
    public static JsonArray? SeriesOf(CardRead read)
    {
        if (read.Body?["buckets"] is not JsonArray buckets)
        {
            return null;
        }

        return new JsonArray(buckets.OfType<JsonObject>()
            .Select(bucket => (JsonNode)new JsonObject { ["start"] = Text(bucket["start"]), ["value"] = Int(bucket["value"]) })
            .ToArray());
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
        var (aMore, qMore) = (More(approvals), More(questions));
        if (a == 0 && q == 0 && !aMore && !qMore)
        {
            return $"Nothing waits for your decision{where}.";
        }

        // A page with a further one is counted with "+", even where it held none: the Agents card cuts one page of every
        // agent's to each, so an agent's "0+" is not "nothing".
        var parts = new List<string>();
        if (a > 0 || aMore)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{a}{(aMore ? "+" : string.Empty)} {(a == 1 && !aMore ? "approval" : "approvals")}"));
        }

        if (q > 0 || qMore)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{q}{(qMore ? "+" : string.Empty)} {(q == 1 && !qMore ? "question" : "questions")}"));
        }

        var verb = a + q == 1 && !aMore && !qMore ? "waits" : "wait";
        return $"{string.Join(" and ", parts)} {verb} for your decision{where}.";
    }
}
