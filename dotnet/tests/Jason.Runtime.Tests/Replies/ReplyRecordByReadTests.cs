using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Runtime.Approvals;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Replies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Jason.Runtime.Tests.Replies.ConversationReads;

namespace Jason.Runtime.Tests.Replies;

/// <summary>
/// A verdict that names its reply by the read Jason made of the conversation: the runtime takes the plugin, the thread, the
/// message and its moment from that read, so every run that read the reply records the same one, and the same one a role
/// names by hand from the moment the read gives. The two ways are one verdict to everything that reads verdicts.
/// </summary>
public class ReplyRecordByReadTests
{
    private static readonly DateTime Noon = new(2026, 9, 14, 12, 0, 0, DateTimeKind.Utc);

    private static readonly ActorRef Ada = new(ActorType.Human, "ada");

    private static readonly ActorRef Manager = new(ActorType.Role, "manager");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>One moment, or one near it, as providers write it: only the first is written as the runtime writes a moment.</summary>
    public static TheoryData<string> Moments() => new(
        "2026-09-14T11:30:00.250Z",
        "2026-09-14T11:30:00Z",
        "2026-09-14T11:30:00.25Z",
        "2026-09-14T11:30:00.2500000Z",
        "2026-09-14T11:30:00.1234567Z",
        "2026-09-14T13:30:00+02:00",
        "2026-09-14T05:00:00.5-06:30",
        "2026-09-14t11:30:00z");

