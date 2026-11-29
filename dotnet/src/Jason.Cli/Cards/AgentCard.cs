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
/// null; the page draws a dash there.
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

        var zoneName = CardReads.ZoneName(zone);

        // A zone with no IANA name is asked for in UTC, so its window is cut in UTC too and the buckets begin where it does.
        if (zoneName == "UTC")
        {
            zone = TimeZoneInfo.Utc;
        }

        var since = CardReads.MidnightBefore(now, zone, Days - 1);
        JsonObject Named() => RequestBody.Empty().Set("campaign_ids", new JsonArray(campaignId));
        JsonObject Window() => Named().Set("since", CardReads.Moment(since)).Set("until", CardReads.Moment(now));
        JsonObject Series(string count) => Named()
            .Set("count", count)
            .Set("period", "day")
            .Set("since", CardReads.Moment(since))
            .Set("until", CardReads.Moment(now))
            .Set("zone", zoneName)
            .Set("exclude_archived_contacts", true);

        var summary = reads.ReadAsync(Operations.CampaignSummary, Named().Set("exclude_archived_contacts", true), cancellationToken);
        var activity = reads.ReadAsync(Operations.CampaignActivity, Window().Set("exclude_archived_contacts", true), cancellationToken);
        var contactedSeries = reads.ReadAsync(Operations.CampaignActivityByPeriod, Series("contacted"), cancellationToken);
        var repliedSeries = reads.ReadAsync(Operations.CampaignActivityByPeriod, Series("replied"), cancellationToken);
        var replies = reads.ReadAsync(Operations.ReplyCount, Window(), cancellationToken);
        var waiting = CardFacts.WaitingAsync(reads, campaignId, cancellationToken);
        await Task.WhenAll(summary, activity, contactedSeries, repliedSeries, replies, waiting).ConfigureAwait(false);

        var row = ((await summary.ConfigureAwait(false)).Body?["campaigns"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault();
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

        var counts = (await activity.ConfigureAwait(false)).Body?["total"];
        var contacted = CardFacts.Int(counts?["contacted"]);
        var replied = CardFacts.Int(counts?["replied"]);
        var judged = await replies.ConfigureAwait(false);
        var (approvals, questions) = await waiting.ConfigureAwait(false);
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

        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "agent",
            ["summary"] = string.Join(' ', said),
            ["as_of"] = CardReads.Moment(now),
            ["zone"] = zoneName,
            ["campaign"] = new JsonObject { ["id"] = id, ["name"] = name, ["status"] = status },
            ["send_modes"] = Modes(campaign.Body?["send_modes_in_force"] as JsonObject),
            ["now"] = standing,
            ["last_30_days"] = new JsonObject
            {
                ["since"] = CardReads.Moment(since),
                ["until"] = CardReads.Moment(now),
                ["contacted"] = new JsonObject
                {
                    ["total"] = contacted,
                    ["series"] = CardFacts.SeriesOf(await contactedSeries.ConfigureAwait(false)),
                },
                ["replied"] = new JsonObject
                {
                    ["total"] = replied,
                    ["series"] = CardFacts.SeriesOf(await repliedSeries.ConfigureAwait(false)),
                    ["reply_rate"] = CardFacts.Rate(replied, contacted),
                },
                ["bounced"] = CardFacts.Int(counts?["bounced"]),
                ["opted_out"] = CardFacts.Int(counts?["opted_out"]),

                // As the agent's Results tab counts them: a category no reply was judged as is none.
                ["interested"] = CardFacts.Threads(judged, CardFacts.Interested, absent: 0),
                ["meetings_booked"] = CardFacts.Threads(judged, CardFacts.MeetingBooked, absent: 0),
            },
            ["waiting"] = waitingFacts,
        });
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
