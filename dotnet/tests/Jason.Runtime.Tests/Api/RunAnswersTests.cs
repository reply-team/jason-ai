using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Runtime.Contacts;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// What a request from inside a run is answered, through the runtime's own doors, in the places
/// <see cref="RunAnswerPlaces"/> lists: a message by its moment, an address and a name where they are written plainly. The same request without the run's header is answered as the store holds it, byte
/// for byte what the service hands to any caller, and asking changes nothing that is stored.
/// </summary>
public class RunAnswersTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Critical(Family.R2, "a read as a run is answered it and as everybody else is")]
    public async Task A_conversation_read_is_answered_plainly_inside_a_run_and_as_it_is_stored_outside_one()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        var stored = await ResultsAsync(world);

        var inside = await AnswerAsync(world, Operations.WorkItemGet, new { work_item_id = world.Read }, insideARun: true);
        var outside = await AnswerAsync(world, Operations.WorkItemGet, new { work_item_id = world.Read }, insideARun: false);

        Assert.Equal(RunAnswersWorld.ThreadInARun.ToJsonString(), inside["result"]!.ToJsonString());
        Assert.Equal(RunAnswersWorld.Thread.ToJsonString(), outside["result"]!.ToJsonString());

        // The result aside, the two answers are one: the item, its attempts and its moments.
        inside["result"] = null;
        outside["result"] = null;
        Assert.Equal(outside.ToJsonString(), inside.ToJsonString());
        Assert.Equal(stored, await ResultsAsync(world));
    }

    [Fact]
    public async Task A_list_of_conversations_keeps_the_plain_name_inside_a_run_and_both_outside_one()
    {
        await using var world = await RunAnswersWorld.StartAsync();

        var inside = await AnswerAsync(world, Operations.WorkItemGet, new { work_item_id = world.Listed }, insideARun: true);
        var outside = await AnswerAsync(world, Operations.WorkItemGet, new { work_item_id = world.Listed }, insideARun: false);

        var plain = RunAnswersWorld.Threads;
        plain["items"]![0]!["contact"]!["name"] = null;
        plain["items"]![2]!["contact"]!["external_id"] = null;
        Assert.Equal(plain.ToJsonString(), inside["result"]!.ToJsonString());
        Assert.Equal(RunAnswersWorld.Threads.ToJsonString(), outside["result"]!.ToJsonString());
    }

    /// <summary>One exchange of a run's, recorded for whoever writes a role or a host against the API.</summary>
    [Fact]
    public async Task A_conversation_read_asked_for_inside_a_run_is_recorded()
    {
        await using var world = await RunAnswersWorld.StartAsync();

        var read = await world.Api.RecordAsync<WorkItemDto>(Operations.WorkItemGet, "inside-a-run", new { work_item_id = world.Read }, world.Inside, Ct);

        Assert.Equal(RunAnswersWorld.ThreadInARun.ToJsonString(), read.Result!.ToJsonString());
    }

    /// <summary>
    /// The answer outside a run is the service's own, in the one dialect, to the byte: nothing about the answer a run is
    /// given is anywhere on the way of anybody else's.
    /// </summary>
    [Fact]
    [Critical(Family.R2, "nobody else's answer changes by a byte")]
    public async Task Outside_a_run_every_answer_is_to_the_byte_what_the_service_hands_over()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        using var scope = world.Api.Resolve<IServiceScopeFactory>().CreateScope();
        var services = scope.ServiceProvider;

        var item = await services.GetRequiredService<WorkItemService>().GetAsync(new WorkItemGetRequest(world.Refused, IncludeSnapshots: true), Ct);
        var lines = await services.GetRequiredService<JournalService>().ListAsync(new JournalListRequest(null, null, null, null, 100, null), Ct);
        var entries = await services.GetRequiredService<SuppressionService>().ListAsync(new SuppressionListRequest(null, null, null, null), Ct);

        await SaysAsync(item, Operations.WorkItemGet, new { work_item_id = world.Refused, include_snapshots = true });
        await SaysAsync(lines, Operations.JournalList, new { limit = 100 });
        await SaysAsync(entries, Operations.SuppressionList, new { });

        async Task SaysAsync<T>(T handed, string operation, object request)
        {
            var (status, body) = await world.AskAsync(operation, request, insideARun: false);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(JsonSerializer.Serialize(handed, JasonJson.Options), body);
            Assert.Contains(RunAnswersWorld.Mark, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>An answer that holds no message, no address and no name of a read, a line or an entry is one and the same, to the byte, whoever asks.</summary>
    [Fact]
    public async Task Any_other_answer_is_to_the_byte_the_same_inside_a_run()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        (string Operation, object Request)[] reads =
        [
            (Operations.WorkItemGet, new { work_item_id = world.Running, include_snapshots = true }),
            (Operations.WorkItemGet, new { work_item_id = world.Send }),
            (Operations.WorkItemList, new { campaign_id = world.Campaign }),
            (Operations.CampaignGet, new { campaign_id = world.Campaign }),
            (Operations.ApprovalGet, new { approval_id = world.Approval }),
            (Operations.DecisionGet, new { decision_id = world.Decision }),
            (Operations.ContactGet, new { contact_id = world.Grace }),
            (Operations.JournalList, new { campaign_id = world.Campaign, kind = JournalKinds.WorkItemCreated }),
            (Operations.JournalKinds, new { limit = 1000 }),
            (Operations.SuppressionList, new { channel = "email", value = "marta@example.com" }),
        ];

        foreach (var (operation, request) in reads)
        {
            var (inside, outside) = (await world.AskAsync(operation, request, insideARun: true), await world.AskAsync(operation, request, insideARun: false));
            Assert.Equal(HttpStatusCode.OK, outside.Status);
            Assert.Equal(outside, inside);
        }
    }

    /// <summary>
    /// A create sent again under its key answers with the item it made, so with its result once it has ended: the same
    /// answer, by another operation.
    /// </summary>
    [Fact]
    public async Task A_create_sent_again_under_its_key_answers_the_read_as_reading_it_does()
    {
        await using var world = await RunAnswersWorld.StartAsync();

        var inside = await AnswerAsync(world, Operations.WorkItemCreate, world.ReadRequest, insideARun: true);
        var outside = await AnswerAsync(world, Operations.WorkItemCreate, world.ReadRequest, insideARun: false);

        Assert.Equal((world.Read, world.Read), ((string?)inside["id"], (string?)outside["id"]));
        Assert.Equal(RunAnswersWorld.ThreadInARun.ToJsonString(), inside["result"]!.ToJsonString());
        Assert.Equal(RunAnswersWorld.Thread.ToJsonString(), outside["result"]!.ToJsonString());
    }

    /// <summary>
    /// A read whose answer its contract refused ends with a code and a message, which a run is told, and keeps the answer
    /// beside its record, whole and in its trace, and the identifiers returned with it, which a run is not.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_refused_read_is_told_by_its_code_and_message_and_the_refused_answer_is_for_everybody_else(bool snapshots)
    {
        await using var world = await RunAnswersWorld.StartAsync();
        var request = new { work_item_id = world.Refused, include_snapshots = snapshots };

        var inside = (await AnswerAsync(world, Operations.WorkItemGet, request, insideARun: true))["attempts"]![0]!.AsObject();
        var outside = (await AnswerAsync(world, Operations.WorkItemGet, request, insideARun: false))["attempts"]![0]!.AsObject();

        Assert.Equal("result_invalid", (string?)inside["error"]!["code"]);
        Assert.Equal((string?)outside["error"]!["message"], (string?)inside["error"]!["message"]);
        Assert.False(inside["error"]!.AsObject().ContainsKey("trace"), inside.ToJsonString());
        Assert.False(inside["provenance"]!.AsObject().ContainsKey("rejected_result"), inside.ToJsonString());
        Assert.False(inside["provenance"]!.AsObject().ContainsKey("external_ids_returned"), inside.ToJsonString());
        Assert.Equal(RunAnswersWorld.MarkedAddress, (string?)outside["provenance"]!["external_ids_returned"]!["contact"]);
        Assert.Equal(RunAnswersWorld.Thread.ToJsonString(), (string?)outside["error"]!["trace"]);
        Assert.Equal(snapshots ? RunAnswersWorld.Thread.ToJsonString() : null, outside["provenance"]!["rejected_result"]?.ToJsonString());

        outside["error"]!.AsObject().Remove("trace");
        outside["provenance"]!.AsObject().Remove("rejected_result");
        outside["provenance"]!.AsObject().Remove("external_ids_returned");
        Assert.Equal(outside.ToJsonString(), inside.ToJsonString());
    }

    /// <summary>
    /// A person's reply to one message, as a critic or a responder reads it: in the work item and in what its attempt was
    /// handed, in the approval it waited for, and in the line of its edit the message is named where its identifier is
    /// plain, and by one word otherwise. Everything else, the hash a review names among it, is the same inside a run and
    /// outside one.
    /// </summary>
    [Fact]
    [Critical(Family.R2, "a reply to one message as a run is answered it")]
    public async Task The_message_a_person_s_reply_answers_is_shown_inside_a_run_where_it_is_plain()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        (string Operation, object Request, int Said)[] reads =
        [
            (Operations.WorkItemGet, new { work_item_id = world.Reply, include_snapshots = true }, 2),
            (Operations.ApprovalGet, new { approval_id = world.ReplyApproval }, 3),
            (Operations.JournalList, new { work_item_id = world.Reply, kind = JournalKinds.WorkItemContextUpdated }, 2),
        ];

        foreach (var (operation, request, said) in reads)
        {
            var (_, inside) = await world.AskAsync(operation, request, insideARun: true);
            var (_, outside) = await world.AskAsync(operation, request, insideARun: false);
            var stored = JsonSerializer.Serialize(RunAnswersWorld.MarkedAnswered, JasonJson.Options);
            var expected = JsonNode.Parse(outside)!;
            if (expected["attempts"]?[0] is { } attempt)
            {
                // What the reply's plugin answered at its attempt is left out, as it is of a read's.
                Assert.True(attempt["error"]!.AsObject().Remove("trace"));
                Assert.True(attempt["provenance"]!.AsObject().Remove("rejected_result"));
                Assert.True(attempt["provenance"]!.AsObject().Remove("external_ids_returned"));
            }

            var rest = expected.ToJsonString(JasonJson.Options);
            Assert.Equal((operation, said), (operation, rest.Split(stored).Length - 1));
            Assert.Equal(rest.Replace(stored, "\"not_shown\"", StringComparison.Ordinal), JsonNode.Parse(inside)!.ToJsonString(JasonJson.Options));
        }

        const string Plain = "msg-77310";
        var input = new { channel = "email", thread = new { external_id = "501" }, body = "Friday.", reply_to_message = new { external_id = Plain } };
        var written = await AnswerAsync(world, Operations.WorkItemCreate, new { campaign_id = world.Campaign, kind = "provider_op", operation = "conversation.reply", contact_id = world.Ingrid, context = new { input }, actor = RunAnswersWorld.Ada }, insideARun: false);
        var read = await AnswerAsync(world, Operations.WorkItemGet, new { work_item_id = (string?)written["id"] }, insideARun: true);
        Assert.Equal(Plain, (string?)read["context"]!["input"]!["reply_to_message"]!["external_id"]);
    }

    /// <summary>
    /// The register inside a run: every entry with its id, its channel, its reason and its moment, a plain value as it is
    /// and any other as one word. An entry a run puts on it, or takes off, is answered the same way, and is stored whole.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "the register as a run is answered it")]
    public async Task The_register_s_values_are_shown_inside_a_run_where_they_are_plain()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        const string Another = "zephyrine#new@example.com";

        var inside = (await AnswerAsync(world, Operations.SuppressionList, new { }, insideARun: true))["items"]!.AsArray();
        var outside = (await AnswerAsync(world, Operations.SuppressionList, new { }, insideARun: false))["items"]!.AsArray();

        Assert.Equal(["not_shown", "marta@example.com"], inside.Select(entry => (string?)entry!["value"]));
        Assert.Equal([RunAnswersWorld.MarkedAddress, "marta@example.com"], outside.Select(entry => (string?)entry!["value"]));
        foreach (var (shown, whole) in inside.Zip(outside))
        {
            shown!["value"] = null;
            whole!["value"] = null;
            Assert.Equal(whole.ToJsonString(), shown.ToJsonString());
        }

        var added = await AnswerAsync(world, Operations.SuppressionAdd, new { channel = "email", value = Another, reason = "asked to stop" }, insideARun: true);
        Assert.Equal("not_shown", (string?)added["value"]);
        Assert.Contains(await AddressesAsync(world), value => value == Another);

        var removed = await AnswerAsync(world, Operations.SuppressionRemove, new { channel = "email", value = Another, reason = "a mistake" }, insideARun: true);
        Assert.Equal("""{"channel":"email","value":"not_shown","removed":true}""", removed.ToJsonString());
        Assert.DoesNotContain(await AddressesAsync(world), value => value == Another);
    }

    /// <summary>
    /// What a read or an entry's id names is answered to a run by the same rule as what a channel and a value name: an
    /// entry's value as the register shows it, and a contact's own record as it is stored. Outside a run each is whole.
    /// </summary>
    [Theory]
    [InlineData(Operations.ContactList, RunAnswersWorld.MarkedAddress)]
    [InlineData(Operations.SuppressionAdd, "not_shown")]
    [InlineData(Operations.SuppressionRemove, "not_shown")]
    public async Task What_a_read_or_an_entry_s_id_names_is_answered_by_the_one_rule(string operation, string shown)
    {
        await using var world = await RunAnswersWorld.StartAsync();
        var holder = await AnswerAsync(world, Operations.ContactCreate, new { first_name = "Zoe", channels = new[] { new { channel = "email", value = RunAnswersWorld.MarkedAddress } } }, insideARun: false);

        var inside = await AnswerAsync(world, operation, Request(world.Entry), insideARun: true);
        Assert.Equal(operation != Operations.SuppressionRemove, (await AddressesAsync(world)).Contains(RunAnswersWorld.MarkedAddress));

        // The entry the read makes, or finds: the lift above took the first one off.
        var entry = await AnswerAsync(world, Operations.SuppressionAdd, new { read = world.Read }, insideARun: false);
        var outside = await AnswerAsync(world, operation, Request((string)entry["id"]!), insideARun: false);

        Assert.Equal((shown, RunAnswersWorld.MarkedAddress), (Value(inside), Value(outside)));
        if (operation == Operations.SuppressionAdd)
        {
            Assert.Equal((world.Entry, world.Entry), ((string?)inside["id"], (string?)outside["id"]));
        }

        object Request(string id) => operation == Operations.SuppressionRemove ? new { entry_id = id, reason = "a mistake" } : new { read = world.Read };

        string? Value(JsonObject answer)
        {
            if (operation != Operations.ContactList)
            {
                return (string?)answer["value"];
            }

            var found = Assert.Single(answer["items"]!.AsArray())!;
            Assert.Equal((string?)holder["id"], (string?)found["id"]);
            return (string?)found["channels"]![0]!["value"];
        }
    }

    /// <summary>
    /// The journal inside a run: a line about the register shows its value as the register does, a verdict's names its
    /// reply by the moment it came where its own name for it is not plain, and every other line and member is as the line
    /// holds it.
    /// </summary>
    [Fact]
    [Critical(Family.R2, "the journal's lines as a run is answered them")]
    public async Task The_journal_s_lines_about_an_address_or_a_reply_are_plain_inside_a_run()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        var request = new { limit = 100 };

        var inside = (await AnswerAsync(world, Operations.JournalList, request, insideARun: true))["items"]!.AsArray();
        var outside = (await AnswerAsync(world, Operations.JournalList, request, insideARun: false))["items"]!.AsArray();

        Assert.Equal(outside.Count, inside.Count);
        var changed = new List<(string? Kind, string? Shown)>();
        foreach (var (shown, whole) in inside.Zip(outside))
        {
            if (shown!.ToJsonString() == whole!.ToJsonString())
            {
                continue;
            }

            if ((string?)whole["kind"] == JournalKinds.WorkItemContextUpdated)
            {
                changed.Add(((string?)shown["kind"], (string?)shown["new"]!["reply_to_message"]!["external_id"]));
                Assert.Equal((string?)shown["new"]!["reply_to_message"]!["external_id"], (string?)shown["old"]!["reply_to_message"]!["external_id"]);
                foreach (var arguments in new[] { shown["old"], shown["new"], whole["old"], whole["new"] })
                {
                    arguments!["reply_to_message"] = null;
                }

                Assert.Equal(whole.ToJsonString(), shown.ToJsonString());
                continue;
            }

            var member = (string?)whole["kind"] == JournalKinds.ReplyClassified ? "message_id" : "value";
            changed.Add(((string?)shown["kind"], (string?)shown["new"]![member]));
            shown["new"]![member] = null;
            whole["new"]![member] = null;
            Assert.Equal(whole.ToJsonString(), shown.ToJsonString());
        }

        Assert.Equal(
            [
                (JournalKinds.ReplyClassified, "at-2026-10-15T07:41:09.000Z"),
                (JournalKinds.SuppressionRemoved, "not_shown"),
                (JournalKinds.SuppressionAdded, "not_shown"),
                (JournalKinds.SuppressionAdded, "not_shown"),
                (JournalKinds.WorkItemContextUpdated, "not_shown"),
            ],
            changed);
    }

    /// <summary>A verdict a run records is answered as the line it wrote, which holds the name it was given; where that is not plain, the answer names a moment.</summary>
    [Fact]
    public async Task A_verdict_recorded_inside_a_run_is_answered_by_a_moment_and_kept_as_it_was_given()
    {
        await using var world = await RunAnswersWorld.StartAsync();

        var line = await AnswerAsync(world, Operations.ReplyRecord, world.Verdict("<zephyrine-9@mail.example.com>"), insideARun: true);

        Assert.Equal("at-2026-10-15T07:41:09.000Z", (string?)line["new"]!["message_id"]);
        var kept = (await AnswerAsync(world, Operations.JournalList, new { kind = JournalKinds.ReplyClassified, limit = 1 }, insideARun: false))["items"]![0]!;
        Assert.Equal((string?)line["id"], (string?)kept["id"]);
        Assert.Equal("<zephyrine-9@mail.example.com>", (string?)kept["new"]!["message_id"]);
    }

    /// <summary>A person's record carries the newest line about them: the same line, in the same form.</summary>
    [Theory]
    [InlineData(Operations.ContactGet)]
    [InlineData(Operations.ContactList)]
    [InlineData(Operations.CampaignListContacts)]
    public async Task The_newest_line_beside_a_person_s_record_is_plain_inside_a_run(string operation)
    {
        await using var world = await RunAnswersWorld.StartAsync();
        object request = operation switch
        {
            Operations.ContactGet => new { contact_id = world.Ingrid },
            Operations.ContactList => new { query = "Ingrid" },
            _ => new { campaign_id = world.Campaign, query = "Ingrid" },
        };

        var inside = LastActivity(await AnswerAsync(world, operation, request, insideARun: true));
        var outside = LastActivity(await AnswerAsync(world, operation, request, insideARun: false));

        Assert.Equal((JournalKinds.ReplyClassified, "at-2026-10-15T07:41:09.000Z"), ((string?)inside["kind"], (string?)inside["new"]!["message_id"]));
        Assert.Equal(RunAnswersWorld.MarkedMessage, (string?)outside["new"]!["message_id"]);

        JsonObject LastActivity(JsonObject answer) => (operation switch
        {
            Operations.ContactGet => answer,
            Operations.ContactList => answer["items"]![0]!,
            _ => answer["items"]![0]!["contact"]!,
        })["last_activity"]!.AsObject();
    }

    /// <summary>
    /// The journal's stream, opened from inside a run and from outside one, after the same line: each frame is the line
    /// exactly as <c>journal.list</c> answers it there.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_stream_sends_each_line_as_the_list_answers_it_inside_a_run_and_outside_one(bool insideARun)
    {
        await using var world = await RunAnswersWorld.StartAsync();
        var listed = (await AnswerAsync(world, Operations.JournalList, new { limit = 100 }, insideARun))["items"]!.AsArray().Reverse().ToList();

        var frames = await FramesAsync(world, (string)listed[0]!["id"]!, listed.Count - 1, insideARun);

        Assert.Equal(listed.Skip(1).Select(line => line!.ToJsonString()), frames.Select(frame => JsonNode.Parse(frame)!.ToJsonString()));
        Assert.Equal(insideARun ? 0 : 5, frames.Count(frame => frame.Contains(RunAnswersWorld.Mark, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// The name a verdict was recorded with, of each kind there is, on the list and on the stream: inside a run a moment's
    /// and a plain one are the line's own, and any other is the moment the reply came; outside one each is the line's own.
    /// </summary>
    [Fact]
    public async Task A_verdict_s_name_for_its_reply_is_the_line_s_own_inside_a_run_where_it_is_a_moment_or_plain()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        string[] recorded = ["at-2026-10-15T07:41:09Z", "msg-77310", "<zephyrine-9@mail.example.com>"];
        string[] shown = ["at-2026-10-15T07:41:09Z", "msg-77310", "at-2026-10-15T07:41:09.000Z"];
        var newest = (string)(await AnswerAsync(world, Operations.JournalList, new { limit = 1 }, insideARun: true))["items"]![0]!["id"]!;
        foreach (var name in recorded)
        {
            await AnswerAsync(world, Operations.ReplyRecord, world.Verdict(name), insideARun: false);
        }

        Assert.Equal(shown, await ListedAsync(insideARun: true));
        Assert.Equal(shown, await StreamedAsync(insideARun: true));
        Assert.Equal(recorded, await ListedAsync(insideARun: false));
        Assert.Equal(recorded, await StreamedAsync(insideARun: false));

        async Task<IEnumerable<string?>> ListedAsync(bool insideARun) =>
            (await AnswerAsync(world, Operations.JournalList, new { kind = JournalKinds.ReplyClassified, limit = recorded.Length }, insideARun))["items"]!.AsArray().Reverse().Select(Name);

        async Task<IEnumerable<string?>> StreamedAsync(bool insideARun) =>
            (await FramesAsync(world, newest, recorded.Length, insideARun)).Select(frame => Name(JsonNode.Parse(frame)));

        static string? Name(JsonNode? line) => (string?)line!["new"]!["message_id"];
    }

    /// <summary>The first <paramref name="count"/> frames the journal's stream sends after a line, to a run or to anybody else.</summary>
    private static async Task<List<string>> FramesAsync(RunAnswersWorld world, string after, int count, bool insideARun)
    {
        using var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol(Streams.JournalSubProtocol);
        socket.Options.SetRequestHeader("Authorization", $"Bearer {world.Api.Runtime.Token}");
        foreach (var (name, value) in insideARun ? world.Inside : new Dictionary<string, string>())
        {
            socket.Options.SetRequestHeader(name, value);
        }

        var address = string.Create(CultureInfo.InvariantCulture, $"ws://127.0.0.1:{world.Api.Runtime.BaseUrl.Port}{Streams.JournalRoute}?{Streams.AfterParameter}={after}");
        await socket.ConnectAsync(new Uri(address), Ct);

        var frames = new List<string>();
        while (frames.Count < count)
        {
            frames.Add(await FrameAsync(socket));
        }

        return frames;
    }

    private static async Task<string> FrameAsync(ClientWebSocket socket)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        using var frame = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var received = await socket.ReceiveAsync(buffer, limit.Token);
            frame.Write(buffer, 0, received.Count);
            if (received.EndOfMessage)
            {
                return Encoding.UTF8.GetString(frame.ToArray());
            }
        }
    }

    private static async Task<JsonObject> AnswerAsync(RunAnswersWorld world, string operation, object request, bool insideARun)
    {
        var (status, body) = await world.AskAsync(operation, request, insideARun);
        Assert.True(status == HttpStatusCode.OK, $"{operation} {(insideARun ? "inside a run" : "outside a run")} answered {(int)status}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    /// <summary>Every stored result, as the bytes the database holds.</summary>
    private static async Task<List<string?>> ResultsAsync(RunAnswersWorld world)
    {
        using var scope = world.Api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var results = await db.Database.SqlQuery<string?>($"SELECT result_json AS \"Value\" FROM work_items ORDER BY id").ToListAsync(Ct);
        Assert.Contains(results, result => result is not null && result.Contains(RunAnswersWorld.Mark, StringComparison.Ordinal));
        return results;
    }

    private static async Task<List<string>> AddressesAsync(RunAnswersWorld world)
    {
        using var scope = world.Api.Resolve<IServiceScopeFactory>().CreateScope();
        return await scope.ServiceProvider.GetRequiredService<JasonDbContext>().Suppressions.AsNoTracking().Select(entry => entry.Value).ToListAsync(Ct);
    }
}
