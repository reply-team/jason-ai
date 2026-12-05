using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The Agent report, <c>show_agent</c>: Jason Desktop's status card with numbers for one agent. Its status; where its
/// people stand now (<c>campaign.summary</c>); the last <see cref="Days"/> days over the Results tab's own window
/// (<c>campaign.activity</c> for the totals, <c>campaign.activity_by_period</c> for a daily point of Contacted and of
/// Replied in the machine's zone, <c>reply.count</c> for the categories, counted as the Results tab counts them); how its
/// sends are decided now (<c>campaign.get</c>'s modes in force); and what waits in it. A read that failed leaves its part
/// null; the page draws a dash there. For a client that draws the page, its result carries the Agents card in
/// <c>_meta</c>, the channel the model is not handed, so the page can move to the list in its own frame.
/// </summary>
internal static class AgentCard
{
    /// <summary>Desktop's thirty days: the calendar days back from today, today included.</summary>
    public const int Days = 30;

    public const int Rows = 10;

    private static readonly string[] Standings = ["people", "waiting", "failed", "working", "new", "idle", "sequence", "out", "paused", "finished", "removed"];

    /// <summary>
    /// The report of one agent; with <paramref name="page"/>, for a client that draws the cards' page, its <c>_meta</c>
    /// carries the Agents card and its rows' reports, and without it neither is read.
    /// </summary>
    public static async Task<CardAnswer> BuildAsync(CardReads reads, string campaignId, DateTimeOffset now, TimeZoneInfo zone, bool page, CancellationToken cancellationToken)
    {
        var campaign = await reads.ReadAsync(Operations.CampaignGet, RequestBody.Empty().Set("campaign_id", campaignId), cancellationToken).ConfigureAwait(false);
        if (campaign.Code == "campaign_not_found")
        {
            return CardAnswer.Refused("This agent is not in this installation; `jason campaign list` lists the agents.");
        }

        var window = Window.Of(now, zone);
        JsonObject Named() => RequestBody.Empty().Set("campaign_ids", new JsonArray(campaignId));

        var summary = reads.ReadAsync(Operations.CampaignSummary, Named().Set("exclude_archived_contacts", true), cancellationToken);
        var activity = reads.ReadAsync(Operations.CampaignActivity, window.Body(Named()).Set("exclude_archived_contacts", true), cancellationToken);
        var contactedSeries = reads.ReadAsync(Operations.CampaignActivityByPeriod, window.Series(campaignId, "contacted"), cancellationToken);
        var repliedSeries = reads.ReadAsync(Operations.CampaignActivityByPeriod, window.Series(campaignId, "replied"), cancellationToken);
        var replies = reads.ReadAsync(Operations.ReplyCount, window.Body(Named()), cancellationToken);
        var waiting = CardFacts.WaitingAsync(reads, campaignId, cancellationToken);

        // The Agents card, with its rows' reports, in the page-only channel, so "All agents" and a row's Open move inside
        // this card's own frame (A10.5); for a client that draws no page, not read at all.
        var list = page ? AgentsCard.ReadAsync(reads, null, now, zone, reports: true, cancellationToken) : null;
        Task[] reading = list is null
            ? [summary, activity, contactedSeries, repliedSeries, replies, waiting]
            : [summary, activity, contactedSeries, repliedSeries, replies, waiting, list];
        await Task.WhenAll(reading).ConfigureAwait(false);

        var (approvals, questions) = await waiting.ConfigureAwait(false);
        var card = Compose(
            new Facts(
                campaign,
                await summary.ConfigureAwait(false),
                await activity.ConfigureAwait(false),
                await contactedSeries.ConfigureAwait(false),
                await repliedSeries.ConfigureAwait(false),
                await replies.ConfigureAwait(false),
                approvals,
                questions),
            now,
            window);
        if (list is null)
        {
            return CardAnswer.Of(card);
        }

        var agents = await list.ConfigureAwait(false);
        var meta = new JsonObject { [AgentsCard.ListKey] = agents.Card };
        if (agents.Meta?[AgentsCard.ReportsKey] is { } reports)
        {
            meta[AgentsCard.ReportsKey] = reports.DeepClone();
        }

        return CardAnswer.Of(card) with { Meta = meta };
    }

    /// <summary>
    /// The reads one Agent report is made of: its campaign; its people now (<c>campaign.summary</c>, its row first); the
    /// window's totals (<c>campaign.activity</c>, its <c>total</c>); the two daily series; the replies judged
    /// (<c>reply.count</c>, its <c>total</c>); and what waits in it. Read for one agent by <see cref="BuildAsync"/>, or cut
    /// for each row from the reads the Agents card shares.
    /// </summary>
    internal sealed record Facts(CardRead Campaign, CardRead Summary, CardRead Activity, CardRead ContactedSeries, CardRead RepliedSeries, CardRead Replies, CardRead Approvals, CardRead Questions);

