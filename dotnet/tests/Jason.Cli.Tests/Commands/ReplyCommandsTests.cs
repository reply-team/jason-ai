using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.Tests.Folders;
using Jason.Contracts.Api;
using Jason.Contracts.Json;

namespace Jason.Cli.Tests.Commands;

/// <summary><c>jason reply record</c> and <c>jason reply count</c>: each verb one operation, every option a field of the request and nothing else.</summary>
public class ReplyCommandsTests
{
    private static readonly DateTimeOffset Moment = new(2026, 9, 14, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] Required =
    [
        "reply", "record", "cmp_A", "--plugin", "mailbox", "--thread", "thr-1042", "--message", "msg-77",
        "--message-at", "2026-09-14T09:30:00Z", "--category", "interested", "--confidence", "0.9", "--reaction", "draft",
    ];

    private static readonly string[] ByRead =
    [
        "reply", "record", "cmp_A", "--read", "wi_A", "--category", "interested", "--confidence", "0.9", "--reaction", "draft",
    ];

    [Fact]
    public async Task Record_sends_every_field_and_the_actor()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync(
            [.. Required, "--contact", "cnt_A", "--goal", "demo", "--decision", "dec_A", "--nature", "opt_out", "--reason", "category rule matched; draft for approval", "--actor", "attempt:att_A"]);

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.ReplyRecord,
            "{\"campaign_id\":\"cmp_A\",\"plugin_id\":\"mailbox\",\"thread_id\":\"thr-1042\",\"message_id\":\"msg-77\",\"message_at\":\"2026-09-14T09:30:00Z\",\"category\":\"interested\",\"confidence\":0.9,\"reaction\":\"draft\",\"contact_id\":\"cnt_A\",\"goal_id\":\"demo\",\"decision_id\":\"dec_A\",\"nature\":\"opt_out\",\"reason\":\"category rule matched; draft for approval\",\"actor\":{\"type\":\"attempt\",\"id\":\"att_A\"}}");
    }

    /// <summary>
    /// A runtime that does not know a read skips it and asks for the plugin, the thread, the message and its moment, and the
    /// command says that it is an older one. The moment alone is asked for by a runtime that knows the read, where the read
    /// gives none: that answer is printed, and so is any answer to a verdict that names no read.
    /// </summary>
    [Theory]
    [InlineData(true, "plugin_id thread_id message_id message_at", true)]
    [InlineData(true, "message_at", false)]
    [InlineData(false, "plugin_id thread_id message_id message_at", false)]
    public async Task An_older_runtime_is_said_to_be_one_where_a_read_is_named(bool byRead, string asked, bool older)
    {
        var refusal = SuppressionCommandsTests.RefusalAsking(asked.Split(' '));
        using var cli = new CliRun(refusal, status: HttpStatusCode.BadRequest);

        var exit = await cli.RunAsync(byRead ? ByRead : Required);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(older ? SuppressionCommandsTests.TooOldFor("--read") : refusal, cli.Text.Trim());
        Assert.Equal(string.Empty, cli.Error.ToString());
    }

    [Fact]
    public async Task Record_sends_only_what_was_given()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync(Required);

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.ReplyRecord,
            "{\"campaign_id\":\"cmp_A\",\"plugin_id\":\"mailbox\",\"thread_id\":\"thr-1042\",\"message_id\":\"msg-77\",\"message_at\":\"2026-09-14T09:30:00Z\",\"category\":\"interested\",\"confidence\":0.9,\"reaction\":\"draft\"}");
    }

    [Theory]
    [InlineData("--category")]
    [InlineData("--confidence")]
    [InlineData("--reaction")]
    [InlineData("--plugin")]
    [InlineData("--thread")]
    [InlineData("--message")]
    [InlineData("--message-at")]
    public async Task A_missing_required_option_is_a_usage_error_and_nothing_is_sent(string option)
    {
        using var cli = new CliRun();
        var at = Array.IndexOf(Required, option);
        string[] args = [.. Required[..at], .. Required[(at + 2)..]];

        var exit = await cli.RunAsync(args);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains(option, cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>
    /// Everything that is missing is named at once, each in the same words, so one look at the refusal is enough to type the
    /// command again.
    /// </summary>
    [Fact]
    public async Task Every_missing_option_is_named_at_once_in_the_same_words()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("reply", "record", "cmp_A", "--confidence", "0.9", "--reaction", "draft");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal(
            [
                "Option '--plugin' is required.",
                "Option '--thread' is required.",
                "Option '--message' is required.",
                "Option '--message-at' is required.",
                "Option '--category' is required.",
                "Run 'jason --help' for usage.",
            ],
            cli.Error.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>A read names the reply alone, so the verdict is sent with the read and none of what it stands in place of.</summary>
    [Fact]
    public async Task Record_by_a_read_sends_the_read_in_place_of_the_reply_s_own_names()
    {
        using var bare = new CliRun();
        using var dated = new CliRun();

        Assert.Equal(ExitCodes.Success, await bare.RunAsync(ByRead));
        Assert.Equal(ExitCodes.Success, await dated.RunAsync([.. ByRead, "--message-at", "2026-09-14T09:30:00Z", "--contact", "cnt_A"]));

        bare.AssertPosted(
            Operations.ReplyRecord,
            "{\"campaign_id\":\"cmp_A\",\"read\":\"wi_A\",\"category\":\"interested\",\"confidence\":0.9,\"reaction\":\"draft\"}");
        dated.AssertPosted(
            Operations.ReplyRecord,
            "{\"campaign_id\":\"cmp_A\",\"read\":\"wi_A\",\"message_at\":\"2026-09-14T09:30:00Z\",\"category\":\"interested\",\"confidence\":0.9,\"reaction\":\"draft\",\"contact_id\":\"cnt_A\"}");
    }

    [Theory]
    [InlineData("--plugin", "mailbox")]
    [InlineData("--thread", "thr-1042")]
    [InlineData("--message", "at-2026-09-14T09:30:00Z")]
    public async Task A_read_beside_another_name_of_the_reply_is_a_usage_error_and_nothing_is_sent(string option, string value)
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync([.. ByRead, option, value]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.StartsWith("--read names the reply alone: give it, or --plugin, --thread and --message, not both.", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("is required", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(value, cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>
    /// A read given empty is still a read given: it is sent, for the runtime to refuse at <c>read</c>, and never taken for a
    /// command that names the reply by hand.
    /// </summary>
    [Fact]
    public async Task An_empty_read_is_sent_as_it_is_given()
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Success, await cli.RunAsync([.. ByRead[..4], string.Empty, .. ByRead[5..]]));

        cli.AssertPosted(
            Operations.ReplyRecord,
            "{\"campaign_id\":\"cmp_A\",\"read\":\"\",\"category\":\"interested\",\"confidence\":0.9,\"reaction\":\"draft\"}");
    }

    /// <summary>Beside a read what it does not say is still required: the category, the confidence and the reaction.</summary>
    [Theory]
    [InlineData("--category")]
    [InlineData("--confidence")]
    [InlineData("--reaction")]
    public async Task Beside_a_read_the_verdict_itself_is_still_required(string option)
    {
        using var cli = new CliRun();
        var at = Array.IndexOf(ByRead, option);

        var exit = await cli.RunAsync([.. ByRead[..at], .. ByRead[(at + 2)..]]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.StartsWith($"Option '{option}' is required.", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(cli.Error.ToString(), "is required"));
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>
    /// The help says there are two ways to name a reply and which options each takes: the four a read stands in place of are
    /// not marked as always required, and each says when it is. What names the message is said as the runtime takes it: the
    /// name Jason's roles make of the moment, first.
    /// </summary>
    [Fact]
    public async Task The_help_says_how_a_reply_is_named_with_a_read_and_without()
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("reply", "record", "--help"));

        var help = System.Text.RegularExpressions.Regex.Replace(cli.Text, @"\s+", " ");
        Assert.Contains("--read <read> The read Jason made of the conversation, a conversation.get work item of this campaign that succeeded, as wi_....", help, StringComparison.Ordinal);
        Assert.Contains("The runtime takes the plugin and the thread from that read, and the message and its moment from the last inbound message of its page, so --plugin, --thread and --message are left out.", help, StringComparison.Ordinal);
        Assert.Contains("--message <message> What names the reply within the thread: at- and the moment it came, as Jason's own roles write it, or the provider's identifier. Required without --read.", help, StringComparison.Ordinal);
        Assert.Equal(["--category", "--confidence", "--reaction"], System.Text.RegularExpressions.Regex.Matches(help, @"(--[a-z-]+) <[^>]+> \(REQUIRED\)").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal));
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(help, "Required without --read").Count);
        Assert.Equal(0, cli.Requests);
    }

    [Fact]
    public async Task A_reaction_outside_the_four_is_a_usage_error_naming_them()
    {
        using var cli = new CliRun();
        var args = (string[])Required.Clone();
        args[Array.IndexOf(args, "draft")] = "maybe";

        var exit = await cli.RunAsync(args);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("act, draft, escalate or none", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, cli.Requests);
    }

    [Fact]
    public async Task A_nature_outside_the_four_is_a_usage_error_naming_them()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync([.. Required, "--nature", "spam"]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("person, automatic, bounce or opt_out", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, cli.Requests);
    }

    [Fact]
    public async Task A_confidence_that_is_not_a_number_is_a_usage_error()
    {
        using var cli = new CliRun();
        var args = (string[])Required.Clone();
        args[Array.IndexOf(args, "0.9")] = "high";

        var exit = await cli.RunAsync(args);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal(0, cli.Requests);
    }

    [Fact]
    public async Task A_refusal_is_printed_verbatim_and_exits_1()
    {
        const string envelope = "{\"error\":{\"code\":\"validation_failed\",\"message\":\"Validation failed: goal_id: unknown.\",\"retryable\":false}}";
        using var cli = new CliRun(envelope, status: HttpStatusCode.BadRequest);

        var exit = await cli.RunAsync(Required);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Contains("validation_failed", cli.Output.ToString() + cli.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_runtime_the_verb_exits_3()
    {
        using var cli = new CliRun(descriptor: false);

        var exit = await cli.RunAsync(Required);

        Assert.Equal(ExitCodes.RuntimeUnavailable, exit);
    }

    [Fact]
    public async Task Human_mode_renders_the_recorded_line()
    {
        var entry = JsonSerializer.Serialize(
            new JournalEntryDto(
                "jrn_A",
                Moment,
                new ActorRef(ActorType.Attempt, "att_A"),
                "reply_classified",
                "cmp_A",
                "wi_A",
                "att_A",
                "msg-77",
                null,
                JsonNode.Parse("{\"category\":\"interested\",\"reaction\":\"draft\"}"),
                null),
            JasonJson.Options);
        using var cli = new CliRun(entry);

        var exit = await cli.RunAsync([.. Required, "--human"]);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("jrn_A", cli.Text, StringComparison.Ordinal);
        Assert.Contains("reply_classified", cli.Text, StringComparison.Ordinal);
        Assert.Contains("attempt:att_A", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Count_sends_its_window_and_the_campaigns_named()
    {
        using var named = new CliRun();
        using var unnamed = new CliRun();

        Assert.Equal(ExitCodes.Success, await named.RunAsync("reply", "count", "cmp_A", "cmp_B", "--since", "2026-10-15T09:00:00Z", "--until", "2026-10-16T09:00:00Z"));
        Assert.Equal(ExitCodes.Success, await unnamed.RunAsync("reply", "count", "--since", "2026-10-15T09:00:00Z", "--until", "now"));

        named.AssertPosted(
            Operations.ReplyCount,
            "{\"campaign_ids\":[\"cmp_A\",\"cmp_B\"],\"since\":\"2026-10-15T09:00:00Z\",\"until\":\"2026-10-16T09:00:00Z\"}");
        var sent = JsonNode.Parse(unnamed.Sent!)!.AsObject();
        Assert.False(sent.ContainsKey("campaign_ids"));
        Assert.EndsWith("Z", sent["until"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.NotEqual("now", sent["until"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("--since")]
    [InlineData("--until")]
    public async Task Count_without_both_ends_of_its_window_is_a_usage_error_and_nothing_is_sent(string missing)
    {
        using var cli = new CliRun();
        string[] args = ["reply", "count", "--since", "2026-10-15T09:00:00Z", "--until", "2026-10-16T09:00:00Z"];
        var at = Array.IndexOf(args, missing);

        var exit = await cli.RunAsync([.. args[..at], .. args[(at + 2)..]]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains(missing, cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>
    /// Each campaign by its name, read from the campaign listing, a row per category and one for all of its judged replies,
    /// and the total last.
    /// </summary>
    [Fact]
    public async Task Human_mode_renders_each_campaign_s_categories_and_the_total()
    {
        ReplyCategoryCount[] spring = [new("interested", 2, 1), new("not_now", 1, 1)];
        var counts = JsonSerializer.Serialize(
            new ReplyCountResponse(
                [new ReplyCountRow("cmp_A", 3, 2, spring), new ReplyCountRow("cmp_B", 0, 0, [])],
                new ReplyCountTotal(3, 2, spring)),
            JasonJson.Options);
        var listing = JsonSerializer.Serialize(
            new Page<CampaignSummaryDto>(
                [
                    new CampaignSummaryDto("cmp_A", "Spring outreach", CampaignStatus.Active, "prj_A", "default", Moment, Moment, null),
                    new CampaignSummaryDto("cmp_B", "Partners", CampaignStatus.Archived, "prj_A", "default", Moment, Moment, null),
                ],
                null),
            JasonJson.Options);
        using var cli = new FolderRun(null, (operation, _) => (HttpStatusCode.OK, operation == Operations.CampaignList ? listing : counts));

        var exit = await cli.RunAsync("reply", "count", "--since", "2026-10-15T09:00:00Z", "--until", "2026-10-16T09:00:00Z", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var lines = cli.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(["CAMPAIGN", "ID", "CATEGORY", "REPLIES", "THREADS"], Cells(lines[0]));
        Assert.Equal(["Spring outreach", "cmp_A", "interested", "2", "1"], Cells(lines[2]));
        Assert.Equal(["Spring outreach", "cmp_A", "not_now", "1", "1"], Cells(lines[3]));
        Assert.Equal(["Spring outreach", "cmp_A", "(all)", "3", "2"], Cells(lines[4]));
        Assert.Equal(["Partners", "cmp_B", "(all)", "0", "0"], Cells(lines[5]));
        Assert.Equal(["TOTAL", "-", "interested", "2", "1"], Cells(lines[6]));
        Assert.Equal(["TOTAL", "-", "not_now", "1", "1"], Cells(lines[7]));
        Assert.Equal(["TOTAL", "-", "(all)", "3", "2"], Cells(lines[^1]));
    }

    /// <summary>A rendered row's cells: columns are set apart by two spaces or more.</summary>
    private static string[] Cells(string line) =>
        System.Text.RegularExpressions.Regex.Split(line.Trim(), " {2,}");
}
