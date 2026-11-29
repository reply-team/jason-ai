using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The Today card, <c>show_today</c>: what waits, and the last <see cref="Days"/> days by day in the machine's zone, across
/// every agent not archived, people of archived campaigns left out as Desktop's Dashboard leaves them out. Every number
/// comes from an operation a verb has: <c>approval.list</c>, <c>decision.list</c>, <c>campaign.activity</c>,
/// <c>campaign.activity_by_period</c> and <c>reply.count</c>. A read that failed leaves its number null.
/// </summary>
internal static class TodayCard
{
    public const int Days = 14;

    /// <summary>How many waiting rows the card lists, questions first.</summary>
    public const int Rows = 10;

    public static async Task<CardAnswer> BuildAsync(CardReads reads, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        var zoneName = CardReads.ZoneName(zone);

        // A zone with no IANA name is asked for in UTC, so its window is cut in UTC too and the buckets begin where it does.
        if (zoneName == "UTC")
        {
            zone = TimeZoneInfo.Utc;
        }

        var since = CardReads.MidnightBefore(now, zone, Days - 1);
        var lastStart = now.AddHours(-24);
        var priorStart = now.AddHours(-48);

        JsonObject Window(DateTimeOffset from, DateTimeOffset to) =>
            RequestBody.Empty().Set("since", CardReads.Moment(from)).Set("until", CardReads.Moment(to));
        JsonObject People(DateTimeOffset from, DateTimeOffset to) => Window(from, to).Set("exclude_archived_contacts", true);
        JsonObject Series(string count) => RequestBody.Empty()
            .Set("count", count)
            .Set("period", "day")
            .Set("since", CardReads.Moment(since))
            .Set("until", CardReads.Moment(now))
            .Set("zone", zoneName)
            .Set("exclude_archived_contacts", true);

        var waiting = CardFacts.WaitingAsync(reads, null, cancellationToken);
        var activity = reads.ReadAsync(Operations.CampaignActivity, People(since, now), cancellationToken);
        var contactedSeries = reads.ReadAsync(Operations.CampaignActivityByPeriod, Series("contacted"), cancellationToken);
        var repliedSeries = reads.ReadAsync(Operations.CampaignActivityByPeriod, Series("replied"), cancellationToken);
        var replies = reads.ReadAsync(Operations.ReplyCount, Window(since, now), cancellationToken);
        var lastActivity = reads.ReadAsync(Operations.CampaignActivity, People(lastStart, now), cancellationToken);
        var priorActivity = reads.ReadAsync(Operations.CampaignActivity, People(priorStart, lastStart), cancellationToken);
        var lastReplies = reads.ReadAsync(Operations.ReplyCount, Window(lastStart, now), cancellationToken);
        var priorReplies = reads.ReadAsync(Operations.ReplyCount, Window(priorStart, lastStart), cancellationToken);
        // The pane's recent activity: the journal's newest lines of the window, newest first, as `jason journal list` reads them.
        var journal = reads.ReadAsync(
            Operations.JournalList,
            RequestBody.Empty().Set("since", CardReads.Moment(since)).Set("limit", RecentLines).Set("kinds", new JsonArray(RecentKinds.Select(kind => (JsonNode)kind).ToArray())),
            cancellationToken);
        await Task.WhenAll(waiting, activity, contactedSeries, repliedSeries, replies, lastActivity, priorActivity, lastReplies, priorReplies, journal).ConfigureAwait(false);

        var (approvals, questions) = await waiting.ConfigureAwait(false);
        var total = (await activity.ConfigureAwait(false)).Body?["total"];
        var last = (await lastActivity.ConfigureAwait(false)).Body?["total"];
        var prior = (await priorActivity.ConfigureAwait(false)).Body?["total"];
        int? Of(JsonNode? counts, string key) => CardFacts.Int(counts?[key]);

        var contacted = Of(total, "contacted");
        var replied = Of(total, "replied");
        var judged = await replies.ConfigureAwait(false);
        var judgedLast = await lastReplies.ConfigureAwait(false);
        var judgedPrior = await priorReplies.ConfigureAwait(false);

        var card = new JsonObject
        {
            ["card"] = "today",
            ["summary"] = null,
            ["as_of"] = CardReads.Moment(now),
            ["zone"] = zoneName,
            ["window"] = new JsonObject { ["since"] = CardReads.Moment(since), ["until"] = CardReads.Moment(now), ["days"] = Days },
            ["needs"] = new JsonObject
            {
                ["approvals"] = approvals.Body is null ? null : CardFacts.Items(approvals).Count,
                ["questions"] = questions.Body is null ? null : CardFacts.Items(questions).Count,
                ["approvals_more"] = CardFacts.More(approvals),
                ["questions_more"] = CardFacts.More(questions),
            },
            ["contacted"] = new JsonObject
            {
                ["total"] = contacted,
                ["series"] = CardFacts.SeriesOf(await contactedSeries.ConfigureAwait(false)),
                ["trend"] = CardFacts.Trend(Of(last, "contacted"), Of(prior, "contacted")),
            },
            ["replied"] = new JsonObject
            {
                ["total"] = replied,
                ["series"] = CardFacts.SeriesOf(await repliedSeries.ConfigureAwait(false)),
                ["trend"] = CardFacts.Trend(Of(last, "replied"), Of(prior, "replied")),
                ["reply_rate"] = CardFacts.Rate(replied, contacted),
            },
            ["interested"] = new JsonObject
            {
                ["total"] = CardFacts.Threads(judged, CardFacts.Interested, absent: null),
                ["trend"] = CardFacts.Trend(CardFacts.Threads(judgedLast, CardFacts.Interested, absent: 0), CardFacts.Threads(judgedPrior, CardFacts.Interested, absent: 0)),
            },
            ["meetings_booked"] = new JsonObject
            {
                ["total"] = CardFacts.Threads(judged, CardFacts.MeetingBooked, absent: null),
                ["trend"] = CardFacts.Trend(CardFacts.Threads(judgedLast, CardFacts.MeetingBooked, absent: 0), CardFacts.Threads(judgedPrior, CardFacts.MeetingBooked, absent: 0)),
            },
            ["bounced"] = new JsonObject { ["total"] = Of(total, "bounced") },
            ["waiting"] = CardFacts.Waiting(approvals, questions, Rows),
            ["recent"] = Recent(await journal.ConfigureAwait(false)),
        };
        card["summary"] = Summary(approvals, questions, contacted, replied, CardFacts.Rate(replied, contacted));
        return CardAnswer.Of(card);
    }

