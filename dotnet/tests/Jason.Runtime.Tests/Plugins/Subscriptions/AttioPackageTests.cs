using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Ids;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Plugins.Subscriptions;
using Jason.Runtime.Tests.Documentation;
using Jason.Runtime.Tests.Integration;
using Jason.Runtime.Tests.Plugins.Invocation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// The Attio subscriber, through the real plugin host and the real Runtime API, against <see cref="FakeAttio"/>, a stand-in
/// shaped from Attio's published reference (each exchange names its page there). The package is copied with its one host and
/// its API's base replaced by the stand-in's. Nothing here has met a real Attio workspace.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class AttioPackageTests
{
    private const string Id = "attio";
    private const string TokenVariable = "ATTIO_ACCESS_TOKEN";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Token = "attio-jason-test-token-0123456789abcdef";

    private const string Email = "ada.okafor@kavali.example";
    private const string Moment = "2026-12-18T10:15:00.000Z";

    private const string Query = "POST /v2/objects/people/records/query";
    private const string Create = "POST /v2/objects/people/records";
    private const string List = "GET /v2/notes";
    private const string Write = "POST /v2/notes";
    private const string Enter = "POST /v2/lists/outreach/entries";

    private static readonly string[] Kinds =
        ["message_sent_observed", "provider_send_observed", "message_bounce_observed", "inbound_reply_observed", "reply_classified", "suppression_added"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    private static string Step(FakeAttio.Received request) => request.Method + " " + request.Path;

    private static IEnumerable<string> Steps(FakeAttio attio) => attio.Requests.Select(Step);

    private static bool IsNewest(FakeAttio.Received request) => Step(request) == Query && request.Json.ContainsKey("sorts");

    /// <summary>The package copied with its host replaced by the stand-in's, granted what it asks for, and configured.</summary>
    private static void Install(JasonPaths paths, string? host, string? token = Token, string? create = null, string? list = null, string? doorFails = null)
    {
        var root = paths.PluginPackageDirectory(Id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        if (host is not null)
        {
            Replace(Path.Combine(root, "plugin.yaml"), "hosts: [api.attio.com]", $"hosts: [{host}]");
            Replace(Path.Combine(root, "main.js"), "const HOST = \"https://api.attio.com\";", $"const HOST = \"http://{host}\";");
        }

        if (doorFails is not null)
        {
            Replace(Path.Combine(root, "main.js"), "host.call(\"contact.get\", { contact_id: contactId })", HubSpotPackageTests.AmbiguousDoor(doorFails));
        }

        TestPlugins.Grant(paths, Id, http: [host ?? "api.attio.com"], env: [TokenVariable], api: [OperationFamilies.Read]);
        var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
        settings["Plugins"]!["Grants"]![Id]!["Subscriptions"] = new JsonArray("*");
        var configuration = new JsonObject();
        foreach (var (key, value) in new[] { ("token", token), ("create_persons", create), ("list", list) })
        {
            if (value is not null)
            {
                configuration[key] = value;
            }
        }

        settings["Plugins"]!["Config"] = new JsonObject { [Id] = configuration };
        File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));

        static void Replace(string file, string from, string to)
        {
            var text = File.ReadAllText(file);
            var edited = text.Replace(from, to, StringComparison.Ordinal);
            Assert.NotEqual(text, edited);
            File.WriteAllText(file, edited);
        }
    }

    private static Task<RuntimeApiFixture> StartAsync(FakeAttio attio, string? token = Token, string? create = null, string? list = null, string? doorFails = null) =>
        PluginInvokerTests.StartAsync(paths => Install(paths, attio.HostKey, token, create, list, doorFails));

    private static string Outcome(JsonObject envelope) => envelope["attio"]!["outcome"]!.GetValue<string>();

    /// <summary>
    /// No address, no name and no token in anything the runs left: the whole stderr of every invocation, where the host's own
    /// line for each request must be, the runtime's log files, and the words given.
    /// </summary>
    private static void NothingOfThePersonLeft(RuntimeApiFixture api, params string?[] words)
    {
        var stderr = InvocationFiles(api);
        Assert.Contains("\"http\"", stderr, StringComparison.Ordinal);
        Assert.Contains("\"path\":\"/v2/", stderr, StringComparison.Ordinal);
        var logs = RuntimeLogs(api);
        Assert.NotEqual(string.Empty, logs);
        var all = stderr + logs + string.Concat(words);
        NoAddressIn(all);
        Assert.DoesNotContain("Okafor", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Token, all, StringComparison.Ordinal);
    }

    /// <summary>The person as Jason holds them, made through the API: the names given, company, title and the email given.</summary>
    private static async Task<string> PersonAsync(RuntimeApiFixture api, string? email = Email, string? firstName = "Ada", string? lastName = "Okafor")
    {
        var channels = email is null
            ? new object[] { new { channel = "phone", value = "+13125550118", primary = true } }
            : [new { channel = "email", value = email, primary = true }];
        var contact = await api.PostOkAsync<ContactDto>(
            Operations.ContactCreate,
            new { first_name = firstName, last_name = lastName, company = "Kavali", title = "CTO", channels },
            Ct);
        return contact.Id;
    }

    /// <summary>A line of the kind, shaped by its contract under <c>docs/contracts/journal/</c>, about the contact given.</summary>
    private static JsonObject Line(string kind, string? contact, string? campaignName = "Spring outreach", string? contactName = "Ada Okafor", Action<JsonObject>? edit = null)
    {
        var line = new JsonObject
        {
            ["id"] = PublicId.New("jrn"),
            ["ts"] = "2026-12-18T10:20:00.000Z",
            ["actor"] = new JsonObject { ["type"] = "system", ["id"] = "runtime" },
            ["kind"] = kind,
            ["campaign_id"] = kind == "suppression_added" ? null : "cmp_01K0CAMPAIGN0000000000001",
            ["work_item_id"] = kind is "message_sent_observed" or "message_bounce_observed" ? "wi_01K0SEND000000000000000001" : null,
            ["attempt_id"] = null,
            ["old"] = null,
            ["reason"] = null,
            ["contact_id"] = kind == "suppression_added" ? null : contact,
            ["campaign_name"] = kind == "suppression_added" ? null : campaignName,
            ["contact_name"] = kind == "suppression_added" ? null : contactName,
        };
        (line["key"], line["new"]) = kind switch
        {
            "message_sent_observed" => ((JsonNode)"wi_01K0SEND000000000000000001", (JsonNode)new JsonObject
            {
                ["plugin"] = "reply",
                ["reference"] = "ref-1",
                ["channel"] = "email",
                ["sent_at"] = Moment,
                ["message_id"] = "msg-4471",
                ["observed_by"] = "status",
                ["read_work_item"] = "wi_01K0READ000000000000000001",
            }),
            "provider_send_observed" => ("sha256:" + new string('a', 64), new JsonObject
            {
                ["plugin"] = "reply",
                ["event_id"] = "evt_01K0EVENT00000000000000001",
                ["occurred_at"] = Moment,
                ["channel"] = "email",
                ["contact_id"] = contact,
                ["attributed_by"] = "campaign_pin",
                ["thread"] = "thr-9",
                ["message"] = "msg-4471",
            }),
            "message_bounce_observed" => ("wi_01K0SEND000000000000000001", new JsonObject
            {
                ["plugin"] = "reply",
                ["reference"] = "ref-1",
                ["channel"] = "email",
                ["message_id"] = "msg-4471",
                ["bounce"] = "hard",
                ["bounce_code"] = "mailbox_full",
                ["bounced_at"] = Moment,
                ["read_work_item"] = "wi_01K0READ000000000000000001",
            }),
            "inbound_reply_observed" => ("sha256:" + new string('b', 64), new JsonObject
            {
                ["plugin"] = "reply",
                ["thread"] = "thr-9",
                ["channel"] = "email",
                ["last_activity_at"] = Moment,
                ["unread"] = true,
                ["has_meeting_intent"] = true,
                ["contact_id"] = contact,
            }),
            "reply_classified" => ("sha256:" + new string('c', 64), new JsonObject
            {
                ["plugin"] = "reply",
                ["thread"] = "thr-9",
                ["message_id"] = "msg-4480",
                ["message_at"] = Moment,
                ["contact_id"] = contact,
                ["category"] = "interested",
                ["confidence"] = 0.87,
                ["reaction"] = "draft",
                ["goal_id"] = null,
                ["goal_kind"] = null,
                ["decision_id"] = null,
                ["answered_by"] = null,
                ["nature"] = "person",
            }),
            "suppression_added" => ("email", new JsonObject { ["channel"] = "email", ["value"] = Email }),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        edit?.Invoke(line);
        return line;
    }

    /// <summary>The line handed to the plugin as the subscription runner hands it, with its door to the Runtime API.</summary>
    private static async Task<PluginInvocationResult> HandAsync(RuntimeApiFixture api, JsonObject line, int attempt = 1, JsonObject? envelope = null)
    {
        var id = line["id"]!.GetValue<string>();
        var request = new PluginInvocationRequest(
            Id,
            line["kind"]!.GetValue<string>(),
            new JsonObject { ["line"] = line.DeepClone(), ["envelope"] = envelope ?? new JsonObject(), ["attempt"] = attempt },
            null,
            id,
            Purpose: InvocationPurpose.Subscription,
            Door: new DoorRequest(id));
        return await PluginInvokerTests.InvokeAsync(api, request, Ct);
    }

    private static JsonObject Envelope(PluginInvocationResult result) =>
        Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome).Result!["envelope"]!.AsObject();

    private static OutcomeError Failure(PluginInvocationResult result) =>
        Assert.IsType<InvocationOutcome.Failed>(result.Outcome).Error;

    /// <summary>Everything the invocations wrote in their own directories: the stderr of every run, the host's lines among them.</summary>
    private static string InvocationFiles(RuntimeApiFixture api)
    {
        var work = api.Resolve<JasonPaths>().PluginWorkDirectory;
        return Directory.Exists(work)
            ? string.Concat(Directory.EnumerateFiles(work, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
            : string.Empty;
    }

    private static string RuntimeLogs(RuntimeApiFixture api) =>
        Directory.Exists(api.Paths.LogsDirectory)
            ? string.Concat(Directory.EnumerateFiles(api.Paths.LogsDirectory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
            : string.Empty;

    /// <summary>No address, whole or encoded, in the text given.</summary>
    private static void NoAddressIn(string text)
    {
        Assert.DoesNotContain(Email, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("kavali.example", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ada.okafor", text, StringComparison.OrdinalIgnoreCase);
    }

    public static TheoryData<string, string, string[]> EachKindsNote() => new()
    {
        { "message_sent_observed", "Jason: message sent", ["Jason sent a message by email in the campaign Spring outreach.", "Sent through reply.", "jason:msg:reply:msg-4471"] },
        { "provider_send_observed", "Jason: message sent by the provider", ["A message went by email in the provider's campaign behind Spring outreach, read from the account.", "Read through reply.", "jason:msg:reply:msg-4471"] },
        { "message_bounce_observed", "Jason: message bounced", ["A message Jason sent by email in Spring outreach bounced: hard (mailbox_full).", "jason:bounce:wi_01K0SEND000000000000000001"] },
        { "inbound_reply_observed", "Jason: reply received", ["Ada Okafor wrote back by email in Spring outreach.", "The provider marks it as asking for a meeting.", "jason:reply:sha256:" + new string('b', 64)] },
        { "reply_classified", "Jason: verdict on a reply", ["Jason's verdict on a reply in Spring outreach: interested, a person's answer, confidence 87%, to do: a draft to review.", "jason:line:{line}"] },
        { "suppression_added", "Jason: do not contact", ["Put on Jason's do-not-contact list for email: Jason will not write to this address.", "jason:line:{line}"] },
    };

    /// <summary>
    /// Each kind writes its one note: the person found by an exact filter on the email attribute, in the body of a POST; the
    /// person's notes read for the marker; one plain-text note, its created_at the fact's moment. The token travels as a
    /// bearer token and no address is in any URL. Attio's pages:
    /// https://docs.attio.com/rest-api/endpoint-reference/people/list-person-records,
    /// https://docs.attio.com/rest-api/endpoint-reference/notes/list-notes and
    /// https://docs.attio.com/rest-api/endpoint-reference/notes/create-a-note.
    /// </summary>
    [Theory]
    [MemberData(nameof(EachKindsNote))]
    public async Task Each_kind_writes_its_one_note_on_the_person_found_by_the_address(string kind, string title, string[] words)
    {
        using var attio = new FakeAttio();
        var personId = attio.AddPerson(Email);
        await using var api = await StartAsync(attio);
        var line = Line(kind, await PersonAsync(api));

        var envelope = Envelope(await HandAsync(api, line, envelope: new JsonObject { ["before"] = "kept" }));

        var note = Assert.Single(attio.Notes);
        Assert.Equal((personId, title), (note.PersonId, note.Title));
        Assert.Equal(kind == "suppression_added" ? "2026-12-18T10:20:00.000Z" : Moment, note.CreatedAt);
        Assert.Equal([.. words.Select(word => word.Replace("{line}", line["id"]!.GetValue<string>(), StringComparison.Ordinal))], note.Content.Split('\n'));
        Assert.Equal([Query, List, Write], Steps(attio));
        Assert.Equal("""{"filter":{"email_addresses":{"email_address":{"$eq":"ada.okafor@kavali.example"}}},"limit":10}""", attio.Requests[0].Json.ToJsonString());
        Assert.Equal($"?parent_object=people&parent_record_id={personId}&limit=50&offset=0", attio.Requests[1].Query);
        Assert.All(attio.Requests, request =>
        {
            Assert.Equal("Bearer " + Token, request.Headers["Authorization"]);
            Assert.DoesNotContain("kavali", Uri.UnescapeDataString(request.Path + request.Query), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Token, request.Path + request.Query + request.Body, StringComparison.Ordinal);
        });
        Assert.DoesNotContain(Email, attio.Requests[2].Body, StringComparison.Ordinal);
        Assert.Equal($$$"""{"before":"kept","attio":{"outcome":"written","person":"{{{personId}}}","note":"{{{note.Id}}}"}}""", envelope.ToJsonString());
    }

    /// <summary>A verdict is a person's only where the line's actor is one and it was not recorded under the chat marker.</summary>
    [Theory]
    [InlineData("system", false, "Jason's verdict on a reply in ")]
    [InlineData("human", false, "A verdict recorded by a person on a reply in ")]
    [InlineData("human", true, "Jason's verdict on a reply in ")]
    public async Task A_verdict_says_whose_it_is(string actor, bool confined, string opening)
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        await using var api = await StartAsync(attio);
        var line = Line("reply_classified", await PersonAsync(api), edit: line =>
        {
            line["actor"] = new JsonObject { ["type"] = actor, ["id"] = "someone" };
            line["new"]!["confined"] = confined;
        });

        Envelope(await HandAsync(api, line));

        var lines = Assert.Single(attio.Notes).Content.Split('\n');
        Assert.StartsWith(opening, lines[0], StringComparison.Ordinal);
        Assert.Equal(confined, lines.Contains("Recorded under Jason's chat marker, not as a person's own verdict."));
    }

    /// <summary>
    /// A name with line breaks stays on its line of the note, and an identifier shaped like an address is written escaped in
    /// the marker.
    /// </summary>
    [Fact]
    public async Task A_name_cannot_write_a_line_of_its_own_and_the_marker_holds_no_address()
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        await using var api = await StartAsync(attio);
        var line = Line("message_sent_observed", await PersonAsync(api), campaignName: "Q1\r\njason:line:x\n<b>", edit: line => line["new"]!["message_id"] = "<CAF+x7@mail.kavali.example>");

        Envelope(await HandAsync(api, line));

        Assert.Equal(
            ["Jason sent a message by email in the campaign Q1 jason:line:x <b>.", "Sent through reply.", "jason:msg:reply:%3CCAF%2Bx7%40mail.kavali.example%3E"],
            Assert.Single(attio.Notes).Content.Split('\n'));
    }

    /// <summary>Attio takes no created_at in the future (create-a-note), so such a moment is left out rather than refused.</summary>
    [Fact]
    public async Task A_moment_in_the_future_is_left_out_of_the_note()
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        await using var api = await StartAsync(attio);

        Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api), edit: line => line["new"]!["sent_at"] = "2999-01-01T00:00:00.000Z")));

        Assert.Null(Assert.Single(attio.Notes).CreatedAt);
    }

    /// <summary>
    /// A line handed again, by a retry or a rewind, finds its note and writes no second; one send seen by both kinds is one
    /// note.
    /// </summary>
    [Fact]
    public async Task A_line_handed_again_and_one_send_seen_twice_are_one_note()
    {
        using var attio = new FakeAttio();
        var personId = attio.AddPerson(Email);
        await using var api = await StartAsync(attio);
        var contact = await PersonAsync(api);
        var line = Line("message_sent_observed", contact);
        Envelope(await HandAsync(api, line));

        var again = Envelope(await HandAsync(api, line, attempt: 2));
        var seen = Envelope(await HandAsync(api, Line("provider_send_observed", contact)));

        Assert.Equal($$$"""{"attio":{"outcome":"already_written","person":"{{{personId}}}"}}""", again.ToJsonString());
        Assert.Equal("already_written", Outcome(seen));
        Assert.Single(attio.Notes);
    }

    /// <summary>A marker is matched whole: a message whose identifier begins an earlier one's writes its own note.</summary>
    [Fact]
    public async Task A_marker_that_begins_another_notes_marker_is_not_taken_for_it()
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        await using var api = await StartAsync(attio);
        var contact = await PersonAsync(api);

        Envelope(await HandAsync(api, Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "12345")));
        Envelope(await HandAsync(api, Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "123")));

        Assert.Equal(2, attio.Notes.Count);
    }

    /// <summary>
    /// The check reads by offset, 50 notes at a page (Attio's maximum), until a page that is not full
    /// (https://docs.attio.com/rest-api/guides/pagination); a person with more than eight pages has nothing written.
    /// </summary>
    [Theory]
    [InlineData(50, true)]
    [InlineData(400, false)]
    public async Task The_check_reads_every_page_or_writes_nothing(int before, bool found)
    {
        using var attio = new FakeAttio();
        var personId = attio.AddPerson(Email);
        for (var i = 0; i < before; i++)
        {
            attio.AddNote(personId, "Called about pricing.");
        }

        await using var api = await StartAsync(attio);
        var line = Line("reply_classified", await PersonAsync(api));
        attio.AddNote(personId, $"Written before.\njason:line:{line["id"]}");

        var result = await HandAsync(api, line);

        if (found)
        {
            Assert.Equal("already_written", Outcome(Envelope(result)));
            Assert.Equal([Query, List, List], Steps(attio));
        }
        else
        {
            var failure = Failure(result);
            Assert.Equal((FailureClass.Permanent, "attio_check_incomplete"), (failure.Class, failure.Code));
            Assert.Equal(8, Steps(attio).Count(step => step == List));
        }

        Assert.Equal(before + 1, attio.Notes.Count);
    }

    /// <summary>
    /// Long notes, each answered twice over, are read within the package's memory: eight pages near the host's cap on an
    /// answer. One page past that cap is cut short and ends unreadable, with nothing written.
    /// </summary>
    [Theory]
    [InlineData(399, 38_000, true)]
    [InlineData(50, 60_000, false)]
    public async Task Long_notes_are_read_up_to_the_hosts_cap_on_an_answer(int notes, int length, bool readable)
    {
        using var attio = new FakeAttio();
        var personId = attio.AddPerson(Email);
        for (var i = 0; i < notes; i++)
        {
            attio.AddNote(personId, new string('x', length));
        }

        await using var api = await StartAsync(attio);

        var result = await HandAsync(api, Line("reply_classified", await PersonAsync(api)));

        if (readable)
        {
            Assert.Equal("written", Outcome(Envelope(result)));
        }
        else
        {
            var failure = Failure(result);
            Assert.Equal((FailureClass.Transient, "attio_answer_unreadable"), (failure.Class, failure.Code));
            Assert.Equal(notes, attio.Notes.Count);
        }
    }

    /// <summary>
    /// A person Attio does not hold is skipped unless creating is on, and with it on every kind but a message Jason sent
    /// still skips: nobody is created and no list is touched.
    /// </summary>
    [Theory]
    [InlineData("message_sent_observed", null)]
    [InlineData("message_sent_observed", "false")]
    [InlineData("provider_send_observed", "true")]
    [InlineData("message_bounce_observed", "true")]
    [InlineData("inbound_reply_observed", "true")]
    [InlineData("reply_classified", "true")]
    [InlineData("suppression_added", "true")]
    public async Task A_missing_person_is_skipped_unless_jason_sent_a_message_and_creating_is_on(string kind, string? create)
    {
        using var attio = new FakeAttio();
        attio.AddPerson("someone.else@example.org");
        await using var api = await StartAsync(attio, create: create, list: FakeAttio.ListSlug);

        var envelope = Envelope(await HandAsync(api, Line(kind, await PersonAsync(api))));

        Assert.Equal("""{"attio":{"outcome":"skipped","reason":"person_not_in_attio"}}""", envelope.ToJsonString());
        Assert.Equal([Query], Steps(attio));
        Assert.Single(attio.Persons);
        NothingOfThePersonLeft(api, envelope.ToJsonString());
    }

    /// <summary>
    /// With creating on, the person is searched for again, looked for among the newest, and then made with the address and
    /// the names Jason holds: an object of all three parts where both are held, a string where one is, no name where none is
    /// (https://docs.attio.com/rest-api/attribute-types/attribute-types-personal-name).
    /// </summary>
    [Theory]
    [InlineData("true", "Ada", "Okafor", """{"data":{"values":{"email_addresses":[{"email_address":"ada.okafor@kavali.example"}],"name":[{"first_name":"Ada","last_name":"Okafor","full_name":"Ada Okafor"}]}}}""")]
    [InlineData("True", null, "Okafor, Jr", """{"data":{"values":{"email_addresses":[{"email_address":"ada.okafor@kavali.example"}],"name":"Okafor Jr"}}}""")]
    [InlineData("true", null, null, """{"data":{"values":{"email_addresses":[{"email_address":"ada.okafor@kavali.example"}]}}}""")]
    public async Task A_missing_person_is_created_for_a_message_jason_sent_when_creating_is_on(string create, string? first, string? last, string body)
    {
        using var attio = new FakeAttio();
        await using var api = await StartAsync(attio, create: create);

        var envelope = Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api, firstName: first, lastName: last))));

        Assert.Equal([Query, Query, Query, Create, List, Write], Steps(attio));
        Assert.Equal("""{"sorts":[{"direction":"desc","attribute":"created_at"}],"limit":100}""", attio.Requests[2].Json.ToJsonString());
        Assert.Equal(body, attio.Requests[3].Json.ToJsonString());
        Assert.Equal(Assert.Single(attio.Persons).Id, Assert.Single(attio.Notes).PersonId);
        Assert.Equal("written", Outcome(envelope));
        NothingOfThePersonLeft(api, envelope.ToJsonString());
    }

    /// <summary>
    /// The guard: the person was made, the run failed after it, and the filter does not show the person yet. The retry finds
    /// it among the newest. Two sends to one new address are the same case. One person either way.
    /// </summary>
    [Theory]
    [InlineData("a retry")]
    [InlineData("a second send")]
    public async Task Where_the_search_lags_the_newest_persons_keep_it_one_person(string shape)
    {
        using var attio = new FakeAttio { SearchLagsBehindCreates = true };
        await using var api = await StartAsync(attio, create: "true");
        var contact = await PersonAsync(api);
        var line = Line("message_sent_observed", contact);
        if (shape == "a retry")
        {
            attio.Override = request => Step(request) == List ? FakeAttio.Error(500, "Error") : null;
            var failure = Failure(await HandAsync(api, line));
            Assert.Equal((FailureClass.Transient, "attio_unavailable"), (failure.Class, failure.Code));
            attio.Override = null;
        }
        else
        {
            Envelope(await HandAsync(api, line));
            line = Line("message_sent_observed", contact, edit: next => next["new"]!["message_id"] = "msg-4472");
        }

        Assert.Equal("written", Outcome(Envelope(await HandAsync(api, line, attempt: 2))));

        var made = Assert.Single(attio.Persons);
        Assert.Equal(1, Steps(attio).Count(step => step == Create));
        Assert.All(attio.Notes, note => Assert.Equal(made.Id, note.PersonId));
    }

    /// <summary>
    /// Where the newest persons do not show the person either, Attio itself refuses the second one, since an address is
    /// unique among people (https://docs.attio.com/rest-api/endpoint-reference/people/create-a-person-record, 409):
    /// transient, and nothing is made.
    /// </summary>
    [Fact]
    public async Task Where_neither_read_shows_the_person_attios_409_is_transient_and_there_is_no_second()
    {
        using var attio = new FakeAttio { SearchLagsBehindCreates = true, ListLagsBehindCreates = true };
        await using var api = await StartAsync(attio, create: "true");
        var contact = await PersonAsync(api);
        Envelope(await HandAsync(api, Line("message_sent_observed", contact)));

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "msg-4472")));

        Assert.Equal((FailureClass.Transient, "attio_person_conflict"), (failure.Class, failure.Code));
        Assert.Single(attio.Persons);
        Assert.Single(attio.Notes);
        NothingOfThePersonLeft(api, failure.Message, failure.Details?.ToJsonString());
    }

    /// <summary>
    /// A create whose answer was lost, is a 5xx other than 503, or is not the documented one may have made the person: it ends
    /// permanent and is not tried again by itself. The rewind finds the person, or makes it, and writes the note on it.
    /// </summary>
    [Theory]
    [InlineData(0, "")]
    [InlineData(200, "<html><body>Sign in</body></html>")]
    [InlineData(200, """{"data":{"id":{"record_id":null}}}""")]
    [InlineData(500, "{}")]
    [InlineData(504, "")]
    public async Task A_create_that_was_not_confirmed_is_not_retried_and_the_rewind_makes_no_second(int status, string body)
    {
        using var attio = new FakeAttio();
        attio.Override = request => Step(request) != Create ? null : status == 0 ? FakeAttio.Reply.Lost : new FakeAttio.Reply(status, body);
        await using var api = await StartAsync(attio, create: "true");
        var line = Line("message_sent_observed", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        attio.Override = null;
        var rewound = Envelope(await HandAsync(api, line));

        Assert.Equal((FailureClass.Permanent, "attio_create_unconfirmed"), (failure.Class, failure.Code));
        Assert.Equal("written", Outcome(rewound));
        Assert.Equal(Assert.Single(attio.Persons).Id, Assert.Single(attio.Notes).PersonId);
        NothingOfThePersonLeft(api, failure.Message, failure.Details?.ToJsonString());
    }

    /// <summary>
    /// An address Jason holds with capitals is asked for in both forms, and a person counts by either form Attio gives. Should
    /// several persons hold it, the lowest id is the one, every time.
    /// </summary>
    [Fact]
    public async Task An_address_is_matched_without_regard_to_case_and_the_lowest_id_is_the_one()
    {
        using var attio = new FakeAttio();
        attio.AddPerson(812, Email);
        attio.AddPerson(507, "someone@example.org", "ADA.Okafor@kavali.example");
        await using var api = await StartAsync(attio);

        var envelope = Envelope(await HandAsync(api, Line("suppression_added", null, edit: line => line["new"]!["value"] = "Ada.Okafor@Kavali.example")));

        Assert.Equal(FakeAttio.Uuid(507), envelope["attio"]!["person"]!.GetValue<string>());
        Assert.Equal(
            """{"$or":[{"email_addresses":{"email_address":{"$eq":"Ada.Okafor@Kavali.example"}}},{"email_addresses":{"email_address":{"$eq":"ada.okafor@kavali.example"}}}]}""",
            attio.Requests[0].Json["filter"]!.ToJsonString());
    }

    /// <summary>A search as full as it was asked to be may have more behind it: the plugin does not choose, and writes nothing.</summary>
    [Fact]
    public async Task A_full_search_writes_nothing()
    {
        using var attio = new FakeAttio();
        for (var i = 0; i < 10; i++)
        {
            attio.AddPerson(Email);
        }

        await using var api = await StartAsync(attio);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "attio_search_incomplete"), (failure.Class, failure.Code));
        Assert.Empty(attio.Notes);
    }

    /// <summary>
    /// With a list named, by its slug or its ID, a person Jason sent a message to is added to it by one POST after the note,
    /// once: a second send, a rewind and another kind add nothing, though Attio would allow a second entry
    /// (https://docs.attio.com/rest-api/endpoint-reference/entries/create-an-entry-add-record-to-list).
    /// </summary>
    [Theory]
    [InlineData(FakeAttio.ListSlug)]
    [InlineData(FakeAttio.ListId)]
    public async Task A_person_jason_wrote_to_is_added_to_the_named_list_once(string list)
    {
        using var attio = new FakeAttio();
        var personId = attio.AddPerson(Email);
        await using var api = await StartAsync(attio, list: list);
        var contact = await PersonAsync(api);
        Envelope(await HandAsync(api, Line("reply_classified", contact)));
        Assert.Empty(attio.Entries);
        var line = Line("message_sent_observed", contact);

        var first = Envelope(await HandAsync(api, line));
        var again = Envelope(await HandAsync(api, line));
        var second = Envelope(await HandAsync(api, Line("message_sent_observed", contact, edit: next => next["new"]!["message_id"] = "msg-4472")));

        Assert.Equal(["added", "already_there", "already_there"], new[] { first, again, second }.Select(envelope => envelope["attio"]!["list"]!.GetValue<string>()));
        Assert.Equal(personId, Assert.Single(attio.Entries).PersonId);
        var entered = Assert.Single(attio.Requests, request => request.Path.StartsWith("/v2/lists/", StringComparison.Ordinal));
        Assert.Equal($"/v2/lists/{list}/entries", entered.Path);
        Assert.Equal("""{"data":{"parent_object":"people","parent_record_id":"ID","entry_values":{}}}""".Replace("ID", personId, StringComparison.Ordinal), entered.Body);
        NothingOfThePersonLeft(api, first.ToJsonString());
    }

    /// <summary>
    /// A list Attio does not know costs no fact: the note stands. An entry whose answer was lost is not tried again by itself,
    /// and the rewind finds it. A name that is no slug or ID stops before anything is sent.
    /// </summary>
    [Theory]
    [InlineData("unknown", "attio_not_found")]
    [InlineData("lost", "attio_create_unconfirmed")]
    [InlineData("invalid", "attio_list_invalid")]
    public async Task A_list_entry_that_fails_costs_no_note_and_makes_no_second_entry(string shape, string code)
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        attio.Override = request => shape == "lost" && Step(request) == Enter ? FakeAttio.Reply.Lost : null;
        await using var api = await StartAsync(attio, list: shape switch { "unknown" => "nowhere", "invalid" => "../people", _ => FakeAttio.ListSlug });
        var line = Line("message_sent_observed", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));

        Assert.Equal((FailureClass.Permanent, code), (failure.Class, failure.Code));
        Assert.Equal(shape == "invalid" ? 0 : 1, attio.Notes.Count);
        if (shape == "invalid")
        {
            Assert.Empty(attio.Requests);
        }

        if (shape == "lost")
        {
            attio.Override = null;
            var rewound = Envelope(await HandAsync(api, line));
            Assert.Equal(("already_written", "already_there"), (Outcome(rewound), rewound["attio"]!["list"]!.GetValue<string>()));
            Assert.Single(attio.Entries);
            Assert.Single(attio.Notes);
        }
    }

    /// <summary>
    /// Each answer Attio may give ends in its class and code at each step, and neither Attio's words nor anything of the
    /// person reaches a record. The statuses are those of each endpoint's page and of
    /// https://docs.attio.com/rest-api/guides/rate-limiting; 401 and the 5xx are not on the pages.
    /// </summary>
    [Theory]
    [InlineData(Query, 400, "permanent", "attio_refused")]
    [InlineData(Query, 401, "permanent", "attio_unauthorized")]
    [InlineData(Query, 403, "permanent", "attio_forbidden")]
    [InlineData(Query, 404, "permanent", "attio_not_found")]
    [InlineData(Query, 429, "transient", "attio_rate_limited")]
    [InlineData(Query, 500, "transient", "attio_unavailable")]
    [InlineData(Create, 400, "permanent", "attio_refused")]
    [InlineData(Create, 429, "transient", "attio_rate_limited")]
    [InlineData(Create, 503, "transient", "attio_unavailable")]
    [InlineData(List, 408, "transient", "attio_unavailable")]
    [InlineData(Write, 403, "permanent", "attio_forbidden")]
    [InlineData(Write, 413, "permanent", "attio_refused")]
    [InlineData(Write, 502, "transient", "attio_unavailable")]
    public async Task Each_answer_of_attio_ends_in_its_class_and_code(string step, int status, string failureClass, string code)
    {
        const string Words = "attio words that stay with attio";
        using var attio = new FakeAttio { Override = request => Step(request) == step ? FakeAttio.Error(status, Words + " " + Email) : null };
        await using var api = await StartAsync(attio, create: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Empty(attio.Notes);
        Assert.DoesNotContain(Words, InvocationFiles(api) + failure.Message, StringComparison.Ordinal);
        NothingOfThePersonLeft(api, failure.Message, failure.Details?.ToJsonString());
    }

    /// <summary>
    /// A 2xx that is not the documented answer is nothing found and nothing written, and transient: the retry reads before it
    /// writes, so a note that landed, its answer lost or unreadable, is found and no second is written.
    /// </summary>
    [Theory]
    [InlineData(Query, "<html><body>Sign in</body></html>")]
    [InlineData(Query, """{"data":null}""")]
    [InlineData(Query, """{"data":[{"id":{"record_id":"812"},"values":{"email_addresses":[]}}]}""")]
    [InlineData(Query, """{"data":[{"id":{"record_id":"891dcbfc-9141-415d-9b2a-2238a6cc012d"},"values":{}}]}""")]
    [InlineData(List, """{"data":{}}""")]
    [InlineData(List, """{"data":[{"title":"x"}]}""")]
    [InlineData(Write, """{"data":{}}""")]
    [InlineData(Write, "")]
    [InlineData(Write, null)]
    public async Task An_undocumented_or_lost_answer_is_transient_and_the_retry_writes_no_second(string step, string? body)
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        attio.Override = request => Step(request) != step ? null : body is null ? FakeAttio.Reply.Lost : new FakeAttio.Reply(200, body);
        await using var api = await StartAsync(attio, create: "true");
        var line = Line("message_sent_observed", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        attio.Override = null;
        var retried = Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal((FailureClass.Transient, body is null ? "attio_unavailable" : "attio_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Equal(step == Write ? "already_written" : "written", Outcome(retried));
        Assert.Single(attio.Notes);
        Assert.Single(attio.Persons);
    }

    /// <summary>An unreadable list of the newest persons creates nobody.</summary>
    [Fact]
    public async Task Newest_persons_that_cannot_be_read_end_in_no_create()
    {
        using var attio = new FakeAttio { Override = request => IsNewest(request) ? new FakeAttio.Reply(200, """{"data":[{"id":{}}]}""") : null };
        await using var api = await StartAsync(attio, create: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "attio_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Empty(attio.Persons);
    }

    /// <summary>A line that names nobody Attio could hold is skipped before any request, by its own reason.</summary>
    [Theory]
    [InlineData("no contact on the line", "no_contact_on_line")]
    [InlineData("a contact Jason does not hold", "contact_not_in_jason")]
    [InlineData("a contact with no email", "no_email")]
    [InlineData("an opt-out of a phone number", "channel_not_email")]
    public async Task A_line_with_no_address_to_find_is_skipped_by_its_reason(string shape, string reason)
    {
        using var attio = new FakeAttio();
        await using var api = await StartAsync(attio, create: "true");
        var line = shape switch
        {
            "no contact on the line" => Line("message_sent_observed", contact: null),
            "a contact Jason does not hold" => Line("message_sent_observed", "cnt_01K0NOBODY000000000000001"),
            "a contact with no email" => Line("message_sent_observed", await PersonAsync(api, email: null)),
            _ => Line("suppression_added", null, edit: line => line["new"] = new JsonObject { ["channel"] = "phone", ["value"] = "+13125550118" }),
        };

        var envelope = Envelope(await HandAsync(api, line));

        Assert.Equal($$$"""{"attio":{"outcome":"skipped","reason":"{{{reason}}}"}}""", envelope.ToJsonString());
        Assert.Empty(attio.Requests);
    }

    /// <summary>A read of the person from Jason whose answer was lost is safe to repeat, so it is transient under the door's own code.</summary>
    [Fact]
    public async Task A_read_of_the_person_whose_answer_did_not_come_is_transient()
    {
        using var attio = new FakeAttio();
        await using var api = await StartAsync(attio, doorFails: "runtime_answer_lost");

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "runtime_answer_lost"), (failure.Class, failure.Code));
        Assert.Empty(attio.Requests);
    }

    /// <summary>The environment's token stands in where the settings say nothing; with neither, nothing is sent.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_token_comes_from_the_environment_where_the_settings_hold_none(bool set)
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        Environment.SetEnvironmentVariable(TokenVariable, set ? Token : null);
        try
        {
            await using var api = await StartAsync(attio, token: null);

            var result = await HandAsync(api, Line("reply_classified", await PersonAsync(api)));

            if (set)
            {
                Envelope(result);
                Assert.All(attio.Requests, request => Assert.Equal("Bearer " + Token, request.Headers["Authorization"]));
                NothingOfThePersonLeft(api, result.Provenance?.ToString());
            }
            else
            {
                var failure = Failure(result);
                Assert.Equal((FailureClass.Permanent, "attio_token_missing"), (failure.Class, failure.Code));
                Assert.Empty(attio.Requests);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, null);
        }
    }

    /// <summary>
    /// Through the real subscription runner a verdict is written once, a rewind writes nothing more, and nothing of the person
    /// is in any log, record or envelope.
    /// </summary>
    [Fact]
    public async Task Through_the_runner_a_verdict_is_written_once_and_a_rewind_writes_nothing_more()
    {
        using var attio = new FakeAttio();
        attio.AddPerson(Email);
        await using var api = await StartAsync(attio);
        var campaign = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Spring outreach" }, Ct)).Id;
        var verdict = await api.PostOkAsync<JournalEntryDto>(
            Operations.ReplyRecord,
            new
            {
                campaign_id = campaign,
                plugin_id = "reply",
                thread_id = "thr-9",
                message_id = "msg-4480",
                message_at = Moment,
                contact_id = await PersonAsync(api),
                category = "interested",
                confidence = 0.9,
                reaction = "act",
                actor = new { type = "human", id = "someone" },
            },
            Ct);

        var first = await TakeAsync(api, "reply_classified");
        await api.PostOkAsync<JsonObject>(Operations.SubscriptionRewind, new { kind = "reply_classified", line = verdict.Id, actor = new { type = "human", id = "someone" } }, Ct);
        var second = await TakeAsync(api, "reply_classified");

        Assert.Equal((SubscriptionRunStatus.Succeeded, SubscriptionRunStatus.Succeeded), (first.Status, second.Status));
        Assert.Equal(("written", "already_written"), (Outcome(first.Envelope!), Outcome(second.Envelope!)));
        Assert.Contains($"jason:line:{verdict.Id}", Assert.Single(attio.Notes).Content, StringComparison.Ordinal);
        NothingOfThePersonLeft(api, first.Handlers.ToJsonString(), second.Handlers.ToJsonString(), first.Envelope!.ToJsonString(), second.Envelope!.ToJsonString());
    }

    private static async Task<SubscriptionRun> TakeAsync(RuntimeApiFixture api, string kind)
    {
        await api.Resolve<SubscriptionRunner>().RunNextAsync(kind, Ct);
        using var scope = api.Runtime.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return await db.SubscriptionRuns.AsNoTracking().OrderBy(run => run.Id).LastAsync(Ct);
    }

    /// <summary>The shipped package loads as a subscriber of the six kinds and asks for one host, one variable and the read family alone.</summary>
    [Fact]
    public async Task The_shipped_package_loads_and_asks_only_for_what_it_uses()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal((PluginStatus.Valid, PluginKind.Subscriber, "1.0.0"), (plugin.Status, plugin.Manifest.Kind, plugin.Manifest.Version));
        Assert.Equal(["api.attio.com"], plugin.Manifest.Capabilities.Http!.Hosts);
        Assert.False(plugin.Manifest.Capabilities.Http.AnyGrantedHost);
        Assert.Equal([TokenVariable], plugin.Manifest.Capabilities.Env!.Variables);
        Assert.Equal([OperationFamilies.Read], plugin.Manifest.Capabilities.Api!.Families);
        Assert.Null(plugin.Manifest.Capabilities.Exec);
        Assert.Null(plugin.Manifest.Capabilities.Files);
        Assert.Equal(Kinds, plugin.Manifest.Subscriptions);
        Assert.Equal((120000, 512), (plugin.Manifest.Limits.TimeoutMs, plugin.Manifest.Limits.MemoryMb));
    }

    /// <summary>
    /// The code calls Attio by GET and POST alone, on its one host, and Jason by contact.get alone; and the most calls one line
    /// takes, each at its own timeout, fit within the invocation's limit with ten seconds and more to spare.
    /// </summary>
    [Fact]
    public void The_package_only_reads_and_adds_and_its_calls_fit_the_invocations_limit()
    {
        var code = File.ReadAllText(Path.Combine(Shipped, "main.js"));

        Assert.Equal(["GET", "POST"], Regex.Matches(code, "attio\\(token, \"([A-Z]+)\"").Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["contact.get"], Regex.Matches(code, "host\\.call\\(\"([a-z_.]+)\"").Select(match => match.Groups[1].Value).Distinct());
        Assert.Single(Regex.Matches(code, "host\\.http\\("));
        Assert.Single(Regex.Matches(code, "https?://"));
        var perCall = int.Parse(Assert.Single(Regex.Matches(code, "timeout_ms: ([0-9]+)")).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var pages = int.Parse(Regex.Match(code, "const PAGES = ([0-9]+);").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange((3 + pages + 1 + 2) * perCall, 1, 110_000);
    }

    /// <summary>
    /// The README says at its top what the package is proven against, names every code and every reason the code can give and
    /// the scopes the token needs, says that Attio may make a company for a person created, and gives each unproven fact its
    /// step.
    /// </summary>
    [Fact]
    public void The_readme_says_what_is_proven_and_names_every_code_reason_and_scope()
    {
        var readme = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "README.md")).ReplaceLineEndings("\n");
        var flat = Regex.Replace(readme, "\\s+", " ");
        var code = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "main.js"));

        var opening = Regex.Replace(readme[..readme.IndexOf("\n## ", StringComparison.Ordinal)], "\\s+", " ");
        Assert.Contains("**Proven against Attio's documentation only, not yet against the real service.**", opening, StringComparison.Ordinal);
        var codes = Regex.Matches(code, "code: \"(attio_[a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        var reasons = Regex.Matches(code, "skip(?:ped\\(input, |: )\"([a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        Assert.Equal((13, 5), (codes.Count, reasons.Count));
        Assert.All(codes.Concat(reasons), word => Assert.Contains($"`{word}`", readme, StringComparison.Ordinal));
        Assert.All(
            new[] { "record_permission:read-write", "object_configuration:read", "note:read-write", "list_entry:read-write", "list_configuration:read" },
            scope => Assert.Contains($"`{scope}`", readme, StringComparison.Ordinal));
        Assert.Contains("Attio makes or matches a company from the domain of the person's address", flat, StringComparison.Ordinal);
        var unproven = readme[readme.IndexOf("\n## Not yet proven against a real Attio workspace\n", StringComparison.Ordinal)..];
        var items = Regex.Matches(unproven, "\n[0-9]+\\. \\*\\*").Count;
        Assert.True(items >= 8, unproven);
        Assert.Equal(items, Regex.Matches(unproven, "Step: ").Count);
    }

    private const string DigestList = "plugins/attio.digests";

    /// <summary>
    /// A package's version is its content: the digest of the shipped package has one line on the list beside it, for the
    /// version its manifest names, and that line is the last. The list starts at 1.0.0, the package's first version.
    /// </summary>
    [Fact]
    [Critical(Family.R1, "a package's version is its content")]
    public void The_package_is_the_digest_its_version_has_on_the_list()
    {
        var root = RepositoryTree.Root();
        var package = Path.Combine(root, "plugins", Id);
        var version = YamlToJson.Convert(File.ReadAllText(Path.Combine(package, "plugin.yaml")))!["version"]!.GetValue<string>();
        var line = $"{version} {PackageDigest.Compute(package).Digest}";

        var path = Path.Combine(root, DigestList);
        Assert.True(File.Exists(path), $"{DigestList} is missing. Create it with a header comment and this line:{Environment.NewLine}{line}");

        var listed = File.ReadAllLines(path).Where(entry => entry.Length > 0 && !entry.StartsWith('#')).ToList();
        foreach (var entry in listed)
        {
            Assert.Matches(new Regex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*) sha256:[0-9a-f]{64}$"), entry);
        }

        Assert.True(listed.Count > 0, $"{DigestList} has no line. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
        Assert.StartsWith("1.0.0 sha256:", listed[0], StringComparison.Ordinal);
        Assert.Equal(listed.Count, listed.Select(entry => entry.Split(' ')[0]).Distinct(StringComparer.Ordinal).Count());
        Assert.True(
            listed[^1] == line,
            $"The last line of {DigestList} is the shipped package's, version {version}. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
    }
}
