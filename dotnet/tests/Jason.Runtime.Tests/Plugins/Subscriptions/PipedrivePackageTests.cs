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
/// The Pipedrive subscriber, through the real plugin host and the real Runtime API, against <see cref="FakePipedrive"/>, a
/// stand-in shaped from Pipedrive's published reference (each exchange names its source there). The package is copied with
/// its one host and its API's base replaced by the stand-in's, so the copy is a package of a different identity. Every
/// row runs against the stand-in; what a real Pipedrive account has proven is the README's to say.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class PipedrivePackageTests
{
    private const string Id = "pipedrive";
    private const string TokenVariable = "PIPEDRIVE_API_TOKEN";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Token = "pipedrive-jason-test-token-0123456789abcdef";

    private const string Email = "ada.okafor@kavali.example";
    private const string Moment = "2026-12-18T10:15:00.000Z";
    private const string AddTime = "2026-12-18 10:15:00";

    private const string Search = "GET /api/v2/persons/search";
    private const string Newest = "GET /api/v2/persons";
    private const string Create = "POST /api/v2/persons";
    private const string List = "GET /api/v1/notes";
    private const string Write = "POST /api/v1/notes";

    private static readonly string[] Kinds =
        ["message_sent_observed", "provider_send_observed", "message_bounce_observed", "inbound_reply_observed", "reply_classified", "suppression_added"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    private static string Step(FakePipedrive.Received request) => request.Method + " " + request.Path;

    private static IEnumerable<string> Steps(FakePipedrive pipedrive) => pipedrive.Requests.Select(Step);

    /// <summary>
    /// The package copied into a data directory with its host and its API's base replaced by the stand-in's, granted that
    /// host, the token's variable, the read family and every kind it declares; the token and the switch for creating
    /// persons written under <c>Plugins:Config:pipedrive</c>.
    /// </summary>
    private static void Install(JasonPaths paths, string? host, string? token = Token, string? createPersons = null, string? doorFails = null)
    {
        var root = paths.PluginPackageDirectory(Id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        if (host is not null)
        {
            Replace(Path.Combine(root, "plugin.yaml"), "hosts: [api.pipedrive.com]", $"hosts: [{host}]");
            Replace(Path.Combine(root, "main.js"), "const HOST = \"https://api.pipedrive.com\";", $"const HOST = \"http://{host}\";");
        }

        if (doorFails is not null)
        {
            Replace(Path.Combine(root, "main.js"), "host.call(\"contact.get\", { contact_id: contactId })", HubSpotPackageTests.AmbiguousDoor(doorFails));
        }

        TestPlugins.Grant(paths, Id, http: [host ?? "api.pipedrive.com"], env: [TokenVariable], api: [OperationFamilies.Read]);
        var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
        settings["Plugins"]!["Grants"]![Id]!["Subscriptions"] = new JsonArray("*");
        var configuration = new JsonObject();
        if (token is not null)
        {
            configuration["token"] = token;
        }

        if (createPersons is not null)
        {
            configuration["create_persons"] = createPersons;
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

    private static Task<RuntimeApiFixture> StartAsync(FakePipedrive pipedrive, string? token = Token, string? createPersons = null, string? doorFails = null) =>
        PluginInvokerTests.StartAsync(paths => Install(paths, pipedrive.HostKey, token, createPersons, doorFails));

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

    /// <summary>The paragraphs of a note's content, unescaped words as Pipedrive shows them.</summary>
    private static string[] Paragraphs(string content) =>
        [.. Regex.Matches(content, "<p>(.*?)</p>").Select(match => match.Groups[1].Value)];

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

    public static TheoryData<string, string[]> EachKindsNote() => new()
    {
        { "message_sent_observed", ["Jason sent a message by email in the campaign Spring outreach.", "Sent through reply.", "jason:msg:reply:msg-4471"] },
        { "provider_send_observed", ["A message went by email in the provider's campaign behind Spring outreach, read from the account.", "Read through reply.", "jason:msg:reply:msg-4471"] },
        { "message_bounce_observed", ["A message Jason sent by email in Spring outreach bounced: hard (mailbox_full).", "jason:bounce:wi_01K0SEND000000000000000001"] },
        { "inbound_reply_observed", ["Ada Okafor wrote back by email in Spring outreach.", "The provider marks it as asking for a meeting.", "jason:reply:sha256:" + new string('b', 64)] },
        { "reply_classified", ["Jason's verdict on a reply in Spring outreach: interested, a person's answer, confidence 87%, to do: a draft to review.", "jason:line:{line}"] },
        { "suppression_added", ["Put on Jason's do-not-contact list for email: Jason will not write to this address.", "jason:line:{line}"] },
    };

    /// <summary>
    /// Each kind writes its one note: the person found by an exact search of the email field for the address, the person's
    /// notes read for the marker, and one note on the person, its add_time the fact's moment in UTC and its content the
    /// kind's words with the marker last. The address is the search's term and nothing else's; the token travels in the
    /// x-api-token header of every request and in no URL.
    /// </summary>
    [Theory]
    [MemberData(nameof(EachKindsNote))]
    public async Task Each_kind_writes_its_one_note_on_the_person_found_by_the_address(string kind, string[] words)
    {
        using var pipedrive = new FakePipedrive();
        var personId = pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive);
        var line = Line(kind, await PersonAsync(api));

        var envelope = Envelope(await HandAsync(api, line, envelope: new JsonObject { ["before"] = "kept" }));

        var note = Assert.Single(pipedrive.Notes);
        Assert.Equal(personId, note.PersonId);
        Assert.Equal(kind == "suppression_added" ? "2026-12-18 10:20:00" : AddTime, note.AddTime);
        Assert.Equal([.. words.Select(word => word.Replace("{line}", line["id"]!.GetValue<string>(), StringComparison.Ordinal))], Paragraphs(note.Content));
        Assert.Equal([Search, List, Write], Steps(pipedrive));
        Assert.All(pipedrive.Requests, request =>
        {
            Assert.Equal(Token, request.Headers["x-api-token"]);
            Assert.False(request.Headers.ContainsKey("Authorization"));
            Assert.DoesNotContain(Token, request.Path + request.Query, StringComparison.Ordinal);
            Assert.DoesNotContain("api_token", request.Query, StringComparison.Ordinal);
        });
        var search = pipedrive.Requests[0].Parameters;
        Assert.Equal((Email, "email", "true", "100"), (search["term"], search["fields"], search["exact_match"], search["limit"]));
        var notes = pipedrive.Requests[1].Parameters;
        Assert.Equal((personId.ToString(System.Globalization.CultureInfo.InvariantCulture), "0", "100", "add_time DESC"), (notes["person_id"], notes["start"], notes["limit"], notes["sort"]));
        var written = pipedrive.Requests[2].Json;
        Assert.Equal(personId, written["person_id"]!.GetValue<int>());
        Assert.DoesNotContain(Email, written.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(
            """{"before":"kept","pipedrive":{"outcome":"written","person":"PERSON","note":"NOTE"}}""".Replace("PERSON", personId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("NOTE", note.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal),
            envelope.ToJsonString());
    }

    /// <summary>
    /// A verdict says whose it is in the contract's own terms: a person's where the line's actor is a person, Jason's
    /// otherwise; and one recorded under the chat marker is Jason's whoever the actor is, with the sentence that says it
    /// was recorded under that marker and is not a person's own verdict.
    /// </summary>
    [Theory]
    [InlineData("system", false, "Jason's verdict on a reply in Spring outreach: ", null)]
    [InlineData("role", false, "Jason's verdict on a reply in Spring outreach: ", null)]
    [InlineData("human", false, "A verdict recorded by a person on a reply in Spring outreach: ", null)]
    [InlineData("human", true, "Jason's verdict on a reply in Spring outreach: ", "Recorded under Jason's chat marker, not as a person's own verdict.")]
    [InlineData("system", true, "Jason's verdict on a reply in Spring outreach: ", "Recorded under Jason's chat marker, not as a person's own verdict.")]
    public async Task A_verdict_says_whose_it_is_and_one_under_the_chat_marker_says_so(string actor, bool confined, string opening, string? marked)
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive);
        var line = Line("reply_classified", await PersonAsync(api), edit: line =>
        {
            line["actor"] = new JsonObject { ["type"] = actor, ["id"] = actor == "human" ? "ada" : "runtime" };
            if (confined)
            {
                line["new"]!["confined"] = true;
            }
        });

        Envelope(await HandAsync(api, line));

        var paragraphs = Paragraphs(Assert.Single(pipedrive.Notes).Content);
        Assert.StartsWith(opening, paragraphs[0], StringComparison.Ordinal);
        Assert.Equal(marked is null ? 2 : 3, paragraphs.Length);
        if (marked is not null)
        {
            Assert.Equal(marked, paragraphs[1]);
        }
    }

    /// <summary>
    /// A marker is matched whole, never as the beginning of another: a message whose identifier is the start of an earlier
    /// one's (123 after 12345), and a soft bounce handled after the note of the bounce that stopped the address
    /// (<c>wi_…</c> after <c>wi_…/stop</c>), each write their own note.
    /// </summary>
    [Theory]
    [InlineData("a message id that begins an earlier one")]
    [InlineData("a soft bounce after the stopping bounce's note")]
    public async Task A_marker_that_begins_another_notes_marker_is_not_taken_for_it(string shape)
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive);
        var contact = await PersonAsync(api);
        var (first, second) = shape == "a message id that begins an earlier one"
            ? (Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "12345"),
               Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "123"))
            : (Line("message_bounce_observed", contact, edit: line => line["key"] = "wi_01K0SEND000000000000000001/stop"),
               Line("message_bounce_observed", contact, edit: line => line["new"]!["bounce"] = "soft"));

        Envelope(await HandAsync(api, first));
        var envelope = Envelope(await HandAsync(api, second));

        Assert.Equal("written", envelope["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Equal(2, pipedrive.Notes.Count);
        Assert.Equal(
            shape == "a message id that begins an earlier one"
                ? ["jason:msg:reply:12345", "jason:msg:reply:123"]
                : ["jason:bounce:wi_01K0SEND000000000000000001/stop", "jason:bounce:wi_01K0SEND000000000000000001"],
            pipedrive.Notes.Select(note => Paragraphs(note.Content)[^1]));
        var again = Envelope(await HandAsync(api, second, attempt: 2));
        Assert.Equal("already_written", again["pipedrive"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    /// The plugin's configuration as a person writes it in <c>settings.json</c> and the runtime reads it at its start: the
    /// token, and <c>create_persons</c> as the JSON boolean <c>true</c> or the text <c>"true"</c>, both of which create a
    /// missing person for a message Jason sent; the boolean comes back from the settings as the text <c>True</c>.
    /// <c>false</c> in either form creates nothing.
    /// </summary>
    [Theory]
    [InlineData("true", "True", true)]
    [InlineData("\"true\"", "true", true)]
    [InlineData("false", "False", false)]
    [InlineData("\"false\"", "false", false)]
    public async Task The_settings_file_gives_the_token_and_create_persons_as_a_boolean_or_as_text(string written, string read, bool creates)
    {
        using var pipedrive = new FakePipedrive();
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, pipedrive.HostKey, token: null);
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Plugins"]!["Config"] = JsonNode.Parse($$"""{ "pipedrive": { "token": "{{Token}}", "create_persons": {{written}} } }""");
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
            Assert.Contains($"\"create_persons\":{written}", File.ReadAllText(paths.UserSettingsFile).Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        });

        var loaded = api.Resolve<PluginRegistry>().Snapshot.Find(Id);
        var envelope = Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.NotNull(loaded);
        Assert.Equal(read, loaded.Config["create_persons"]);
        Assert.Equal(creates ? "written" : "skipped", envelope["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Equal(creates ? 1 : 0, pipedrive.Persons.Count);
        Assert.All(pipedrive.Requests, request => Assert.Equal(Token, request.Headers["x-api-token"]));
    }

    /// <summary>
    /// A line handed out again - a restart's attempt above 1, a transient retry, or a rewind's new chain at attempt 1 - finds
    /// its marker on the person's notes and writes nothing, and a note of the person that is not this fact's does not count.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_line_handed_again_finds_its_note_and_writes_no_second(int attempt)
    {
        using var pipedrive = new FakePipedrive();
        var personId = pipedrive.AddPerson(Email);
        pipedrive.AddNote(personId, AddTime, "<p>Called Ada about pricing.</p>");
        await using var api = await StartAsync(pipedrive);
        var line = Line("reply_classified", await PersonAsync(api));
        Envelope(await HandAsync(api, line));

        var again = Envelope(await HandAsync(api, line, attempt));

        Assert.Equal(2, pipedrive.Notes.Count);
        Assert.Equal($$$"""{"pipedrive":{"outcome":"already_written","person":"{{{personId}}}"}}""", again.ToJsonString());
        Assert.Equal(2, Steps(pipedrive).Count(step => step == List));
        Assert.Equal(1, Steps(pipedrive).Count(step => step == Write));
    }

    /// <summary>
    /// The check reads the person's notes as a list, not a search, with no window of dates: an older note of the same fact,
    /// whatever its add_time, is found on the list's second page, read from the offset the first page's pagination names.
    /// A person with no note at all is read the same whether Pipedrive answers its data as null or as an empty list.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_check_reads_the_next_page_and_finds_the_marker_there(bool noNotesAsNull)
    {
        using var pipedrive = new FakePipedrive { NoNotesAsNull = noNotesAsNull };
        var personId = pipedrive.AddPerson(Email);
        for (var i = 0; i < 100; i++)
        {
            pipedrive.AddNote(personId, "2026-12-19 08:00:00", $"<p>Note {i}.</p>");
        }

        var other = pipedrive.AddPerson("someone.else@example.org");
        await using var api = await StartAsync(pipedrive);
        var line = Line("reply_classified", await PersonAsync(api));
        pipedrive.AddNote(personId, "2025-01-01 00:00:00", $"<p>Written before.</p><p>jason:line:{line["id"]}</p>");

        var envelope = Envelope(await HandAsync(api, line));
        var empty = Envelope(await HandAsync(api, Line("reply_classified", await PersonAsync(api, email: "someone.else@example.org"))));

        Assert.Equal("already_written", envelope["pipedrive"]!["outcome"]!.GetValue<string>());
        var lists = pipedrive.Requests.Where(request => Step(request) == List).ToList();
        Assert.Equal(3, lists.Count);
        Assert.Equal("100", lists[1].Parameters["start"]);
        Assert.Equal("written", empty["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Equal(other, pipedrive.Notes[^1].PersonId);
        Assert.Equal(102, pipedrive.Notes.Count);
    }

    /// <summary>A person with more notes than eight pages of 100 hold is not checked whole, so nothing is written, and that is permanent.</summary>
    [Fact]
    public async Task A_person_with_more_notes_than_the_check_reads_has_nothing_written()
    {
        using var pipedrive = new FakePipedrive();
        var personId = pipedrive.AddPerson(Email);
        for (var i = 0; i < 801; i++)
        {
            pipedrive.AddNote(personId, AddTime, $"<p>Note {i}.</p>");
        }

        await using var api = await StartAsync(pipedrive);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "pipedrive_check_incomplete"), (failure.Class, failure.Code));
        Assert.Equal([Search, .. Enumerable.Repeat(List, 8)], Steps(pipedrive));
        Assert.Equal(801, pipedrive.Notes.Count);
    }

    /// <summary>
    /// Long notes stay readable: a page is 100 notes, so a person whose notes are long, pasted email threads of 15,000
    /// characters each, is read in pages far under the host's 4 MiB cap on an answer, where one page of 500 such notes would
    /// come back cut short and unreadable; and the package asks for 512 MiB, since the host counts every answer a run reads
    /// against its memory, and the default 64 MiB ends this check on its first page. The fact's own note, the oldest, is
    /// found on the third page.
    /// </summary>
    [Fact]
    public async Task A_person_with_long_notes_is_read_in_pages_under_the_hosts_cap_on_an_answer()
    {
        using var pipedrive = new FakePipedrive();
        var personId = pipedrive.AddPerson(Email);
        var thread = new string('x', 15_000);
        for (var i = 0; i < 299; i++)
        {
            pipedrive.AddNote(personId, "2026-12-19 08:00:00", $"<p>Thread {i}: {thread}</p>");
        }

        await using var api = await StartAsync(pipedrive);
        var line = Line("reply_classified", await PersonAsync(api));
        pipedrive.AddNote(personId, "2025-01-01 00:00:00", $"<p>Written before.</p><p>jason:line:{line["id"]}</p>");

        var envelope = Envelope(await HandAsync(api, line));

        Assert.Equal("already_written", envelope["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Equal(["0", "100", "200"], pipedrive.Requests.Where(request => Step(request) == List).Select(request => request.Parameters["start"]));
        Assert.Equal(300, pipedrive.Notes.Count);
    }

    /// <summary>
    /// A page of notes past the plugin host's cap on an answer (4 MiB by default) is cut short, so the check cannot read it:
    /// Pipedrive takes a note of up to about 100,000 characters, and a page of a hundred notes of 60,000 is over the cap. The
    /// check ends <c>pipedrive_answer_unreadable</c>, transient, on its first page, and nothing is written.
    /// </summary>
    [Fact]
    public async Task A_page_of_notes_past_the_answer_cap_is_unreadable_and_writes_nothing()
    {
        using var pipedrive = new FakePipedrive();
        var personId = pipedrive.AddPerson(Email);
        var thread = new string('x', 60_000);
        for (var i = 0; i < 130; i++)
        {
            pipedrive.AddNote(personId, "2026-12-19 08:00:00", $"<p>Thread {i}: {thread}</p>");
        }

        await using var api = await StartAsync(pipedrive);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "pipedrive_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Equal(["0"], pipedrive.Requests.Where(request => Step(request) == List).Select(request => request.Parameters["start"]));
        Assert.DoesNotContain(pipedrive.Requests, request => Step(request) == Write);
        Assert.Equal(130, pipedrive.Notes.Count);
    }

    /// <summary>
    /// A send Jason made and the same send read from the account's events are one note: one key for both kinds, and no date
    /// window, so one note however far apart the two moments are.
    /// </summary>
    [Fact]
    public async Task One_send_seen_by_both_kinds_is_one_note()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive);
        var contact = await PersonAsync(api);

        Envelope(await HandAsync(api, Line("message_sent_observed", contact)));
        var second = Envelope(await HandAsync(api, Line("provider_send_observed", contact, edit: line => line["new"]!["occurred_at"] = "2026-12-25T10:15:00.000Z")));

        Assert.Single(pipedrive.Notes);
        Assert.Equal("already_written", second["pipedrive"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    /// "None" is read exactly: an answer whose items are empty, or hold only persons none of whose emails is the address, is
    /// Pipedrive saying it holds no person for it. While create_persons is absent or anything but true, the line is skipped -
    /// success, said in the envelope and on stderr by its reason - and nothing is created.
    /// </summary>
    [Theory]
    [InlineData(null, "no item")]
    [InlineData(null, "an item holding another address")]
    [InlineData("false", "no item")]
    [InlineData("yes", "an item holding another address")]
    public async Task A_person_missing_in_pipedrive_is_skipped_unless_creation_is_on(string? setting, string shape)
    {
        using var pipedrive = new FakePipedrive();
        if (shape == "an item holding another address")
        {
            pipedrive.Override = request => Step(request) != Search ? null : new FakePipedrive.Reply(
                200,
                """{"success":true,"data":{"items":[{"result_score":0.5,"item":{"id":731,"type":"person","name":"Ada O.","phones":[],"emails":["ada.okafor@kavali-group.example"],"visible_to":3,"owner":{"id":1},"organization":null,"custom_fields":[],"notes":[]}}]},"additional_data":{"next_cursor":null}}""");
        }

        await using var api = await StartAsync(pipedrive, createPersons: setting);
        var line = Line("message_sent_observed", await PersonAsync(api));

        var result = await HandAsync(api, line);

        Assert.Equal("""{"pipedrive":{"outcome":"skipped","reason":"person_not_in_pipedrive"}}""", Envelope(result).ToJsonString());
        Assert.Equal([Search], Steps(pipedrive));
        Assert.Empty(pipedrive.Persons);
        Assert.Empty(pipedrive.Notes);
        var stderr = InvocationFiles(api);
        Assert.Contains("person_not_in_pipedrive", stderr, StringComparison.Ordinal);
        Assert.Contains(line["id"]!.GetValue<string>(), stderr, StringComparison.Ordinal);
    }

    /// <summary>
    /// One kind creates: with create_persons on, a reply, a verdict, a bounce or a send read from the account's events for a
    /// person Pipedrive does not hold writes nothing and creates nobody, skipped by its reason after the one search.
    /// </summary>
    [Theory]
    [InlineData("inbound_reply_observed")]
    [InlineData("reply_classified")]
    [InlineData("message_bounce_observed")]
    [InlineData("provider_send_observed")]
    public async Task A_reply_for_a_person_not_in_pipedrive_with_creation_on_writes_nothing_and_creates_nobody(string kind)
    {
        using var pipedrive = new FakePipedrive();
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var envelope = Envelope(await HandAsync(api, Line(kind, await PersonAsync(api))));

        Assert.Equal("""{"pipedrive":{"outcome":"skipped","reason":"person_not_in_pipedrive"}}""", envelope.ToJsonString());
        Assert.Equal([Search], Steps(pipedrive));
        Assert.Empty(pipedrive.Persons);
        Assert.Empty(pipedrive.Notes);
    }

    /// <summary>
    /// A read of the person from Jason whose answer was lost or late, the door's <c>runtime_answer_lost</c> or
    /// <c>runtime_timeout</c> of the class ambiguous, is handed on as transient under the door's own code, so the
    /// subscription's wait tries the line again: <c>contact.get</c> is a read, safe to repeat. Nothing reaches Pipedrive.
    /// </summary>
    [Theory]
    [InlineData("runtime_answer_lost")]
    [InlineData("runtime_timeout")]
    public async Task A_read_of_the_person_whose_answer_did_not_come_is_transient(string code)
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive, doorFails: code);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, code), (failure.Class, failure.Code));
        Assert.DoesNotContain("did not come", failure.Message, StringComparison.Ordinal);
        Assert.Empty(pipedrive.Requests);
    }

    /// <summary>
    /// With create_persons true (a JSON true arrives as the text True), a message Jason sent to a person Pipedrive does not
    /// hold searches again at once, then creates the person with the address and the names Jason holds - first and last
    /// where both are set, else the one name set, else the address as the name - and no organization, and the note goes on
    /// it. The address is in the create's body and the searches' term alone.
    /// </summary>
    [Theory]
    [InlineData("true", "Ada", "Okafor", """{"first_name":"Ada","last_name":"Okafor","emails":[{"value":"ada.okafor@kavali.example","primary":true,"label":"work"}]}""")]
    [InlineData("True", "Ada", null, """{"name":"Ada","emails":[{"value":"ada.okafor@kavali.example","primary":true,"label":"work"}]}""")]
    [InlineData("true", null, "Okafor", """{"name":"Okafor","emails":[{"value":"ada.okafor@kavali.example","primary":true,"label":"work"}]}""")]
    [InlineData("true", null, null, """{"name":"ada.okafor@kavali.example","emails":[{"value":"ada.okafor@kavali.example","primary":true,"label":"work"}]}""")]
    public async Task A_person_missing_in_pipedrive_is_created_for_a_message_sent_when_creation_is_on(string setting, string? firstName, string? lastName, string body)
    {
        using var pipedrive = new FakePipedrive();
        await using var api = await StartAsync(pipedrive, createPersons: setting);
        var line = Line("message_sent_observed", await PersonAsync(api, firstName: firstName, lastName: lastName));

        var envelope = Envelope(await HandAsync(api, line));

        var created = Assert.Single(pipedrive.Persons);
        Assert.Equal([Email], created.Emails);
        Assert.Equal([Search, Search, Newest, Create, List, Write], Steps(pipedrive));
        Assert.Equal(body, pipedrive.Requests[3].Json.ToJsonString());
        Assert.Equal(created.Id, Assert.Single(pipedrive.Notes).PersonId);
        Assert.Equal("written", envelope["pipedrive"]!["outcome"]!.GetValue<string>());
        NoAddressIn(InvocationFiles(api) + RuntimeLogs(api) + envelope.ToJsonString());
    }

    /// <summary>
    /// The search made again at once before the create finds a person someone made since the first: that person is used as
    /// it stands and nobody is created.
    /// </summary>
    [Fact]
    public async Task The_search_made_again_before_the_create_finds_a_person_made_meanwhile_and_creates_nobody()
    {
        using var pipedrive = new FakePipedrive();
        var searches = 0;
        int? existing = null;
        pipedrive.Override = request =>
        {
            if (Step(request) == Search && ++searches == 2)
            {
                existing = pipedrive.AddPerson(Email);
            }

            return null;
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var envelope = Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal([Search, Search, List, Write], Steps(pipedrive));
        Assert.Equal(existing, Assert.Single(pipedrive.Notes).PersonId);
        Assert.Single(pipedrive.Persons);
        Assert.Equal("written", envelope["pipedrive"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    /// The list guard: the search shows nobody, a person holding the address is among the newest persons Pipedrive's list
    /// gives, which is not the search, and that person is used as it stands and nobody is created. The address stands in the
    /// list as objects of value, primary and label (OpenAPI version 2, GET /persons), written here in another case.
    /// </summary>
    [Fact]
    public async Task A_person_the_search_does_not_show_but_the_list_does_is_used_and_nobody_is_created()
    {
        using var pipedrive = new FakePipedrive();
        var lagging = pipedrive.AddPerson("someone@example.org", "ADA.OKAFOR@kavali.example");
        pipedrive.AddPersonWithNoAddress();
        pipedrive.Override = request => Step(request) == Search ? new FakePipedrive.Reply(200, """{"success":true,"data":{"items":[]},"additional_data":{"next_cursor":null}}""") : null;
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var envelope = Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal([Search, Search, Newest, List, Write], Steps(pipedrive));
        Assert.Equal(lagging, Assert.Single(pipedrive.Notes).PersonId);
        Assert.Equal(2, pipedrive.Persons.Count);
        Assert.Equal(lagging.ToString(System.Globalization.CultureInfo.InvariantCulture), envelope["pipedrive"]!["person"]!.GetValue<string>());
    }

    /// <summary>
    /// The list is asked for the newest persons by add time, one page of 100, with the token in the header and no address in
    /// any URL of the run: the list has no parameter to filter by an address, so this read carries none, and the search's
    /// term is the one place the address is in a URL.
    /// </summary>
    [Fact]
    public async Task The_list_is_asked_for_the_hundred_newest_by_add_time_and_carries_no_address()
    {
        using var pipedrive = new FakePipedrive();
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        var asked = Assert.Single(pipedrive.Requests, request => Step(request) == Newest);
        Assert.Equal("add_time", asked.Parameters["sort_by"]);
        Assert.Equal("desc", asked.Parameters["sort_direction"]);
        Assert.Equal("100", asked.Parameters["limit"]);
        Assert.Null(asked.Parameters["cursor"]);
        Assert.Equal(3, asked.Parameters.Count);
        Assert.Equal(Token, asked.Headers["x-api-token"]);
        Assert.Empty(asked.Body);
        Assert.All(
            pipedrive.Requests.Where(request => Step(request) != Search),
            request => Assert.DoesNotContain("kavali", Uri.UnescapeDataString(request.Path + request.Query), StringComparison.OrdinalIgnoreCase));
        Assert.Equal([Search, Search, Newest, Create, List, Write], Steps(pipedrive));
    }

    /// <summary>
    /// Where several persons of the list hold the address the lowest id is used, as with the search; a person the list marks
    /// deleted is not used, and one with no address, or only another, is passed over.
    /// </summary>
    [Fact]
    public async Task Several_persons_in_the_list_the_lowest_id_is_used_and_a_deleted_one_is_not()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddDeletedPerson(Email);
        pipedrive.AddPerson(9031, Email);
        var lowest = pipedrive.AddPerson(9020, "x@example.org", Email.ToUpperInvariant());
        pipedrive.AddPersonWithNoAddress();
        pipedrive.Override = request => Step(request) == Search ? new FakePipedrive.Reply(200, """{"success":true,"data":{"items":[]}}""") : null;
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal(lowest, Assert.Single(pipedrive.Notes).PersonId);
        Assert.DoesNotContain(Create, Steps(pipedrive));
    }

    /// <summary>
    /// A person holding only another address, and one the list marks deleted that holds this one, are no person for the
    /// address: the plugin creates one.
    /// </summary>
    [Fact]
    public async Task A_list_with_no_person_for_the_address_ends_in_a_create()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddDeletedPerson(Email);
        pipedrive.AddPerson("someone@example.org");
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal([Search, Search, Newest, Create, List, Write], Steps(pipedrive));
        Assert.Equal(3, pipedrive.Persons.Count);
    }

    /// <summary>
    /// What Pipedrive's list answers for a company with no persons is not documented: success with <c>data</c> null is taken
    /// as nobody, the same as an empty array, and the person is created.
    /// </summary>
    [Theory]
    [InlineData("""{"success":true,"data":null,"additional_data":{"next_cursor":null}}""")]
    [InlineData("""{"success":true,"data":[],"additional_data":{"next_cursor":null}}""")]
    [InlineData("""{"success":true,"data":null}""")]
    public async Task A_list_with_no_persons_null_or_empty_is_nobody_and_the_person_is_created(string body)
    {
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) == Newest ? new FakePipedrive.Reply(200, body) : null,
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var envelope = Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal([Search, Search, Newest, Create, List, Write], Steps(pipedrive));
        Assert.Equal("written", envelope["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Single(pipedrive.Persons);
    }

    public static TheoryData<string> UnreadableLists() => new()
    {
        "<html><body>Sign in to continue</body></html>",
        "",
        """{"success":false,"data":[]}""",
        """{"success":true}""",
        """{"success":true,"data":{"id":1}}""",
        """{"success":true,"data":"none"}""",
        """{"success":true,"data":{"items":[]}}""",
        """{"success":true,"data":["x"]}""",
        """{"success":true,"data":[{"name":"No id","emails":[]}]}""",
        """{"success":true,"data":[{"id":"7","emails":[]}]}""",
        """{"success":true,"data":[{"id":7}]}""",
        """{"success":true,"data":[{"id":7,"emails":null}]}""",
        """{"success":true,"data":[{"id":7,"emails":"ada.okafor@kavali.example"}]}""",
        """{"success":true,"data":[{"id":7,"emails":["ada.okafor@kavali.example"]}]}""",
        """{"success":true,"data":[{"id":7,"emails":[{"primary":true}]}]}""",
        """["x"]""",
    };

    /// <summary>
    /// A list answer that is not the documented one, a malformed element among a good one's neighbours included, is
    /// unreadable and transient, and nothing is created: the plugin does not guess that nobody holds the address.
    /// </summary>
    [Theory]
    [MemberData(nameof(UnreadableLists))]
    public async Task An_answer_of_the_list_that_is_not_the_documented_one_is_unreadable_and_nothing_is_created(string body)
    {
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) == Newest ? new FakePipedrive.Reply(200, body) : null,
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "pipedrive_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Equal([Search, Search, Newest], Steps(pipedrive));
        Assert.Empty(pipedrive.Persons);
        Assert.Empty(pipedrive.Notes);
        NoAddressIn(InvocationFiles(api) + RuntimeLogs(api) + failure.Message + failure.Details?.ToJsonString());
    }

    /// <summary>
    /// A refusal at the list is Pipedrive's, in the classes every step has, and nothing is created: its own words and the
    /// address reach no record.
    /// </summary>
    [Theory]
    [InlineData(401, false, "permanent", "pipedrive_unauthorized")]
    [InlineData(403, false, "permanent", "pipedrive_forbidden")]
    [InlineData(403, true, "transient", "pipedrive_rate_limited")]
    [InlineData(429, false, "transient", "pipedrive_rate_limited")]
    [InlineData(408, false, "transient", "pipedrive_unavailable")]
    [InlineData(500, false, "transient", "pipedrive_unavailable")]
    [InlineData(400, false, "permanent", "pipedrive_refused")]
    public async Task A_refusal_at_the_list_ends_in_its_class_and_code_and_nobody_is_created(int status, bool html, string failureClass, string code)
    {
        const string Words = "pipedrive words that stay with pipedrive";
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) != Newest ? null
                : html ? FakePipedrive.EdgeBlocked()
                : status == 401 ? FakePipedrive.Unauthorized()
                : FakePipedrive.Error(status, Words),
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Equal([Search, Search, Newest], Steps(pipedrive));
        Assert.Empty(pipedrive.Persons);
        Assert.DoesNotContain(Words, InvocationFiles(api) + failure.Message, StringComparison.Ordinal);
        NoAddressIn(InvocationFiles(api) + RuntimeLogs(api) + failure.Message + failure.Details?.ToJsonString());
    }

    /// <summary>
    /// A list read that gets no answer at all (the host reports status 0) is Pipedrive not answering for now: transient,
    /// and nothing is created.
    /// </summary>
    [Fact]
    public async Task A_list_that_gets_no_answer_is_transient_and_nobody_is_created()
    {
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) == Newest ? FakePipedrive.Reply.Lost : null,
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "pipedrive_unavailable"), (failure.Class, failure.Code));
        Assert.Equal([Search, Search, Newest], Steps(pipedrive));
        Assert.Empty(pipedrive.Persons);
        NoAddressIn(InvocationFiles(api) + RuntimeLogs(api) + failure.Message + failure.Details?.ToJsonString());
    }

    /// <summary>
    /// The first danger the guard is for: creating is on, the person is created and confirmed, the check of the notes then
    /// fails for a moment, and the run is tried again while Pipedrive's search does not show the person made. The retry's
    /// search finds nobody twice and the list finds the person: one person, and the note written on it.
    /// </summary>
    [Fact]
    public async Task A_run_that_fails_after_a_confirmed_create_is_tried_again_and_finds_its_person_through_the_list()
    {
        using var pipedrive = new FakePipedrive { SearchLagsBehindCreates = true };
        var failNotes = true;
        pipedrive.Override = request => failNotes && Step(request) == List ? FakePipedrive.Error(500, "Generic server error") : null;
        await using var api = await StartAsync(pipedrive, createPersons: "true");
        var line = Line("message_sent_observed", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        var made = Assert.Single(pipedrive.Persons);
        failNotes = false;
        var requestsBefore = pipedrive.Requests.Count;
        var retried = Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal((FailureClass.Transient, "pipedrive_unavailable"), (failure.Class, failure.Code));
        Assert.Equal([Search, Search, Newest, Create, List], pipedrive.Requests.Take(requestsBefore).Select(Step));
        Assert.Equal([Search, Search, Newest, List, Write], pipedrive.Requests.Skip(requestsBefore).Select(Step));
        Assert.Single(pipedrive.Persons);
        Assert.Equal(made.Id, Assert.Single(pipedrive.Notes).PersonId);
        Assert.Equal("written", retried["pipedrive"]!["outcome"]!.GetValue<string>());
        NoAddressIn(InvocationFiles(api) + RuntimeLogs(api) + retried.ToJsonString());
    }

    /// <summary>
    /// The second danger: two sends to one new address, handled one after the other while the search does not show the
    /// person the first made. The second finds the person in the list: one person, two notes.
    /// </summary>
    [Fact]
    public async Task Two_sends_to_one_new_address_while_the_search_lags_make_one_person()
    {
        using var pipedrive = new FakePipedrive { SearchLagsBehindCreates = true };
        await using var api = await StartAsync(pipedrive, createPersons: "true");
        var contact = await PersonAsync(api);

        Envelope(await HandAsync(api, Line("message_sent_observed", contact)));
        Envelope(await HandAsync(api, Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "msg-4472")));

        var made = Assert.Single(pipedrive.Persons);
        Assert.Equal(2, pipedrive.Notes.Count);
        Assert.All(pipedrive.Notes, note => Assert.Equal(made.Id, note.PersonId));
    }

    /// <summary>
    /// What stays possible, said in the README: where the list does not show the person yet either, or where more than a
    /// hundred persons were added since, a second person is made. Pipedrive does not say that either happens or does not.
    /// </summary>
    [Theory]
    [InlineData("list lags")]
    [InlineData("more than a page of newer persons")]
    public async Task A_second_person_remains_possible_where_the_list_lags_or_a_hundred_newer_persons_push_it_off_the_page(string case_)
    {
        using var pipedrive = new FakePipedrive { SearchLagsBehindCreates = true, ListLagsBehindCreates = case_ == "list lags" };
        var failNotes = true;
        pipedrive.Override = request => failNotes && Step(request) == List ? FakePipedrive.Error(500, "Generic server error") : null;
        await using var api = await StartAsync(pipedrive, createPersons: "true");
        var line = Line("message_sent_observed", await PersonAsync(api));
        Failure(await HandAsync(api, line));
        if (case_ != "list lags")
        {
            for (var index = 0; index < 100; index++)
            {
                pipedrive.AddPerson("newer" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "@example.org");
            }
        }

        failNotes = false;
        Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal(case_ == "list lags" ? 2 : 102, pipedrive.Persons.Count);
    }

    /// <summary>
    /// A refused create is Pipedrive's refusal, and nothing is read again: Pipedrive keeps no address unique, so a refusal
    /// does not mean someone made the person meanwhile. Nothing is written.
    /// </summary>
    [Fact]
    public async Task A_refused_create_is_refused_and_nothing_is_read_again()
    {
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) == Create ? FakePipedrive.Error(400, "Request not understood") : null,
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "pipedrive_refused"), (failure.Class, failure.Code));
        Assert.Equal([Search, Search, Newest, Create], Steps(pipedrive));
        Assert.Empty(pipedrive.Notes);
    }

    /// <summary>
    /// Two persons found: where several persons hold the address, the note goes to the one with the lowest id, whatever
    /// order the search gives them in and whatever case an address is written in, and every later line of the person goes to
    /// the same one, so a line handed again finds its note there.
    /// </summary>
    [Fact]
    public async Task Two_persons_found_the_note_goes_to_the_lowest_id_every_time()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(812, Email);
        pipedrive.AddPerson(507, "someone@example.org", "ADA.OKAFOR@kavali.example");
        pipedrive.AddPerson(9031, Email);
        await using var api = await StartAsync(pipedrive);
        var contact = await PersonAsync(api);
        var verdict = Line("reply_classified", contact);

        var first = Envelope(await HandAsync(api, verdict));
        var again = Envelope(await HandAsync(api, verdict, attempt: 2));
        var reply = Envelope(await HandAsync(api, Line("inbound_reply_observed", contact)));

        Assert.Equal("507", first["pipedrive"]!["person"]!.GetValue<string>());
        Assert.Equal("""{"pipedrive":{"outcome":"already_written","person":"507"}}""", again.ToJsonString());
        Assert.Equal("507", reply["pipedrive"]!["person"]!.GetValue<string>());
        Assert.All(pipedrive.Notes, note => Assert.Equal(507, note.PersonId));
        Assert.Equal(2, pipedrive.Notes.Count);
    }

    /// <summary>
    /// A search that says more persons follow than it gave is not chosen from: the lowest id could be among those not given.
    /// Nothing is written, and that is permanent.
    /// </summary>
    [Fact]
    public async Task A_search_with_more_persons_than_one_answer_gives_writes_nothing()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        pipedrive.Override = request => Step(request) != Search ? null : new FakePipedrive.Reply(
            200,
            """{"success":true,"data":{"items":[{"result_score":1,"item":{"id":812,"type":"person","name":"Ada Okafor","phones":[],"emails":["ada.okafor@kavali.example"],"visible_to":3,"owner":{"id":1},"organization":null,"custom_fields":[],"notes":[]}}]},"additional_data":{"next_cursor":"eyJmaWVsZCI6ImlkIiwiZmllbGRWYWx1ZSI6ODEyLCJpZCI6ODEyfQ"}}""");
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "pipedrive_search_incomplete"), (failure.Class, failure.Code));
        Assert.Equal([Search], Steps(pipedrive));
        Assert.Empty(pipedrive.Notes);
    }

    /// <summary>An opt-out is never a reason to create a person: with creation on, a missing one is still skipped.</summary>
    [Fact]
    public async Task An_opt_out_for_an_address_pipedrive_does_not_hold_creates_nothing()
    {
        using var pipedrive = new FakePipedrive();
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var envelope = Envelope(await HandAsync(api, Line("suppression_added", contact: null)));

        Assert.Equal("person_not_in_pipedrive", envelope["pipedrive"]!["reason"]!.GetValue<string>());
        Assert.Empty(pipedrive.Persons);
        Assert.Equal([Search], Steps(pipedrive));
    }

    /// <summary>Each line that names nobody Pipedrive could hold is skipped before any request, by its own reason.</summary>
    [Theory]
    [InlineData("no contact on the line", "no_contact_on_line")]
    [InlineData("a contact Jason does not hold", "contact_not_in_jason")]
    [InlineData("a contact with no email", "no_email")]
    [InlineData("an opt-out of a phone number", "channel_not_email")]
    public async Task A_line_with_no_address_to_find_is_skipped_by_its_reason(string shape, string reason)
    {
        using var pipedrive = new FakePipedrive();
        await using var api = await StartAsync(pipedrive, createPersons: "true");
        var line = shape switch
        {
            "no contact on the line" => Line("message_sent_observed", contact: null),
            "a contact Jason does not hold" => Line("message_sent_observed", "cnt_01K0NOBODY000000000000001"),
            "a contact with no email" => Line("message_sent_observed", await PersonAsync(api, email: null)),
            _ => Line("suppression_added", null, edit: line => line["new"] = new JsonObject { ["channel"] = "phone", ["value"] = "+13125550118" }),
        };

        var envelope = Envelope(await HandAsync(api, line));

        Assert.Equal($$$"""{"pipedrive":{"outcome":"skipped","reason":"{{{reason}}}"}}""", envelope.ToJsonString());
        Assert.Empty(pipedrive.Requests);
    }

    /// <summary>
    /// Each answer Pipedrive may give ends in its class and code, at each step: 401 the token, 402 the account, a JSON 403
    /// a refusal of the user, the HTML 403 of Pipedrive's edge and 429 its limits (transient), 410 a retired endpoint, 5xx
    /// and a timeout transient, any other refusal permanent. Pipedrive's own text and the address reach no record and no
    /// failure.
    /// </summary>
    [Theory]
    [InlineData(Search, 401, false, "permanent", "pipedrive_unauthorized")]
    [InlineData(Search, 402, false, "permanent", "pipedrive_account_closed")]
    [InlineData(Search, 403, false, "permanent", "pipedrive_forbidden")]
    [InlineData(Write, 403, false, "permanent", "pipedrive_forbidden")]
    [InlineData(List, 403, true, "transient", "pipedrive_rate_limited")]
    [InlineData(Search, 403, true, "transient", "pipedrive_rate_limited")]
    [InlineData(Search, 429, false, "transient", "pipedrive_rate_limited")]
    [InlineData(Write, 429, false, "transient", "pipedrive_rate_limited")]
    [InlineData(Search, 500, false, "transient", "pipedrive_unavailable")]
    [InlineData(Write, 503, false, "transient", "pipedrive_unavailable")]
    [InlineData(List, 408, false, "transient", "pipedrive_unavailable")]
    [InlineData(List, 400, false, "permanent", "pipedrive_refused")]
    [InlineData(Search, 404, false, "permanent", "pipedrive_refused")]
    [InlineData(Write, 410, false, "permanent", "pipedrive_gone")]
    public async Task Each_answer_of_pipedrive_ends_in_its_class_and_code(string step, int status, bool html, string failureClass, string code)
    {
        const string Words = "pipedrive words that stay with pipedrive";
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        pipedrive.Override = request => Step(request) != step ? null
            : html ? FakePipedrive.EdgeBlocked()
            : status == 401 ? FakePipedrive.Unauthorized()
            : FakePipedrive.Error(status, Words);
        await using var api = await StartAsync(pipedrive);

        var result = await HandAsync(api, Line("reply_classified", await PersonAsync(api)));

        var failure = Failure(result);
        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Empty(pipedrive.Notes);
        Assert.DoesNotContain(Words, InvocationFiles(api) + failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Cloudflare", InvocationFiles(api) + failure.Message, StringComparison.Ordinal);
        Assert.Contains("\"http\"", InvocationFiles(api), StringComparison.Ordinal);
        NoAddressIn(InvocationFiles(api) + RuntimeLogs(api) + failure.Message + failure.Details?.ToJsonString());
    }

    public static TheoryData<string, int, string> UndocumentedAnswers() => new()
    {
        { Search, 200, "<html><body>Sign in to continue</body></html>" },
        { Search, 200, """{"success":false,"data":{"items":[]}}""" },
        { Search, 200, """{"success":true,"data":null}""" },
        { Search, 200, """{"success":true,"data":{"items":[{"result_score":1,"item":{"type":"person","emails":["ada.okafor@kavali.example"]}}]}}""" },
        { Search, 200, """{"success":true,"data":{"items":[{"result_score":1,"item":{"id":812,"emails":[{"value":"ada.okafor@kavali.example"}]}}]}}""" },
        { List, 200, "<html><body>Sign in to continue</body></html>" },
        { List, 200, """{"success":true,"data":[]}""" },
        { List, 200, """{"success":true,"data":{"id":1},"additional_data":{"pagination":{"start":0,"limit":500,"more_items_in_collection":false}}}""" },
        { List, 200, """{"success":true,"data":[{"id":1}],"additional_data":{"pagination":{"start":0,"limit":500,"more_items_in_collection":false}}}""" },
        { Write, 200, "<html><body>Sign in to continue</body></html>" },
        { Write, 201, "" },
        { Write, 200, """{"success":true,"data":{"content":"<p>x</p>"}}""" },
        { Write, 200, """{"success":true,"data":{"id":null}}""" },
        { Write, 200, """["12345"]""" },
    };

    /// <summary>
    /// At the search, the check and the note, a 2xx that is not Pipedrive's documented answer - an HTML page, an empty body,
    /// <c>success</c> not true, a missing or unreadable id, data of another shape - is taken as nothing found and nothing
    /// written, while Pipedrive did what it was asked: the stand-in acts before it answers. It is transient only because the
    /// retry searches and reads the notes before it writes: a note that landed is found, and the retry writes no second.
    /// </summary>
    [Theory]
    [MemberData(nameof(UndocumentedAnswers))]
    public async Task An_undocumented_2xx_is_unreadable_and_transient_because_the_retry_searches_before_it_writes(string step, int status, string body)
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        pipedrive.Override = request => Step(request) == step ? new FakePipedrive.Reply(status, body) : null;
        await using var api = await StartAsync(pipedrive, createPersons: "true");
        var line = Line("message_sent_observed", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        var notesBefore = pipedrive.Notes.Count;
        pipedrive.Override = null;
        var retried = Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal((FailureClass.Transient, "pipedrive_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Equal(step == Write ? 1 : 0, notesBefore);
        Assert.Equal(step == Write ? "already_written" : "written", retried["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Single(pipedrive.Notes);
        Assert.Single(pipedrive.Persons);
    }

    public static TheoryData<string, int, string> UnconfirmedCreates() => new()
    {
        { "lost", 0, "" },
        { "undocumented", 201, "" },
        { "undocumented", 200, "<html><body>Sign in to continue</body></html>" },
        { "undocumented", 200, """{"success":true,"data":{"name":"Ada Okafor"}}""" },
        { "undocumented", 200, """{"success":false,"data":{"id":901}}""" },
    };

    /// <summary>
    /// A create whose answer was lost, or came back a 2xx that is not the documented one, may have made the person: the
    /// stand-in made it before it answered. Whether Pipedrive's search shows a person made a moment ago is not documented,
    /// so nothing is retried, which could make a second person 30 seconds later: it ends permanent,
    /// <c>pipedrive_create_unconfirmed</c>, with no note written. A rewind to the line then finds the person and writes the
    /// note on it, and still one person holds the address.
    /// </summary>
    [Theory]
    [MemberData(nameof(UnconfirmedCreates))]
    public async Task A_create_whose_answer_was_lost_or_unreadable_is_unconfirmed_and_not_retried(string shape, int status, string body)
    {
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) != Create ? null : shape == "lost" ? FakePipedrive.Reply.Lost : new FakePipedrive.Reply(status, body),
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");
        var line = Line("message_sent_observed", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));

        Assert.Equal((FailureClass.Permanent, "pipedrive_create_unconfirmed"), (failure.Class, failure.Code));
        Assert.Equal([Search, Search, Newest, Create], Steps(pipedrive));
        var made = Assert.Single(pipedrive.Persons);
        Assert.Empty(pipedrive.Notes);
        NoAddressIn(InvocationFiles(api) + failure.Message + failure.Details?.ToJsonString());

        pipedrive.Override = null;
        var rewound = Envelope(await HandAsync(api, line));

        Assert.Equal("written", rewound["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Equal(made.Id, Assert.Single(pipedrive.Notes).PersonId);
        Assert.Single(pipedrive.Persons);
    }

    /// <summary>
    /// At the create, any 5xx but 503 may have been answered after Pipedrive made the person: 500 is its "Generic server
    /// error" and the others are not documented for the endpoint at all. Such an answer is treated as a lost one,
    /// <c>pipedrive_create_unconfirmed</c>, permanent and not retried, since a retry could make a second person. The status
    /// codes page of Pipedrive's developer documentation lists the codes.
    /// </summary>
    [Theory]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(504)]
    [InlineData(599)]
    public async Task A_5xx_other_than_503_at_the_create_is_unconfirmed_and_not_retried(int status)
    {
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) == Create ? FakePipedrive.Error(status, "pipedrive words that stay with pipedrive") : null,
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "pipedrive_create_unconfirmed"), (failure.Class, failure.Code));
        Assert.Equal([Search, Search, Newest, Create], Steps(pipedrive));
        Assert.Empty(pipedrive.Notes);
        Assert.DoesNotContain("pipedrive words that stay with pipedrive", InvocationFiles(api) + failure.Message, StringComparison.Ordinal);
        NoAddressIn(InvocationFiles(api) + failure.Message + failure.Details?.ToJsonString());
    }

    /// <summary>
    /// A 503 at the create is Pipedrive's "Scheduled maintenance": it did not take the request up, so the create stays
    /// transient and is tried again.
    /// </summary>
    [Fact]
    public async Task A_503_at_the_create_stays_transient()
    {
        using var pipedrive = new FakePipedrive
        {
            Override = request => Step(request) == Create ? FakePipedrive.Error(503, "pipedrive words that stay with pipedrive") : null,
        };
        await using var api = await StartAsync(pipedrive, createPersons: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "pipedrive_unavailable"), (failure.Class, failure.Code));
        Assert.Equal([Search, Search, Newest, Create], Steps(pipedrive));
        Assert.Empty(pipedrive.Notes);
        Assert.Empty(pipedrive.Persons);
    }

    /// <summary>
    /// A note whose answer never came back is transient, not ambiguous: the retry reads the person's notes first, finds the
    /// note that landed, and writes no second.
    /// </summary>
    [Fact]
    public async Task A_note_whose_answer_was_lost_is_transient_and_the_retry_writes_no_second()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        pipedrive.Override = request => Step(request) == Write ? FakePipedrive.Reply.Lost : null;
        await using var api = await StartAsync(pipedrive);
        var line = Line("message_bounce_observed", await PersonAsync(api), edit: line => line["key"] = "wi_01K0SEND000000000000000001/stop");

        var lost = Failure(await HandAsync(api, line));
        pipedrive.Override = null;
        var retried = Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal((FailureClass.Transient, "pipedrive_unavailable"), (lost.Class, lost.Code));
        Assert.Equal("already_written", retried["pipedrive"]!["outcome"]!.GetValue<string>());
        var note = Assert.Single(pipedrive.Notes);
        Assert.Equal("Jason stopped writing to this address.", Paragraphs(note.Content)[1]);
        Assert.Equal("jason:bounce:wi_01K0SEND000000000000000001/stop", Paragraphs(note.Content)[^1]);
    }

    /// <summary>A Pipedrive that does not answer at all is transient.</summary>
    [Fact]
    public async Task A_pipedrive_that_does_not_answer_is_transient()
    {
        var host = $"127.0.0.1:{Notifications.LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host));

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "pipedrive_unavailable"), (failure.Class, failure.Code));
        NoAddressIn(InvocationFiles(api) + failure.Message);
    }

    /// <summary>No token in the settings and none in the environment is permanent, and nothing is sent.</summary>
    [Fact]
    public async Task No_token_is_permanent_and_nothing_is_sent()
    {
        using var pipedrive = new FakePipedrive();
        await using var api = await StartAsync(pipedrive, token: null);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "pipedrive_token_missing"), (failure.Class, failure.Code));
        Assert.Empty(pipedrive.Requests);
    }

    /// <summary>
    /// The environment's token stands in where the settings say nothing. It travels in the x-api-token header alone, never as
    /// the api_token query parameter, in no URL and no body, and is found in no record.
    /// </summary>
    [Fact]
    public async Task The_environments_token_travels_in_the_x_api_token_header_alone_and_is_found_in_no_record()
    {
        using var pipedrive = new FakePipedrive();
        Environment.SetEnvironmentVariable(TokenVariable, Token);
        try
        {
            await using var api = await StartAsync(pipedrive, token: null, createPersons: "true");

            var result = await HandAsync(api, Line("message_sent_observed", await PersonAsync(api)));

            Envelope(result);
            Assert.Equal([Search, Search, Newest, Create, List, Write], Steps(pipedrive));
            Assert.All(pipedrive.Requests, request =>
            {
                Assert.Equal(Token, request.Headers["x-api-token"]);
                Assert.Null(request.Parameters["api_token"]);
                Assert.DoesNotContain(Token, request.Path + request.Query + request.Body, StringComparison.Ordinal);
            });
            Assert.DoesNotContain(Token, InvocationFiles(api) + result.Outcome + result.Provenance + RuntimeLogs(api), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, null);
        }
    }

    /// <summary>
    /// Every value a note's content carries is escaped: a campaign's name and a contact's name with markup, quotes and an
    /// ampersand reach Pipedrive as text, never as markup.
    /// </summary>
    [Fact]
    public async Task Every_value_in_a_note_is_escaped()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive);
        var line = Line(
            "inbound_reply_observed",
            await PersonAsync(api),
            campaignName: "<b>Q1</b> & \"friends\" 'east'",
            contactName: "<img src=x onerror=alert(1)> O'Neil & Co");

        Envelope(await HandAsync(api, line));

        var content = Assert.Single(pipedrive.Notes).Content;
        Assert.Equal(
            "&lt;img src=x onerror=alert(1)&gt; O&#39;Neil &amp; Co wrote back by email in &lt;b&gt;Q1&lt;/b&gt; &amp; &quot;friends&quot; &#39;east&#39;.",
            Paragraphs(content)[0]);
        Assert.DoesNotContain("<img", content, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", content, StringComparison.Ordinal);
        Assert.Equal(["<p>", "</p>"], Regex.Matches(content, "</?[a-z]+>").Select(match => match.Value).Distinct());
    }

    /// <summary>
    /// The marker is ids and the journal key alone: no address and no name, even where the provider's identifier for a
    /// message is shaped like an address, and nothing in it that HTML gives a meaning.
    /// </summary>
    [Fact]
    public async Task The_marker_carries_identifiers_and_the_key_only()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive);
        var line = Line("message_sent_observed", await PersonAsync(api), edit: line => line["new"]!["message_id"] = "<CAF+x7@mail.kavali.example>");

        Envelope(await HandAsync(api, line));

        var marker = Paragraphs(Assert.Single(pipedrive.Notes).Content)[^1];
        Assert.Equal("jason:msg:reply:%3CCAF%2Bx7%40mail.kavali.example%3E", marker);
        Assert.Matches("^jason:[A-Za-z0-9._:/%-]+$", marker);
        Assert.DoesNotContain("@", marker, StringComparison.Ordinal);
        Assert.DoesNotContain("Okafor", marker, StringComparison.Ordinal);
        Assert.DoesNotContain("Ada", marker, StringComparison.Ordinal);
    }

    /// <summary>
    /// Through the real subscription runner, a verdict recorded through the API is written as a note; the run records the
    /// envelope. A rewind hands the line again in a new chain, at attempt 1, and it writes nothing more. The address goes to
    /// Pipedrive as the search's term, as Pipedrive's API asks, and nowhere else: the host's own line for every request is on
    /// the invocation's stderr, and no line of that stderr, no runtime log file, no record of the run and no envelope
    /// carries the address, whole or in part.
    /// </summary>
    [Fact]
    public async Task Through_the_runner_a_verdict_is_written_once_a_rewind_writes_nothing_more_and_no_address_is_in_any_log_record_or_envelope()
    {
        using var pipedrive = new FakePipedrive();
        pipedrive.AddPerson(Email);
        await using var api = await StartAsync(pipedrive);
        var campaign = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Spring outreach" }, Ct)).Id;
        var contact = await PersonAsync(api);
        var verdict = await api.PostOkAsync<JournalEntryDto>(
            Operations.ReplyRecord,
            new
            {
                campaign_id = campaign,
                plugin_id = "reply",
                thread_id = "thr-9",
                message_id = "msg-4480",
                message_at = Moment,
                contact_id = contact,
                category = "interested",
                confidence = 0.9,
                reaction = "act",
                actor = new { type = "human", id = "ada" },
            },
            Ct);

        var first = await TakeAsync(api, "reply_classified");
        await api.PostOkAsync<JsonObject>(Operations.SubscriptionRewind, new { kind = "reply_classified", line = verdict.Id, actor = new { type = "human", id = "Ada" } }, Ct);
        var second = await TakeAsync(api, "reply_classified");

        Assert.Equal(SubscriptionRunStatus.Succeeded, first.Status);
        Assert.Equal("written", first.Envelope!["pipedrive"]!["outcome"]!.GetValue<string>());
        Assert.Equal(SubscriptionRunStatus.Succeeded, second.Status);
        Assert.Equal("already_written", second.Envelope!["pipedrive"]!["outcome"]!.GetValue<string>());
        var note = Assert.Single(pipedrive.Notes);
        Assert.Contains($"jason:line:{verdict.Id}", note.Content, StringComparison.Ordinal);
        Assert.Contains("A verdict recorded by a person on a reply in Spring outreach: interested", note.Content, StringComparison.Ordinal);
        Assert.Contains("confidence 90%, to do: act on it.", note.Content, StringComparison.Ordinal);

        Assert.Equal([Search], pipedrive.Requests.Where(request => (request.Query + request.Body).Contains("kavali.example", StringComparison.OrdinalIgnoreCase)).Select(Step).Distinct());
        Assert.All(pipedrive.Requests, request => Assert.DoesNotContain("@", request.Path, StringComparison.Ordinal));
        var stderr = InvocationFiles(api);
        Assert.Contains("\"http\"", stderr, StringComparison.Ordinal);
        Assert.Contains("\"path\":\"/api/v2/persons/search\"", stderr, StringComparison.Ordinal);
        Assert.Contains("\"path\":\"/api/v1/notes\"", stderr, StringComparison.Ordinal);
        Assert.Contains("wrote the note", stderr, StringComparison.Ordinal);
        NoAddressIn(stderr + RuntimeLogs(api) + first.Handlers.ToJsonString() + second.Handlers.ToJsonString() + first.Envelope.ToJsonString() + second.Envelope.ToJsonString());
    }

    private static async Task<SubscriptionRun> TakeAsync(RuntimeApiFixture api, string kind)
    {
        await api.Resolve<SubscriptionRunner>().RunNextAsync(kind, Ct);
        using var scope = api.Runtime.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return await db.SubscriptionRuns.AsNoTracking().OrderBy(run => run.Id).LastAsync(Ct);
    }

    /// <summary>
    /// The shipped package loads as a subscriber of the six kinds that asks for Pipedrive's one host, its token's variable
    /// and the read family, and nothing else: no other host, no host a person may add, no program, no file; with two minutes
    /// a run and 512 MiB of memory, for the long notes a check may read.
    /// </summary>
    [Fact]
    public async Task The_shipped_package_loads_as_a_subscriber_of_six_kinds_with_one_host_one_variable_and_the_read_family()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(PluginKind.Subscriber, plugin.Manifest.Kind);
        Assert.Equal("1.1.5", plugin.Manifest.Version);
        Assert.Equal(["api.pipedrive.com"], plugin.Manifest.Capabilities.Http!.Hosts);
        Assert.False(plugin.Manifest.Capabilities.Http.AnyGrantedHost);
        Assert.Equal([TokenVariable], plugin.Manifest.Capabilities.Env!.Variables);
        Assert.Equal([OperationFamilies.Read], plugin.Manifest.Capabilities.Api!.Families);
        Assert.Null(plugin.Manifest.Capabilities.Exec);
        Assert.Null(plugin.Manifest.Capabilities.Files);
        Assert.Equal(Kinds, plugin.Manifest.Subscriptions);
        Assert.Equal((120000, 512), (plugin.Manifest.Limits.TimeoutMs, plugin.Manifest.Limits.MemoryMb));
    }

    /// <summary>
    /// The package's code calls Pipedrive by GET and POST alone, on its one host, and Jason by contact.get alone; the token
    /// is set as the x-api-token header and nowhere else.
    /// </summary>
    [Fact]
    public void The_package_calls_pipedrive_by_get_and_post_alone_and_jason_by_contact_get_alone()
    {
        var code = File.ReadAllText(Path.Combine(Shipped, "main.js"));

        Assert.Equal(["GET", "POST"], Regex.Matches(code, "pipedrive\\(token, \"([A-Z]+)\"").Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["contact.get"], Regex.Matches(code, "host\\.call\\(\"([a-z_.]+)\"").Select(match => match.Groups[1].Value).Distinct());
        Assert.Single(Regex.Matches(code, "host\\.http\\("));
        Assert.Contains("const HOST = \"https://api.pipedrive.com\";", code, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(code, "https?://"));
        Assert.Single(Regex.Matches(code, "\"x-api-token\": token"));
        Assert.DoesNotContain("api_token=", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// The most calls one line can take - the search, the search again, the list of the newest persons, which may find a
    /// person someone made meanwhile with notes of its own, every page of the check and the note - each at its own timeout
    /// fit within the invocation's limit, so the plugin's own failure, not the runtime's kill, ends a line Pipedrive is slow
    /// on. A person the plugin creates has no note yet, so a line that creates takes six calls: the two searches, the list,
    /// the create, one page and the note.
    /// </summary>
    [Fact]
    public void The_most_calls_one_line_takes_fit_within_the_invocations_limit()
    {
        var code = File.ReadAllText(Path.Combine(Shipped, "main.js"));
        var manifest = File.ReadAllText(Path.Combine(Shipped, "plugin.yaml"));

        var perCall = int.Parse(Assert.Single(Regex.Matches(code, "timeout_ms: ([0-9]+)")).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var pages = int.Parse(Regex.Match(code, "const PAGES = ([0-9]+);").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var limit = int.Parse(Regex.Match(manifest, "\n  timeout_ms: ([0-9]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(8, pages);
        Assert.Equal(100, int.Parse(Regex.Match(code, "const NEWEST = ([0-9]+);").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        var most = Math.Max(3 + pages + 1, 3 + 1 + 1 + 1);
        Assert.Equal(12, most);
        Assert.True(most * perCall <= 110_000 && most * perCall < limit, $"{most} calls of {perCall} ms leave less than 10 s of the limit of {limit} ms");
    }

    /// <summary>
    /// The package's README says first what a real Pipedrive account has proven, installs it from the
    /// release by <c>jason plugin install pipedrive</c>, says when a message Jason sent gets its note, that the address is
    /// sent to Pipedrive in the search, which person a note goes to where several hold the address and while that holds, that two sends to one new address can make
    /// two persons only where neither the search nor the list shows the person just made, and both refusals of a grant; names every failure code and
    /// every skip reason <c>main.js</c> can give; and keeps the list of what is not yet proven against a real account, each
    /// item with its step.
    /// </summary>
    [Fact]
    public void The_readme_says_what_is_proven_installs_from_the_release_and_names_every_code_and_reason()
    {
        var readme = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "README.md")).ReplaceLineEndings("\n");
        var code = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "main.js"));
        var flat = Regex.Replace(readme, "\\s+", " ");

        var opening = readme[..readme.IndexOf("\n## ", StringComparison.Ordinal)];
        Assert.Contains("**Proven against a real Pipedrive account for its main path: notes written to real persons.**", opening, StringComparison.Ordinal);
        Assert.Contains("jason plugin install pipedrive", readme, StringComparison.Ordinal);
        Assert.Contains("for each message Jason sent, once a read of its status finds it sent", flat, StringComparison.Ordinal);
        Assert.Contains("A message sent straight away gets no note until somebody asks Jason to check it; one scheduled for a set time is checked about 15 minutes after that time", flat, StringComparison.Ordinal);
        Assert.Contains("Jason makes that read by itself for a send the provider took for a named later moment", flat, StringComparison.Ordinal);
        Assert.Contains("`Dispatcher:DeferredReadGraceSeconds` after that moment (900 seconds unless set)", flat, StringComparison.Ordinal);
        Assert.Contains("--kind provider_op --operation message.status --input '{\"send\":\"<wi_id of the send>\"}'", flat, StringComparison.Ordinal);
        Assert.Contains("{\"context\":{\"input\":{\"send\":\"<wi_id of the send>\"}}}", flat, StringComparison.Ordinal);
        Assert.Contains("An answer in a thread (`conversation.reply`) has no such read, so it is never noted as a message Jason sent.", flat, StringComparison.Ordinal);
        Assert.DoesNotContain("it gets no note.", flat, StringComparison.Ordinal);
        Assert.Contains("a note may say the person wrote back when the thread moved by Jason's own answer", flat, StringComparison.Ordinal);
        Assert.Contains("Only a send whose status was read and found sent has a line to rewind", flat, StringComparison.Ordinal);
        Assert.Contains("The person's email address is sent to Pipedrive in the query of the search request, as Pipedrive's own API asks", flat, StringComparison.Ordinal);
        Assert.Contains("the note goes to the one with the lowest id, every time", flat, StringComparison.Ordinal);
        Assert.Contains("this holds while the persons holding the address do not change", flat, StringComparison.Ordinal);
        Assert.Contains("before it creates, the plugin searches once more and then also reads the hundred newest persons of the company from Pipedrive's list of persons", flat, StringComparison.Ordinal);
        Assert.Contains("uses a person that holds the address in either", flat, StringComparison.Ordinal);
        Assert.Contains("A duplicate person can still follow where Pipedrive's list does not show the person just made either, or where more than a hundred persons were added to the company between the first creation and the retry", flat, StringComparison.Ordinal);
        Assert.DoesNotContain("has not yet indexed the person the first one made", flat, StringComparison.Ordinal);
        Assert.DoesNotContain("never make two persons", flat, StringComparison.Ordinal);
        Assert.Contains("**How soon the search and the list show a person just made.**", readme, StringComparison.Ordinal);
        Assert.Contains("what Pipedrive's list answers for a company with no persons is not documented; the plugin takes null and an empty array as nobody", flat, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("`capability_not_granted`", readme, StringComparison.Ordinal);
        Assert.Contains("ends `plugin_exception`, the host's code", flat, StringComparison.Ordinal);
        Assert.Contains("one send whose run fails after the person was created, and is tried again", flat, StringComparison.Ordinal);
        Assert.Contains("No number of seconds is promised as safe", flat, StringComparison.Ordinal);
        foreach (var package in new[] { "pipedrive", "hubspot", "journal-forwarder" })
        {
            var text = Regex.Replace(File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", package, "README.md")), "\\s+", " ");
            Assert.DoesNotContain("30, 60 and 120", text, StringComparison.Ordinal);
            Assert.DoesNotContain("after 30 seconds", text, StringComparison.Ordinal);
            Assert.DoesNotContain("at least 30 seconds", text, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("`http_host_not_allowed`", readme, StringComparison.Ordinal);
        Assert.Contains("a host other than `api.pipedrive.com` was granted", flat, StringComparison.Ordinal);
        var codes = Regex.Matches(code, "code: \"(pipedrive_[a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        var reasons = Regex.Matches(code, "skip(?:ped\\(input, |: )\"([a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        Assert.Equal(12, codes.Count);
        Assert.Equal(5, reasons.Count);
        Assert.All(codes.Concat(reasons), word => Assert.Contains($"`{word}`", readme, StringComparison.Ordinal));
        var unproven = readme[readme.IndexOf("\n## Not yet proven against a real Pipedrive account\n", StringComparison.Ordinal)..];
        var items = Regex.Matches(unproven, "\n[0-9]+\\. \\*\\*").Count;
        Assert.True(items >= 11, unproven);
        Assert.Equal(items, Regex.Matches(unproven, "Step: ").Count);
    }


    private const string DigestList = "plugins/pipedrive.digests";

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