    /// <summary>The window every Agent report is read over: the machine's zone by its IANA name, UTC where it has none, from its midnight <see cref="Days"/> - 1 days back to now.</summary>
    internal sealed record Window(string ZoneName, DateTimeOffset Since, DateTimeOffset Until)
    {
        public static Window Of(DateTimeOffset now, TimeZoneInfo zone)
        {
            var zoneName = CardReads.ZoneName(zone);

            // A zone with no IANA name is asked for in UTC, so its window is cut in UTC too and the buckets begin where it does.
            return new Window(zoneName, CardReads.MidnightBefore(now, zoneName == "UTC" ? TimeZoneInfo.Utc : zone, Days - 1), now);
        }

        public JsonObject Body(JsonObject body) => body.Set("since", CardReads.Moment(Since)).Set("until", CardReads.Moment(Until));

        public JsonObject Series(string campaignId, string count) => Body(RequestBody.Empty().Set("campaign_ids", new JsonArray(campaignId)))
            .Set("count", count)
            .Set("period", "day")
            .Set("zone", ZoneName)
            .Set("exclude_archived_contacts", true);
    }

    /// <summary>The Agent report from its reads: the one place its rules are written, for <c>show_agent</c> and for every report the Agents card carries.</summary>
    internal static JsonObject Compose(Facts read, DateTimeOffset now, Window window)
    {
        var campaign = read.Campaign;
        var row = (read.Summary.Body?["campaigns"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault();
        JsonObject? standing = null;
        if (row is not null)
        {
            standing = [];
            foreach (var key in Standings)
            {
                standing[key] = CardFacts.Int(row[key]);
            }

            // "In the sequence" counts nothing until a sequence is linked, so Desktop shows it only once one is.
            standing["sequence_linked"] = row["sequence_linked"] is JsonValue linked && linked.GetValueKind() == System.Text.Json.JsonValueKind.True;
        }

        var counts = read.Activity.Body?["total"];
        var contacted = CardFacts.Int(counts?["contacted"]);
        var replied = CardFacts.Int(counts?["replied"]);
        var judged = read.Replies;
        var (approvals, questions) = (read.Approvals, read.Questions);
        var name = CardFacts.Text(campaign.Body?["name"]);
        // The agent as the runtime answered it: the argument only names it.
        var id = CardFacts.Text(campaign.Body?["id"]);
        var status = CardFacts.Text(campaign.Body?["status"]);

        var waitingFacts = CardFacts.Waiting(approvals, questions, Rows);
        waitingFacts["approvals"] = approvals.Body is null ? null : CardFacts.Items(approvals).Count;
        waitingFacts["questions"] = questions.Body is null ? null : CardFacts.Items(questions).Count;
        waitingFacts["approvals_more"] = CardFacts.More(approvals);
        waitingFacts["questions_more"] = CardFacts.More(questions);

        // The summary names the agent by its id: its name is free text, a member of the object where it reads as data.
        var named = id ?? "whose id was not read";
        var said = new List<string> { status is null ? $"The agent {named}." : $"The agent {named} is {status}." };
        if (standing?["people"] is { } people)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"{CardFacts.Count(people.GetValue<int>(), "person", "people")}, {standing["waiting"]} waiting on you."));
        }

        if (contacted is { } c && replied is { } r)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"In the last {Days} days {c} contacted and {r} replied."));
        }

        if (CardFacts.NeedsSentence(approvals, questions) is { } needs)
        {
            said.Add(needs);
        }

        return new JsonObject
        {
            ["card"] = "agent",
            ["summary"] = string.Join(' ', said),
            ["as_of"] = CardReads.Moment(now),
            ["zone"] = window.ZoneName,
            ["campaign"] = new JsonObject { ["id"] = id, ["name"] = name, ["status"] = status },
            ["send_modes"] = Modes(campaign.Body?["send_modes_in_force"] as JsonObject),
            ["now"] = standing,
            ["last_30_days"] = new JsonObject
            {
                ["since"] = CardReads.Moment(window.Since),
                ["until"] = CardReads.Moment(window.Until),
                ["contacted"] = new JsonObject
                {
                    ["total"] = contacted,
                    ["series"] = CardFacts.SeriesOf(read.ContactedSeries),
                },
                ["replied"] = new JsonObject
                {
                    ["total"] = replied,
                    ["series"] = CardFacts.SeriesOf(read.RepliedSeries),
                    ["reply_rate"] = CardFacts.Rate(replied, contacted),
                },
                ["bounced"] = CardFacts.Int(counts?["bounced"]),
                ["opted_out"] = CardFacts.Int(counts?["opted_out"]),

                // As the agent's Results tab counts them: a category no reply was judged as is none.
                ["interested"] = CardFacts.Threads(judged, CardFacts.Interested, absent: 0),
                ["meetings_booked"] = CardFacts.Threads(judged, CardFacts.MeetingBooked, absent: 0),
            },
            ["waiting"] = waitingFacts,
        };
    }

    /// <summary>How a send to each kind of person is decided now, the mode and where it comes from; null where the runtime did not say.</summary>
    internal static JsonObject? Modes(JsonObject? inForce)
    {
        if (inForce?["cold"] is not JsonObject cold || inForce["warm"] is not JsonObject warm)
        {
            return null;
        }

        JsonObject Mode(JsonObject mode) => new() { ["mode"] = CardFacts.Text(mode["mode"]), ["source"] = CardFacts.Text(mode["source"]) };
        return new JsonObject { ["cold"] = Mode(cold), ["warm"] = Mode(warm) };
    }
}
