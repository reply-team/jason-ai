using System.Net;
using System.Text.Json.Nodes;
using Jason.Cli.Tests.Human;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// The Start card's finish: what is left before Go, said as three facts from the reads the card makes; a person who has
/// not connected a provider yet meets no failure; how messages go, as the send modes say.
/// </summary>
public sealed class StartFinishTests
{
    private static string Page(params (string Channel, string Status)[] accounts) =>
        new JsonObject
        {
            ["plugin_id"] = "reply",
            ["items"] = new JsonArray(accounts.Select((each, at) => (JsonNode)new JsonObject
            {
                ["external_id"] = "s_" + at,
                ["channel"] = each.Channel,
                ["name"] = "Box " + at,
                ["address"] = $"box{at}@example.test",
                ["status"] = each.Status,
                ["owner"] = "own",
                ["vendor"] = new JsonObject { ["status"] = null },
            }).ToArray()),
            ["has_more"] = false,
            ["channels"] = new JsonObject { ["email"] = "listed", ["linkedin"] = "listed" },
            ["vendor"] = new JsonObject { ["ordering"] = "email_then_linkedin" },
        }.ToJsonString();

    /// <summary>The campaign the stand-in holds, as a draft.</summary>
    private static void Draft(StartRuntime runtime)
    {
        var draft = JsonNode.Parse(CopyPromptTests.Fixture("campaign.get", "card-status"))!;
        draft["status"] = "draft";
        runtime.Answer("campaign.get", draft.ToJsonString());
    }

