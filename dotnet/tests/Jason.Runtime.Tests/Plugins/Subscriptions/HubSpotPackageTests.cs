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
/// The HubSpot subscriber, through the real plugin host and the real Runtime API, against <see cref="FakeHubSpot"/>, a
/// stand-in shaped from HubSpot's published reference (each exchange names its source there). The package is copied with
/// its one host and its API's base replaced by the stand-in's, so the copy is a package of a different identity. Every
/// row runs against the stand-in; what a real HubSpot account has proven is the README's to say.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class HubSpotPackageTests
{
    private const string Id = "hubspot";
    private const string TokenVariable = "HUBSPOT_TOKEN";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Token = "pat-na1-jason-hubspot-test-0123456789";

    private const string Email = "ada.okafor@kavali.example";
    private const string Moment = "2026-12-18T10:15:00.000Z";

    private static readonly string[] Kinds =
        ["message_sent_observed", "provider_send_observed", "message_bounce_observed", "inbound_reply_observed", "reply_classified", "suppression_added"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    /// <summary>
    /// The package copied into a data directory with its host and its API's base replaced by the stand-in's, granted that
    /// host, the token's variable, the read family and every kind it declares; the token and the switch for creating
    /// contacts written under <c>Plugins:Config:hubspot</c>.
    /// </summary>
    private static void Install(JasonPaths paths, string? host, string? token = Token, string? createContacts = null, string? doorFails = null)
    {
        var root = Place(paths, host);
        if (doorFails is not null)
        {
            Replace(Path.Combine(root, "main.js"), "host.call(\"contact.get\", { contact_id: contactId })", AmbiguousDoor(doorFails));
        }

        TestPlugins.Grant(paths, Id, http: [host ?? "api.hubapi.com"], env: [TokenVariable], api: [OperationFamilies.Read]);
        var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
        settings["Plugins"]!["Grants"]![Id]!["Subscriptions"] = new JsonArray("*");
        var configuration = new JsonObject();
        if (token is not null)
        {
            configuration["token"] = token;
        }

        if (createContacts is not null)
        {
            configuration["create_contacts"] = createContacts;
        }

        settings["Plugins"]!["Config"] = new JsonObject { [Id] = configuration };
        File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
    }

    /// <summary>
    /// The shipped package copied into a data directory, granted nothing, with its one host and its API's base replaced by
    /// the stand-in's where one is given; the package's directory.
    /// </summary>
    internal static string Place(JasonPaths paths, string? host)
    {
        var root = paths.PluginPackageDirectory(Id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        if (host is not null)
        {
            Replace(Path.Combine(root, "plugin.yaml"), "hosts: [api.hubapi.com]", $"hosts: [{host}]");
            Replace(Path.Combine(root, "main.js"), "https://api.hubapi.com/crm/v3", $"http://{host}/crm/v3");
        }

        return root;
    }

    private static void Replace(string file, string from, string to)
    {
        var text = File.ReadAllText(file);
        var edited = text.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(text, edited);
        File.WriteAllText(file, edited);
    }

    /// <summary>
    /// In place of the call to <c>contact.get</c>, the failure the plugin host's door throws where the runtime's answer was
    /// lost or late (docs/plugins.md, section 6, <c>host.call</c>): an error built as <c>host.fail</c> builds one, of the
    /// class <c>ambiguous</c>, with the door's code. The door builds its own failures the same way (<c>DoorService</c>), so
    /// the plugin catches what it would catch from a runtime that is busy for a moment.
    /// </summary>
    internal static string AmbiguousDoor(string code) =>
        "(() => { throw host.fail({ class: \"ambiguous\", code: \"" + code + "\", message: \"The runtime's answer to 'contact.get' did not come.\", details: { operation: \"contact.get\", status: null } }); })()";

    private static Task<RuntimeApiFixture> StartAsync(FakeHubSpot hubspot, string? token = Token, string? createContacts = null, string? doorFails = null) =>
        PluginInvokerTests.StartAsync(paths => Install(paths, hubspot.HostKey, token, createContacts, doorFails));

    /// <summary>The person as Jason holds them, made through the API: names, company, title and the email given.</summary>
    private static async Task<string> PersonAsync(RuntimeApiFixture api, string? email = Email, string lastName = "Okafor")
    {
        var channels = email is null
            ? new object[] { new { channel = "phone", value = "+13125550118", primary = true } }
            : [new { channel = "email", value = email, primary = true }];
        var contact = await api.PostOkAsync<ContactDto>(
            Operations.ContactCreate,
            new { first_name = "Ada", last_name = lastName, company = "Kavali", title = "CTO", channels },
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

    /// <summary>The paragraphs of a note's body, unescaped words as HubSpot shows them.</summary>
    private static string[] Paragraphs(string body) =>
        [.. Regex.Matches(body, "<p>(.*?)</p>").Select(match => match.Groups[1].Value)];

    /// <summary>Everything the invocations wrote in their own directories.</summary>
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
    /// Each kind writes its one note: the contact found by a batch read whose one input is the address, the contact's notes
    /// near the fact's moment read for the marker, and one note associated with the contact by type 202, its moment the
    /// fact's and its body the kind's words with the marker last. Every request is a POST to a path that names no address.
    /// </summary>
    [Theory]
    [MemberData(nameof(EachKindsNote))]
    public async Task Each_kind_writes_its_one_note_on_the_contact_found_by_the_address(string kind, string[] words)
    {
        using var hubspot = new FakeHubSpot();
        var contactId = hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot);
        var line = Line(kind, await PersonAsync(api));

        var envelope = Envelope(await HandAsync(api, line, envelope: new JsonObject { ["before"] = "kept" }));

        var note = Assert.Single(hubspot.Notes);
        Assert.Equal(contactId, note.ContactId);
        Assert.Equal(kind == "suppression_added" ? line["ts"]!.GetValue<string>() : Moment, note.Timestamp);
        Assert.Equal([.. words.Select(word => word.Replace("{line}", line["id"]!.GetValue<string>(), StringComparison.Ordinal))], Paragraphs(note.Body));
        Assert.Equal(
            ["/crm/v3/objects/contacts/batch/read", "/crm/v3/objects/notes/search", "/crm/v3/objects/notes"],
            hubspot.Requests.Select(request => request.Path));
        Assert.All(hubspot.Requests, request =>
        {
            Assert.Equal("POST", request.Method);
            Assert.Equal(string.Empty, request.Query);
            Assert.Equal($"Bearer {Token}", request.Headers["Authorization"]);
        });
        var read = hubspot.Requests[0].Json;
        Assert.Equal(("email", Email), (read["idProperty"]!.GetValue<string>(), Assert.Single(read["inputs"]!.AsArray())!["id"]!.GetValue<string>()));
        var filters = hubspot.Requests[1].Json["filterGroups"]![0]!["filters"]!.AsArray();
        Assert.Equal(("associations.contact", "EQ", contactId), (filters[0]!["propertyName"]!.GetValue<string>(), filters[0]!["operator"]!.GetValue<string>(), filters[0]!["value"]!.GetValue<string>()));
        Assert.Equal(("hs_timestamp", "BETWEEN"), (filters[1]!["propertyName"]!.GetValue<string>(), filters[1]!["operator"]!.GetValue<string>()));
        Assert.Equal(100, hubspot.Requests[1].Json["limit"]!.GetValue<int>());
        Assert.Equal(
            """{"before":"kept","hubspot":{"outcome":"written","contact":"CONTACT","note":"NOTE"}}""".Replace("CONTACT", contactId, StringComparison.Ordinal).Replace("NOTE", note.Id, StringComparison.Ordinal),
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
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot);
        var line = Line("reply_classified", await PersonAsync(api), edit: line =>
        {
            line["actor"] = new JsonObject { ["type"] = actor, ["id"] = actor == "human" ? "ada" : "runtime" };
            if (confined)
            {
                line["new"]!["confined"] = true;
            }
        });

        Envelope(await HandAsync(api, line));

        var paragraphs = Paragraphs(Assert.Single(hubspot.Notes).Body);
        Assert.StartsWith(opening, paragraphs[0], StringComparison.Ordinal);
        Assert.Equal(marked is null ? 2 : 3, paragraphs.Length);
        if (marked is not null)
        {
            Assert.Equal(marked, paragraphs[1]);
        }

        Assert.DoesNotContain(paragraphs, paragraph => paragraph.Contains("Desktop", StringComparison.Ordinal));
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
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot);
        var contact = await PersonAsync(api);
        var (first, second) = shape == "a message id that begins an earlier one"
            ? (Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "12345"),
               Line("message_sent_observed", contact, edit: line => line["new"]!["message_id"] = "123"))
            : (Line("message_bounce_observed", contact, edit: line => line["key"] = "wi_01K0SEND000000000000000001/stop"),
               Line("message_bounce_observed", contact, edit: line => line["new"]!["bounce"] = "soft"));

        Envelope(await HandAsync(api, first));
        var envelope = Envelope(await HandAsync(api, second));

        Assert.Equal("written", envelope["hubspot"]!["outcome"]!.GetValue<string>());
        Assert.Equal(2, hubspot.Notes.Count);
        Assert.Equal(
            shape == "a message id that begins an earlier one"
                ? ["jason:msg:reply:12345", "jason:msg:reply:123"]
                : ["jason:bounce:wi_01K0SEND000000000000000001/stop", "jason:bounce:wi_01K0SEND000000000000000001"],
            hubspot.Notes.Select(note => Paragraphs(note.Body)[^1]));
        var again = Envelope(await HandAsync(api, second, attempt: 2));
        Assert.Equal("already_written", again["hubspot"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    /// The plugin's configuration as a person writes it in <c>settings.json</c> and the runtime reads it at its start: the
    /// token, and <c>create_contacts</c> as the JSON boolean <c>true</c> or the text <c>"true"</c>, both of which create a
    /// missing contact; the boolean comes back from the settings as the text <c>True</c>. <c>false</c> in either form
    /// creates nothing.
    /// </summary>
    [Theory]
    [InlineData("true", "True", true)]
    [InlineData("\"true\"", "true", true)]
    [InlineData("false", "False", false)]
    [InlineData("\"false\"", "false", false)]
    public async Task The_settings_file_gives_the_token_and_create_contacts_as_a_boolean_or_as_text(string written, string read, bool creates)
    {
        using var hubspot = new FakeHubSpot();
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, hubspot.HostKey, token: null);
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Plugins"]!["Config"] = JsonNode.Parse($$"""{ "hubspot": { "token": "{{Token}}", "create_contacts": {{written}} } }""");
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
            Assert.Contains($"\"create_contacts\":{written}", File.ReadAllText(paths.UserSettingsFile).Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        });

        var loaded = api.Resolve<PluginRegistry>().Snapshot.Find(Id);
        var envelope = Envelope(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.NotNull(loaded);
        Assert.Equal(read, loaded.Config["create_contacts"]);
        Assert.Equal(creates ? "written" : "skipped", envelope["hubspot"]!["outcome"]!.GetValue<string>());
        Assert.Equal(creates ? 1 : 0, hubspot.Contacts.Count);
        Assert.All(hubspot.Requests, request => Assert.Equal($"Bearer {Token}", request.Headers["Authorization"]));
    }

    /// <summary>
    /// A line handed out again - a restart's attempt above 1, a transient retry, or a rewind's new chain at attempt 1 - finds
    /// its marker on the contact's notes and writes nothing, and a note of the contact that is not this fact's does not count.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_line_handed_again_finds_its_note_and_writes_no_second(int attempt)
    {
        using var hubspot = new FakeHubSpot();
        var contactId = hubspot.AddContact(Email);
        hubspot.AddNote(contactId, Moment, "<p>Called Ada about pricing.</p>");
        await using var api = await StartAsync(hubspot);
        var line = Line("reply_classified", await PersonAsync(api));
        Envelope(await HandAsync(api, line));

        var again = Envelope(await HandAsync(api, line, attempt));

        Assert.Equal(2, hubspot.Notes.Count);
        Assert.Equal($$$"""{"hubspot":{"outcome":"already_written","contact":"{{{contactId}}}"}}""", again.ToJsonString());
        Assert.Equal(2, hubspot.Requests.Count(request => request.Path == "/crm/v3/objects/notes/search"));
        Assert.Equal(1, hubspot.Requests.Count(request => request.Path == "/crm/v3/objects/notes"));
    }

    /// <summary>
    /// The check reads every page of the contact's notes near the moment before it decides, 100 notes to a page: the marker
    /// on the third page is found there.
    /// </summary>
    [Fact]
    public async Task The_check_reads_the_next_page_and_finds_the_marker_there()
    {
        using var hubspot = new FakeHubSpot();
        var contactId = hubspot.AddContact(Email);
        for (var i = 0; i < 230; i++)
        {
            hubspot.AddNote(contactId, Moment, $"<p>Note {i}.</p>");
        }

        await using var api = await StartAsync(hubspot);
        var line = Line("reply_classified", await PersonAsync(api));
        hubspot.AddNote(contactId, Moment, $"<p>Written before.</p><p>jason:line:{line["id"]}</p>");

        var envelope = Envelope(await HandAsync(api, line));

        Assert.Equal("already_written", envelope["hubspot"]!["outcome"]!.GetValue<string>());
        var searches = hubspot.Requests.Where(request => request.Path == "/crm/v3/objects/notes/search").ToList();
        Assert.Equal(3, searches.Count);
        Assert.All(searches, search => Assert.Equal(100, search.Json["limit"]!.GetValue<int>()));
        Assert.Equal(["100", "200"], searches.Skip(1).Select(search => search.Json["after"]!.GetValue<string>()));
        Assert.Equal(231, hubspot.Notes.Count);
    }

    /// <summary>
    /// Long notes are read: a contact whose notes near the fact are pasted threads of 25,000 characters each, two and a half
    /// megabytes a page of 100, is read page by page and the fact's note is written. The plugin host counts every answer a run
    /// reads and parses against the package's memory, and at its default of 64 MiB this check ended on its first page
    /// (<c>plugin_memory_exceeded</c>); the package asks for 512 MiB.
    /// </summary>
    [Fact]
    public async Task A_contact_with_long_notes_is_read_and_the_note_is_written()
    {
        using var hubspot = new FakeHubSpot();
        var contactId = hubspot.AddContact(Email);
        var thread = new string('x', 25_000);
        for (var i = 0; i < 230; i++)
        {
            hubspot.AddNote(contactId, Moment, $"<p>Thread {i}: {thread}</p>");
        }

        await using var api = await StartAsync(hubspot);

        var envelope = Envelope(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal("written", envelope["hubspot"]!["outcome"]!.GetValue<string>());
        var searches = hubspot.Requests.Where(request => request.Path == "/crm/v3/objects/notes/search").ToList();
        Assert.Equal(3, searches.Count);
        Assert.All(searches, search => Assert.Equal(100, search.Json["limit"]!.GetValue<int>()));
        Assert.Single(hubspot.Requests, request => request.Path == "/crm/v3/objects/notes");
        Assert.Equal(231, hubspot.Notes.Count);
    }

    /// <summary>
    /// A page of notes past the plugin host's cap on an answer (4 MiB by default) is cut short, so the check cannot read it:
    /// HubSpot takes a note's body of up to 65,536 characters (notes guide), and a page of a hundred notes of 60,000 is over
    /// the cap. The check ends <c>hubspot_answer_unreadable</c>, permanent, on its first page, and nothing is written.
    /// </summary>
    [Fact]
    public async Task A_page_of_notes_past_the_answer_cap_is_unreadable_and_writes_nothing()
    {
        using var hubspot = new FakeHubSpot();
        var contactId = hubspot.AddContact(Email);
        var thread = new string('x', 60_000);
        for (var i = 0; i < 130; i++)
        {
            hubspot.AddNote(contactId, Moment, $"<p>Thread {i}: {thread}</p>");
        }

        await using var api = await StartAsync(hubspot);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "hubspot_answer_unreadable"), (failure.Class, failure.Code));
        var search = Assert.Single(hubspot.Requests, request => request.Path == "/crm/v3/objects/notes/search");
        Assert.Equal(100, search.Json["limit"]!.GetValue<int>());
        Assert.DoesNotContain(hubspot.Requests, request => request.Path == "/crm/v3/objects/notes");
        Assert.Equal(130, hubspot.Notes.Count);
    }

    /// <summary>A send Jason made and the same send read from the account's events are one note: one key for both kinds.</summary>
    [Fact]
    public async Task One_send_seen_by_both_kinds_is_one_note()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot);
        var contact = await PersonAsync(api);

        Envelope(await HandAsync(api, Line("message_sent_observed", contact)));
        var second = Envelope(await HandAsync(api, Line("provider_send_observed", contact)));

        Assert.Single(hubspot.Notes);
        Assert.Equal("already_written", second["hubspot"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    /// An address HubSpot holds no contact for is skipped while create_contacts is absent or anything but true - success, said
    /// in the envelope and on stderr by its reason - and nothing is created. Either answer a batch read may give for a missing
    /// input is read the same.
    /// </summary>
    [Theory]
    [InlineData(null, "ErrorNamingTheInputInContext")]
    [InlineData(null, "ErrorNamingTheInputById")]
    [InlineData(null, "NoResult")]
    [InlineData("false", "ErrorNamingTheInputInContext")]
    [InlineData("yes", "NoResult")]
    public async Task A_contact_missing_in_hubspot_is_skipped_unless_creation_is_on(string? setting, string missing)
    {
        using var hubspot = new FakeHubSpot { Missing = Enum.Parse<FakeHubSpot.MissingAnswer>(missing) };
        await using var api = await StartAsync(hubspot, createContacts: setting);
        var line = Line("message_sent_observed", await PersonAsync(api));

        var result = await HandAsync(api, line);

        Assert.Equal("""{"hubspot":{"outcome":"skipped","reason":"contact_not_in_hubspot"}}""", Envelope(result).ToJsonString());
        Assert.Equal(["/crm/v3/objects/contacts/batch/read"], hubspot.Requests.Select(request => request.Path));
        Assert.Empty(hubspot.Contacts);
        Assert.Empty(hubspot.Notes);
        var stderr = InvocationFiles(api);
        Assert.Contains("contact_not_in_hubspot", stderr, StringComparison.Ordinal);
        Assert.Contains(line["id"]!.GetValue<string>(), stderr, StringComparison.Ordinal);
    }

    /// <summary>
    /// "None" is read exactly: a 207 with no result is an answer that the contact is missing only where one of its errors
    /// names this input with the category <c>OBJECT_NOT_FOUND</c>. One whose errors name another input, or none, or name
    /// this one for another reason (an address refused as invalid, a permission), is not, so nothing is created, even with
    /// creation on, and nothing is written.
    /// </summary>
    [Theory]
    [InlineData("an error naming another input")]
    [InlineData("an error naming no input")]
    [InlineData("no error at all")]
    [InlineData("an error naming the input in its context for another reason")]
    [InlineData("an error naming the input by its id for another reason")]
    [InlineData("an error naming the input with no category")]
    public async Task A_207_that_does_not_say_the_input_was_not_found_is_unreadable_and_creates_nothing(string shape)
    {
        var error = shape switch
        {
            "an error naming another input" => new JsonObject { ["status"] = "error", ["category"] = "OBJECT_NOT_FOUND", ["context"] = new JsonObject { ["ids"] = new JsonArray("someone.else@kavali.example") } },
            "an error naming no input" => new JsonObject { ["status"] = "error", ["category"] = "VALIDATION_ERROR", ["message"] = "Property values were not valid" },
            "an error naming the input in its context for another reason" => new JsonObject { ["status"] = "error", ["category"] = "VALIDATION_ERROR", ["message"] = "Property values were not valid", ["context"] = new JsonObject { ["ids"] = new JsonArray(Email) } },
            "an error naming the input by its id for another reason" => new JsonObject { ["status"] = "error", ["category"] = "MISSING_SCOPES", ["id"] = Email },
            "an error naming the input with no category" => new JsonObject { ["status"] = "error", ["context"] = new JsonObject { ["ids"] = new JsonArray(Email) } },
            _ => null,
        };
        using var hubspot = new FakeHubSpot();
        hubspot.Override = request => request.Path != "/crm/v3/objects/contacts/batch/read" ? null
            : error is null ? new FakeHubSpot.Reply(207, """{"status":"COMPLETE","results":[],"numErrors":0,"errors":[],"startedAt":"2026-12-20T09:00:00.000Z","completedAt":"2026-12-20T09:00:00.000Z"}""")
            : FakeHubSpot.NotFound207(error);
        await using var api = await StartAsync(hubspot, createContacts: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "hubspot_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Equal(["/crm/v3/objects/contacts/batch/read"], hubspot.Requests.Select(request => request.Path));
        Assert.Empty(hubspot.Notes);
    }

    /// <summary>
    /// With create_contacts true (a JSON true arrives as the text True), a missing contact is created with the address and the
    /// names Jason holds, in the body alone, and the note goes on it.
    /// </summary>
    [Theory]
    [InlineData("true", "ErrorNamingTheInputInContext")]
    [InlineData("True", "NoResult")]
    [InlineData("true", "ErrorNamingTheInputById")]
    public async Task A_contact_missing_in_hubspot_is_created_when_creation_is_on(string setting, string missing)
    {
        using var hubspot = new FakeHubSpot { Missing = Enum.Parse<FakeHubSpot.MissingAnswer>(missing) };
        await using var api = await StartAsync(hubspot, createContacts: setting);
        var line = Line("message_sent_observed", await PersonAsync(api));

        var envelope = Envelope(await HandAsync(api, line));

        var created = Assert.Single(hubspot.Contacts);
        Assert.Equal(Email, created.Key);
        var create = Assert.Single(hubspot.Requests, request => request.Path == "/crm/v3/objects/contacts");
        Assert.Equal(
            """{"email":"ada.okafor@kavali.example","firstname":"Ada","lastname":"Okafor","company":"Kavali","jobtitle":"CTO"}""",
            create.Json["properties"]!.ToJsonString());
        Assert.Equal(created.Value, Assert.Single(hubspot.Notes).ContactId);
        Assert.Equal("written", envelope["hubspot"]!["outcome"]!.GetValue<string>());
        Assert.All(hubspot.Requests, request => Assert.DoesNotContain("@", request.Path + request.Query, StringComparison.Ordinal));
        var records = InvocationFiles(api) + RuntimeLogs(api) + envelope.ToJsonString();
        Assert.DoesNotContain(Email, records, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("kavali.example", records, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A contact someone made meanwhile: the create is refused, the address is read again and the contact found is used as
    /// it stands. No request ever updates or deletes, since every one is a POST to a create, a read or a search.
    /// </summary>
    [Fact]
    public async Task A_create_refused_because_the_contact_exists_uses_the_contact_found_and_changes_nothing()
    {
        using var hubspot = new FakeHubSpot();
        var reads = 0;
        string? existing = null;
        hubspot.Override = request =>
        {
            if (request.Path == "/crm/v3/objects/contacts/batch/read" && ++reads == 2)
            {
                existing = hubspot.AddContact(Email);
            }

            return request.Path == "/crm/v3/objects/contacts"
                ? FakeHubSpot.Error(409, "CONFLICT", "Contact already exists.")
                : null;
        };
        await using var api = await StartAsync(hubspot, createContacts: "true");
        var line = Line("message_sent_observed", await PersonAsync(api));

        var envelope = Envelope(await HandAsync(api, line));

        Assert.Equal(existing, Assert.Single(hubspot.Notes).ContactId);
        Assert.Equal("written", envelope["hubspot"]!["outcome"]!.GetValue<string>());
        Assert.Equal(
            ["/crm/v3/objects/contacts/batch/read", "/crm/v3/objects/contacts", "/crm/v3/objects/contacts/batch/read", "/crm/v3/objects/notes/search", "/crm/v3/objects/notes"],
            hubspot.Requests.Select(request => request.Path));
    }

    /// <summary>A refused create whose address is still not found is HubSpot's refusal, and nothing is written.</summary>
    [Fact]
    public async Task A_create_refused_for_an_address_still_not_found_is_refused()
    {
        using var hubspot = new FakeHubSpot
        {
            Override = request => request.Path == "/crm/v3/objects/contacts" ? FakeHubSpot.Error(400, "VALIDATION_ERROR", "Property values were not valid") : null,
        };
        await using var api = await StartAsync(hubspot, createContacts: "true");

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "hubspot_refused"), (failure.Class, failure.Code));
        Assert.Empty(hubspot.Notes);
    }

    /// <summary>An opt-out is never a reason to create a contact: with creation on, a missing one is still skipped.</summary>
    [Fact]
    public async Task An_opt_out_for_an_address_hubspot_does_not_hold_creates_nothing()
    {
        using var hubspot = new FakeHubSpot();
        await using var api = await StartAsync(hubspot, createContacts: "true");

        var envelope = Envelope(await HandAsync(api, Line("suppression_added", contact: null)));

        Assert.Equal("contact_not_in_hubspot", envelope["hubspot"]!["reason"]!.GetValue<string>());
        Assert.Empty(hubspot.Contacts);
        Assert.DoesNotContain(hubspot.Requests, request => request.Path == "/crm/v3/objects/contacts");
    }

    /// <summary>
    /// One kind creates, as in the Pipedrive plugin: with create_contacts on, a send read from the account's events, a bounce
    /// (a hard one included, for an address just proven undeliverable), a reply and a verdict about an address HubSpot does
    /// not hold write nothing and create nobody, skipped by their reason after the one lookup.
    /// </summary>
    [Theory]
    [InlineData("provider_send_observed")]
    [InlineData("message_bounce_observed")]
    [InlineData("inbound_reply_observed")]
    [InlineData("reply_classified")]
    public async Task A_kind_other_than_a_message_sent_for_an_address_hubspot_does_not_hold_creates_nothing(string kind)
    {
        using var hubspot = new FakeHubSpot();
        await using var api = await StartAsync(hubspot, createContacts: "true");

        var envelope = Envelope(await HandAsync(api, Line(kind, await PersonAsync(api))));

        Assert.Equal("""{"hubspot":{"outcome":"skipped","reason":"contact_not_in_hubspot"}}""", envelope.ToJsonString());
        Assert.Equal(["/crm/v3/objects/contacts/batch/read"], hubspot.Requests.Select(request => request.Path));
        Assert.Empty(hubspot.Contacts);
        Assert.Empty(hubspot.Notes);
    }

    /// <summary>
    /// A read of the person from Jason whose answer was lost or late, the door's <c>runtime_answer_lost</c> or
    /// <c>runtime_timeout</c> of the class ambiguous, is handed on as transient under the door's own code, so the
    /// subscription's wait tries the line again: <c>contact.get</c> is a read, safe to repeat. Nothing reaches HubSpot.
    /// </summary>
    [Theory]
    [InlineData("runtime_answer_lost")]
    [InlineData("runtime_timeout")]
    public async Task A_read_of_the_person_whose_answer_did_not_come_is_transient(string code)
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot, doorFails: code);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, code), (failure.Class, failure.Code));
        Assert.DoesNotContain("did not come", failure.Message, StringComparison.Ordinal);
        Assert.Empty(hubspot.Requests);
    }

    /// <summary>Each line that names nobody HubSpot could hold is skipped before any request, by its own reason.</summary>
    [Theory]
    [InlineData("no contact on the line", "no_contact_on_line")]
    [InlineData("a contact Jason does not hold", "contact_not_in_jason")]
    [InlineData("a contact with no email", "no_email")]
    [InlineData("an opt-out of a phone number", "channel_not_email")]
    public async Task A_line_with_no_address_to_find_is_skipped_by_its_reason(string shape, string reason)
    {
        using var hubspot = new FakeHubSpot();
        await using var api = await StartAsync(hubspot, createContacts: "true");
        var line = shape switch
        {
            "no contact on the line" => Line("message_sent_observed", contact: null),
            "a contact Jason does not hold" => Line("message_sent_observed", "cnt_01K0NOBODY000000000000001"),
            "a contact with no email" => Line("message_sent_observed", await PersonAsync(api, email: null)),
            _ => Line("suppression_added", null, edit: line => line["new"] = new JsonObject { ["channel"] = "phone", ["value"] = "+13125550118" }),
        };

        var envelope = Envelope(await HandAsync(api, line));

        Assert.Equal($$$"""{"hubspot":{"outcome":"skipped","reason":"{{{reason}}}"}}""", envelope.ToJsonString());
        Assert.Empty(hubspot.Requests);
    }

    /// <summary>
    /// Each answer HubSpot may give ends in its class and code, at the first request and at the note's: 401 the token, 403
    /// the scopes (named), 429 by its policy (both transient), 5xx and a timeout transient, any other refusal permanent.
    /// HubSpot's own text reaches no record.
    /// </summary>
    [Theory]
    [InlineData("/crm/v3/objects/contacts/batch/read", 401, null, "permanent", "hubspot_unauthorized")]
    [InlineData("/crm/v3/objects/contacts/batch/read", 403, null, "permanent", "hubspot_forbidden")]
    [InlineData("/crm/v3/objects/notes", 403, null, "permanent", "hubspot_forbidden")]
    [InlineData("/crm/v3/objects/contacts/batch/read", 429, "DAILY", "transient", "hubspot_daily_limit")]
    [InlineData("/crm/v3/objects/notes/search", 429, "TEN_SECONDLY_ROLLING", "transient", "hubspot_rate_limited")]
    [InlineData("/crm/v3/objects/notes", 429, "DAILY", "transient", "hubspot_daily_limit")]
    [InlineData("/crm/v3/objects/contacts/batch/read", 500, null, "transient", "hubspot_unavailable")]
    [InlineData("/crm/v3/objects/notes", 503, null, "transient", "hubspot_unavailable")]
    [InlineData("/crm/v3/objects/notes/search", 408, null, "transient", "hubspot_unavailable")]
    [InlineData("/crm/v3/objects/notes/search", 400, null, "permanent", "hubspot_refused")]
    [InlineData("/crm/v3/objects/contacts/batch/read", 404, null, "permanent", "hubspot_refused")]
    public async Task Each_answer_of_hubspot_ends_in_its_class_and_code(string path, int status, string? policy, string failureClass, string code)
    {
        const string Words = "hubspot words that stay with hubspot";
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        hubspot.Override = request => request.Path != path ? null
            : policy is not null ? FakeHubSpot.RateLimited(policy)
            : FakeHubSpot.Error(status, status == 403 ? "MISSING_SCOPES" : "ERROR", Words);
        await using var api = await StartAsync(hubspot);

        var result = await HandAsync(api, Line("reply_classified", await PersonAsync(api)));

        var failure = Failure(result);
        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Empty(hubspot.Notes);
        Assert.DoesNotContain(Words, InvocationFiles(api) + failure.Message, StringComparison.Ordinal);
        if (status == 403)
        {
            Assert.Contains("crm.objects.contacts.write", failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A note whose answer never came back is transient, not ambiguous: the retry reads the contact's notes first, finds the
    /// note that landed, and writes no second.
    /// </summary>
    [Fact]
    public async Task A_note_whose_answer_was_lost_is_transient_and_the_retry_writes_no_second()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        hubspot.Override = request => request.Path == "/crm/v3/objects/notes" ? FakeHubSpot.Reply.Lost : null;
        await using var api = await StartAsync(hubspot);
        var line = Line("message_bounce_observed", await PersonAsync(api), edit: line => line["key"] = "wi_01K0SEND000000000000000001/stop");

        var lost = Failure(await HandAsync(api, line));
        hubspot.Override = null;
        var retried = Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal((FailureClass.Transient, "hubspot_unavailable"), (lost.Class, lost.Code));
        Assert.Equal("already_written", retried["hubspot"]!["outcome"]!.GetValue<string>());
        var note = Assert.Single(hubspot.Notes);
        Assert.Equal("Jason stopped writing to this address.", Paragraphs(note.Body)[1]);
        Assert.Equal("jason:bounce:wi_01K0SEND000000000000000001/stop", Paragraphs(note.Body)[^1]);
    }

    /// <summary>
    /// A note is written only when the answer is HubSpot's documented create answer, a JSON object with an id
    /// (https://developers.hubspot.com/docs/api/crm/notes, "Create a note", 201). Any other 2xx - a proxy's page, an empty
    /// body, an object with no id - ends unreadable, and transient only because the retry reads the contact's notes first: it finds the note if one landed
    /// and writes it if none did, so it never writes a second.
    /// </summary>
    [Theory]
    [InlineData(200, "<html><body>Sign in to continue</body></html>")]
    [InlineData(201, "")]
    [InlineData(200, """{"properties":{"hs_note_body":"<p>x</p>"}}""")]
    [InlineData(201, """{"id":null}""")]
    [InlineData(201, """["12345"]""")]
    public async Task A_2xx_answer_to_the_note_that_is_not_a_created_note_is_unreadable_and_retried_because_the_retry_reads_the_notes_first(int status, string body)
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        hubspot.Override = request => request.Path == "/crm/v3/objects/notes" ? new FakeHubSpot.Reply(status, body) : null;
        await using var api = await StartAsync(hubspot);
        var line = Line("reply_classified", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        hubspot.Override = null;
        var retried = Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal((FailureClass.Transient, "hubspot_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Equal("written", retried["hubspot"]!["outcome"]!.GetValue<string>());
        Assert.Single(hubspot.Notes);
    }

    /// <summary>A HubSpot that does not answer at all is transient.</summary>
    [Fact]
    public async Task A_hubspot_that_does_not_answer_is_transient()
    {
        var host = $"127.0.0.1:{Notifications.LoopbackNtfy.FreePort()}";
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host));

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "hubspot_unavailable"), (failure.Class, failure.Code));
    }

    /// <summary>No token in the settings and none in the environment is permanent, and nothing is sent.</summary>
    [Fact]
    public async Task No_token_is_permanent_and_nothing_is_sent()
    {
        using var hubspot = new FakeHubSpot();
        await using var api = await StartAsync(hubspot, token: null);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "hubspot_token_missing"), (failure.Class, failure.Code));
        Assert.Empty(hubspot.Requests);
    }

    /// <summary>The environment's token stands in where the settings say nothing, as a bearer header, and is found nowhere else.</summary>
    [Fact]
    public async Task The_environments_token_travels_as_a_bearer_header_and_is_found_in_no_record()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        Environment.SetEnvironmentVariable(TokenVariable, Token);
        try
        {
            await using var api = await StartAsync(hubspot, token: null);

            var result = await HandAsync(api, Line("reply_classified", await PersonAsync(api)));

            Envelope(result);
            Assert.All(hubspot.Requests, request => Assert.Equal($"Bearer {Token}", request.Headers["Authorization"]));
            Assert.DoesNotContain(Token, InvocationFiles(api) + result.Outcome + result.Provenance + RuntimeLogs(api), StringComparison.Ordinal);
            Assert.DoesNotContain(hubspot.Requests, request => request.Body.Contains(Token, StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, null);
        }
    }

    /// <summary>
    /// Every value a note's body carries is escaped: a campaign's name and a contact's name with markup, quotes and an
    /// ampersand reach HubSpot as text, never as markup.
    /// </summary>
    [Fact]
    public async Task Every_value_in_a_note_is_escaped()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot);
        var line = Line(
            "inbound_reply_observed",
            await PersonAsync(api),
            campaignName: "<b>Q1</b> & \"friends\" 'east'",
            contactName: "<img src=x onerror=alert(1)> O'Neil & Co");

        Envelope(await HandAsync(api, line));

        var body = Assert.Single(hubspot.Notes).Body;
        Assert.Equal(
            "&lt;img src=x onerror=alert(1)&gt; O&#39;Neil &amp; Co wrote back by email in &lt;b&gt;Q1&lt;/b&gt; &amp; &quot;friends&quot; &#39;east&#39;.",
            Paragraphs(body)[0]);
        Assert.DoesNotContain("<img", body, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", body, StringComparison.Ordinal);
        Assert.Equal(["<p>", "</p>"], Regex.Matches(body, "</?[a-z]+>").Select(match => match.Value).Distinct());
    }

    /// <summary>
    /// The marker is ids and the journal key alone: no address and no name, even where the provider's identifier for a
    /// message is shaped like an address, and nothing in it that HTML gives a meaning.
    /// </summary>
    [Fact]
    public async Task The_marker_carries_identifiers_and_the_key_only()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot);
        var line = Line("message_sent_observed", await PersonAsync(api), edit: line => line["new"]!["message_id"] = "<CAF+x7@mail.kavali.example>");

        Envelope(await HandAsync(api, line));

        var marker = Paragraphs(Assert.Single(hubspot.Notes).Body)[^1];
        Assert.Equal("jason:msg:reply:%3CCAF%2Bx7%40mail.kavali.example%3E", marker);
        Assert.Matches("^jason:[A-Za-z0-9._:/%-]+$", marker);
        Assert.DoesNotContain("@", marker, StringComparison.Ordinal);
        Assert.DoesNotContain("Okafor", marker, StringComparison.Ordinal);
        Assert.DoesNotContain("Ada", marker, StringComparison.Ordinal);
    }

    /// <summary>
    /// Through the real subscription runner, a verdict recorded through the API is written as a note; the run records the
    /// envelope. A rewind hands the line again in a new chain, at attempt 1, and it writes nothing more. The address the note
    /// is about travels in the lookup's body alone, and a verdict creates no contact even with creating on: the address is in
    /// no path or query, no line of the invocation's stderr, no record of the run, no envelope, no runtime log. (A contact
    /// created on the way, for a message sent, is held to the same in the test of creating.)
    /// </summary>
    [Fact]
    public async Task Through_the_runner_a_verdict_is_written_once_a_rewind_writes_nothing_more_and_no_address_is_anywhere_but_a_body()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        await using var api = await StartAsync(hubspot, createContacts: "true");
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
        Assert.Equal("written", first.Envelope!["hubspot"]!["outcome"]!.GetValue<string>());
        Assert.Equal(SubscriptionRunStatus.Succeeded, second.Status);
        Assert.Equal("already_written", second.Envelope!["hubspot"]!["outcome"]!.GetValue<string>());
        var note = Assert.Single(hubspot.Notes);
        Assert.Contains($"jason:line:{verdict.Id}", note.Body, StringComparison.Ordinal);
        Assert.Contains("A verdict recorded by a person on a reply in Spring outreach: interested", note.Body, StringComparison.Ordinal);
        Assert.Contains("confidence 90%, to do: act on it.", note.Body, StringComparison.Ordinal);

        Assert.All(hubspot.Requests, request => Assert.DoesNotContain("@", request.Path + request.Query, StringComparison.Ordinal));
        Assert.Equal(
            ["/crm/v3/objects/contacts/batch/read"],
            hubspot.Requests.Where(request => request.Body.Contains(Email, StringComparison.Ordinal)).Select(request => request.Path).Distinct().Order(StringComparer.Ordinal));
        var records = InvocationFiles(api) + RuntimeLogs(api) + first.Handlers.ToJsonString() + second.Handlers.ToJsonString() + first.Envelope.ToJsonString() + second.Envelope.ToJsonString();
        Assert.Contains("\"http\"", InvocationFiles(api), StringComparison.Ordinal);
        Assert.DoesNotContain(Email, records, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("kavali.example", records, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<SubscriptionRun> TakeAsync(RuntimeApiFixture api, string kind)
    {
        await api.Resolve<SubscriptionRunner>().RunNextAsync(kind, Ct);
        using var scope = api.Runtime.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return await db.SubscriptionRuns.AsNoTracking().OrderBy(run => run.Id).LastAsync(Ct);
    }

    /// <summary>
    /// The shipped package loads as a subscriber of the six kinds that asks for HubSpot's one host, its token's variable and
    /// the read family, and nothing else: no other host, no host a person may add, no program, no file; with two minutes a run
    /// and 512 MiB of memory, for the long notes a check may read.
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
        Assert.Equal(["api.hubapi.com"], plugin.Manifest.Capabilities.Http!.Hosts);
        Assert.False(plugin.Manifest.Capabilities.Http.AnyGrantedHost);
        Assert.Equal([TokenVariable], plugin.Manifest.Capabilities.Env!.Variables);
        Assert.Equal([OperationFamilies.Read], plugin.Manifest.Capabilities.Api!.Families);
        Assert.Null(plugin.Manifest.Capabilities.Exec);
        Assert.Null(plugin.Manifest.Capabilities.Files);
        Assert.Equal(Kinds, plugin.Manifest.Subscriptions);
        Assert.Equal((120000, 512), (plugin.Manifest.Limits.TimeoutMs, plugin.Manifest.Limits.MemoryMb));
    }

    /// <summary>The package's code calls HubSpot by POST alone and Jason by contact.get alone.</summary>
    [Fact]
    public void The_package_calls_hubspot_by_post_alone_and_jason_by_contact_get_alone()
    {
        var code = File.ReadAllText(Path.Combine(Shipped, "main.js"));

        Assert.Equal(["POST"], Regex.Matches(code, "method: \"([A-Z]+)\"").Select(match => match.Groups[1].Value).Distinct());
        Assert.Equal(["contact.get"], Regex.Matches(code, "host\\.call\\(\"([a-z_.]+)\"").Select(match => match.Groups[1].Value).Distinct());
        Assert.Single(Regex.Matches(code, "host\\.http\\("));
        Assert.Contains("const API = \"https://api.hubapi.com/crm/v3\";", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// The most calls one line can take - the lookup, the create, the lookup again, every page of the check and the note -
    /// each at its own timeout fit within the invocation's limit, so the plugin's own failure, not the runtime's kill, ends a
    /// line HubSpot is slow on.
    /// </summary>
    [Fact]
    public void The_most_calls_one_line_takes_fit_within_the_invocations_limit()
    {
        var code = File.ReadAllText(Path.Combine(Shipped, "main.js"));
        var manifest = File.ReadAllText(Path.Combine(Shipped, "plugin.yaml"));

        var perCall = int.Parse(Assert.Single(Regex.Matches(code, "timeout_ms: ([0-9]+)")).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var pages = int.Parse(Regex.Match(code, "const PAGES = ([0-9]+);").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var limit = int.Parse(Regex.Match(manifest, "\n  timeout_ms: ([0-9]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(5, pages);
        Assert.True((3 + pages + 1) * perCall <= limit, $"{3 + pages + 1} calls of {perCall} ms exceed the limit of {limit} ms");
    }


    /// <summary>
    /// The package's README says first what a real HubSpot account has proven, installs it from the release
    /// by <c>jason plugin install hubspot</c>, says when a message Jason sent gets its note, names every failure code and
    /// every skip reason <c>main.js</c> can give, and keeps the list of what is not yet proven against a real account, each
    /// item with its step.
    /// </summary>
    [Fact]
    public void The_readme_says_what_is_proven_installs_from_the_release_and_names_every_code_and_reason()
    {
        var readme = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "README.md")).ReplaceLineEndings("\n");
        var code = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "main.js"));

        var opening = readme[..readme.IndexOf("\n## ", StringComparison.Ordinal)];
        Assert.Contains("**Proven against a real HubSpot account for its main path: notes written to real contacts.**", opening, StringComparison.Ordinal);
        Assert.Contains("jason plugin install hubspot", readme, StringComparison.Ordinal);
        var flat = Regex.Replace(readme, "\\s+", " ");
        Assert.Contains("for each message Jason sent, once a read of its status finds it sent", flat, StringComparison.Ordinal);
        Assert.Contains("A message sent straight away gets no note until somebody asks Jason to check it; one scheduled for a set time is checked about 15 minutes after that time", flat, StringComparison.Ordinal);
        Assert.Contains("Jason makes that read by itself for a send the provider took for a named later moment", flat, StringComparison.Ordinal);
        Assert.Contains("`Dispatcher:DeferredReadGraceSeconds` after that moment (900 seconds unless set)", flat, StringComparison.Ordinal);
        Assert.Contains("--kind provider_op --operation message.status --input '{\"send\":\"<wi_id of the send>\"}'", flat, StringComparison.Ordinal);
        Assert.Contains("{\"context\":{\"input\":{\"send\":\"<wi_id of the send>\"}}}", flat, StringComparison.Ordinal);
        Assert.Contains("An answer in a thread (`conversation.reply`) has no such read, so it is never noted as a message Jason sent.", flat, StringComparison.Ordinal);
        Assert.DoesNotContain("it gets no note.", flat, StringComparison.Ordinal);
        Assert.Contains("a note may say the contact wrote back when the thread moved by Jason's own answer", flat, StringComparison.Ordinal);
        Assert.Contains("Only a send whose status was read and found sent has a line to rewind", flat, StringComparison.Ordinal);
        var codes = Regex.Matches(code, "code: \"(hubspot_[a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        var reasons = Regex.Matches(code, "skip(?:ped\\(input, |: )\"([a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        Assert.Equal(9, codes.Count);
        Assert.Equal(5, reasons.Count);
        Assert.All(codes.Concat(reasons), word => Assert.Contains($"`{word}`", readme, StringComparison.Ordinal));
        var unproven = readme[readme.IndexOf("\n## Not yet proven against a real HubSpot account\n", StringComparison.Ordinal)..];
        var items = Regex.Matches(unproven, "\n[0-9]+\\. \\*\\*").Count;
        Assert.True(items >= 10, unproven);
        Assert.Equal(items, Regex.Matches(unproven, "Step: ").Count);
    }


    private const string DigestList = "plugins/hubspot.digests";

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
