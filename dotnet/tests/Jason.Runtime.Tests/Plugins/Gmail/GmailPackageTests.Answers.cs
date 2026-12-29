using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Events;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Events;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Tests.Dispatch;
using Jason.Runtime.Tests.Plugins.Invocation;
using Jason.Runtime.Tests.Plugins.Reply;
using Jason.Runtime.Tests.Routing;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Plugins.Gmail;

/// <summary>The answers to the plugin's letters: noticed by headers alone, read, and answered, and no other letter touched.</summary>
public sealed partial class GmailPackageTests
{
    private const string Get = "conversation.get";
    private const string Reply = "conversation.reply";
    private const string List = "conversation.list";

    /// <summary>
    /// A person's line through the runtime's own steps: a letter approved and sent, their answer in its thread among letters of
    /// other people, the events read of the account, and the line it says. The answer is found by the contact the send pinned and
    /// is the campaign's own; it holds the person's line, and it queues the read of its thread, which succeeds, and the responder that
    /// waits for it. The campaign's follow-up in the thread is no answer.
    /// </summary>
    [Fact]
    public async Task An_answer_reaches_the_campaign_that_wrote_as_its_own()
    {
        var clock = new FixedClock(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        await using var started = await StartAsync(clock: clock, prepare: paths =>
        {
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Dispatcher"] = JsonNode.Parse("""{"TickSeconds":3600,"RetryDelaySeconds":0}""");
            settings["Manager"] = new JsonObject
            {
                ["Triggers"] = new JsonArray(JournalKinds.DecisionAnswered),
                ["ReviewSeconds"] = ManagerOptions.MaximumReviewSeconds,
                ["DeepReviewSeconds"] = ManagerOptions.MaximumReviewSeconds,
            };

            // A responder is created only where one could be launched. No program of this name is there, and none is started here:
            // the responder waits for the read first.
            settings["Roles"] = new JsonObject { ["DefaultEntryCommand"] = new JsonArray("agent-host") };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString());
            TestRoutes.WriteGlobal(paths, TestRoutes.GlobalDefault(Id));
        });
        var api = await DispatchHarness.ScannedOnceAsync(started, Ct);
        var (campaign, contact) = await WorkAsync(api);

        var first = await SendApprovedAsync(api, campaign, contact, "Hi Marta");
        var second = await SendApprovedAsync(api, campaign, contact, "Any news?");
        Assert.Contains($".{campaign}.{contact}.", first, StringComparison.Ordinal);
        Assert.Equal(first, Header(Sends[1], "In-Reply-To"));

        // Eleven minutes on, past the events cadence and short of the dispatcher's tick, with somebody else's letter on each side.
        var at = clock.GetUtcNow().AddMinutes(5);
        Arrives("From: Stranger <stranger@elsewhere.example>\r\nMessage-ID: <s1@elsewhere.example>\r\nSubject: Private matter", "Not for Jason", at);
        Arrives(Answer(second, "Re: The Lisbon meetup"), "Yes, Tuesday works.", at);
        Arrives("From: Stranger <stranger@elsewhere.example>\r\nReferences: <s1@elsewhere.example>\r\nSubject: Private matter", "Still not", at);
        clock.Advance(TimeSpan.FromMinutes(11));
        for (var scan = 0; scan < 12 && (await LinesAsync(api, campaign, JournalKinds.ContactsPaused)).Count == 0; scan++)
        {
            await ScanAsync(api);
        }

        var line = Assert.Single(await LinesAsync(api, campaign, JournalKinds.InboundReplyObserved));
        var said = JsonNode.Parse(line.New!.ToJsonString())!;
        Assert.Equal(("contact_pin", true, contact, Id), ((string?)said["attributed_by"], (bool?)said["campaign_own"], (string?)said["contact_id"], (string?)said["plugin"]));
        Assert.Equal(at, DateTimeOffset.Parse((string)said["last_activity_at"]!, CultureInfo.InvariantCulture));
        Assert.Single(await LinesAsync(api, campaign, JournalKinds.ContactsPaused));
        await using (var db = new JasonDbContext(JasonDbContext.CreateOptions(api.Paths.DatabaseFile)))
        {
            Assert.Equal("thread_moved", Assert.Single(await db.Events.AsNoTracking().ToListAsync(Ct)).Kind);
            var made = await db.WorkItems.AsNoTracking().Where(item => item.Operation == Get || item.Role == Responder.Role).ToListAsync(Ct);
            var queued = Assert.Single(made, item => item.Operation == Get);
            var responder = Assert.Single(made, item => item.Role == Responder.Role);
            Assert.Equal((WorkItemStatus.Succeeded, (string?)said["thread"]), (queued.Status, (string?)queued.Context["input"]!["thread"]!["external_id"]));
            var about = responder.Context["inbound_reply"]!;
            Assert.Equal((queued.PublicId, (string?)said["thread"], contact, Id), ((string?)about["read"], (string?)about["thread"], (string?)about["contact_id"], (string?)about["plugin"]));
            Assert.Equal(WorkItemStatus.Waiting, responder.Status);
        }

        // The thread the line names is the one a read opens, whole and in order, by the same moment.
        var read = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation((string)said["thread"]!)));
        Assert.Equal(["Hi Marta", "Any news?", "Yes, Tuesday works."], read["messages"]!.AsArray().Select(message => (string?)message!["body"]));
        Assert.Equal(at, DateTimeOffset.Parse((string)read["messages"]![2]!["sent_at"]!, CultureInfo.InvariantCulture));

        // Of a letter in another thread not a header was asked for, and nothing of it is written; nothing was marked as read.
        Assert.Equal([1, 2, 4], Fetched().Distinct().Order());
        Assert.Empty(Marked);
        var written = Files(api.Resolve<JasonPaths>().PluginWorkDirectory) + Files(api.Paths.LogsDirectory);
        foreach (var secret in new[] { "stranger", "elsewhere", "Private matter", "Not for Jason", "Tuesday", "marta", "Lisbon" })
        {
            Assert.DoesNotContain(secret, written, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// A page is the answers after the cursor and nothing else, each by its identifiers and the moment it reached the mailbox; the
    /// cursor goes on from there. The server is asked which letters answer one of ours or stand with one that does, and of no other is a header fetched.
    /// </summary>
    [Fact]
    public async Task A_read_of_events_is_the_answers_and_nothing_else()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Arrives("From: Other <other@elsewhere.example>\r\nReferences: <x@elsewhere.example>", "x", at);
        Arrives(Answer(sent, "Re: The Lisbon meetup") + "\r\nAuto-Submitted: auto-replied", "Out of office", at, seen: true);
        Arrives("From: mailer-daemon@googlemail.example\r\nX-Failed-Recipients: marta@puerto.example\r\nReferences: " + sent, "x", at);
        Arrives("From: " + Mailbox + "\r\nMessage-ID: <by-hand@gmail.example>\r\nReferences: " + sent, "x", at);
        Arrives(Answer(sent, "Re: The Lisbon meetup"), "Not sent", at, draft: true);

        var first = Page(await EventsAsync(api, since: at.AddDays(-30)));
        var again = Page(await EventsAsync(api, (string)first["cursor"]!));
        Arrives(Answer(sent, "Re: The Lisbon meetup"), "Back now", at);
        var next = Page(await EventsAsync(api, (string)again["cursor"]!));

        var moved = Assert.Single(first["events"]!.AsArray())!.AsObject();
        Assert.Equal(
            $$"""{"kind":"thread_moved","id":null,"occurred_at":"{{at:yyyy-MM-dd'T'HH:mm:ss'.000Z'}}","thread":"1851234567890100001","contact":"{{Contact}}","campaign":null,"moved_by":"other_side","channel":"email","unread":false,"has_meeting_intent":null}""",
            moved.ToJsonString());
        Assert.Equal(("1.7.6", false), ((string?)first["cursor"], (bool)first["has_more"]!));
        Assert.Empty(again["events"]!.AsArray());
        Assert.Equal("1.7.6", (string?)again["cursor"]);
        Assert.True((bool)Assert.Single(next["events"]!.AsArray())!["unread"]!);
        Assert.Equal("1.7.7", (string?)next["cursor"]);

        // After the letter's one sign-in, a page is five where something new may be an answer, and two where no letter came at all.
        Assert.Equal(1 + 5 + 2 + 5, Starts.Length);
        Assert.Equal([1, 3, 4, 5, 7], Fetched());
        Assert.All(
            Runs.Where(run => Option(run, "url").Contains(";UID=", StringComparison.Ordinal)),
            run => Assert.EndsWith(";SECTION=HEADER.FIELDS%20(FROM%20IN-REPLY-TO%20REFERENCES%20X-FAILED-RECIPIENTS)/;PARTIAL=0.16384", Option(run, "url"), StringComparison.Ordinal));
        Assert.Empty(Marked);
    }

    /// <summary>
    /// A letter that is neither the plugin's nor an answer to one is never asked for, so its unread mark cannot change, whatever becomes of the
    /// connection. Those that are asked for stay as unread as they were: where the connection is lost on the way, before any of the
    /// transfers, or given up each time because the server said something unasked, what was unread is marked so again and what was read is left.
    /// </summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(null, true)]
    public async Task A_letter_stays_as_unread_as_it_was(int? lost, bool chatty)
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.UtcNow;
        Arrives("From: Other <other@elsewhere.example>\r\nMessage-ID: <o@elsewhere.example>\r\nSubject: Lisbon", "Unrelated", at);
        Arrives(Answer(sent, "Re: The Lisbon meetup", "<m1@puerto.example>"), "One", at.AddMinutes(1));
        Arrives(Answer(sent, "Re: The Lisbon meetup", "<m2@puerto.example>"), "Two", at.AddMinutes(2), seen: true);
        Arrives(Answer(sent, "Re: The Lisbon meetup", "<m3@puerto.example>"), "Three", at.AddMinutes(3));
        Arrives("From: Other <other@elsewhere.example>\r\nReferences: <o@elsewhere.example>", "Unrelated too", at.AddMinutes(4));
        Curl(lost: lost, chatty: chatty);

        var page = Page(await EventsAsync(api, since: at.AddDays(-1)));
        var read = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread)));

        Assert.Equal([true, false, true], page["events"]!.AsArray().Select(moved => (bool)moved!["unread"]!));
        Assert.Equal(["Hi Marta", "One", "Two", "Three"], read["messages"]!.AsArray().Select(message => (string?)message!["body"]));
        Assert.Equal([1, 3, 4, 5], Fetched().Distinct().Order());
        Assert.Empty(Marked);
        var unread = Runs.Select(Request).Where(request => request.StartsWith("UID STORE ", StringComparison.Ordinal)).ToList();
        Assert.Equal(lost is not null || chatty, unread.Count > 0);
        Assert.All(unread, request => Assert.Matches("^UID STORE (3|5|3,5) -FLAGS\\.SILENT \\(\\\\Seen\\)$", request));
    }

    /// <summary>
    /// Where the unread mark cannot be put back, the read goes on, and one line says how many letters may stay marked as read, and not which.
    /// </summary>
    [Fact]
    public async Task A_mark_that_cannot_be_put_back_is_said_by_its_count()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        Arrives(Answer(sent, "Re: The Lisbon meetup"), "One", DateTimeOffset.UtcNow);
        Arrives(Answer(sent, "Re: The Lisbon meetup"), "Two", DateTimeOffset.UtcNow);
        Curl(imap: On("UID STORE", 28), lost: 1);

        var page = Page(await EventsAsync(api, "1.7.1"));

        Assert.Equal(2, page["events"]!.AsArray().Count);
        Assert.Equal(["2", "3"], Marked);
        var line = Assert.Single(
            Files(api.Resolve<JasonPaths>().PluginWorkDirectory).Split('\n'), each => each.Contains("may stay marked as read", StringComparison.Ordinal));
        var said = JsonNode.Parse(line)!;
        Assert.Equal(("warn", """{"letters":2}"""), ((string?)said["level"], said["data"]!.ToJsonString()));
    }

    /// <summary>
    /// The mailbox is opened read-only again after every ten letters of a run, so what a lost connection can mark is the few letters up to
    /// there, and those alone are marked unread again.
    /// </summary>
    [Fact]
    public async Task A_lost_connection_reaches_no_further_than_the_next_opening()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        for (var letter = 0; letter < 25; letter++)
        {
            Arrives(Answer(sent, "Re: The Lisbon meetup"), "x", DateTimeOffset.UtcNow);
        }

        // The run is EXAMINE, the facts, ten heads, EXAMINE, ten heads, EXAMINE, five: the connection goes before the ninth head.
        Curl(lost: 10);
        var page = Page(await EventsAsync(api, "1.7.1"));

        Assert.Equal(25, page["events"]!.AsArray().Count);
        Assert.Equal("UID STORE 10,11 -FLAGS.SILENT (\\Seen)", Request(Runs[^1]));
        Assert.Empty(Marked);
    }

    /// <summary>
    /// A letter is the person's answer where it says it answers one of ours, whoever wrote it, or where it comes from the address ours
    /// went to. What a colleague answers to the owner, who passed the letter on, only stands under ours and is no event.
    /// </summary>
    [Fact]
    public async Task A_letter_that_only_stands_under_ours_is_judged_by_who_wrote_it()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.UtcNow;
        Arrives(Forwarded(sent), "What do you think?", at, seen: true, thread: Thread);
        Arrives(Colleague(sent), "Floor is 5k", at.AddMinutes(1), thread: Thread);
        Arrives("From: Boss <boss@puerto.example>\r\nMessage-ID: <b@puerto.example>\r\nIn-Reply-To: " + sent, "For Marta: yes", at.AddMinutes(2));
        Arrives($"From: <{Person}>\r\nMessage-ID: <m@puerto.example>\r\nIn-Reply-To: <b@puerto.example>\r\nReferences: {sent} <b@puerto.example>", "Yes from me too", at.AddMinutes(3));

        var page = Page(await EventsAsync(api, since: at.AddDays(-1)));

        Assert.Equal(
            [Stamp(at.AddMinutes(2)), Stamp(at.AddMinutes(3))],
            page["events"]!.AsArray().Select(moved => (string?)moved!["occurred_at"]));
    }

    /// <summary>
    /// A person's second letter answers their own first one and not the plugin's. It is found by its conversation, which was answered before, and
    /// so is one that names what it answers in References alone. In a conversation nobody answered yet such a letter is not found, and
    /// nothing of it is asked for.
    /// </summary>
    [Fact]
    public async Task A_further_answer_is_found_by_its_conversation()
    {
        await using var api = await StartAsync();
        var answered = Reference(await InvokeAsync(api, Send, Letter()));
        var alone = Reference(await InvokeAsync(api, Send, Letter(Second, "Another matter")));
        var at = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Arrives(Answer(answered, "Re: The Lisbon meetup", "<m1@puerto.example>"), "One", at.AddDays(-3));
        Arrives($"From: <{Person}>\r\nMessage-ID: <m2@puerto.example>\r\nIn-Reply-To: <m1@puerto.example>\r\nReferences: {answered} <m1@puerto.example>", "Two", at);
        Arrives($"From: <{Person}>\r\nMessage-ID: <m3@puerto.example>\r\nReferences: {answered}", "Three", at.AddMinutes(1));
        Arrives($"From: <{Person}>\r\nMessage-ID: <m4@puerto.example>\r\nReferences: {alone}", "Nothing says what it answers", at.AddMinutes(2));
        Arrives("From: Other <other@elsewhere.example>\r\nMessage-ID: <o@elsewhere.example>", "Unrelated", at.AddMinutes(3));

        var page = Page(await EventsAsync(api, "1.7.3"));

        Assert.Equal([Stamp(at), Stamp(at.AddMinutes(1))], page["events"]!.AsArray().Select(moved => (string?)moved!["occurred_at"]));
        Assert.All(page["events"]!.AsArray(), moved => Assert.Equal((Thread, Contact), ((string?)moved!["thread"], (string?)moved["contact"])));
        Assert.Equal([4, 5], Fetched());
    }

    /// <summary>
    /// Under another subject Gmail begins a new conversation, with none of the plugin's letters in it. The answer there says which one it
    /// answers, and that letter tells who the conversation is with: it is listed, read and answered as any other, in itself and under its own
    /// subject. One that names a letter the mailbox does not hold is still no conversation of the plugin's.
    /// </summary>
    [Fact]
    public async Task An_answer_under_another_subject_is_a_conversation_of_its_own()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Arrives("From: Other <other@elsewhere.example>\r\nMessage-ID: <o@elsewhere.example>\r\nSubject: Another matter", "Unrelated", at);
        Arrives(Answer(sent, "Another matter", "<m1@puerto.example>"), "Something else", at.AddMinutes(1));
        Arrives($"From: <{Person}>\r\nMessage-ID: <m2@puerto.example>\r\nSubject: Re: Another matter\r\nIn-Reply-To: <m1@puerto.example>\r\nReferences: {sent} <m1@puerto.example>", "And more", at.AddMinutes(2));
        Arrives(Answer(sent.Replace(First, Third, StringComparison.Ordinal), "A letter deleted since"), "x", at.AddMinutes(3), thread: "13");
        const string thread = "1851234567890100003";

        var page = Page(await EventsAsync(api, "1.7.1"));
        var listed = ReplyOperations.Succeeded(List, await InvokeAsync(api, List, Threads()));
        var read = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(thread)));

        Assert.Equal([thread, thread, "13"], page["events"]!.AsArray().Select(moved => (string?)moved!["thread"]));
        var item = Assert.Single(listed["items"]!.AsArray())!;
        Assert.Equal(
            (thread, "Another matter", Contact, Campaign, Stamp(at.AddMinutes(2))),
            ((string?)item["external_id"], (string?)item["subject"], (string?)item["contact"]!["external_id"], (string?)item["campaign_external_id"], (string?)item["last_activity_at"]));
        Assert.Equal(["Something else", "And more"], read["messages"]!.AsArray().Select(message => (string?)message!["body"]));
        Assert.Equal(Contact, (string?)read["thread"]!["contact"]!["external_id"]);
        Assert.Equal("conversation_not_found", ReplyOperations.Failed(Get, await InvokeAsync(api, Get, Conversation("13"))).Code);
        Assert.DoesNotContain(2, Fetched());
        Assert.Empty(Marked);

        var elsewhere = AnswerTo(thread);
        elsewhere["contacts"]![0]!["channels"]![0]!["value"] = "marta@elsewhere.example";
        Assert.Equal("thread_contact_mismatch", ReplyOperations.Failed(Reply, await InvokeAsync(api, Reply, elsewhere)).Code);
        ReplyOperations.Succeeded(Reply, await InvokeAsync(api, Reply, AnswerTo(thread)));
        Assert.Equal(
            ("<" + Person + ">", "Re: Another matter", "<m2@puerto.example>"),
            (Option(Sends[^1], "mail-rcpt"), Header(Sends[^1], "Subject"), Header(Sends[^1], "In-Reply-To")));
        Assert.Equal(3, ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(thread)))["messages"]!.AsArray().Count);
    }

    /// <summary>
    /// A letter of the plugin's that nobody answered is no conversation to read or to answer yet; with the plugin's own follow-up under it, it
    /// is. Of a conversation refused nothing is asked for.
    /// </summary>
    [Fact]
    public async Task A_letter_nobody_answered_is_no_conversation_yet()
    {
        await using var api = await StartAsync();
        var first = Reference(await InvokeAsync(api, Send, Letter()));

        var read = ReplyOperations.Failed(Get, await InvokeAsync(api, Get, Conversation(Thread)));
        Assert.Equal("conversation_not_found", read.Code);
        Assert.Contains("answered or followed up", read.Message, StringComparison.Ordinal);
        Assert.Empty(Fetched());

        Reference(await InvokeAsync(api, Send, Letter(Second, follows: first)));
        Assert.Equal(2, ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread)))["messages"]!.AsArray().Count);
        Assert.Empty(ReplyOperations.Succeeded(List, await InvokeAsync(api, List, Threads()))["items"]!.AsArray());
    }

    /// <summary>
    /// The list is the conversations in which a letter of the plugin's was answered, the one answered last first, each at the moment the
    /// events say of its last answer; a later letter of the owner's, a draft or a colleague's moves none.
    /// </summary>
    [Fact]
    public async Task The_answered_conversations_are_listed()
    {
        await using var api = await StartAsync();
        var first = Reference(await InvokeAsync(api, Send, Letter()));
        var second = Reference(await InvokeAsync(api, Send, Letter(Second, "Зустріч")));
        Reference(await InvokeAsync(api, Send, Letter(Third, "Unanswered")));
        var at = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Arrives(Answer(second, "Re: " + Header(Sends[1], "Subject"), "<m1@puerto.example>"), "One", at.AddMinutes(1), seen: true);
        Arrives(Answer(first, "Re: The Lisbon meetup", "<m2@puerto.example>"), "Two", at.AddMinutes(2));
        Arrives($"From: <{Mailbox}>\r\nMessage-ID: <hand@gmail.example>\r\nIn-Reply-To: {second}", "By hand", at.AddMinutes(3), seen: true);
        Arrives(Colleague(second), "5k", at.AddMinutes(4), seen: true, thread: "1851234567890100002");
        Arrives($"From: <{Mailbox}>\r\nMessage-ID: <draft@gmail.example>\r\nIn-Reply-To: {second}", "Not sent", at.AddMinutes(5), seen: true, draft: true);
        Arrives("From: Other <other@elsewhere.example>\r\nMessage-ID: <o@elsewhere.example>", "Unrelated", at.AddMinutes(6));

        var listed = await InvokeAsync(api, List, Threads());
        var page = ReplyOperations.Succeeded(List, listed);
        var last = ReplyOperations.Succeeded(List, await InvokeAsync(api, List, Threads(limit: 1, offset: 1)));
        var since = ReplyOperations.Succeeded(List, await InvokeAsync(api, List, Threads(since: at.AddMinutes(2))));
        var person = ReplyOperations.Succeeded(List, await InvokeAsync(api, List, Threads(contact: Contact)));
        var moved = Page(await EventsAsync(api, since: at.AddDays(-1)))["events"]!.AsArray();

        var items = page["items"]!.AsArray();
        Assert.Equal(
            $$$"""{"external_id":"{{{Thread}}}","channel":"email","subject":"The Lisbon meetup","preview":null,"last_activity_at":"{{{Stamp(at.AddMinutes(2))}}}","unread":true,"contact":{"external_id":"{{{Contact}}}","name":null},"campaign_external_id":"{{{Campaign}}}","has_meeting_intent":null,"vendor":{"is_last_message_planned":null,"state":null,"category":null}}""",
            items[0]!.ToJsonString());
        Assert.Equal(("Зустріч", Stamp(at.AddMinutes(1)), false), ((string?)items[1]!["subject"], (string?)items[1]!["last_activity_at"], (bool)items[1]!["unread"]!));
        Assert.Equal((2, false), (items.Count, (bool)page["has_more"]!));
        Assert.Equal(items[1]!.ToJsonString(), Assert.Single(last["items"]!.AsArray())!.ToJsonString());
        Assert.Equal(items[0]!.ToJsonString(), Assert.Single(since["items"]!.AsArray())!.ToJsonString());
        Assert.Equal(items.ToJsonString(), person["items"]!.ToJsonString());
        Assert.Equal(
            items.Select(item => ((string?)item!["external_id"], (string?)item["last_activity_at"])).Order(),
            moved.Select(each => ((string?)each!["thread"], (string?)each["occurred_at"])).Order());
        Assert.DoesNotContain(8, Fetched());
        Assert.DoesNotContain(9, Fetched());
        Assert.Empty(Marked);

        // The read that names the campaign for the first time links it, by Jason's own identifier.
        Assert.Equal(Campaign, (string?)((InvocationOutcome.Succeeded)listed.Outcome).ExternalIds!["campaign"]);
    }

    /// <summary>What the mailbox holds nothing of is an empty page, asked of nobody; a person the plugin never wrote to is said to be one.</summary>
    [Fact]
    public async Task A_list_of_what_is_not_there_is_empty()
    {
        await using var api = await StartAsync();
        var linkedin = Threads();
        linkedin["args"]!["thread_channel"] = "linkedin";
        var filed = Threads();
        filed["args"]!["category"] = new JsonObject { ["external_id"] = "3" };

        foreach (var input in new[] { linkedin, filed, Threads(campaign: "c_7714\" OR ALL") })
        {
            Assert.Empty(ReplyOperations.Succeeded(List, await InvokeAsync(api, List, input))["items"]!.AsArray());
        }

        var unknown = Threads(contact: Contact);
        unknown["contacts"]![0]!["external_ids"] = new JsonObject();
        Assert.Equal("contact_not_linked", ReplyOperations.Failed(List, await InvokeAsync(api, List, unknown)).Code);
        Assert.Empty(Runs);
        Assert.Empty(ReplyOperations.Succeeded(List, await InvokeAsync(api, List, Threads(campaign: "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRX")))["items"]!.AsArray());
    }

    /// <summary>
    /// Where more letters are found than curl reads in one line, the mailbox is searched a window of numbers at a time, and none is passed over.
    /// </summary>
    [Fact]
    public async Task A_search_longer_than_curl_reads_goes_by_windows()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddDays(-9).ToUnixTimeSeconds());
        int[] numbers = [.. Enumerable.Range(2_000_000_010, 15), .. Enumerable.Range(2_000_007_001, 9), 2_000_012_000];
        foreach (var uid in numbers)
        {
            Arrives(Answer(sent, "Re: The Lisbon meetup"), "x", at.AddMinutes(uid - 2_000_000_000), uid: uid);
        }

        Curl(line: 200);
        var moments = new List<string>();
        var page = Page(await EventsAsync(api, "1.7.2000000000"));
        for (var pages = 0; pages < 6; pages++)
        {
            moments.AddRange(page["events"]!.AsArray().Select(moved => (string)moved!["occurred_at"]!));
            if (!(bool)page["has_more"]!)
            {
                break;
            }

            page = Page(await EventsAsync(api, (string)page["cursor"]!));
        }

        Assert.Equal(numbers.Select(uid => Stamp(at.AddMinutes(uid - 2_000_000_000))), moments);
        Assert.Equal("1.7.2000012000", (string?)page["cursor"]);
    }

    /// <summary>
    /// What a letter holds is never read as the server's words, whichever way this curl reads a command's answer, and every letter asked for
    /// comes whole: a list of lines that begin with a star, lines that end a command, and one longer than curl reads.
    /// </summary>
    [Theory]
    [InlineData("first")]
    [InlineData("protocol")]
    public async Task A_letter_s_text_is_never_the_server_s_word(string literals)
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        Curl(literals: literals);
        string[] texts =
        [
            "* price\r\n* date\r\n* 9 FETCH (UID 9 BODY[] {5}\r\nabc",
            string.Concat(Enumerable.Range(1, 12).Select(tag => $"A{tag:D3} BAD x\r\n")),
            string.Concat(Enumerable.Range(1, 12).Select(tag => $"A{tag:D3} OK x\r\n")),
            new string('y', 70_000) + "\r\nend",
        ];
        for (var letter = 0; letter < texts.Length; letter++)
        {
            Arrives(Answer(sent, "Re: The Lisbon meetup") + "\r\nContent-Type: text/plain; charset=utf-8", texts[letter], DateTimeOffset.UtcNow.AddMinutes(letter + 1));
        }

        var read = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread)));
        var page = Page(await EventsAsync(api, since: DateTimeOffset.UtcNow.AddDays(-1)));

        Assert.Equal(["Hi Marta", .. texts.Select(text => text.Length > 12_000 ? text[..12_000] : text)], read["messages"]!.AsArray().Select(message => (string?)message!["body"]));
        Assert.Equal(4, page["events"]!.AsArray().Count);
        Assert.DoesNotContain(Runs, run => Request(run).Contains("BODY", StringComparison.Ordinal));
    }

    /// <summary>A read by date keeps to its span across its pages, and a full page goes on from its last answer.</summary>
    [Fact]
    public async Task A_read_by_date_keeps_to_its_span()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var from = new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
        foreach (var hours in new[] { -48, -1, 0, 5, 9, 10, 72 })
        {
            Arrives(Answer(sent, "Re: The Lisbon meetup"), "x", from.AddHours(hours));
        }

        var moments = new List<string>();
        var page = Page(await EventsAsync(api, since: from, until: from.AddHours(10), limit: 2));
        for (var pages = 0; pages < 6; pages++)
        {
            moments.AddRange(page["events"]!.AsArray().Select(moved => (string)moved!["occurred_at"]!));
            if (!(bool)page["has_more"]!)
            {
                break;
            }

            page = Page(await EventsAsync(api, (string)page["cursor"]!, limit: 2));
        }

        Assert.Equal(["2026-11-10T12:00:00.000Z", "2026-11-10T17:00:00.000Z", "2026-11-10T21:00:00.000Z"], moments);
        Assert.Equal("1.7.8", (string?)page["cursor"]);
    }

    /// <summary>Each way a read of events fails, in the contract's four codes; a mailbox numbered anew is a cursor not known.</summary>
    [Fact]
    public async Task A_read_of_events_fails_in_the_contract_s_codes()
    {
        await using var api = await StartAsync();

        Curl(validity: 8);
        Assert.Equal("events_cursor_unknown", Failure(await EventsAsync(api, "1.7.5")).Code);
        Assert.Equal("events_cursor_unknown", Failure(await EventsAsync(api, "m|501")).Code);
        Curl(folders: ["(\\HasNoChildren) \"/\" \"INBOX\"", "(\\Sent) \"/\" \"[Gmail]/Sent\""]);
        Assert.Contains("All Mail", Failure(await EventsAsync(api, "1.7.5"), "events_unsupported").Message, StringComparison.Ordinal);
        Curl(imap: Answer(1, string.Empty, stderr: "curl: (1) Protocol \"imaps\" not supported"));
        Assert.Contains("install the full curl package", Failure(await EventsAsync(api, "1.7.5"), "events_unsupported").Message, StringComparison.Ordinal);
        Curl(login: Refused);
        Failure(await EventsAsync(api, "1.7.5"), "events_unauthorized");
        Curl(login: "NO [ALERT] Too many simultaneous connections. (Failure)");
        Failure(await EventsAsync(api, "1.7.5"), "events_unreachable");
        Curl(imap: Answer(28, string.Empty));
        Failure(await EventsAsync(api, "1.7.5"), "events_unreachable");

        // A folder that cannot be opened is exit 67 too, and no refused password.
        Curl(imap: On("STATUS", 67, "A003 NO [NONEXISTENT] Unknown Mailbox\r\n"));
        Failure(await EventsAsync(api, "1.7.5"), "events_unreachable");
        Curl(imap: On("UID SEARCH", 67));
        Assert.Equal("provider_unavailable", ReplyOperations.Failed(Get, await InvokeAsync(api, Get, Conversation(Thread))).Code);

        // An answer that ends without the server's word that it is done is not read as a whole one, though curl says nothing is wrong.
        Curl(imap: On("UID SEARCH", 0, "* SEARCH\r\n"));
        Failure(await EventsAsync(api, "1.7.5"), "events_unreachable");

        await using var unset = await StartAsync(password: null);
        Failure(await EventsAsync(unset, "1.7.5"), "events_unauthorized");
    }

    /// <summary>A conversation is read as its letters stand, the oldest first and a page at a time, with nothing marked read.</summary>
    [Fact]
    public async Task A_conversation_of_ours_is_read()
    {
        await using var api = await StartAsync(name: "Ann Seller");
        var sent = Reference(await InvokeAsync(api, Send, Letter(subject: "Зустріч", body: "Перший\nлист")));
        var at = DateTimeOffset.UtcNow;
        Arrives(
            Answer(sent, "=?windows-1251?B?UmU6IMfz8fLw8/c=?=") + "\r\nCc: \"Boss, the\" <boss@puerto.example>, nobody\r\nContent-Type: text/html; charset=utf-8",
            "<p>" + new string('я', 13_000) + "</p>",
            at.AddMinutes(1),
            thread: Thread);
        Arrives("From: broken\r\nReferences: " + sent + "\r\nContent-Type: image/png", "\u0001", at.AddMinutes(2));

        var whole = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread)));
        var page = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread, 1, 1)));

        Assert.Equal(("Зустріч", Contact, true), ((string?)whole["thread"]!["subject"], (string?)whole["thread"]!["contact"]!["external_id"], (bool)whole["thread"]!["unread"]!));
        var messages = whole["messages"]!.AsArray();
        Assert.Equal(["outbound", "inbound", "unknown"], messages.Select(message => (string?)message!["direction"]));
        Assert.Equal(("Перший\r\nлист", sent, Mailbox), ((string?)messages[0]!["body"], (string?)messages[0]!["external_id"], (string?)messages[0]!["from"]));
        Assert.Equal((12_000, true, Person), (((string)messages[1]!["body"]!).Length, (bool)messages[1]!["truncated"]!, (string?)messages[1]!["from"]));
        Assert.Equal("""["boss@puerto.example"]""", messages[1]!["cc"]!.ToJsonString());
        Assert.Null(messages[2]!["body"]);
        Assert.False((bool)whole["has_more"]!);
        // The letter, then for each page the folder, the conversation, its heads and its letters: four sign-ins.
        Assert.Equal([1, 1, 2, 5, 4, 1, 2, 5, 2], Starts.Select(start => start["options"]!.AsArray().Count(option => (string?)option![0] == "url")));
        Assert.Equal((1, true), (page["messages"]!.AsArray().Count, (bool)page["has_more"]!));
        Assert.Equal(messages[1]!.ToJsonString(), page["messages"]![0]!.ToJsonString());
        Assert.Empty(Marked);
    }

    /// <summary>
    /// A conversation that holds no letter of this plugin is refused, to a read and to an answer, with none of its letters' text
    /// fetched: somebody else's, one the person began by hand, one with a letter that only claims to be ours, and one not there.
    /// </summary>
    [Fact]
    public async Task A_conversation_that_is_not_ours_is_refused()
    {
        await using var api = await StartAsync();
        var ours = $"<{First}.{Campaign}.{Contact}.1636f913@gmail.example>";
        Arrives("From: Other <other@elsewhere.example>\r\nMessage-ID: <a@elsewhere.example>\r\nSubject: Private", "x", DateTimeOffset.UtcNow, thread: "11");
        Arrives("From: " + Mailbox + "\r\nMessage-ID: <by-hand@gmail.example>\r\nTo: " + Person, "x", DateTimeOffset.UtcNow, thread: "12");
        Arrives("From: Marta <" + Person + ">\r\nMessage-ID: " + ours + "\r\nTo: " + Person, "x", DateTimeOffset.UtcNow, thread: "13");

        foreach (var thread in new[] { "11", "12", "13", "14", "0", "11 OR ALL", "t_501" })
        {
            var read = ReplyOperations.Failed(Get, await InvokeAsync(api, Get, Conversation(thread)));
            var answer = ReplyOperations.Failed(Reply, await InvokeAsync(api, Reply, AnswerTo(thread)));
            Assert.Equal(("conversation_not_found", "conversation_not_found"), (read.Code, answer.Code));
        }

        Assert.Empty(Sends);
        Assert.DoesNotContain(Runs, run => Option(run, "url").EndsWith("/;PARTIAL=0.262144", StringComparison.Ordinal) || Request(run).Contains(" OR ", StringComparison.Ordinal));
        Assert.DoesNotContain(1, Fetched());
        Assert.DoesNotContain(2, Fetched());
    }

    /// <summary>
    /// An answer goes to the person alone, under the letter it answers, the latest one or the one named, with that letter's subject
    /// and the letters above it; it carries a Message-ID of ours, so what comes back to it is an answer too.
    /// </summary>
    [Fact]
    public async Task An_answer_goes_into_the_conversation_to_the_person_alone()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.UtcNow;
        Arrives(Answer(sent, "RE: re: The \"Lisbon\"\r\n meetup", "<m1@puerto.example>") + "\r\nCc: boss@puerto.example\r\nReply-To: other@elsewhere.example", "Yes", at.AddMinutes(1), thread: Thread);
        Arrives(Answer(sent, "=?utf-8?Q?=D0=A2=D0=B0=D0=BA=0D=0ABcc:_x@y.example?=", "<m2@puerto.example>"), "And", at.AddMinutes(2), thread: Thread);
        Arrives("From: mailer-daemon@googlemail.example\r\nMessage-ID: <d@googlemail.example>\r\nReferences: " + sent, "x", at.AddMinutes(3));
        Arrives(Forwarded(sent), "x", at.AddMinutes(4), thread: Thread);
        Arrives(Colleague(sent), "x", at.AddMinutes(5), thread: Thread);
        Arrives("From: <" + Mailbox + ">\r\nMessage-ID: <draft@gmail.example>\r\nSubject: Re: my floor\r\nIn-Reply-To: <m2@puerto.example>\r\nReferences: " + sent, "x", at.AddMinutes(6), draft: true);

        var latest = await InvokeAsync(api, Reply, AnswerTo(Thread, "Thursday\nat 10", Second));
        var named = await InvokeAsync(api, Reply, AnswerTo(Thread, "ok", Third, message: "<m1@puerto.example>"));
        var unknown = await InvokeAsync(api, Reply, AnswerTo(Thread, message: "<none@puerto.example>"));
        var colleague = await InvokeAsync(api, Reply, AnswerTo(Thread, message: "<c@gmail.example>"));
        var held = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread)));

        var item = ReplyOperations.Succeeded(Reply, latest)["items"]![0]!;
        var id = $"<{Second}.{Campaign}.{Contact}.1636f913@gmail.example>";
        Assert.Equal((Thread, id, Contact), ((string?)item["thread_external_id"], (string?)item["message"]!["external_id"], (string?)item["external_ids"]!["contact"]));
        ReplyOperations.Succeeded(Reply, named);
        Assert.Equal("provider_call_failed", ReplyOperations.Failed(Reply, unknown).Code);
        Assert.Equal("provider_call_failed", ReplyOperations.Failed(Reply, colleague).Code);
        Assert.DoesNotContain("<draft@gmail.example>", held["messages"]!.AsArray().Select(message => (string?)message!["external_id"]));
        var (first, second) = (Sends[1], Sends[2]);
        Assert.Equal(3, Sends.Length);
        Assert.Equal(SendOptions.Length + 2, Names(first).Length);
        Assert.Equal(("<" + Person + ">", "<" + Person + ">", id), (Option(first, "mail-rcpt"), Header(first, "To"), Header(first, "Message-ID")));
        Assert.Equal("Thursday\r\nat 10", Body(first));
        Assert.Equal(("Re: Так Bcc: x@y.example", "<m2@puerto.example>", sent + "\r\n <m2@puerto.example>"), (Decoded(Header(first, "Subject")), Header(first, "In-Reply-To"), Header(first, "References")));
        Assert.Equal(("Re: The \"Lisbon\" meetup", "<m1@puerto.example>"), (Header(second, "Subject"), Header(second, "In-Reply-To")));
    }

    /// <summary>
    /// An answer is for the person this plugin wrote to there, at the address it wrote to, or nothing goes; and one whose answer was
    /// lost says so, with the person it was for.
    /// </summary>
    [Fact]
    public async Task An_answer_for_somebody_else_sends_nothing()
    {
        await using var api = await StartAsync();
        Arrives(Answer(Reference(await InvokeAsync(api, Send, Letter())), "Re: The Lisbon meetup"), "Yes", DateTimeOffset.UtcNow);
        var elsewhere = AnswerTo(Thread);
        elsewhere["contacts"]![0]!["channels"]![0]!["value"] = "marta@elsewhere.example";
        var another = AnswerTo(Thread);
        another["contacts"]![0]!["id"] = "cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRX";
        var pinned = AnswerTo(Thread);
        pinned["contacts"]![0]!["external_ids"] = new JsonObject { ["contact"] = "p_88421" };
        var linkedin = AnswerTo(Thread);
        linkedin["args"]!["channel"] = "linkedin";

        foreach (var (input, code) in new[]
        {
            (elsewhere, "thread_contact_mismatch"), (another, "thread_contact_mismatch"), (pinned, "thread_contact_mismatch"),
            (linkedin, "channel_mismatch"), (AnswerTo(Thread, "a\u0000b"), "message_invalid"),
        })
        {
            Assert.Equal(code, ReplyOperations.Failed(Reply, await InvokeAsync(api, Reply, input)).Code);
        }

        Assert.Single(Sends);
        Curl(smtp: Answer(28, UpToData + "354 Go ahead\r\n\n354"));
        var lost = ReplyOperations.Failed(Reply, await InvokeAsync(api, Reply, AnswerTo(Thread)));
        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous, Contact), (lost.Code, lost.Class, (string?)lost.ExternalIds!["contact"]));
    }

    /// <summary>
    /// Letters whose headers somebody made as large as they could, and wrote like the server's own words, do not end the read of the
    /// others: every answer among them is found, over as many pages as it takes, inside the package's limits.
    /// </summary>
    [Fact]
    public async Task Large_headers_do_not_end_a_read()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.UtcNow;
        var said = " X-GM-THRID 1 UID 1 INTERNALDATE \"27-Dec-2026 10:00:00 +0000\")\r\n\t* 9 FETCH (UID 9 X-GM-THRID 9 BODY[] {1}\r\n A004 BAD x\r\n ";
        var junk = "From: x@elsewhere.example\r\nReferences: " + sent + said + string.Concat(Enumerable.Repeat("<aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa@b.example>\r\n ", 2_000)) + "<end@b.example>";
        for (var letter = 0; letter < 120; letter++)
        {
            Arrives(junk, "x", at);
        }

        Arrives(Answer(sent, "Re: The Lisbon meetup"), "Yes", at);

        var first = Page(await EventsAsync(api, since: at.AddDays(-1)));
        var second = Page(await EventsAsync(api, (string)first["cursor"]!));

        Assert.Equal((0, true), (first["events"]!.AsArray().Count, (bool)first["has_more"]!));
        Assert.Single(second["events"]!.AsArray());
        Assert.Equal(("1.7.122", false), ((string?)second["cursor"], (bool)second["has_more"]!));
    }

    /// <summary>A page of the most letters a read may ask for, each as large as is read of one, ends inside the package's limits.</summary>
    [Fact]
    public async Task A_page_of_large_letters_is_read()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var attached = string.Concat(Enumerable.Repeat(new string('A', 76) + "\r\n", 4_000));
        for (var letter = 1; letter < 20; letter++)
        {
            Arrives(
                Answer(sent, "Re: The Lisbon meetup") + "\r\nContent-Type: multipart/mixed; boundary=b",
                "--b\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n" + new string('я', 12_000) + "\r\n--b\r\nContent-Type: image/png\r\nContent-Transfer-Encoding: base64\r\n\r\n" + attached + "--b--",
                DateTimeOffset.UtcNow.AddMinutes(letter));
        }

        var page = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread)));

        // The folder, the conversation, its heads, and its letters: as many of them in one run as fit in what may be read at once.
        Assert.Equal(1 + 4, Starts.Length);
        Assert.Equal([1, 1, 2, 23, 14], Starts.Select(start => start["options"]!.AsArray().Count(option => (string?)option![0] == "url")));

        // Twelve thousand letters outside ASCII are 72 kB of a result, so ten of them and the first letter fill a page.
        Assert.Equal((11, true), (page["messages"]!.AsArray().Count, (bool)page["has_more"]!));
        Assert.All(page["messages"]!.AsArray().Skip(1), message => Assert.Equal(12_000, ((string)message!["body"]!).Length));
    }

    /// <summary>The one conversation of a test: the stand-in's name for that of its first letter.</summary>
    private const string Thread = "1851234567890100001";

    private static JsonObject On(string command, int exit, string said = "")
    {
        var answer = Answer(exit, said);
        answer["on"] = command;
        return answer;
    }

    /// <summary>The letters any part of which was asked for, in order.</summary>
    private int[] Fetched() =>
        [.. Runs.Select(run => Regex.Match(Option(run, "url"), ";UID=([0-9]+)")).Where(uid => uid.Success).Select(uid => int.Parse(uid.Groups[1].Value, CultureInfo.InvariantCulture))];

    /// <summary>The letters a read marked as read.</summary>
    private string[] Marked => File.Exists(Path.Combine(_programs.Root, "curl.marked")) ? File.ReadAllLines(Path.Combine(_programs.Root, "curl.marked")) : [];

    private static string Stamp(DateTimeOffset moment) => moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'.000Z'", CultureInfo.InvariantCulture);

    /// <summary>The owner passes the thread on to a colleague, and the colleague answers the owner.</summary>
    private static string Forwarded(string sent) =>
        $"From: <{Mailbox}>\r\nTo: floor@gmail.example\r\nMessage-ID: <fwd@gmail.example>\r\nSubject: Fwd: Lisbon\r\nReferences: {sent}";

    private static string Colleague(string sent) =>
        $"From: Floor <floor@gmail.example>\r\nMessage-ID: <c@gmail.example>\r\nSubject: Re: Fwd: Lisbon - floor is 5k\r\nIn-Reply-To: <fwd@gmail.example>\r\nReferences: {sent} <fwd@gmail.example>";

    private static string Request(JsonObject run) => Options(run).FirstOrDefault(option => option[0] == "request")?[1] ?? string.Empty;

    private static string Answer(string to, string subject, string id = "<r1@puerto.example>") =>
        $"From: \"Alvarez, Marta\" <Marta.Alvarez@puerto.example>\r\nTo: <{Mailbox}>\r\nMessage-ID: {id}\r\nSubject: {subject}\r\nIn-Reply-To: {to}\r\nReferences: {to}";

    /// <summary>A letter that reaches the stand-in's mailbox.</summary>
    private void Arrives(string headers, string text, DateTimeOffset came, bool seen = false, string? thread = null, int? uid = null, bool draft = false) => File.AppendAllText(
        Path.Combine(_programs.Root, "curl.letters"),
        new JsonObject { ["source"] = headers + "\r\n\r\n" + text, ["came"] = came, ["seen"] = seen, ["draft"] = draft, ["thread"] = thread, ["uid"] = uid }.ToJsonString() + "\n");

    private static JsonObject Conversation(string thread, int limit = 20, int offset = 0) => new()
    {
        ["args"] = new JsonObject { ["thread"] = new JsonObject { ["external_id"] = thread }, ["limit"] = limit, ["offset"] = offset },
        ["campaign"] = CampaignFacts(),
    };

    private static JsonObject Threads(string? contact = null, string campaign = Campaign, int limit = 20, int offset = 0, DateTimeOffset? since = null)
    {
        var args = new JsonObject { ["limit"] = limit, ["offset"] = offset, ["source"] = "inbound" };
        if (since is not null)
        {
            args["since"] = Moment(since);
        }

        if (contact is not null)
        {
            return new JsonObject
            {
                ["args"] = args,
                ["contacts"] = new JsonArray(new JsonObject { ["id"] = contact, ["external_ids"] = new JsonObject { ["contact"] = contact } }),
            };
        }

        args["campaign"] = new JsonObject { ["external_id"] = campaign };
        return new JsonObject { ["args"] = args, ["campaign"] = CampaignFacts() };
    }

    private static JsonObject AnswerTo(string thread, string body = "Thursday works", string item = Second, string? message = null)
    {
        var input = Letter(item);
        input.Remove("follows");
        input["args"] = new JsonObject { ["channel"] = "email", ["thread"] = new JsonObject { ["external_id"] = thread }, ["body"] = body };
        if (message is not null)
        {
            input["args"]!["reply_to_message"] = new JsonObject { ["external_id"] = message };
        }

        var person = input["contacts"]![0]!.AsObject();
        person.Remove("first_name");
        person.Remove("last_name");
        return input;
    }

    private static Task<PluginInvocationResult> EventsAsync(
        RuntimeApiFixture api, string? cursor = null, DateTimeOffset? since = null, DateTimeOffset? until = null, int limit = 100)
    {
        var input = new JsonObject { ["cursor"] = cursor, ["since"] = Moment(since), ["until"] = Moment(until), ["limit"] = limit };
        Assert.Empty(SchemaValidator.Validate(input, EventsCatalog.Find("events.read")!.InputSchema));
        return PluginInvokerTests.InvokeAsync(
            api, new PluginInvocationRequest(Id, "events.read", input, null, "evr_01K0GMAILEVENTSREAD", Purpose: InvocationPurpose.Events), Ct);
    }

    private static string? Moment(DateTimeOffset? moment) => moment?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>The page the package answered, held to the events contract's output and carrying no pins.</summary>
    private static JsonObject Page(PluginInvocationResult result)
    {
        Assert.True(result.Outcome is InvocationOutcome.Succeeded, result.Outcome is InvocationOutcome.Failed failed ? failed.Error.Code + " " + failed.Error.Message + failed.Error.Details : result.Outcome.ToString());
        var succeeded = (InvocationOutcome.Succeeded)result.Outcome;
        Assert.Empty(EventsCatalog.Find("events.read")!.CheckResult(succeeded.Result));
        Assert.Null(succeeded.ExternalIds);
        return succeeded.Result!.AsObject();
    }

    private static OutcomeError Failure(PluginInvocationResult result, string? code = null)
    {
        var failed = Assert.IsType<InvocationOutcome.Failed>(result.Outcome).Error;
        var declared = Assert.Single(EventsCatalog.Find("events.read")!.FailureCodes, declared => declared.Code == failed.Code);
        Assert.Equal(declared.Class, failed.Class);
        Assert.Equal(code ?? failed.Code, failed.Code);
        return failed;
    }

    private static async Task<(string Campaign, string Contact)> WorkAsync(RuntimeApiFixture api)
    {
        var campaign = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Q3 founders" }, Ct)).Id;
        await api.PostOkAsync<CampaignDto>(Operations.CampaignStart, new { campaign_id = campaign }, Ct);
        var contact = (await api.PostOkAsync<ContactDto>(
            Operations.ContactCreate, new { first_name = "Marta", channels = new[] { new { channel = "email", value = Person } } }, Ct)).Id;
        await api.PostOkAsync<AddContactsResult>(
            Operations.CampaignAddContacts, new { campaign_id = campaign, contacts = new[] { new { contact_id = contact } } }, Ct);
        return (campaign, contact);
    }

    /// <summary>A letter parked by the claim, approved by a person and sent: its reference.</summary>
    private static async Task<string> SendApprovedAsync(RuntimeApiFixture api, string campaign, string contact, string body)
    {
        var item = (await api.PostOkAsync<WorkItemDto>(
            Operations.WorkItemCreate,
            new { campaign_id = campaign, kind = "provider_op", operation = Send, contact_id = contact, context = new JsonObject { ["input"] = Letter(body: body)["args"]!.DeepClone() } },
            Ct)).Id;
        await ScanAsync(api);
        var approval = Assert.Single((await api.PostOkAsync<Page<ApprovalSummaryDto>>(Operations.ApprovalList, new { }, Ct)).Items);
        await api.PostOkAsync<ApprovalDto>(
            Operations.ApprovalApprove, new { approval_id = approval.Id, actor = new { type = "human", id = "ada" }, reason = "go ahead" }, Ct);
        await ScanAsync(api);
        var sent = await api.PostOkAsync<WorkItemDto>(Operations.WorkItemGet, new { work_item_id = item, include_snapshots = true }, Ct);
        Assert.True(sent.Status == WorkItemStatus.Succeeded, $"{sent.Status}: {sent.LastError?.Code} {sent.LastError?.Message}");
        return Assert.Single(sent.Attempts!).Provenance!.ExternalIdsReturned!["send"];
    }

    /// <summary>One scan, and what it started waited for: the children and the read of the account's events.</summary>
    private static async Task ScanAsync(RuntimeApiFixture api)
    {
        await api.Resolve<ScanRunner>().ScanOnceAsync(Ct);
        var pool = api.Resolve<HandlerPool>();
        var reader = api.Resolve<EventReader>();
        Assert.True(
            await DispatchHarness.EventuallyAsync(() => pool.InFlightAttemptIds.Count == 0 && reader.Idle, Ct, timeoutMilliseconds: 60_000),
            "A child or a read the scan started never finished.");
    }

    private static async Task<IReadOnlyList<JournalEntryDto>> LinesAsync(RuntimeApiFixture api, string campaign, string kind) =>
        (await api.PostOkAsync<Page<JournalEntryDto>>(Operations.JournalList, new { campaign_id = campaign, kinds = new[] { kind }, limit = 50 }, Ct)).Items;
}
