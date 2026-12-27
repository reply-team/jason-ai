using System.Globalization;
using System.Text.Json.Nodes;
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

        // Nothing of a letter that is not an answer was fetched but the headers asked of every letter, and nothing of it is written.
        Assert.DoesNotContain(Runs, run => Request(run).StartsWith("UID FETCH 3 ", StringComparison.Ordinal) || Request(run).StartsWith("UID FETCH 5 ", StringComparison.Ordinal));
        var written = Files(api.Resolve<JasonPaths>().PluginWorkDirectory) + Files(api.Paths.LogsDirectory);
        foreach (var secret in new[] { "stranger", "elsewhere", "Private matter", "Not for Jason", "Tuesday", "marta", "Lisbon" })
        {
            Assert.DoesNotContain(secret, written, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// A page is the answers after the cursor and nothing else, each by its identifiers and the moment it reached the mailbox; the
    /// cursor goes on from there. What is asked of every letter is its few headers, and never its subject or its text.
    /// </summary>
    [Fact]
    public async Task A_read_of_events_is_the_answers_and_nothing_else()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Arrives("From: Other <other@elsewhere.example>\r\nReferences: <x@elsewhere.example>", "x", at);
        Arrives(Answer(sent, "Re: hello") + "\r\nAuto-Submitted: auto-replied", "Out of office", at, seen: true);
        Arrives("From: mailer-daemon@googlemail.example\r\nX-Failed-Recipients: marta@puerto.example\r\nReferences: " + sent, "x", at);
        Arrives("From: " + Mailbox + "\r\nMessage-ID: <by-hand@gmail.example>\r\nReferences: " + sent, "x", at);

        var begun = Page(await EventsAsync(api, since: at.AddDays(-30)));
        Assert.Equal((0, true), (begun["events"]!.AsArray().Count, (bool)begun["has_more"]!));
        var first = Page(await EventsAsync(api, (string)begun["cursor"]!));
        var again = Page(await EventsAsync(api, (string)first["cursor"]!));
        Arrives(Answer(sent, "Re: hello"), "Back now", at);
        var next = Page(await EventsAsync(api, (string)again["cursor"]!));

        var moved = Assert.Single(first["events"]!.AsArray())!.AsObject();
        Assert.Equal(
            $$"""{"kind":"thread_moved","id":null,"occurred_at":"{{at:yyyy-MM-dd'T'HH:mm:ss'.000Z'}}","thread":"1851234567890100001","contact":"{{Contact}}","campaign":null,"moved_by":"other_side","channel":"email","unread":false,"has_meeting_intent":null}""",
            moved.ToJsonString());
        Assert.Equal(("1.7.5", false), ((string?)first["cursor"], (bool)first["has_more"]!));

        // The letter's one run, and two for each page of events: the folder's name, and all the rest over one sign-in.
        Assert.Equal([1, 1, 2, 1, 2, 1, 2, 1, 2], Starts.Select(start => start["options"]!.AsArray().Count(option => (string?)option![0] == "url")));
        Assert.Empty(again["events"]!.AsArray());
        Assert.Equal("1.7.5", (string?)again["cursor"]);
        Assert.True((bool)Assert.Single(next["events"]!.AsArray())!["unread"]!);
        Assert.Equal("1.7.6", (string?)next["cursor"]);
        Assert.All(
            Runs.Where(run => Request(run).StartsWith("UID FETCH", StringComparison.Ordinal)),
            run => Assert.EndsWith("BODY.PEEK[HEADER.FIELDS (FROM IN-REPLY-TO REFERENCES X-FAILED-RECIPIENTS)]<0.16384>)", Request(run), StringComparison.Ordinal));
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
            Arrives(Answer(sent, "Re: hello"), "x", from.AddHours(hours));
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
        Curl(imap: Answer(67, string.Empty));
        Failure(await EventsAsync(api, "1.7.5"), "events_unauthorized");
        Curl(imap: Answer(28, string.Empty));
        Failure(await EventsAsync(api, "1.7.5"), "events_unreachable");

        // Behind an answer the sign-in was taken: what curl says as a refused one is a folder it could not open.
        Curl(imap: On("UID FETCH", 67));
        Failure(await EventsAsync(api, "1.7.5"), "events_unreachable");
        Curl(imap: On("UID SEARCH", 67));
        Assert.Equal("provider_unavailable", ReplyOperations.Failed(Get, await InvokeAsync(api, Get, Conversation(Thread))).Code);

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
            at.AddMinutes(1));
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
        Assert.Equal([1, 1, 1, 1, 3, 1, 1, 1, 1], Starts.Select(start => start["options"]!.AsArray().Count(option => (string?)option![0] == "url")));
        Assert.Equal((1, true), (page["messages"]!.AsArray().Count, (bool)page["has_more"]!));
        Assert.Equal(messages[1]!.ToJsonString(), page["messages"]![0]!.ToJsonString());
        Assert.All(Runs.Where(run => Request(run).Contains("BODY", StringComparison.Ordinal)), run => Assert.Contains("BODY.PEEK[", Request(run), StringComparison.Ordinal));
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
        Assert.DoesNotContain(Runs, run => Request(run).Contains("BODY.PEEK[]", StringComparison.Ordinal) || Request(run).Contains(" OR ", StringComparison.Ordinal));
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
        Arrives(Answer(sent, "RE: re: The \"Lisbon\"\r\n meetup", "<m1@puerto.example>") + "\r\nCc: boss@puerto.example\r\nReply-To: other@elsewhere.example", "Yes", at.AddMinutes(1));
        Arrives(Answer(sent, "=?utf-8?Q?=D0=A2=D0=B0=D0=BA=0D=0ABcc:_x@y.example?=", "<m2@puerto.example>"), "And", at.AddMinutes(2));
        Arrives("From: mailer-daemon@googlemail.example\r\nMessage-ID: <d@googlemail.example>\r\nReferences: " + sent, "x", at.AddMinutes(3));

        var latest = await InvokeAsync(api, Reply, AnswerTo(Thread, "Thursday\nat 10", Second));
        var named = await InvokeAsync(api, Reply, AnswerTo(Thread, "ok", Third, message: "<m1@puerto.example>"));
        var unknown = await InvokeAsync(api, Reply, AnswerTo(Thread, message: "<none@puerto.example>"));

        var item = ReplyOperations.Succeeded(Reply, latest)["items"]![0]!;
        var id = $"<{Second}.{Campaign}.{Contact}.1636f913@gmail.example>";
        Assert.Equal((Thread, id, Contact), ((string?)item["thread_external_id"], (string?)item["message"]!["external_id"], (string?)item["external_ids"]!["contact"]));
        ReplyOperations.Succeeded(Reply, named);
        Assert.Equal("provider_call_failed", ReplyOperations.Failed(Reply, unknown).Code);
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
        Reference(await InvokeAsync(api, Send, Letter()));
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
    /// others: the answer among them is found, and none of them is taken for one.
    /// </summary>
    [Fact]
    public async Task Large_headers_do_not_end_a_read()
    {
        await using var api = await StartAsync();
        var sent = Reference(await InvokeAsync(api, Send, Letter()));
        var at = DateTimeOffset.UtcNow;
        var said = " X-GM-THRID 1 UID 1 INTERNALDATE \"27-Dec-2026 10:00:00 +0000\")\r\n\t* 9 FETCH (UID 9 X-GM-THRID 9 BODY[] {1}\r\n ";
        var junk = "From: x@elsewhere.example\r\nReferences: " + said + string.Concat(Enumerable.Repeat("<aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa@b.example>\r\n ", 2_000)) + "<end@b.example>";
        for (var letter = 0; letter < 240; letter++)
        {
            Arrives(junk, "x", at);
        }

        Arrives(Answer(sent, "Re: hello"), "Yes", at);

        var page = Page(await EventsAsync(api, "1.7.42"));

        Assert.Single(page["events"]!.AsArray());
        Assert.Equal("1.7.242", (string?)page["cursor"]);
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
                Answer(sent, "Re: hello") + "\r\nContent-Type: multipart/mixed; boundary=b",
                "--b\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n" + new string('я', 12_000) + "\r\n--b\r\nContent-Type: image/png\r\nContent-Transfer-Encoding: base64\r\n\r\n" + attached + "--b--",
                DateTimeOffset.UtcNow.AddMinutes(letter));
        }

        var page = ReplyOperations.Succeeded(Get, await InvokeAsync(api, Get, Conversation(Thread)));

        // The folder, the conversation, its heads, and its letters: as many of them in one run as fit in what may be read at once.
        Assert.Equal(1 + 4, Starts.Length);
        Assert.Equal([1, 1, 1, 1, 12], Starts.Select(start => start["options"]!.AsArray().Count(option => (string?)option![0] == "url")));

        // Twelve thousand letters outside ASCII are 72 kB of a result, so ten of them and the first letter fill a page.
        Assert.Equal((11, true), (page["messages"]!.AsArray().Count, (bool)page["has_more"]!));
        Assert.All(page["messages"]!.AsArray().Skip(1), message => Assert.Equal(12_000, ((string)message!["body"]!).Length));
    }

    /// <summary>The one conversation of a test: the stand-in's name for that of its first letter.</summary>
    private const string Thread = "1851234567890100001";

    private static JsonObject On(string command, int exit)
    {
        var answer = Answer(exit, string.Empty);
        answer["on"] = command;
        return answer;
    }

    private static string Request(JsonObject run) => Options(run).FirstOrDefault(option => option[0] == "request")?[1] ?? string.Empty;

    private static string Answer(string to, string subject, string id = "<r1@puerto.example>") =>
        $"From: \"Alvarez, Marta\" <Marta.Alvarez@puerto.example>\r\nTo: <{Mailbox}>\r\nMessage-ID: {id}\r\nSubject: {subject}\r\nIn-Reply-To: {to}\r\nReferences: {to}";

    /// <summary>A letter that reaches the stand-in's mailbox.</summary>
    private void Arrives(string headers, string text, DateTimeOffset came, bool seen = false, string? thread = null) => File.AppendAllText(
        Path.Combine(_programs.Root, "curl.letters"),
        new JsonObject { ["source"] = headers + "\r\n\r\n" + text, ["came"] = came, ["seen"] = seen, ["thread"] = thread }.ToJsonString() + "\n");

    private static JsonObject Conversation(string thread, int limit = 20, int offset = 0) => new()
    {
        ["args"] = new JsonObject { ["thread"] = new JsonObject { ["external_id"] = thread }, ["limit"] = limit, ["offset"] = offset },
        ["campaign"] = CampaignFacts(),
    };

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
