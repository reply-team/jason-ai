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
        await Task.WhenAll(waiting, activity, contactedSeries, repliedSeries, replies, lastActivity, priorActivity, lastReplies, priorReplies).ConfigureAwait(false);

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
                ["series"] = SeriesOf(await contactedSeries.ConfigureAwait(false)),
                ["trend"] = CardFacts.Trend(Of(last, "contacted"), Of(prior, "contacted")),
            },
            ["replied"] = new JsonObject
            {
                ["total"] = replied,
                ["series"] = SeriesOf(await repliedSeries.ConfigureAwait(false)),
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
        };
        card["summary"] = Summary(approvals, questions, contacted, replied, CardFacts.Rate(replied, contacted));
        return CardAnswer.Of(card);
    }

    /// <summary>A day's start and its count, for each day of the window; null where the read failed.</summary>
    private static JsonArray? SeriesOf(CardRead read)
    {
        if (read.Body?["buckets"] is not JsonArray buckets)
        {
            return null;
        }

        return new JsonArray(buckets.OfType<JsonObject>()
            .Select(bucket => (JsonNode)new JsonObject { ["start"] = CardFacts.Text(bucket["start"]), ["value"] = CardFacts.Int(bucket["value"]) })
            .ToArray());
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