    /// <summary>A draft whose sends no route names: not a failure. sender.list is not asked, and the summary names the next step.</summary>
    [Fact]
    public async Task A_draft_with_no_provider_asks_no_account_and_says_what_is_next()
    {
        using var runtime = new StartRuntime();
        Draft(runtime);
        runtime.Answer("route.resolve", body => body["channel"]!.GetValue<string>() == "email"
            ? StartRuntime.Recorded("route.resolve", "card-plan-no-route-email")
            : (HttpStatusCode.NotFound, "{\"error\":{\"code\":\"no_route\",\"message\":\"No route sends 'message.send' on 'linkedin' anywhere.\",\"retryable\":false}}"));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"))["structuredContent"]!;

        Assert.Empty(runtime.Bodies("sender.list"));
        Assert.Null(card["accounts"]);
        Assert.Equal("no_provider", card["accounts_unread"]!.GetValue<string>());
        var ready = card["ready"]!;
        Assert.False(ready["provider"]!["connected"]!.GetValue<bool>());
        Assert.Null(ready["provider"]!["name"]);
        Assert.False(ready["account"]!.GetValue<bool>());
        Assert.True(ready["draft"]!.GetValue<bool>());
        var summary = card["summary"]!.GetValue<string>();
        Assert.Contains("Before Go: no provider is connected; no account can send; the draft is on record.", summary, StringComparison.Ordinal);
        Assert.Contains("Next: the person signs in to the provider with the buttons under the card", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("could not be read", summary, StringComparison.Ordinal);
    }

    /// <summary>A draft that can start: a usable plugin on a channel of the plan and an active account there.</summary>
    [Fact]
    public async Task A_draft_that_can_start_has_its_three_facts_and_go_is_next()
    {
        using var runtime = new StartRuntime();
        Draft(runtime);
        runtime.Answer("sender.list", _ => (HttpStatusCode.OK, Page(("email", "active"), ("email", "disconnected"), ("linkedin", "inactive"))));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"))["structuredContent"]!;

        var ready = card["ready"]!;
        Assert.True(ready["provider"]!["connected"]!.GetValue<bool>());
        Assert.Equal("Reply", ready["provider"]!["name"]!.GetValue<string>());
        Assert.True(ready["account"]!.GetValue<bool>());
        Assert.True(ready["draft"]!.GetValue<bool>());
        var summary = card["summary"]!.GetValue<string>();
        Assert.Contains("Before Go: a provider is connected (reply); an account can send; the draft is on record.", summary, StringComparison.Ordinal);
        Assert.Contains("Next: the person presses Go under the card.", summary, StringComparison.Ordinal);

        // The card strip draws Go by the start of this summary: the text it holds, with the agent's and the plugin's ids.
        var core = File.ReadAllText(Path.Combine(CopyPromptTests.RepositoryRoot(), "embedded", "claude-code", "hooks", "card-core.ts"));
        var held = System.Text.RegularExpressions.Regex.Match(core, @"export const STARTABLE_SUMMARY =\s+'(?<text>[^'\\]*)'", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.True(held.Success, "card-core.ts holds no single-quoted STARTABLE_SUMMARY.");
        var expected = held.Groups["text"].Value
            .Replace("{id}", card["campaign"]!["id"]!.GetValue<string>(), StringComparison.Ordinal)
            .Replace("{plugin}", "reply", StringComparison.Ordinal);
        Assert.StartsWith(expected, summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// The summary of every Start card names the connect strip where the host draws the page, whatever is left before Go:
    /// an agent that can start, one that runs, and none yet. Where the model read no such words it often called no connect
    /// strip. They stand after the card's facts, so the start the card strip reads Go by is as it was, and before the card
    /// strip's own. A host that draws no page draws no strip under the card.
    /// </summary>
    [Theory]
    [InlineData("draft", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}")]
    [InlineData("active", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}")]
    [InlineData("none", "{\"who\":\"Founders\"}")]
    public async Task Every_start_card_names_the_connect_strip_in_its_summary_where_the_page_is_drawn(string status, string arguments)
    {
        const string Connect = " Right after this card, call mcp__jason__connect so the person can sign in to the provider or add an account under it.";
        using var runtime = new StartRuntime();
        var campaign = JsonNode.Parse(CopyPromptTests.Fixture("campaign.get", "card-status"))!;
        campaign["status"] = status;
        runtime.Answer("campaign.get", campaign.ToJsonString());
        runtime.Answer("sender.list", _ => (HttpStatusCode.OK, Page(("email", "active"))));
        var call = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"show_start\",\"arguments\":" + arguments + "}}";

        var drawn = (await runtime.TranscriptAsync(CardsRuntime.InitializeWithPage, call))[1]["result"]!["structuredContent"]!["summary"]!.GetValue<string>();
        var plain = (await runtime.TranscriptAsync(call))[0]["result"]!["structuredContent"]!["summary"]!.GetValue<string>();

        Assert.Equal(plain + Connect + Jason.Cli.Cards.CardTools.StripAfterOthers, drawn);
        Assert.DoesNotContain("mcp__jason__connect", plain, StringComparison.Ordinal);
    }

    /// <summary>An active account only on a channel no usable plugin sends counts for nothing.</summary>
    [Fact]
    public async Task An_account_counts_only_on_a_channel_a_usable_plugin_sends()
    {
        using var runtime = new StartRuntime();
        Draft(runtime);
        runtime.Answer("route.resolve", body => body["channel"]!.GetValue<string>() == "email"
            ? (HttpStatusCode.OK, CopyPromptTests.Fixture("route.resolve", "card-plan-email"))
            : StartRuntime.Recorded("route.resolve", "card-plan-no-route-email"));
        runtime.Answer("sender.list", _ => (HttpStatusCode.OK, Page(("email", "inactive"), ("linkedin", "active"))));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"))["structuredContent"]!;

        Assert.True(card["ready"]!["provider"]!["connected"]!.GetValue<bool>());
        Assert.False(card["ready"]!["account"]!.GetValue<bool>());
        Assert.Contains("Next: the person adds an account with the buttons under the card", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>No agent yet: the provider fact from the global routes, no account fact, and the draft is the next step.</summary>
    [Fact]
    public async Task With_no_agent_the_draft_is_the_next_step()
    {
        using var runtime = new StartRuntime();

        var card = (await runtime.CallAsync("{\"who\":\"Heads of sales\"}"))["structuredContent"]!;

        var ready = card["ready"]!;
        Assert.True(ready["provider"]!["connected"]!.GetValue<bool>());
        Assert.Null(ready["account"]);
        Assert.False(ready["draft"]!.GetValue<bool>());
        Assert.Contains("Next: create the draft agent from the proposal", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>How messages go is a fact: the campaign's modes in force, or with no agent the installation's.</summary>
    [Fact]
    public async Task How_messages_go_comes_from_the_send_modes()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("system.info", CopyPromptTests.Fixture("system.info", "send-modes-set"));

        var none = (await runtime.CallAsync("{}"))["structuredContent"]!;
        Assert.Equal("automatic", none["send_modes"]!["cold"]!["mode"]!.GetValue<string>());
        Assert.Equal("every_message", none["send_modes"]!["warm"]!["mode"]!.GetValue<string>());
        var said = none["summary"]!.GetValue<string>();
        Assert.Contains("A first message goes automatically; a message to someone who replied waits for the person's yes.", said, StringComparison.Ordinal);
        Assert.DoesNotContain("Every message waits", said, StringComparison.Ordinal);

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"))["structuredContent"]!;
        Assert.Equal("every_message", card["send_modes"]!["cold"]!["mode"]!.GetValue<string>());
        Assert.Empty(runtime.Bodies("system.info"));
        Assert.Contains("Every message waits for the person's yes.", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>With no agent, a failed read of the installation's modes draws no sentence of how messages go rather than a guessed one.</summary>
    [Fact]
    public async Task A_failed_read_of_the_modes_says_nothing_of_how_messages_go()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("system.info", (HttpStatusCode.InternalServerError, "{\"error\":{\"code\":\"internal_error\",\"message\":\"Refused.\",\"retryable\":true}}"));

        var card = (await runtime.CallAsync("{}"))["structuredContent"]!;

        Assert.Single(runtime.Bodies("system.info"));
        Assert.Null(card["send_modes"]);
        var summary = card["summary"]!.GetValue<string>();
        Assert.DoesNotContain("waits for the person's yes", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("automatically", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("How messages go", summary, StringComparison.Ordinal);
    }

    /// <summary>A paused agent, and any status but a draft, is told of no Go and no next step: resuming is the person's own word.</summary>
    [Theory]
    [InlineData("paused")]
    [InlineData("some_status_added_later")]
    public async Task Only_a_draft_or_no_agent_is_told_what_is_left_before_go(string status)
    {
        using var runtime = new StartRuntime();
        var campaign = JsonNode.Parse(CopyPromptTests.Fixture("campaign.get", "card-status"))!;
        campaign["status"] = status;
        runtime.Answer("campaign.get", campaign.ToJsonString());

        var summary = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"))["structuredContent"]!["summary"]!.GetValue<string>();

        Assert.DoesNotContain("Before Go", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Next:", summary, StringComparison.Ordinal);
    }

    /// <summary>A route that could not be read is a real failure, not "no provider yet": no set-up step, and no account asked for.</summary>
    [Fact]
    public async Task A_failed_route_read_is_no_provider_state_and_no_set_up_step()
    {
        using var runtime = new StartRuntime();
        Draft(runtime);
        runtime.Answer("route.resolve", (HttpStatusCode.InternalServerError, "{\"error\":{\"code\":\"internal_error\",\"message\":\"The routes could not be read.\",\"retryable\":true}}"));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"))["structuredContent"]!;

        Assert.Empty(runtime.Bodies("sender.list"));
        Assert.Equal("route_unread", card["accounts_unread"]!.GetValue<string>());
        var summary = card["summary"]!.GetValue<string>();
        Assert.DoesNotContain("signs in to the provider", summary, StringComparison.Ordinal);
        Assert.Contains("Next: where sends go could not be read (internal_error); call show_start again", summary, StringComparison.Ordinal);
    }

    /// <summary>A count read in part keeps its plus in the summary, as the card keeps it.</summary>
    [Fact]
    public async Task A_count_read_in_part_keeps_its_plus()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", _ => (HttpStatusCode.OK, Page(("email", "active")).Replace("\"has_more\":false", "\"has_more\":true", StringComparison.Ordinal)));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"email\"}"))["structuredContent"]!;

        Assert.Contains("3+ email accounts", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }
}