    [Fact]
    public async Task The_read_names_the_reply_on_the_line()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign);

        var entry = await RecordAsync(database, ByRead(seed, read));

        var line = (JsonObject)entry.New!;
        Assert.Equal(
            ("mailbox", "thr-1042", "at-2026-09-14T11:30:00Z", "2026-09-14T11:30:00.000Z"),
            ((string?)line["plugin"], (string?)line["thread"], (string?)line["message_id"], (string?)line["message_at"]));
        Assert.Equal(InboundSync.VerdictKey("mailbox", "thr-1042", "at-2026-09-14T11:30:00Z"), entry.Key);
        Assert.Equal((JournalKinds.ReplyClassified, seed.Campaign.PublicId, seed.Contact.PublicId), (entry.Kind, entry.CampaignId, entry.ContactId));
        Assert.Equal(("interested", 0.9, "draft", "person"), ((string?)line["category"], (double)line["confidence"]!, (string?)line["reaction"], (string?)line["nature"]));
        Assert.Equal(13, line.Count);
    }

    /// <summary>
    /// However the provider writes the moment, the reply's name is that text, character for character, so it is the one a
    /// role that copies <c>sent_at</c> writes; the line's own moment is the runtime's, to the millisecond, either way.
    /// </summary>
    [Theory]
    [MemberData(nameof(Moments))]
    public async Task The_name_is_the_moment_as_the_read_holds_it_and_the_one_a_role_copies(string sentAt)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", sentAt)));

        var byRead = await RecordAsync(database, ByRead(seed, read));
        var byHand = await RecordAsync(database, ByHand(seed, sentAt));

        Assert.Equal("at-" + sentAt, (string?)byRead.New!["message_id"]);
        Assert.Equal(byHand.Key, byRead.Key);
        Assert.Equal(byHand.New!.ToJsonString(), byRead.New!.ToJsonString());
    }

    /// <summary>
    /// The verdict that stands on a reply is the later one, whichever way each names it: a later verdict that says the reply
    /// was automatic takes back the warmth an earlier one gave, and a later one that says a person wrote it gives it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    // Critical: the automatic mode reads the verdict that stands: one by the read replaces one by hand, and one by hand that one.
    [InlineData(false, Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.S2)])]
    public async Task The_later_verdict_stands_whichever_way_each_names_the_reply(bool readFirst)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        await ReplyLines.ObservedAsync(db, seed.Campaign, seed.Contact, InThread, "2026-09-14T11:30:00.000Z");
        var read = await SucceededAsync(db, seed.Campaign);
        var (first, second) = BothWays(seed, read, readFirst);

        Assert.Equal(WarmthState.AwaitingJudgement, await WarmthAsync(database, seed));
        await RecordAsync(database, first with { Nature = ReplyNature.Person });
        Assert.Equal(WarmthState.Warm, await WarmthAsync(database, seed));
        await RecordAsync(database, second with { Nature = ReplyNature.Automatic });
        Assert.Equal(WarmthState.Cold, await WarmthAsync(database, seed));
        await RecordAsync(database, first with { Nature = ReplyNature.Person });
        Assert.Equal(WarmthState.Warm, await WarmthAsync(database, seed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_reply_judged_both_ways_is_counted_once_under_the_later_word(bool readFirst)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign);
        var (first, second) = BothWays(seed, read, readFirst);

        await RecordAsync(database, first with { Category = "interested" });
        await RecordAsync(database, second with { Category = "not_now" });

        var counted = await CountedAsync(database, seed);
        Assert.Equal((1, 1), (counted.Replies, counted.Threads));
        Assert.Equal([new("not_now", 1, 1)], counted.Categories);
    }

    /// <summary>
    /// A person's own later verdict on the reply lifts the lock an opt-out set, and a run's does not, whichever way each
    /// names the reply.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_person_s_later_verdict_lifts_the_opt_out_whichever_way_each_names_the_reply(bool readFirst)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign);
        var (first, second) = BothWays(seed, read, readFirst);

        var optOut = await RecordAsync(database, first with { Category = "unsubscribe", Nature = ReplyNature.OptOut, Actor = RunOf(seed) });
        Assert.Equal(optOut.Id, await OptedOutAsync(database, seed.Contact));
        await RecordAsync(database, second with { Nature = ReplyNature.Person, Actor = RunOf(seed) });
        Assert.Equal(optOut.Id, await OptedOutAsync(database, seed.Contact));
        await RecordAsync(database, second with { Nature = ReplyNature.Person, Actor = Ada });
        Assert.Null(await OptedOutAsync(database, seed.Contact));
    }

    /// <summary>What asks whether a verdict was replaced finds the later one, whichever way each names the reply, and nothing after that one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_later_verdict_replaces_the_one_a_draft_cites_whichever_way_each_names_the_reply(bool readFirst)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign);
        var (first, second) = BothWays(seed, read, readFirst);

        var cited = await RecordAsync(database, first);
        var later = await RecordAsync(database, second);

        await using var fresh = database.Open();
        var lines = await fresh.Journal.AsNoTracking().Where(line => line.Kind == JournalKinds.ReplyClassified).ToDictionaryAsync(line => line.PublicId, Ct);
        Assert.Equal([lines[later.Id].Id], await StandingApprovals.Later(fresh, lines[cited.Id]).ToListAsync(Ct));
        Assert.Empty(await StandingApprovals.Later(fresh, lines[later.Id]).ToListAsync(Ct));
    }

    /// <summary>
    /// A person's answer is carried where the run that asked judged this reply, whichever way the run and whoever records
    /// the answer name it; an answer about this reply is none about another.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_person_s_answer_is_carried_whichever_way_the_asker_named_the_reply(bool readFirst)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign);
        var another = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", "2026-09-14T11:31:00Z")));
        var (guess, answered) = BothWays(seed, read, readFirst);
        await RecordAsync(database, guess with { Category = "not_now", Reaction = ReplyReaction.Escalate, Actor = RunOf(seed) });
        var decision = await OptOutLiftTests.AnsweredAsync(db, seed.Campaign, seed.Run);

        var carried = await RecordAsync(database, answered with { DecisionId = decision.PublicId, Actor = Manager });
        var refused = await Assert.ThrowsAsync<InvalidRequestException>(
            () => RecordAsync(database, ByRead(seed, another) with { DecisionId = decision.PublicId, Actor = Manager }));

        Assert.Equal((decision.PublicId, "operator"), ((string?)carried.New!["decision_id"], (string?)carried.New!["answered_by"]!["id"]));
        Assert.Equal("decision_not_about_reply", refused.Code);
    }

    /// <summary>One person may be here as two contacts: one read names one reply for both, so both are stopped and the reply counts once.</summary>
    [Fact]
    public async Task Two_contacts_recorded_with_one_read_are_two_lines_of_one_reply()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var twin = await OptOutRegisterTests.ContactAsync(db, "cnt_01K52JR000000000000000000B", ("email", "marta@example.test"), ("phone", "+15555550101"));
        var read = await SucceededAsync(db, seed.Campaign);
        var optOut = ByRead(seed, read) with { Category = "unsubscribe", Reaction = ReplyReaction.Act, Nature = ReplyNature.OptOut, Actor = RunOf(seed) };

        var first = await RecordAsync(database, optOut);
        var second = await RecordAsync(database, optOut with { ContactId = twin.PublicId });

        Assert.Equal(first.Key, second.Key);
        Assert.Equal((first.Id, second.Id), (await OptedOutAsync(database, seed.Contact), await OptedOutAsync(database, twin)));
        Assert.Equal((1, 1), ((await CountedAsync(database, seed)).Replies, (await CountedAsync(database, seed)).Threads));
        await using var fresh = database.Open();
        Assert.Equal(
            ["email marta@example.test", "phone +15555550100", "phone +15555550101"],
            (await fresh.Suppressions.AsNoTracking().ToListAsync(Ct)).Select(entry => $"{entry.Channel} {entry.Value}").Order(StringComparer.Ordinal));
    }

    /// <summary>A reply is recorded as any other whatever its provider calls it: by a name longer than a verdict takes, or by none.</summary>
    [Fact]
    public async Task A_reply_its_provider_names_at_length_or_not_at_all_is_recorded_as_any_other()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var usual = await SucceededAsync(db, seed.Campaign);
        var longer = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", SentAt, id: "<" + new string('m', ReplyService.MaxIdentifierLength) + "@mail.example.test>")));
        var unnamed = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", SentAt, id: null)));

        JournalEntryDto[] lines =
        [
            await RecordAsync(database, ByRead(seed, usual)),
            await RecordAsync(database, ByRead(seed, longer)),
            await RecordAsync(database, ByRead(seed, unnamed)),
        ];

        Assert.All(lines, line => Assert.Equal("at-" + SentAt, (string?)line.New!["message_id"]));
        Assert.Single(lines.Select(line => line.Key).Distinct(StringComparer.Ordinal));
    }

    /// <summary>
    /// A second read of the same reply names it the same, whoever asked for it and wherever in the thread its page starts;
    /// one that finds a later reply names that one.
    /// </summary>
    [Fact]
    public async Task A_second_read_of_the_reply_names_it_the_same_and_one_with_a_later_reply_names_that()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var first = await SucceededAsync(db, seed.Campaign);
        var second = await SucceededAsync(
            db, seed.Campaign, Page(Message("inbound", SentAt), Message("outbound", "2026-09-14T11:45:00Z")), offset: 20, by: RunOf(seed));
        var later = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", SentAt), Message("inbound", "2026-09-14T11:50:00Z")));

        var named = await RecordAsync(database, ByRead(seed, first));

        Assert.Equal(named.Key, (await RecordAsync(database, ByRead(seed, second))).Key);
        Assert.Equal("at-2026-09-14T11:50:00Z", (string?)(await RecordAsync(database, ByRead(seed, later))).New!["message_id"]);
    }

    /// <summary>
    /// Where the read gives no moment for the reply, the caller does, and the name is made of it as the runtime writes a
    /// moment: the text a role copies from the runtime's own record of the thread's move.
    /// </summary>
    [Theory]
    [InlineData("2026-09-14T11:30:00.250Z")]
    [InlineData("2026-09-14T13:30:00.25+02:00")]
    public async Task A_reply_the_read_gives_no_moment_for_is_named_by_the_one_given(string given)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", null)));

        var refused = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, ByRead(seed, read)));
        var byRead = await RecordAsync(database, ByRead(seed, read) with { MessageAt = At(given) });
        var byHand = await RecordAsync(database, ByHand(seed, "2026-09-14T11:30:00.250Z"));

        Assert.Equal(["message_at/required"], Codes(refused));
        Assert.Equal(
            ("at-2026-09-14T11:30:00.250Z", "2026-09-14T11:30:00.250Z"),
            ((string?)byRead.New!["message_id"], (string?)byRead.New!["message_at"]));
        Assert.Equal(byHand.Key, byRead.Key);
    }

    /// <summary>
    /// Beside a read that gives the moment, <c>message_at</c> adds nothing: the same instant is taken, however it is
    /// written, to the millisecond a line holds, and changes nothing recorded; another is refused.
    /// </summary>
    [Theory]
    [InlineData("2026-09-14T11:30:00.1234567Z", true)]
    [InlineData("2026-09-14T11:30:00.123Z", true)]
    [InlineData("2026-09-14T13:30:00.1234+02:00", true)]
    [InlineData("2026-09-14T11:30:00.124Z", false)]
    [InlineData("2026-09-14T11:30:00Z", false)]
    [InlineData("2026-09-14T11:30:00.123+02:00", false)]
    public async Task A_moment_given_beside_the_read_s_own_has_to_be_the_same_instant(string given, bool taken)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", "2026-09-14T11:30:00.1234567Z")));
        var request = ByRead(seed, read) with { MessageAt = At(given) };

        if (taken)
        {
            var line = (await RecordAsync(database, request)).New!;
            Assert.Equal(("at-2026-09-14T11:30:00.1234567Z", "2026-09-14T11:30:00.123Z"), ((string?)line["message_id"], (string?)line["message_at"]));
            return;
        }

        var refused = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, request));
        Assert.Equal(["message_at/conflict"], Codes(refused));
        Assert.DoesNotContain("11:30", refused.Details![0].Message, StringComparison.Ordinal);
        Assert.Equal(0, await VerdictsAsync(database));
    }

    /// <summary>
    /// The name a read makes is held to the length and the form of one given by hand: one at the length is taken, in either
    /// case of its letters and with an offset; a longer one, and one written with a space, are refused at <c>read</c>. The
    /// refusal repeats nothing of the moment, and nothing is written.
    /// </summary>
    [Theory]
    [InlineData("2026-09-14t11:30:00.5z", 0, null)]
    [InlineData("2026-09-14T13:30:00+02:00", 0, null)]
    [InlineData("2026-09-14T11:30:00.", ReplyService.MaxIdentifierLength, null)]
    [InlineData("2026-09-14T11:30:00.", ReplyService.MaxIdentifierLength + 1, "read/too_long")]
    [InlineData("2026-09-14 11:30:00Z", 0, "read/invalid")]
    public async Task The_name_a_read_makes_is_held_to_the_length_and_the_form_of_one_given_by_hand(string sentAt, int nameLength, string? refusedWith)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var moment = nameLength == 0 ? sentAt : sentAt + new string('2', nameLength - "at-Z".Length - sentAt.Length) + "Z";
        var read = await SucceededAsync(db, seed.Campaign, Page(Message("inbound", moment)), asStored: true);

        if (refusedWith is null)
        {
            Assert.Equal("at-" + moment, (string?)(await RecordAsync(database, ByRead(seed, read))).New!["message_id"]);
            return;
        }

        var refused = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, ByRead(seed, read)));
        Assert.Equal([refusedWith], Codes(refused));
        Assert.DoesNotContain("11:30", refused.Details![0].Message, StringComparison.Ordinal);
        Assert.Equal(0, await VerdictsAsync(database));
    }

    /// <summary>A read names the reply alone: beside anything else that names it, the verdict is refused at <c>read</c> and nothing is written.</summary>
    [Theory]
    [InlineData("plugin_id")]
    [InlineData("thread_id")]
    [InlineData("message_id")]
    [InlineData("all three")]
    public async Task A_read_beside_another_name_of_the_reply_is_refused_at_the_read(string beside)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var request = ByRead(seed, await SucceededAsync(db, seed.Campaign));
        request = beside switch
        {
            "plugin_id" => request with { PluginId = Mailbox },
            "thread_id" => request with { ThreadId = InThread },
            "message_id" => request with { MessageId = "at-" + SentAt },
            _ => request with { PluginId = Mailbox, ThreadId = InThread, MessageId = "at-" + SentAt },
        };

        var refused = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, request));

        Assert.Equal(["read/conflict"], Codes(refused));
        Assert.Equal(0, await VerdictsAsync(database));
    }

    /// <summary>The read's id is taken without the spaces around it, as the other identifiers of a verdict are.</summary>
    [Fact]
    public async Task A_read_s_id_is_taken_without_the_spaces_around_it()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var read = await SucceededAsync(db, seed.Campaign);

        var entry = await RecordAsync(database, ByRead(seed, read) with { Read = $"  {read.PublicId} " });

        Assert.Equal("at-" + SentAt, (string?)entry.New!["message_id"]);
    }

    [Fact]
    public async Task A_blank_read_is_refused_at_the_read_beside_whatever_else_is_wrong()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var blank = new ReplyRecordRequest(seed.Campaign.PublicId, null, null, null, null, "interested", 0.9, null, Read: "  ");

        var refused = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, blank));

        Assert.Equal(["reaction/required", "read/invalid"], Codes(refused));
    }

    /// <summary>
    /// What a verdict is checked by stays as it is beside a read: whose it is and the campaign its run works in, the goal,
    /// the person an opt-out needs. A person named from inside a run is that run's word, and lifts no opt-out.
    /// </summary>
    [Fact]
    public async Task Every_other_check_of_a_verdict_stands_beside_a_read()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var seed = await SeedAsync(db);
        var other = await SeedAsync(db, "Autumn", "cnt_01K52JR000000000000000000C");
        var request = ByRead(seed, await SucceededAsync(db, seed.Campaign));

        var elsewhere = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, request with { Actor = RunOf(other) }));
        var goal = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, request with { GoalId = "purchase" }));
        var nobody = await Assert.ThrowsAsync<ValidationException>(() => RecordAsync(database, request with { Nature = ReplyNature.OptOut, ContactId = null }));
        var campaign = await Assert.ThrowsAsync<NotFoundException>(() => RecordAsync(database, request with { CampaignId = "cmp_nobody" }));
        Assert.Equal(0, await VerdictsAsync(database));
        var ran = await RecordAsync(database, request with { Nature = ReplyNature.OptOut, Actor = RunOf(seed) });
        JournalEntryDto named;
        using (RunScope.Open(seed.Run.PublicId))
        {
            named = await RecordAsync(database, request with { Nature = ReplyNature.Person });
        }

        Assert.Equal(["actor.id/invalid"], Codes(elsewhere));
        Assert.Equal(["goal_id/unknown"], Codes(goal));
        Assert.Equal(["contact_id/required"], Codes(nobody));
        Assert.Equal("campaign_not_found", campaign.Code);
        Assert.Equal((seed.Run.PublicId, seed.Run.PublicId), (ran.AttemptId, named.AttemptId));
        Assert.Equal(ran.Id, await OptedOutAsync(database, seed.Contact));
    }

    /// <summary>
    /// Every reason a work item names no reply, over the API and typed on the command line: a 400 with a code of its own,
    /// printed whole with exit 1. Nothing is written, whatever the verdict would have done; and neither an answer nor the
    /// runtime's log holds a word of the letter, a name of anybody on it, or what its provider calls it.
    /// </summary>
    [Fact]
    public async Task Each_refusal_has_its_code_over_the_api_and_the_command_line_writes_nothing_and_says_nothing_of_the_letter()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(new DateTimeOffset(Noon)));
        var refusals = new List<(string Read, string Code)>();
        string campaign, contact, whole;
        await using (var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
            var seed = await SeedAsync(db);
            var other = await SeedAsync(db, "Autumn", "cnt_01K52JR000000000000000000C");
            (campaign, contact) = (seed.Campaign.PublicId, seed.Contact.PublicId);

            var running = Asked(seed.Campaign);
            running.Status = WorkItemStatus.Processing;
            running.Result = Letter("inbound");
            db.WorkItems.Add(running);
            var threads = await SucceededAsync(db, seed.Campaign, Letter("inbound"));
            threads.Operation = InboundSync.Operation;
            await db.SaveChangesAsync(Ct);
            var more = Letter("inbound");
            more["has_more"] = true;

            refusals.Add((PublicId.New("wi"), "read_not_a_conversation"));
            refusals.Add((threads.PublicId, "read_not_a_conversation"));
            refusals.Add(((await SucceededAsync(db, other.Campaign, Letter("inbound"))).PublicId, "read_not_a_conversation"));
            refusals.Add((running.PublicId, "read_not_succeeded"));
            refusals.Add(((await SucceededAsync(db, seed.Campaign, more)).PublicId, "read_not_whole"));
            refusals.Add(((await SucceededAsync(db, seed.Campaign, Letter("outbound"))).PublicId, "read_names_no_reply"));
            refusals.Add(((await SucceededAsync(db, seed.Campaign, Letter("unknown"))).PublicId, "read_names_no_reply"));
            whole = (await SucceededAsync(db, seed.Campaign, Letter("inbound"))).PublicId;
        }

        var before = await RowsAsync(api);
        foreach (var (read, code) in refusals)
        {
            var refused = await api.PostErrorAsync(
                Operations.ReplyRecord,
                new { campaign_id = campaign, read, contact_id = contact, category = "unsubscribe", confidence = 0.95, reaction = "act", nature = "opt_out" },
                HttpStatusCode.BadRequest,
                Ct);
            var (exit, output) = await CliAsync(
                api, "reply", "record", campaign, "--read", read, "--contact", contact, "--category", "unsubscribe", "--confidence", "0.95", "--reaction", "act", "--nature", "opt_out");

            Assert.Equal((code, false), (refused.Code, refused.Retryable));
            Assert.Equal(ExitCodes.ApiError, exit);
            var printed = JsonNode.Parse(output)!["error"]!;
            Assert.Equal((code, refused.Message), ((string?)printed["code"], (string?)printed["message"]));
            AssertSaysNothingOfTheLetter(refused.Message + output);
        }

        var twice = await api.PostErrorAsync(
            Operations.ReplyRecord,
            new { campaign_id = campaign, read = whole, thread_id = InThread, contact_id = contact, category = "unsubscribe", confidence = 0.95, reaction = "act", nature = "opt_out" },
            HttpStatusCode.BadRequest,
            Ct);
        Assert.Equal(("validation_failed", "read", "conflict"), (twice.Code, Assert.Single(twice.Details!).Field, twice.Details![0].Code));
        Assert.Equal(before, await RowsAsync(api));

        var (recorded, line) = await CliAsync(
            api, "reply", "record", campaign, "--read", whole, "--contact", contact, "--category", "interested", "--confidence", "0.9", "--reaction", "draft", "--nature", "person");
        Assert.Equal(ExitCodes.Success, recorded);
        Assert.Equal("at-" + SentAt, (string?)JsonNode.Parse(line)!["new"]!["message_id"]);
        AssertSaysNothingOfTheLetter(line);

        // Stopping flushes and closes the rolling file, so what is on disk now is everything there is.
        await api.Runtime.StopAsync();
        var logs = string.Concat(Directory.GetFiles(api.Paths.LogsDirectory, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains(Operations.Route(Operations.ReplyRecord), logs, StringComparison.Ordinal);
        AssertSaysNothingOfTheLetter(logs);
    }

    /// <summary>
    /// The exchanges a consumer renders: a verdict whose reply is named by its read, answered with the line, and a read whose
    /// page does not end the thread, refused.
    /// </summary>
    [Fact]
    public async Task The_exchanges_are_recorded()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(new DateTimeOffset(Noon)));
        string campaign, contact, whole, partial;
        await using (var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
            var seed = await SeedAsync(db);
            var more = Page(Message("inbound", SentAt));
            more["has_more"] = true;
            (campaign, contact) = (seed.Campaign.PublicId, seed.Contact.PublicId);
            whole = (await SucceededAsync(db, seed.Campaign)).PublicId;
            partial = (await SucceededAsync(db, seed.Campaign, more)).PublicId;
        }

        var verdict = new
        {
            campaign_id = campaign,
            read = whole,
            contact_id = contact,
            category = "interested",
            confidence = 0.9,
            reaction = "draft",
            nature = "person",
            actor = new { type = "role", id = "responder" },
            reason = "interested by the table; draft toward the demo",
        };

        var recorded = await api.RecordAsync<JournalEntryDto>(Operations.ReplyRecord, "recorded-by-read", verdict, Ct);
        var refused = await api.RecordErrorAsync(Operations.ReplyRecord, "read-not-whole", verdict with { read = partial }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal((Mailbox, "at-" + SentAt), ((string?)recorded.New!["plugin"], (string?)recorded.New!["message_id"]));
        Assert.Equal("read_not_whole", refused.Code);
    }

    /// <summary>What the letter says, who is on it and what its provider calls it, each a text found nowhere else.</summary>
    private static readonly string[] LetterTexts =
        ["letter-name-5c1d", "letter-from-7a20", "letter-to-91be", "letter-subject-3f44", "letter-body-e8d2", "letter-person-0b6a"];

    /// <summary>A page that ends its thread and whose one message, of this direction, carries <see cref="LetterTexts"/>.</summary>
    private static JsonObject Letter(string direction)
    {
        var message = Message(direction, SentAt, id: $"<{LetterTexts[0]}@mail.example.test>", from: $"{LetterTexts[1]}@example.test");
        message["to"] = new JsonArray($"{LetterTexts[2]}@example.test");
        message["subject"] = LetterTexts[3];
        message["body"] = LetterTexts[4];
        var page = Page(message);
        page["thread"]!["subject"] = LetterTexts[3];
        page["thread"]!["contact"]!["name"] = LetterTexts[5];
        return page;
    }

    private static void AssertSaysNothingOfTheLetter(string text) =>
        Assert.All(LetterTexts, word => Assert.DoesNotContain(word, text, StringComparison.Ordinal));

    /// <summary>How many lines and register entries there are: what a verdict writes.</summary>
    private static async Task<(int Lines, int Entries)> RowsAsync(RuntimeApiFixture api)
    {
        await using var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return (await db.Journal.CountAsync(Ct), await db.Suppressions.CountAsync(Ct));
    }

    /// <summary>The command typed against the running runtime, with an environment of its own, empty; nothing goes to standard error.</summary>
    private static async Task<(int Exit, string Output)> CliAsync(RuntimeApiFixture api, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await CliApp.RunAsync(args, new CliEnvironment(output, error, api.Paths, Variables: new Dictionary<string, string>()), Ct);
        Assert.Equal(string.Empty, error.ToString());
        return (exit, output.ToString());
    }

    /// <summary>The verdict with its reply named by the read, and by hand as a role that copies the read's moment names it.</summary>
    private static (ReplyRecordRequest First, ReplyRecordRequest Second) BothWays(Seed seed, WorkItem read, bool readFirst) =>
        readFirst ? (ByRead(seed, read), ByHand(seed, SentAt)) : (ByHand(seed, SentAt), ByRead(seed, read));

    private static ReplyRecordRequest ByRead(Seed seed, WorkItem read) => new(
        seed.Campaign.PublicId,
        PluginId: null,
        ThreadId: null,
        MessageId: null,
        MessageAt: null,
        "interested",
        0.9,
        ReplyReaction.Draft,
        ContactId: seed.Contact.PublicId,
        Actor: Ada,
        Nature: ReplyNature.Person,
        Read: read.PublicId);

    private static ReplyRecordRequest ByHand(Seed seed, string sentAt) => new(
        seed.Campaign.PublicId,
        Mailbox,
        InThread,
        "at-" + sentAt,
        At(sentAt),
        "interested",
        0.9,
        ReplyReaction.Draft,
        ContactId: seed.Contact.PublicId,
        Actor: Ada,
        Nature: ReplyNature.Person);

    private static DateTimeOffset At(string moment) => DateTimeOffset.Parse(moment, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static ActorRef RunOf(Seed seed) => new(ActorType.Attempt, seed.Run.PublicId);

    private static IEnumerable<string> Codes(ValidationException refused) => refused.Details!.Select(detail => $"{detail.Field}/{detail.Code}");

    /// <summary>One request, through a context of its own, as the API gives each.</summary>
    private static async Task<JournalEntryDto> RecordAsync(TestDatabase database, ReplyRecordRequest request)
    {
        await using var db = database.Open();
        return await new ReplyService(db, new JournalWriter(new FixedClock(new DateTimeOffset(Noon)))).RecordAsync(request, Ct);
    }

    private static async Task<int> VerdictsAsync(TestDatabase database)
    {
        await using var db = database.Open();
        return await db.Journal.CountAsync(line => line.Kind == JournalKinds.ReplyClassified, Ct);
    }

    /// <summary>The campaign's judged replies over the day the reply came.</summary>
    private static async Task<ReplyCountRow> CountedAsync(TestDatabase database, Seed seed)
    {
        await using var db = database.Open();
        var day = new DateTimeOffset(Noon.Date, TimeSpan.Zero);
        return Assert.Single((await new ReplyCounts(db).CountAsync(new ReplyCountRequest([seed.Campaign.PublicId], day, day.AddDays(1)), Ct)).Campaigns);
    }

    private static async Task<WarmthState> WarmthAsync(TestDatabase database, Seed seed)
    {
        await using var db = database.Open();
        return await Warmth.OfAsync(db, seed.Campaign.Id, seed.Contact.Id, Ct);
    }

    private static async Task<string?> OptedOutAsync(TestDatabase database, Contact contact)
    {
        await using var db = database.Open();
        return await OptOuts.StandingAsync(db, contact.Id, Ct);
    }

    /// <summary>A campaign, a person with an address and a number, and a responder's run about them.</summary>
    private static async Task<Seed> SeedAsync(JasonDbContext db, string name = "Spring", string contactId = "cnt_01K52JR000000000000000000A")
    {
        var campaign = await OptOutRegisterTests.CampaignAsync(db, name);
        var contact = await OptOutRegisterTests.ContactAsync(db, contactId, ("email", "marta@example.test"), ("phone", "+15555550100"));
        var (_, run) = await OptOutRegisterTests.RunAsync(db, campaign, contact);
        return new Seed(campaign, contact, run);
    }

    private sealed record Seed(Campaign Campaign, Contact Contact, Attempt Run);
}