    /// <summary>How many of the journal's newest lines the card is given; the page words those its feed knows and shows six.</summary>
    private const int RecentLines = 50;

    /// <summary>The kinds Desktop's feed has words for, from <c>recent-kinds.txt</c> beside this file, which the page's tests hold to the feed.</summary>
    private static readonly string[] RecentKinds = ReadKinds();

    private static string[] ReadKinds()
    {
        using var stream = typeof(TodayCard).Assembly.GetManifestResourceStream("Jason.Cli.Cards.recent-kinds.txt")
            ?? throw new InvalidOperationException("The recent activity's kinds are not embedded in the CLI.");
        using var reader = new StreamReader(stream);
        return [.. reader.ReadToEnd().Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#')];
    }

    /// <summary>
    /// Each line of an agent, with only what Desktop's feed words it by: its id, moment and kind, the agent, the work's
    /// operation or role, and who wrote it. Never what it says (old, new, reason) or the person it is about. Null where the
    /// read failed.
    /// </summary>
    private static JsonArray? Recent(CardRead read)
    {
        if (read.Body?["items"] is not JsonArray items)
        {
            return null;
        }

        return new JsonArray(items.OfType<JsonObject>()
            .Where(line => CardFacts.Text(line["campaign_id"]) is not null)
            .Select(line => (JsonNode)new JsonObject
            {
                ["id"] = CardFacts.Text(line["id"]),
                ["ts"] = CardFacts.Text(line["ts"]),
                ["kind"] = CardFacts.Text(line["kind"]),
                ["campaign_id"] = CardFacts.Text(line["campaign_id"]),
                ["campaign_name"] = CardFacts.Text(line["campaign_name"]),
                ["work_item_id"] = CardFacts.Text(line["work_item_id"]),
                ["work_item_operation"] = CardFacts.Text(line["work_item_operation"]),
                ["work_item_role"] = CardFacts.Text(line["work_item_role"]),
                ["actor"] = Actor(line["actor"]),
                // The role an attempt acted in: the one name the feed gives an attempt's line, never its id.
                ["actor_role"] = CardFacts.Text(line["actor_role"]),
            })
            .ToArray());
    }

    /// <summary>The actor types whose ids the runtime names itself; any other actor, a person above all, goes with its type alone.</summary>
    private static readonly HashSet<string> NamedByTheRuntime = new(StringComparer.Ordinal) { "role", "attempt", "plugin" };

    /// <summary>
    /// A line's actor: its type, and its id only where the runtime names it. A person's id is the name they gave, which
    /// a diagnostic bundle withholds by default, so it never reaches a card.
    /// </summary>
    private static JsonObject Actor(JsonNode? actor)
    {
        var type = CardFacts.Text(actor?["type"]);
        return new JsonObject
        {
            ["type"] = type,
            ["id"] = type is not null && NamedByTheRuntime.Contains(type) ? CardFacts.Text(actor?["id"]) : null,
        };
    }

    private static string Summary(CardRead approvals, CardRead questions, int? contacted, int? replied, double? rate)
    {
        var needs = CardFacts.NeedsSentence(approvals, questions) ?? "What waits for your decision could not be read.";
        if (contacted is not { } people || replied is not { } answered)
        {
            return needs + string.Create(CultureInfo.InvariantCulture, $" The last {Days} days' counts could not be read.");
        }

        var contactedWords = people == 1 ? "1 person was contacted" : string.Create(CultureInfo.InvariantCulture, $"{people} people were contacted");
        var rateWords = rate is { } percent ? string.Create(CultureInfo.InvariantCulture, $" ({percent:0.#}% reply rate)") : string.Empty;
        return needs + string.Create(CultureInfo.InvariantCulture, $" In the last {Days} days {contactedWords} and {answered} replied{rateWords}.");
    }
}
