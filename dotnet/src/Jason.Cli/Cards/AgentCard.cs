using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The report card of one agent, <c>show_agent</c>: its status, where its people stand now (<c>campaign.summary</c>), the
/// last <see cref="Days"/> days of activity (<c>campaign.activity</c>, <c>reply.count</c>) and what waits in it. A first
/// cut: the counts and the rows; the card's series come later.
/// </summary>
internal static class AgentCard
{
    /// <summary>Desktop's thirty days: the calendar days back from today, today included.</summary>
    public const int Days = 30;

    public const int Rows = 10;

    private static readonly string[] Standings = ["people", "waiting", "failed", "working", "new", "idle", "sequence", "out", "paused", "finished", "removed"];

    public static async Task<CardAnswer> BuildAsync(CardReads reads, string campaignId, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        var campaign = await reads.ReadAsync(Operations.CampaignGet, RequestBody.Empty().Set("campaign_id", campaignId), cancellationToken).ConfigureAwait(false);
        if (campaign.Code == "campaign_not_found")
        {
            return CardAnswer.Refused("This agent is not in this installation; `jason campaign list` lists the agents.");
        }

        var since = CardReads.MidnightBefore(now, zone, Days - 1);
        JsonObject Named() => RequestBody.Empty().Set("campaign_ids", new JsonArray(campaignId));
        var summary = reads.ReadAsync(Operations.CampaignSummary, Named().Set("exclude_archived_contacts", true), cancellationToken);
        var activity = reads.ReadAsync(
            Operations.CampaignActivity,
            Named().Set("since", CardReads.Moment(since)).Set("until", CardReads.Moment(now)).Set("exclude_archived_contacts", true),
            cancellationToken);
        var replies = reads.ReadAsync(Operations.ReplyCount, Named().Set("since", CardReads.Moment(since)).Set("until", CardReads.Moment(now)), cancellationToken);
        var waiting = CardFacts.WaitingAsync(reads, campaignId, cancellationToken);
        await Task.WhenAll(summary, activity, replies, waiting).ConfigureAwait(false);

        var row = ((await summary.ConfigureAwait(false)).Body?["campaigns"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault();
        JsonObject? standing = null;
        if (row is not null)
        {
            standing = [];
            foreach (var key in Standings)
            {
                standing[key] = CardFacts.Int(row[key]);
            }
        }

        var counts = (await activity.ConfigureAwait(false)).Body?["total"];
        var contacted = CardFacts.Int(counts?["contacted"]);
        var replied = CardFacts.Int(counts?["replied"]);
        var judged = await replies.ConfigureAwait(false);
        var (approvals, questions) = await waiting.ConfigureAwait(false);
        var name = CardFacts.Text(campaign.Body?["name"]) ?? campaignId;
        var status = CardFacts.Text(campaign.Body?["status"]);

        var waitingFacts = CardFacts.Waiting(approvals, questions, Rows);
        waitingFacts["approvals"] = approvals.Body is null ? null : CardFacts.Items(approvals).Count;
        waitingFacts["questions"] = questions.Body is null ? null : CardFacts.Items(questions).Count;
        waitingFacts["approvals_more"] = CardFacts.More(approvals);
        waitingFacts["questions_more"] = CardFacts.More(questions);

        var said = new List<string> { status is null ? $"{name}." : $"{name} is {status}." };
        if (standing?["people"] is { } people)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"{CardFacts.Count(people.GetValue<int>(), "person", "people")}, {standing["waiting"]} waiting on you."));
        }

        if (contacted is { } c && replied is { } r)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"In the last {Days} days {c} contacted and {r} replied."));
        }

        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "agent",
            ["summary"] = string.Join(' ', said),
            ["as_of"] = CardReads.Moment(now),
            ["campaign"] = new JsonObject { ["id"] = campaignId, ["name"] = name, ["status"] = status },
            ["now"] = standing,
            ["last_30_days"] = new JsonObject
            {
                ["since"] = CardReads.Moment(since),
                ["until"] = CardReads.Moment(now),
                ["contacted"] = contacted,
                ["replied"] = replied,
                ["reply_rate"] = CardFacts.Rate(replied, contacted),
                ["bounced"] = CardFacts.Int(counts?["bounced"]),
                ["opted_out"] = CardFacts.Int(counts?["opted_out"]),
                // As the agent's Results tab counts them: a category no reply was judged as is none.
                ["interested"] = CardFacts.Threads(judged, CardFacts.Interested, absent: 0),
                ["meetings_booked"] = CardFacts.Threads(judged, CardFacts.MeetingBooked, absent: 0),
            },
            ["waiting"] = waitingFacts,
        });
    }
}
