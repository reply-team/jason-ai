using System.Net;
using System.Text.Json.Nodes;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// <c>show_agent</c>, the Agent report: Desktop's status card with numbers, every number from a read a verb makes,
/// against the stand-in runtime of <see cref="McpServerTests"/>.
/// </summary>
public sealed class AgentCardTests
{
    private const string Agent = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"show_agent\",\"arguments\":{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}}}";

    /// <summary>Thirty days of one count, as the runtime cuts them by day in UTC from 17 September.</summary>
    private static string ThirtyDays()
    {
        var start = DateTimeOffset.Parse("2026-09-17T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var buckets = new JsonArray();
        for (var day = 0; day < 30; day++)
        {
            var from = start.AddDays(day);
            var to = day == 29 ? start.AddDays(29).AddHours(9) : start.AddDays(day + 1);
            buckets.Add(new JsonObject
            {
                ["start"] = from.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture),
                ["end"] = to.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture),
                ["value"] = day % 3,
            });
        }

        return new JsonObject { ["period"] = "day", ["zone"] = "UTC", ["buckets"] = buckets }.ToJsonString();
    }

    [Fact]
    public async Task The_agent_report_carries_the_status_card_with_numbers()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("campaign.activity_by_period", ThirtyDays());

        var result = (await runtime.TranscriptAsync(Agent))[0]["result"]!;
        var card = result["structuredContent"]!;

        Assert.Equal(card["summary"]!.GetValue<string>(), result["content"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("agent", card["card"]!.GetValue<string>());
        Assert.Equal("UTC", card["zone"]!.GetValue<string>());
        Assert.Equal("Spring launch", card["campaign"]!["name"]!.GetValue<string>());
        Assert.Equal("active", card["campaign"]!["status"]!.GetValue<string>());

        // How messages go: the send modes in force, as campaign.get gives them.
        Assert.Equal("every_message", card["send_modes"]!["cold"]!["mode"]!.GetValue<string>());
        Assert.Equal("default", card["send_modes"]!["warm"]!["source"]!.GetValue<string>());

        // Now: campaign.summary's row, whether a sequence is linked included.
        Assert.Equal(12, card["now"]!["people"]!.GetValue<int>());
        Assert.Equal(2, card["now"]!["waiting"]!.GetValue<int>());
        Assert.True(card["now"]!["sequence_linked"]!.GetValue<bool>());

        // The last 30 days: the totals of campaign.activity, the 30 daily points of activity_by_period.
        var month = card["last_30_days"]!;
        Assert.Equal("2026-09-17T00:00:00.000Z", month["since"]!.GetValue<string>());
        Assert.Equal(11, month["contacted"]!["total"]!.GetValue<int>());
        Assert.Equal(30, month["contacted"]!["series"]!.AsArray().Count);
        Assert.Equal(2, month["contacted"]!["series"]![2]!["value"]!.GetValue<int>());
        Assert.Equal("2026-09-19T00:00:00.000Z", month["contacted"]!["series"]![2]!["start"]!.GetValue<string>());
        Assert.Equal(3, month["replied"]!["total"]!.GetValue<int>());
        Assert.Equal(30, month["replied"]!["series"]!.AsArray().Count);
        Assert.Equal(27.3, month["replied"]!["reply_rate"]!.GetValue<double>());
        Assert.Equal(2, month["bounced"]!.GetValue<int>());
        Assert.Equal(2, month["opted_out"]!.GetValue<int>());
        Assert.Equal(1, month["interested"]!.GetValue<int>());
        Assert.Equal(0, month["meetings_booked"]!.GetValue<int>());

        // What waits in this agent.
        Assert.Equal(2, card["waiting"]!["approvals"]!.GetValue<int>());
        Assert.Equal(1, card["waiting"]!["questions"]!.GetValue<int>());

        // What it asked: one agent's reads, the series in the machine's zone from its midnight 29 days back.
        // Its own reads, those that name it: for a client that draws the page, the list it carries in _meta reads every
        // agent beside them.
        var series = Own(runtime, "campaign.activity_by_period");
        Assert.Equal(["contacted", "replied"], series.Select(body => body["count"]!.GetValue<string>()).Order());
        Assert.All(series, body =>
        {
            Assert.Equal(["cmp_01ARZ3NDEKTSV4RRFFQ69G5F01"], body["campaign_ids"]!.AsArray().Select(id => id!.GetValue<string>()));
            Assert.Equal("day", body["period"]!.GetValue<string>());
            Assert.Equal("UTC", body["zone"]!.GetValue<string>());
            Assert.Equal("2026-09-17T00:00:00.000Z", body["since"]!.GetValue<string>());
            Assert.Equal("2026-10-16T09:00:00.000Z", body["until"]!.GetValue<string>());
            Assert.True(body["exclude_archived_contacts"]!.GetValue<bool>());
        });
        Assert.Equal("2026-09-17T00:00:00.000Z", Assert.Single(Own(runtime, "campaign.activity"))["since"]!.GetValue<string>());
        Assert.Single(Own(runtime, "approval.list"));
        Assert.Single(Own(runtime, "decision.list"));

        // As the status card and the Results tab ask: people of archived campaigns left out of the counts of people, and
        // the replies judged over the same window with no such flag.
        Assert.True(Assert.Single(Own(runtime, "campaign.summary"))["exclude_archived_contacts"]!.GetValue<bool>());
        Assert.True(Assert.Single(Own(runtime, "campaign.activity"))["exclude_archived_contacts"]!.GetValue<bool>());
        var judged = Assert.Single(Own(runtime, "reply.count"));
        Assert.Equal("2026-09-17T00:00:00.000Z", judged["since"]!.GetValue<string>());
        Assert.Equal("2026-10-16T09:00:00.000Z", judged["until"]!.GetValue<string>());
        Assert.Null(judged["exclude_archived_contacts"]);
    }

    /// <summary>A zone with summer time: the 30 days start at the zone's own midnight, and the series is cut in that zone.</summary>
    [Fact]
    public async Task The_30_days_are_counted_in_the_machines_zone()
    {
        using var runtime = new CardsRuntime(zone: TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles"), now: "2026-11-05T12:00:00Z");

        var card = (await runtime.TranscriptAsync(Agent))[0]["result"]!["structuredContent"]!;

        // 29 days before 5 November is 7 October, on summer time: its midnight is 07:00 UTC.
        Assert.Equal("2026-10-07T07:00:00.000Z", card["last_30_days"]!["since"]!.GetValue<string>());
        Assert.Equal("America/Los_Angeles", card["zone"]!.GetValue<string>());
        Assert.All(runtime.Bodies("campaign.activity_by_period"), body => Assert.Equal("America/Los_Angeles", body["zone"]!.GetValue<string>()));
    }

    /// <summary>A read that failed leaves its part null: the card draws a dash there and keeps the rest.</summary>
    [Fact]
    public async Task A_failed_read_leaves_its_part_null()
    {
        using var runtime = new CardsRuntime();
        runtime.Refuse("campaign.activity_by_period");
        runtime.Refuse("campaign.summary");

        var card = (await runtime.TranscriptAsync(Agent))[0]["result"]!["structuredContent"]!;

        Assert.Null(card["now"]);
        Assert.Null(card["last_30_days"]!["contacted"]!["series"]);
        Assert.Null(card["last_30_days"]!["replied"]!["series"]);
        Assert.Equal(11, card["last_30_days"]!["contacted"]!["total"]!.GetValue<int>());
    }

    [Fact]
    public async Task Totals_unread_are_null_and_so_is_the_rate()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("campaign.activity_by_period", ThirtyDays());
        runtime.Refuse("campaign.activity");

        var month = (await runtime.TranscriptAsync(Agent))[0]["result"]!["structuredContent"]!["last_30_days"]!;

        Assert.Null(month["contacted"]!["total"]);
        Assert.Null(month["replied"]!["reply_rate"]);
        Assert.Null(month["bounced"]);
        Assert.Equal(30, month["contacted"]!["series"]!.AsArray().Count);
    }

    [Fact]
    public async Task An_agent_this_installation_does_not_hold_is_a_tool_error()
    {
        using var runtime = new CardsRuntime();
        runtime.Refuse("campaign.get", HttpStatusCode.NotFound, "campaign_not_found");

        var result = (await runtime.TranscriptAsync(Agent))[0]["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Contains("not in this installation", result["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>The bodies of one operation that name this test's agent, by <c>campaign_id</c> or as the one of <c>campaign_ids</c>.</summary>
    private static List<JsonObject> Own(CardsRuntime runtime, string operation) =>
        [.. runtime.Bodies(operation).Where(body =>
            body["campaign_id"]?.GetValue<string>() == "cmp_01ARZ3NDEKTSV4RRFFQ69G5F01"
            || (body["campaign_ids"] is JsonArray ids && ids.Count == 1 && ids[0]!.GetValue<string>() == "cmp_01ARZ3NDEKTSV4RRFFQ69G5F01"))];
}
