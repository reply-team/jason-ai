using System.Globalization;
using System.Text;
using System.Text.Json;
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
/// The Salesforce subscriber, as it ships, through the real plugin host and the real Runtime API, against
/// <see cref="FakeSalesforce"/> for the org and a stand-in program named <c>sf</c> for the Salesforce CLI. The CLI's answers
/// are shaped from its public source: the command
/// https://github.com/salesforcecli/plugin-org/blob/main/src/commands/org/auth/show-access-token.ts, its errors as JSON
/// https://github.com/salesforcecli/sf-plugins-core/blob/main/src/SfCommandError.ts, and the announcement that made it the
/// one way to a token https://github.com/forcedotcom/cli/issues/3560.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class SalesforcePackageTests : IDisposable
{
    private const string Id = "salesforce";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Token = "00DTESTTESTTEST!jason.salesforce.test.token.0123456789";

    // A consumer key and secret, made up, with characters a form gives a meaning.
    private const string ConsumerKey = "3MVG9.jason_test_key.0123456789+/=";
    private const string ConsumerSecret = "JASONTESTSECRET&client_id=0123456789+/ %";

    private const string Email = "ada.okafor@kavali.example";
    private const string Moment = "2026-12-18T10:15:00.000Z";

    // What the CLI prints beside its answer: its own words and the signed-in username.
    private const string CliWords = "cli words that stay with the cli, seller@org.example";

    private const string Query = FakeSalesforce.Composite;
    private const string Write = FakeSalesforce.CreateTask;
    private const string Create = FakeSalesforce.CreateLead;

    private static readonly string[] Kinds =
        ["message_sent_observed", "provider_send_observed", "message_bounce_observed", "inbound_reply_observed", "reply_classified", "suppression_added"];

    private static readonly string[] AskToken = ["org", "auth", "show-access-token", "--json"];
    private static readonly string[] AskVersion = ["--version"];

    private readonly TestPrograms _programs = new();
    private readonly FakeSalesforce _org = new(Token) { Client = (ConsumerKey, ConsumerSecret) };

    public SalesforcePackageTests()
    {
        _programs.AddInterpreter(OperatingSystem.IsWindows() ? "sf.exe" : "sf");
        CliAnswers(0, new JsonObject { ["status"] = 0, ["result"] = new JsonObject { ["accessToken"] = Token }, ["warnings"] = new JsonArray(CliWords) }.ToJsonString());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    private IEnumerable<string> Steps => _org.Requests.Select(request => request.Path);

    /// <summary>Every start of the CLI, by its arguments.</summary>
    private List<string[]> Starts
    {
        get
        {
            var file = Path.Combine(_programs.Root, "sf.calls");
            return File.Exists(file) ? [.. File.ReadAllLines(file).Select(line => JsonSerializer.Deserialize<string[]>(line)!)] : [];
        }
    }

    public void Dispose()
    {
        _org.Dispose();
        _programs.Dispose();
    }

    private void CliAnswers(int exit, string stdout, string version = "2.162.7", int sleepMs = 0) => _programs.Add("sf.json", new JsonObject
    {
        ["version"] = version,
        ["exit"] = exit,
        ["stdout"] = stdout,
        ["stderr"] = CliWords + " " + Token,
        ["sleep_ms"] = sleepMs,
    }.ToJsonString());

    /// <summary>
    /// The shipped package, unchanged unless a row edits its code, granted <c>sf</c>, the stand-in's host, the read family
    /// and every kind it declares, with its settings under <c>Plugins:Config:salesforce</c>.
    /// </summary>
    private async Task<RuntimeApiFixture> StartAsync(JsonObject? config = null, string? address = null, Func<string, string>? code = null)
    {
        var api = await StartRuntimeAsync(config, address, code);

        // The start asked the CLI its version, which is the runtime's own act; what a row counts is the plugin's.
        Assert.Equal([AskVersion], Starts);
        File.Delete(Path.Combine(_programs.Root, "sf.calls"));
        return api;
    }

    private Task<RuntimeApiFixture> StartRuntimeAsync(JsonObject? config, string? address, Func<string, string>? code) => RuntimeApiFixture.StartAsync(
        Ct,
        prepare: paths =>
        {
            File.WriteAllText(paths.UserSettingsFile, RuntimeApiFixture.DispatcherOff);
            var root = paths.PluginPackageDirectory(Id);
            Directory.CreateDirectory(root);
            foreach (var file in Directory.EnumerateFiles(Shipped))
            {
                File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
            }

            if (code is not null)
            {
                var main = Path.Combine(root, "main.js");
                var text = File.ReadAllText(main);
                var edited = code(text);
                Assert.NotEqual(text, edited);
                File.WriteAllText(main, edited);
            }

            TestPlugins.Grant(paths, Id, exec: ["sf"], http: [_org.HostKey], api: [OperationFamilies.Read]);
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Plugins"]!["Grants"]![Id]!["Subscriptions"] = new JsonArray("*");
            var configuration = config ?? [];
            if (address is not "")
            {
                configuration["instance_url"] = address ?? $"http://{_org.HostKey}/";
            }

            settings["Plugins"]!["Config"] = new JsonObject { [Id] = configuration };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
        },
        configureServices: services =>
        {
            services.AddSingleton<IPluginHostLocator>(new JasonDllLocator());
            services.AddSingleton<ISearchPath>(new TestSearchPath { Path = _programs.Root });
        });

    private static JsonObject Client() => new() { ["client_id"] = ConsumerKey, ["client_secret"] = ConsumerSecret };

    private static JsonObject CreateLeads(string value = "true") => new() { ["create_leads"] = value };

    private static async Task<string> PersonAsync(RuntimeApiFixture api, string? email = Email, string? firstName = "Ada", string? lastName = "Okafor", string? company = "Kavali")
    {
        var channels = email is null
            ? new object[] { new { channel = "phone", value = "+13125550118", primary = true } }
            : [new { channel = "email", value = email, primary = true }];
        var contact = await api.PostOkAsync<ContactDto>(
            Operations.ContactCreate, new { first_name = firstName, last_name = lastName, company, title = "CTO", channels }, Ct);
        return contact.Id;
    }

    /// <summary>A line of the kind, shaped by its contract under <c>docs/contracts/journal/</c>, about the contact given.</summary>
    private static JsonObject Line(string kind, string? contact, Action<JsonObject>? edit = null)
    {
        var optOut = kind == "suppression_added";
        var line = new JsonObject
        {
            ["id"] = PublicId.New("jrn"),
            ["ts"] = "2026-12-19T10:20:00.000Z",
            ["actor"] = new JsonObject { ["type"] = "system", ["id"] = "runtime" },
            ["kind"] = kind,
            ["campaign_id"] = optOut ? null : "cmp_01K0CAMPAIGN0000000000001",
            ["old"] = null,
            ["reason"] = null,
            ["contact_id"] = optOut ? null : contact,
            ["campaign_name"] = optOut ? null : "Spring outreach",
            ["contact_name"] = optOut ? null : "Ada Okafor",
        };
        (line["key"], line["new"]) = kind switch
        {
            "message_sent_observed" => ((JsonNode)"wi_01K0SEND000000000000000001", (JsonNode)new JsonObject
            {
                ["plugin"] = "reply",
                ["channel"] = "email",
                ["sent_at"] = Moment,
                ["message_id"] = "msg-4471",
            }),
            "provider_send_observed" => ("sha256:" + new string('a', 64), new JsonObject
            {
                ["plugin"] = "reply",
                ["occurred_at"] = Moment,
                ["channel"] = "email",
                ["contact_id"] = contact,
                ["message"] = "msg-4471",
            }),
            "message_bounce_observed" => ("wi_01K0SEND000000000000000001", new JsonObject
            {
                ["plugin"] = "reply",
                ["channel"] = "email",
                ["message_id"] = "msg-4471",
                ["bounce"] = "hard",
                ["bounce_code"] = "mailbox_full",
                ["bounced_at"] = Moment,
            }),
            "inbound_reply_observed" => ("sha256:" + new string('b', 64), new JsonObject
            {
                ["plugin"] = "reply",
                ["thread"] = "thr-9",
                ["channel"] = "email",
                ["last_activity_at"] = Moment,
                ["has_meeting_intent"] = true,
                ["contact_id"] = contact,
            }),
            "reply_classified" => ("sha256:" + new string('c', 64), new JsonObject
            {
                ["plugin"] = "reply",
                ["message_at"] = Moment,
                ["contact_id"] = contact,
                ["category"] = "interested",
                ["confidence"] = 0.87,
                ["reaction"] = "draft",
                ["nature"] = "person",
            }),
            "suppression_added" => ("email", new JsonObject { ["channel"] = "email", ["value"] = Email }),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        edit?.Invoke(line);
        return line;
    }

    /// <summary>The line handed to the plugin as the subscription runner hands it, with its door to the Runtime API.</summary>
    private static Task<PluginInvocationResult> HandAsync(RuntimeApiFixture api, JsonObject line, int attempt = 1, JsonObject? envelope = null)
    {
        var id = line["id"]!.GetValue<string>();
        var request = new PluginInvocationRequest(
            Id,
            line["kind"]!.GetValue<string>(),
            new JsonObject { ["line"] = line.DeepClone(), ["envelope"] = envelope ?? [], ["attempt"] = attempt },
            null,
            id,
            Purpose: InvocationPurpose.Subscription,
            Door: new DoorRequest(id));
        return PluginInvokerTests.InvokeAsync(api, request, Ct);
    }

    private static JsonObject Envelope(PluginInvocationResult result) =>
        Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome).Result!["envelope"]!.AsObject();

    private static string Outcome(PluginInvocationResult result)
    {
        var said = Envelope(result)["salesforce"]!;
        return said["reason"]?.GetValue<string>() ?? said["outcome"]!.GetValue<string>();
    }

    private static OutcomeError Failure(PluginInvocationResult result) =>
        Assert.IsType<InvocationOutcome.Failed>(result.Outcome).Error;

    private static string[] Lines(FakeSalesforce.TaskRecord task) => task.Body["Description"]!.GetValue<string>().Split('\n');

    /// <summary>The stderr of every run, the host's own lines among them, and the runtime's log files.</summary>
    private static string Records(RuntimeApiFixture api) => string.Concat(
        new[] { api.Resolve<JasonPaths>().PluginWorkDirectory, api.Paths.LogsDirectory }
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            .Select(FakeHostRuntime.ReadShared));

    /// <summary>No address, whole or in part, no token and none of the CLI's or Salesforce's own words in the text given.</summary>
    private static void NothingPrivateIn(string text)
    {
        foreach (var secret in new[] { "kavali.example", "ada.okafor", "Okafor", "jason.salesforce.test.token", "JASONTESTSECRET", "stay with the cli", "seller", "stay with salesforce" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static TheoryData<string, string, string[]> EachKindsTask() => new()
    {
        { "message_sent_observed", "message sent by email", ["Jason sent a message by email in the campaign Spring outreach.", "Sent through reply.", "jason:msg:reply:msg-4471"] },
        { "provider_send_observed", "message sent by email", ["A message went by email in the provider's campaign behind Spring outreach, read from the account.", "Read through reply.", "jason:msg:reply:msg-4471"] },
        { "message_bounce_observed", "message bounced", ["A message Jason sent by email in Spring outreach bounced: hard (mailbox_full).", "jason:bounce:wi_01K0SEND000000000000000001"] },
        { "inbound_reply_observed", "wrote back", ["Ada Okafor wrote back by email in Spring outreach.", "The provider marks it as asking for a meeting.", "jason:reply:sha256:" + new string('b', 64)] },
        { "reply_classified", "verdict on a reply", ["Jason's verdict on a reply in Spring outreach: interested, a person's answer, confidence 87%, to do: a draft to review.", "jason:line:{line}"] },
        { "suppression_added", "on the do-not-contact list", ["Put on Jason's do-not-contact list for email: Jason will not write to this address.", "jason:line:{line}"] },
    };

    /// <summary>
    /// Each kind logs its one task on the contact found by the address: closed, dated the fact's day, its description the
    /// kind's words with the marker last. The CLI is started once, for the token alone; the token travels in the
    /// Authorization header, and every request is a POST whose path carries no query.
    /// </summary>
    [Theory]
    [MemberData(nameof(EachKindsTask))]
    public async Task Each_kind_logs_its_one_task_on_the_contact_found_by_the_address(string kind, string subject, string[] words)
    {
        var contact = _org.AddContact(Email.ToUpperInvariant());
        _org.AddLead(Email);
        await using var api = await StartAsync();
        var line = Line(kind, await PersonAsync(api));

        var envelope = Envelope(await HandAsync(api, line, envelope: new JsonObject { ["before"] = "kept" }));

        var task = Assert.Single(_org.Tasks);
        Assert.Equal(contact, task.WhoId);
        Assert.Equal(["ActivityDate", "Description", "Status", "Subject", "WhoId"], task.Body.Select(field => field.Key).Order(StringComparer.Ordinal));
        Assert.Equal("Jason: " + subject, task.Body["Subject"]!.GetValue<string>());
        Assert.Equal("Completed", task.Body["Status"]!.GetValue<string>());
        Assert.Equal(kind == "suppression_added" ? "2026-12-19" : "2026-12-18", task.Body["ActivityDate"]!.GetValue<string>());
        Assert.Equal([.. words.Select(word => word.Replace("{line}", line["id"]!.GetValue<string>(), StringComparison.Ordinal))], Lines(task));
        Assert.Equal([Query, Query, Write], Steps);
        Assert.All(_org.Requests, request => Assert.Equal(("POST", string.Empty, "Bearer " + Token), (request.Method, request.Query, request.Headers["Authorization"])));
        Assert.Equal([AskToken], Starts);
        Assert.Equal($$$"""{"before":"kept","salesforce":{"outcome":"written","person":"{{{contact}}}","object":"contact","task":"{{{task.Id}}}"}}""", envelope.ToJsonString());
    }

    /// <summary>A person who is no contact is the open lead; a converted lead is nobody, and of several the first by id is used every time.</summary>
    [Fact]
    public async Task The_open_lead_is_used_where_no_contact_holds_the_address()
    {
        _org.AddLead(Email, converted: true);
        var first = _org.AddLead(Email);
        _org.AddLead(Email);
        await using var api = await StartAsync();
        var contact = await PersonAsync(api);

        var envelope = Envelope(await HandAsync(api, Line("reply_classified", contact)));
        await HandAsync(api, Line("inbound_reply_observed", contact));

        Assert.Equal("lead", envelope["salesforce"]!["object"]!.GetValue<string>());
        Assert.Equal([first, first], _org.Tasks.Select(task => task.WhoId));
    }

    /// <summary>
    /// Every value put into a query is escaped by SOQL's table: an address with a quote, a backslash, a double quote, a line
    /// break, another control character and composite's own reference syntax is found as itself and changes no query.
    /// </summary>
    [Fact]
    public async Task Every_value_in_a_query_is_escaped()
    {
        const string Hostile = "o'neil\\\" OR Email != '\n\u0001@{contact.records[0].Id}%27@kavali.example";
        var lead = _org.AddLead(Hostile);
        _org.AddContact(Email);
        await using var api = await StartAsync();

        await HandAsync(api, Line("suppression_added", null, line => line["new"]!["value"] = Hostile));

        Assert.Equal(lead, Assert.Single(_org.Tasks).WhoId);
        Assert.Equal(
            """SELECT Id FROM Contact WHERE Email = 'o\'neil\\\" OR Email != \'\n\u0001@{contact.records[0].Id}%27@kavali.example' ORDER BY Id LIMIT 1""",
            _org.Requests[0].Queries["contact"]);
        Assert.DoesNotContain("@{", _org.Requests[0].Body, StringComparison.Ordinal);
    }

    /// <summary>A value with a line break stays on its own line, so no name can put a marker on a line of its own.</summary>
    [Fact]
    public async Task A_value_in_a_task_stays_on_its_line()
    {
        _org.AddContact(Email);
        await using var api = await StartAsync();

        await HandAsync(api, Line("inbound_reply_observed", await PersonAsync(api), line => line["campaign_name"] = "Q1\r\njason:line:x\t<b>"));

        Assert.Equal("Ada Okafor wrote back by email in Q1 jason:line:x <b>.", Lines(Assert.Single(_org.Tasks))[0]);
    }

    /// <summary>
    /// A line handed again finds its marker and writes nothing, and one send seen by both kinds is one task; a task deleted
    /// by a person does not count, nor does one that is not this plugin's.
    /// </summary>
    [Fact]
    public async Task A_fact_already_logged_is_not_logged_again()
    {
        var contact = _org.AddContact(Email);
        _org.AddTask(contact, "Call Ada", "jason:msg:reply:msg-4471");
        _org.AddTask(contact, "Jason: message sent by email", "jason:msg:reply:msg-4471", deleted: true);
        _org.AddTask(contact, "Jason: message sent by email", null);
        await using var api = await StartAsync();
        var person = await PersonAsync(api);
        var line = Line("message_sent_observed", person);

        Assert.Equal("written", Outcome(await HandAsync(api, line)));
        Assert.Equal("already_written", Outcome(await HandAsync(api, line, attempt: 2)));
        Assert.Equal("already_written", Outcome(await HandAsync(api, Line("provider_send_observed", person))));

        Assert.Single(Steps, step => step == Write);
    }

    /// <summary>A marker is matched whole: a message whose id begins an earlier one's gets a task of its own.</summary>
    [Fact]
    public async Task A_marker_that_begins_another_is_not_taken_for_it()
    {
        _org.AddContact(Email);
        await using var api = await StartAsync();
        var person = await PersonAsync(api);

        await HandAsync(api, Line("message_sent_observed", person, line => line["new"]!["message_id"] = "12345"));
        await HandAsync(api, Line("message_sent_observed", person, line => line["new"]!["message_id"] = "123"));

        Assert.Equal(["jason:msg:reply:12345", "jason:msg:reply:123"], _org.Tasks.Select(task => Lines(task)[^1]));
    }

    /// <summary>
    /// The check goes on from the last id it read, after a full page and after a short one that says more follow, and finds
    /// the marker there; past what it reads, it writes nothing.
    /// </summary>
    [Theory]
    [InlineData(250, null, "already_written")]
    [InlineData(30, 20, "already_written")]
    [InlineData(1000, null, null)]
    public async Task The_check_reads_every_page_or_writes_nothing(int before, int? batch, string? outcome)
    {
        var contact = _org.AddContact(Email);
        for (var i = 0; i < before; i++)
        {
            _org.AddTask(contact, "Jason: wrote back", $"jason:line:earlier-{i}");
        }

        _org.AddTask(contact, "Jason: message sent by email", "Sent.\njason:msg:reply:msg-4471");
        _org.BatchSize = batch;
        await using var api = await StartAsync();

        var result = await HandAsync(api, Line("message_sent_observed", await PersonAsync(api)));

        if (outcome is null)
        {
            Assert.Equal((FailureClass.Permanent, "salesforce_check_incomplete"), (Failure(result).Class, Failure(result).Code));
            Assert.Equal(6, _org.Requests.Count);
        }
        else
        {
            Assert.Equal(outcome, Outcome(result));
            Assert.Equal(3, _org.Requests.Count);
        }

        Assert.DoesNotContain(Write, Steps);
    }

    /// <summary>A person Salesforce does not hold is skipped, unless a message Jason sent meets the setting that creates leads.</summary>
    [Theory]
    [InlineData("message_sent_observed", null)]
    [InlineData("message_sent_observed", "false")]
    [InlineData("provider_send_observed", "true")]
    [InlineData("inbound_reply_observed", "true")]
    [InlineData("suppression_added", "true")]
    public async Task A_person_missing_in_salesforce_is_skipped(string kind, string? create)
    {
        await using var api = await StartAsync(create is null ? null : CreateLeads(create));

        Assert.Equal("person_not_in_salesforce", Outcome(await HandAsync(api, Line(kind, await PersonAsync(api)))));

        Assert.Equal([Query], Steps);
        Assert.Empty(_org.People);
    }

    /// <summary>
    /// With create_leads on, a message Jason sent makes a lead of the names Jason holds, with a stand-in where Salesforce
    /// requires one, after a second lookup, and logs its task on it; the next line finds that lead.
    /// </summary>
    [Theory]
    [InlineData("Ada", "Okafor", "Kavali", """{"LastName":"Okafor","Company":"Kavali","Email":"ada.okafor@kavali.example","FirstName":"Ada","Title":"CTO"}""")]
    [InlineData("Ada", null, null, """{"LastName":"Ada","Company":"[not provided]","Email":"ada.okafor@kavali.example","Title":"CTO"}""")]
    [InlineData(null, null, null, """{"LastName":"ada.okafor@kavali.example","Company":"[not provided]","Email":"ada.okafor@kavali.example","Title":"CTO"}""")]
    public async Task A_message_sent_creates_the_missing_lead_where_that_is_on(string? firstName, string? lastName, string? company, string body)
    {
        await using var api = await StartAsync(CreateLeads("True"));
        var person = await PersonAsync(api, firstName: firstName, lastName: lastName, company: company);

        Assert.Equal("written", Outcome(await HandAsync(api, Line("message_sent_observed", person))));
        Assert.Equal([Query, Query, Create, Query, Write], Steps);
        Assert.Equal("written", Outcome(await HandAsync(api, Line("reply_classified", person))));

        var lead = Assert.Single(_org.People);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(body), lead.Created), lead.Created!.ToJsonString());
        Assert.All(_org.Tasks, task => Assert.Equal(lead.Id, task.WhoId));
    }

    /// <summary>A record made between the two lookups is used, and nobody is created.</summary>
    [Fact]
    public async Task The_second_lookup_finds_a_record_made_meanwhile()
    {
        _org.Override = _ =>
        {
            if (_org.Requests.Count == 2)
            {
                _org.AddContact(Email);
            }

            return null;
        };
        await using var api = await StartAsync(CreateLeads());

        Assert.Equal("written", Outcome(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api)))));

        Assert.Equal([Query, Query, Query, Write], Steps);
        Assert.Equal("Contact", Assert.Single(_org.People).Kind);
    }

    /// <summary>
    /// A create that may have made the lead and did not say so ends permanent, so no retry makes a second; a rewind finds
    /// the lead that was made.
    /// </summary>
    [Theory]
    [InlineData(-1, "")]
    [InlineData(201, "{}")]
    [InlineData(200, "<html>")]
    [InlineData(500, "[]")]
    public async Task A_create_without_a_confirmed_answer_is_not_tried_again(int status, string body)
    {
        _org.Override = request => request.Path != Create ? null : status < 0 ? FakeSalesforce.Reply.Lost : new FakeSalesforce.Reply(status, body);
        await using var api = await StartAsync(CreateLeads());
        var line = Line("message_sent_observed", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        _org.Override = null;
        var rewound = Outcome(await HandAsync(api, line));

        Assert.Equal((FailureClass.Permanent, "salesforce_create_unconfirmed"), (failure.Class, failure.Code));
        Assert.Equal("written", rewound);
        Assert.Single(_org.People);
        Assert.Single(_org.Tasks);
    }

    /// <summary>A create Salesforce says it did not make ends by its own class: 503 is tried again, a duplicate rule is not.</summary>
    [Theory]
    [InlineData(503, "SERVER_UNAVAILABLE", "transient", "salesforce_unavailable")]
    [InlineData(400, "DUPLICATES_DETECTED", "permanent", "salesforce_refused")]
    public async Task A_refused_create_is_a_refusal(int status, string error, string failureClass, string code)
    {
        _org.Override = request => request.Path == Create ? FakeSalesforce.Error(status, error) : null;
        await using var api = await StartAsync(CreateLeads());

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Contains(error, failure.Message, StringComparison.Ordinal);
        Assert.Empty(_org.People);
    }

    /// <summary>
    /// A task whose answer was lost, or was not the documented one, is transient: the retry reads the tasks first, finds the
    /// one that landed and writes no second.
    /// </summary>
    [Theory]
    [InlineData(-1, "", "salesforce_unavailable")]
    [InlineData(201, "{\"success\":true}", "salesforce_answer_unreadable")]
    public async Task A_task_whose_answer_was_lost_is_found_by_the_retry(int status, string body, string code)
    {
        _org.AddContact(Email);
        _org.Override = request => request.Path != Write ? null : status < 0 ? FakeSalesforce.Reply.Lost : new FakeSalesforce.Reply(status, body);
        await using var api = await StartAsync();
        var line = Line("reply_classified", await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        _org.Override = null;

        Assert.Equal((FailureClass.Transient, code), (failure.Class, failure.Code));
        Assert.Equal("already_written", Outcome(await HandAsync(api, line, attempt: 2)));
        Assert.Single(_org.Tasks);
    }

    /// <summary>
    /// Each refusal ends in its class and code, whether it is the request's own status or one query's inside a composite
    /// answer of 200, naming the status and Salesforce's error code and none of its words.
    /// </summary>
    [Theory]
    [InlineData(Query, false, 401, "INVALID_SESSION_ID", "permanent", "salesforce_unauthorized")]
    [InlineData(Query, false, 403, "API_DISABLED_FOR_ORG", "permanent", "salesforce_forbidden")]
    [InlineData(Query, false, 403, "REQUEST_LIMIT_EXCEEDED", "transient", "salesforce_rate_limited")]
    [InlineData(Query, false, 404, "NOT_FOUND", "permanent", "salesforce_refused")]
    [InlineData(Query, false, 503, "SERVER_UNAVAILABLE", "transient", "salesforce_unavailable")]
    [InlineData(Query, true, 400, "INVALID_FIELD", "permanent", "salesforce_refused")]
    [InlineData(Query, true, 403, "REQUEST_LIMIT_EXCEEDED", "transient", "salesforce_rate_limited")]
    [InlineData(Query, true, 500, "UNKNOWN_EXCEPTION", "transient", "salesforce_unavailable")]
    [InlineData(Write, false, 400, "FIELD_CUSTOM_VALIDATION_EXCEPTION", "permanent", "salesforce_refused")]
    [InlineData(Write, false, 400, "UNABLE_TO_LOCK_ROW", "transient", "salesforce_unavailable")]
    public async Task Each_refusal_ends_in_its_class_and_code(string step, bool inner, int status, string error, string failureClass, string code)
    {
        _org.AddContact(Email);
        _org.Override = request => request.Path != step ? null : inner ? FakeSalesforce.InnerError(request, status, error) : FakeSalesforce.Error(status, error);
        await using var api = await StartAsync();

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Contains($"{status} {error}", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_org.Tasks);
        NothingPrivateIn(failure.Message + failure.Details?.ToJsonString() + Records(api));
    }

    /// <summary>A 200 that is not the documented answer is unreadable: nothing is taken as found, and nobody is created.</summary>
    [Theory]
    [InlineData("<html>")]
    [InlineData("""{"compositeResponse":[]}""")]
    [InlineData("""{"compositeResponse":[{"referenceId":"contact","httpStatusCode":200,"body":{"done":true,"records":[]}}]}""")]
    [InlineData("""{"compositeResponse":[{"referenceId":"contact","httpStatusCode":200,"body":{}},{"referenceId":"lead","httpStatusCode":200,"body":{"done":true,"records":[]}}]}""")]
    [InlineData("""{"compositeResponse":[{"referenceId":"contact","httpStatusCode":200,"body":{"done":true,"records":[{"Id":"x' OR"}]}},{"referenceId":"lead","httpStatusCode":200,"body":{"done":true,"records":[]}}]}""")]
    public async Task An_undocumented_answer_is_unreadable(string body)
    {
        _org.Override = _ => new FakeSalesforce.Reply(200, body);
        await using var api = await StartAsync(CreateLeads());

        var failure = Failure(await HandAsync(api, Line("message_sent_observed", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "salesforce_answer_unreadable"), (failure.Class, failure.Code));
        Assert.Equal([Query], Steps);
    }

    private static string CliError(string name) =>
        new JsonObject { ["name"] = name, ["message"] = CliWords, ["exitCode"] = 1, ["status"] = 1, ["stack"] = CliWords, ["commandName"] = "OrgAuthShowAccessToken" }.ToJsonString();

    public static TheoryData<int, string, string, string> CliFailures() => new()
    {
        { 1, CliError("NoDefaultEnvError"), "2.162.7", "salesforce_not_signed_in" },
        { 1, CliError("NamedOrgNotFoundError"), "2.162.7", "salesforce_not_signed_in" },
        { 1, CliError("NoAccessTokenError"), "2.162.7", "salesforce_cli_no_token" },
        { 0, """{"status":0,"result":{}}""", "2.162.7", "salesforce_cli_no_token" },
        { 0, CliWords, "2.162.7", "salesforce_cli_no_token" },
        { 0, """{"status":0,"result":{"accessToken":"[REDACTED] Use 'sf org auth show-access-token' to view"}}""", "2.162.7", "salesforce_cli_no_token" },
        { 127, CliWords, "2.135.7", "salesforce_cli_too_old" },
        { 127, CliWords, "1.200.9", "salesforce_cli_too_old" },
        { 1, CliError("SomethingElseError"), "2.136.8", "salesforce_cli_failed" },
        { 1, CliWords, "3.0.0", "salesforce_cli_failed" },
    };

    /// <summary>
    /// A CLI that is too old, not signed in, or answers without a token gives one plain error each, permanent, before any
    /// request; and no part of what it printed is in the error or in any record. A CLI too old when the plugins load is the
    /// runtime's to say (below); here it became so afterwards.
    /// </summary>
    [Theory]
    [MemberData(nameof(CliFailures))]
    public async Task A_cli_that_gives_no_token_ends_in_one_plain_error_that_repeats_none_of_its_output(int exit, string stdout, string version, string code)
    {
        await using var api = await StartAsync();
        CliAnswers(exit, stdout, version);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, code), (failure.Class, failure.Code));
        Assert.Empty(_org.Requests);
        Assert.DoesNotContain("REDACTED", failure.Message, StringComparison.Ordinal);
        NothingPrivateIn(failure.Message + failure.Details?.ToJsonString() + Records(api));
        Assert.Equal(code is "salesforce_cli_too_old" or "salesforce_cli_failed" ? [AskToken, AskVersion] : [AskToken], Starts);
    }

    /// <summary>A CLI that does not end in its time is transient.</summary>
    [Fact]
    public async Task A_cli_that_does_not_answer_in_time_is_transient()
    {
        CliAnswers(0, string.Empty, sleepMs: 60_000);
        await using var api = await StartAsync(code: text => text.Replace("const SF_MS = 30000;", "const SF_MS = 1500;", StringComparison.Ordinal));

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "salesforce_cli_timed_out"), (failure.Class, failure.Code));
        Assert.Empty(_org.Requests);
    }

    /// <summary>The org's alias goes on the command line as given; a username, which has the form of an address, never does.</summary>
    [Theory]
    [InlineData("my-org", true)]
    [InlineData("seller@org.example", false)]
    [InlineData("--verbose", false)]
    public async Task The_target_org_is_an_alias_and_never_a_username(string alias, bool taken)
    {
        _org.AddContact(Email);
        await using var api = await StartAsync(new JsonObject { ["target_org"] = alias });

        var result = await HandAsync(api, Line("reply_classified", await PersonAsync(api)));

        if (taken)
        {
            Assert.Equal("written", Outcome(result));
            Assert.Equal([[.. AskToken, "--target-org", alias]], Starts);
        }
        else
        {
            Assert.Equal((FailureClass.Permanent, "salesforce_target_org_invalid"), (Failure(result).Class, Failure(result).Code));
            Assert.DoesNotContain(alias, Failure(result).Message + Records(api), StringComparison.Ordinal);
            Assert.Empty(Starts);
        }
    }

    /// <summary>An org's address that is missing, or is not one, is permanent before the CLI starts.</summary>
    [Theory]
    [InlineData("", "salesforce_instance_url_missing")]
    [InlineData("acme.my.salesforce.com", "salesforce_instance_url_invalid")]
    [InlineData("http://acme.my.salesforce.com", "salesforce_instance_url_invalid")]
    [InlineData("https://acme.my.salesforce.com/services", "salesforce_instance_url_invalid")]
    [InlineData("https://acme.my.salesforce.com@elsewhere.example", "salesforce_instance_url_invalid")]
    [InlineData("https://acme.lightning.force.com", "salesforce_instance_url_invalid")]
    public async Task An_address_that_is_no_orgs_own_is_refused_before_the_cli_starts(string address, string code)
    {
        await using var api = await StartAsync(address: address);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, code), (failure.Class, failure.Code));
        Assert.Empty(Starts);
    }

    /// <summary>The status a person's org counts as closed is used where it is set.</summary>
    [Fact]
    public async Task The_task_status_setting_is_the_tasks_status()
    {
        _org.AddContact(Email);
        await using var api = await StartAsync(new JsonObject { ["task_status"] = "Erledigt" });

        await HandAsync(api, Line("reply_classified", await PersonAsync(api)));

        Assert.Equal("Erledigt", Assert.Single(_org.Tasks).Body["Status"]!.GetValue<string>());
    }

    /// <summary>Each line that names nobody Salesforce could hold is skipped by its own reason, and the CLI is not started.</summary>
    [Theory]
    [InlineData("no contact on the line", "no_contact_on_line")]
    [InlineData("a contact Jason does not hold", "contact_not_in_jason")]
    [InlineData("a contact with no email", "no_email")]
    [InlineData("an opt-out of a phone number", "channel_not_email")]
    public async Task A_line_with_no_address_to_find_is_skipped_by_its_reason(string shape, string reason)
    {
        await using var api = await StartAsync(CreateLeads());
        var line = shape switch
        {
            "no contact on the line" => Line("message_sent_observed", contact: null),
            "a contact Jason does not hold" => Line("message_sent_observed", "cnt_01K0NOBODY000000000000001"),
            "a contact with no email" => Line("message_sent_observed", await PersonAsync(api, email: null)),
            _ => Line("suppression_added", null, line => line["new"] = new JsonObject { ["channel"] = "phone", ["value"] = "+13125550118" }),
        };

        Assert.Equal(reason, Outcome(await HandAsync(api, line)));

        Assert.Empty(_org.Requests);
        Assert.Empty(Starts);
    }

    /// <summary>A read of the person whose answer was lost or late is transient under the door's own code.</summary>
    [Fact]
    public async Task A_read_of_the_person_whose_answer_did_not_come_is_transient()
    {
        await using var api = await StartAsync(code: text => text.Replace(
            "host.call(\"contact.get\", { contact_id: contactId })", HubSpotPackageTests.AmbiguousDoor("runtime_answer_lost"), StringComparison.Ordinal));

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "runtime_answer_lost"), (failure.Class, failure.Code));
    }

    /// <summary>
    /// Through the real subscription runner, with a lead created: the host's own lines for the CLI and for every request are
    /// on the invocation's stderr, and no line of it, no log file, no record of the run and no envelope carries the token,
    /// the address, the person's name or a word the CLI printed. A rewind writes nothing more.
    /// </summary>
    [Fact]
    public async Task Through_the_runner_a_rewind_writes_nothing_more_and_nothing_private_is_in_any_log_or_record()
    {
        _org.AddContact(Email);
        await using var api = await StartAsync();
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
                actor = new { type = "human", id = "sam" },
            },
            Ct);

        var first = await TakeAsync(api, "reply_classified");
        await api.PostOkAsync<JsonObject>(Operations.SubscriptionRewind, new { kind = "reply_classified", line = verdict.Id, actor = new { type = "human", id = "sam" } }, Ct);
        var second = await TakeAsync(api, "reply_classified");

        Assert.Equal((SubscriptionRunStatus.Succeeded, SubscriptionRunStatus.Succeeded), (first.Status, second.Status));
        Assert.Equal("written", first.Envelope!["salesforce"]!["outcome"]!.GetValue<string>());
        Assert.Equal("already_written", second.Envelope!["salesforce"]!["outcome"]!.GetValue<string>());
        Assert.StartsWith("A verdict recorded by a person on a reply in Spring outreach: interested", Lines(Assert.Single(_org.Tasks))[0], StringComparison.Ordinal);

        var records = Records(api);
        Assert.Contains("\"args\":[\"org\",\"auth\",\"show-access-token\",\"--json\"]", records, StringComparison.Ordinal);
        Assert.Contains($"\"path\":\"{Query}\"", records, StringComparison.Ordinal);
        Assert.Contains($"\"path\":\"{Write}\"", records, StringComparison.Ordinal);
        Assert.Contains("logged the task", records, StringComparison.Ordinal);
        NothingPrivateIn(records + string.Concat(new[] { first, second }.Select(run => run.Handlers.ToJsonString() + run.Envelope!.ToJsonString())));
    }

    /// <summary>
    /// With the org's address, a consumer key and a secret set, the token is the org's answer to one form POST to its own
    /// host, every value encoded, and the CLI is never started; the rest of the line goes as the other way's.
    /// </summary>
    [Fact]
    public async Task With_a_consumer_key_and_secret_the_org_gives_the_token_and_the_cli_is_never_started()
    {
        var contact = _org.AddContact(Email);
        var config = Client();
        config["target_org"] = "my-org";
        await using var api = await StartAsync(config);

        Assert.Equal("written", Outcome(await HandAsync(api, Line("reply_classified", await PersonAsync(api)))));

        Assert.Equal([FakeSalesforce.TokenEndpoint, Query, Query, Write], Steps);
        Assert.Equal(
            $"grant_type=client_credentials&client_id={Uri.EscapeDataString(ConsumerKey)}&client_secret={Uri.EscapeDataString(ConsumerSecret)}",
            _org.Requests[0].Body);
        Assert.Equal(("POST", string.Empty, false), (_org.Requests[0].Method, _org.Requests[0].Query, _org.Requests[0].Headers.ContainsKey("Authorization")));
        Assert.All(_org.Requests.Skip(1), request => Assert.Equal("Bearer " + Token, request.Headers["Authorization"]));
        Assert.Equal(contact, Assert.Single(_org.Tasks).WhoId);
        Assert.Empty(Starts);
    }

    /// <summary>Where only some of the three are set, one permanent error names what is missing, nothing is asked and the CLI is not tried.</summary>
    [Theory]
    [InlineData(true, true, false, "client_secret")]
    [InlineData(true, false, true, "client_id")]
    [InlineData(false, true, true, "instance_url")]
    [InlineData(false, true, false, "instance_url, client_secret")]
    [InlineData(false, false, true, "instance_url, client_id")]
    public async Task A_consumer_key_way_half_set_names_what_is_missing_and_the_cli_is_not_tried(bool address, bool key, bool secret, string missing)
    {
        var config = Client();
        if (!key)
        {
            config.Remove("client_id");
        }

        if (!secret)
        {
            config.Remove("client_secret");
        }

        await using var api = await StartAsync(config, address: address ? null : string.Empty);

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "salesforce_credentials_incomplete"), (failure.Class, failure.Code));
        Assert.EndsWith("; missing: " + missing, failure.Message, StringComparison.Ordinal);
        Assert.Empty(_org.Requests);
        Assert.Empty(Starts);
    }

    /// <summary>
    /// Each answer of the token endpoint that gives no token ends in its class and code before any query, with Salesforce's
    /// closed word and none of its description, and the CLI is not tried in its place.
    /// </summary>
    [Theory]
    [InlineData(400, "invalid_client", "permanent", "salesforce_credentials_refused", "400 invalid_client)")]
    [InlineData(401, "invalid_client_id", "permanent", "salesforce_credentials_refused", "401 invalid_client_id)")]
    [InlineData(400, "Seller 42", "permanent", "salesforce_credentials_refused", "400)")]
    [InlineData(302, "", "permanent", "salesforce_credentials_refused", "302)")]
    [InlineData(429, "", "transient", "salesforce_rate_limited", "429)")]
    [InlineData(503, "", "transient", "salesforce_unavailable", "503)")]
    [InlineData(200, "", "transient", "salesforce_answer_unreadable", "asking for a token)")]
    public async Task Each_refusal_of_a_token_ends_in_its_class_and_code(int status, string error, string failureClass, string code, string said)
    {
        _org.Override = _ => FakeSalesforce.TokenError(status, error);
        await using var api = await StartAsync(Client());

        var failure = Failure(await HandAsync(api, Line("reply_classified", await PersonAsync(api))));

        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Contains(said, failure.Message, StringComparison.Ordinal);
        Assert.Equal([FakeSalesforce.TokenEndpoint], Steps);
        Assert.Empty(Starts);
        NothingPrivateIn(failure.Message + failure.Details?.ToJsonString() + Records(api));
    }

    /// <summary>
    /// The token, and the consumer secret, live in the plugin's invocation alone, whichever way the token came and however
    /// the run ends: after a task, a refusal that says them back, a lost answer, a sign-in that fails after it said them, and
    /// a malformed token. They are in no outcome, no line of the whole stderr, no log file and no file of the data directory,
    /// the database that holds the journal and every run among them; the secret is in the settings file alone, where the
    /// person put it.
    /// </summary>
    [Theory]
    [InlineData(false, "a task", "written")]
    [InlineData(false, "a refusal", "salesforce_refused")]
    [InlineData(false, "a lost answer", "salesforce_unavailable")]
    [InlineData(false, "a failed sign-in", "salesforce_cli_failed")]
    [InlineData(false, "a malformed token", "salesforce_cli_no_token")]
    [InlineData(true, "a task", "written")]
    [InlineData(true, "a refusal", "salesforce_refused")]
    [InlineData(true, "a lost answer", "salesforce_unavailable")]
    [InlineData(true, "a failed sign-in", "salesforce_credentials_refused")]
    [InlineData(true, "a malformed token", "salesforce_answer_unreadable")]
    public async Task The_token_and_the_secret_are_in_no_outcome_no_stderr_no_log_and_no_file_of_the_data_directory(bool client, string shape, string ends)
    {
        const string Both = Token + " " + ConsumerSecret;
        _org.AddContact(Email);
        await using var api = await StartAsync(client ? Client() : null);
        switch (shape)
        {
            case "a refusal":
                _org.Override = request => request.Path == Write ? FakeSalesforce.Error(400, "INVALID_FIELD", "refused " + Both) : null;
                break;
            case "a lost answer":
                _org.Override = _ => FakeSalesforce.Reply.Lost;
                break;
            case "a failed sign-in":
                CliAnswers(1, new JsonObject { ["name"] = Token, ["message"] = Both, ["result"] = new JsonObject { ["accessToken"] = Token } }.ToJsonString());
                _org.Override = _ => FakeSalesforce.TokenError(400, ConsumerSecret, Both);
                break;
            case "a malformed token":
                CliAnswers(0, new JsonObject { ["status"] = 0, ["result"] = new JsonObject { ["accessToken"] = Token + "\n" + Token } }.ToJsonString());
                _org.Override = request => request.Path == FakeSalesforce.TokenEndpoint ? new FakeSalesforce.Reply(200, new JsonObject { ["access_token"] = Token + "\n" + Token }.ToJsonString()) : null;
                break;
        }

        var contact = await PersonAsync(api);
        var result = await HandAsync(api, Line("reply_classified", contact));
        await api.PostOkAsync<JournalEntryDto>(
            Operations.ReplyRecord,
            new
            {
                campaign_id = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Spring outreach" }, Ct)).Id,
                plugin_id = "reply",
                thread_id = "thr-9",
                message_id = "msg-4480",
                message_at = Moment,
                contact_id = contact,
                category = "interested",
                confidence = 0.9,
                reaction = "act",
                actor = new { type = "human", id = "sam" },
            },
            Ct);
        var run = await TakeAsync(api, "reply_classified");

        var outcome = result.Outcome is InvocationOutcome.Failed failed
            ? failed.Error.Code + failed.Error.Message + failed.Error.Details?.ToJsonString()
            : Envelope(result).ToJsonString();
        Assert.Contains(ends, outcome, StringComparison.Ordinal);
        Assert.Contains(ends, run.Handlers.ToJsonString() + run.Envelope?.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains(client ? $"\"path\":\"{FakeSalesforce.TokenEndpoint}\"" : "show-access-token", Records(api), StringComparison.Ordinal);

        var files = Directory.EnumerateFiles(api.Paths.Root, "*", SearchOption.AllDirectories)
            // The runtime holds the first two locked, and neither holds text: its lock file and the database's shared memory.
            .Where(file => !file.EndsWith("-shm", StringComparison.Ordinal) && !file.EndsWith("runtime.lock", StringComparison.Ordinal)
                && file != api.Paths.UserSettingsFile)
            .ToDictionary(file => file, FakeHostRuntime.ReadShared);
        Assert.Contains(files, file => file.Value.Contains("thr-9", StringComparison.Ordinal));

        // Each by a part no form or JSON escapes, so an encoded copy is found as well.
        foreach (var part in new[] { Token, "jason.salesforce.test.token", "JASONTESTSECRET" })
        {
            Assert.DoesNotContain(part, outcome + result.Provenance, StringComparison.Ordinal);
            Assert.All(files, file => Assert.False(file.Value.Contains(part, StringComparison.Ordinal), $"{file.Key} holds the token or the secret"));
        }
    }

    private static async Task<SubscriptionRun> TakeAsync(RuntimeApiFixture api, string kind)
    {
        await api.Resolve<SubscriptionRunner>().RunNextAsync(kind, Ct);
        using var scope = api.Runtime.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return await db.SubscriptionRuns.AsNoTracking().OrderBy(run => run.Id).LastAsync(Ct);
    }

    /// <summary>
    /// The shipped package loads as a subscriber of the six kinds that asks for the Salesforce CLI, a host the person grants
    /// and the read family, and nothing else. At a reload an older CLI holds the plugin back.
    /// </summary>
    [Theory]
    [InlineData("2.136.8", PluginStatus.Valid)]
    [InlineData("2.135.7", PluginStatus.Unavailable)]
    public async Task The_shipped_package_asks_for_the_cli_a_granted_host_and_the_read_family_alone(string version, PluginStatus status)
    {
        await using var api = await StartAsync();
        CliAnswers(0, string.Empty, version);

        await api.PostOkAsync<PluginRegistryDto>(Operations.PluginReload, null, Ct);
        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(status, plugin.Status);
        Assert.Equal(PluginKind.Subscriber, plugin.Manifest.Kind);
        var program = Assert.Single(plugin.Manifest.Capabilities.Exec!.Executables);
        Assert.Equal(("sf", "2.136.8"), (program.Name, program.MinVersion));
        Assert.True(plugin.Manifest.Capabilities.Http!.AnyGrantedHost);
        Assert.Equal([OperationFamilies.Read], plugin.Manifest.Capabilities.Api!.Families);
        Assert.Null(plugin.Manifest.Capabilities.Env);
        Assert.Null(plugin.Manifest.Capabilities.Files);
        Assert.Equal(Kinds, plugin.Manifest.Subscriptions);
    }

    /// <summary>
    /// The code starts <c>sf</c> alone, calls Jason by contact.get alone and Salesforce by POST alone, its composite
    /// requests holding only GETs; and the most calls one line takes fit within the invocation's limit.
    /// </summary>
    [Fact]
    public void The_package_changes_nothing_in_place_and_fits_its_limit()
    {
        var code = File.ReadAllText(Path.Combine(Shipped, "main.js"));

        Assert.Equal(["sf"], Regex.Matches(code, "executable: \"([a-z]+)\"").Select(match => match.Groups[1].Value).Distinct());
        Assert.Equal(["contact.get"], Regex.Matches(code, "host\\.call\\(\"([a-z_.]+)\"").Select(match => match.Groups[1].Value));
        Assert.Equal(["GET", "POST"], Regex.Matches(code, "method: \"([A-Z]+)\"").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal));
        Assert.Single(Regex.Matches(code, "host\\.http\\("));
        Assert.Equal(["/composite", "/sobjects/Lead", "/sobjects/Task"], Regex.Matches(code, "salesforce\\(session, \"([^\"]+)\"").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal));
        Assert.Contains("const LEAST_SF = [2, 136, 8];", code, StringComparison.Ordinal);

        // The address and the token are obtained in one function, whichever the way.
        var signIn = code[code.IndexOf("function signIn()", StringComparison.Ordinal)..];
        signIn = signIn[..signIn.IndexOf("\n}", StringComparison.Ordinal)];
        foreach (var source in new[] { "instance()", "cliToken()", "clientToken(address" })
        {
            var called = Regex.Matches(code, "(?<!function )\\b" + Regex.Escape(source)).Count;
            Assert.True(called > 0 && called == Regex.Matches(signIn, Regex.Escape(source)).Count, source);
        }

        Assert.Equal(2, Regex.Matches(code, "\\bsignIn\\(\\)").Count);

        var cli = Number("const SF_MS = ([0-9]+);");
        var most = cli + ((2 + Number("const PAGES = ([0-9]+);") + 1) * Number("timeout_ms: ([0-9]+)"));
        Assert.True(most <= 110_000, $"{most} ms leave too little of the limit of 120000 ms");
        Assert.Contains("\n  timeout_ms: 120000", File.ReadAllText(Path.Combine(Shipped, "plugin.yaml")).ReplaceLineEndings("\n"), StringComparison.Ordinal);

        int Number(string pattern) => int.Parse(Regex.Match(code, pattern).Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The README says first that nothing is proven on a real org; it names the one installation of the CLI Jason starts on
    /// Windows, the CLI's least version, and what granting it allows with Salesforce's own advice; and it names every failure code and skip reason.
    /// </summary>
    [Fact]
    public void The_readme_says_what_is_not_proven_what_granting_sf_allows_and_names_every_code_and_reason()
    {
        var readme = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "README.md")).ReplaceLineEndings("\n");
        var code = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "plugins", Id, "main.js"));
        var opening = Flat(readme[..readme.IndexOf("\n## ", StringComparison.Ordinal)]);

        Assert.Contains("**Proven against Salesforce's documentation only, not yet against the real service.**", opening, StringComparison.Ordinal);
        Assert.Contains("npm install --global @salesforce/cli", readme, StringComparison.Ordinal);
        Assert.Contains("Jason does not start the `sf` that Salesforce's Windows installer places", Flat(readme), StringComparison.Ordinal);
        Assert.Contains("2.136.8 or later", Flat(readme), StringComparison.Ordinal);
        Assert.Contains("**What granting `sf` allows.**", readme, StringComparison.Ordinal);
        Assert.Contains("The CLI acts as you", Flat(readme), StringComparison.Ordinal);
        Assert.Contains("One fixed user an admin picks", Flat(readme), StringComparison.Ordinal);
        Assert.Contains("Either way needs an admin once", Flat(readme), StringComparison.Ordinal);
        Assert.Contains("We also recommend prohibiting these `sf org auth show-*` commands from any AI coding agent's permissions", Flat(readme), StringComparison.Ordinal);
        var words = Regex.Matches(code, "code: \"(salesforce_[a-z_]+)\"|skip(?:ped\\(input, |: )\"([a-z_]+)\"")
            .Select(match => match.Groups[1].Value + match.Groups[2].Value).Distinct().ToList();
        Assert.Equal(23, words.Count);
        Assert.All(words, word => Assert.Contains($"`{word}`", readme, StringComparison.Ordinal));

        static string Flat(string text) => Regex.Replace(text, "\\s+", " ");
    }

    private const string DigestList = "plugins/salesforce.digests";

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
        Assert.All(listed, entry => Assert.Matches(new Regex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*) sha256:[0-9a-f]{64}$"), entry));
        Assert.True(listed.Count > 0, $"{DigestList} has no line. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
        Assert.StartsWith("1.0.0 sha256:", listed[0], StringComparison.Ordinal);
        Assert.Equal(listed.Count, listed.Select(entry => entry.Split(' ')[0]).Distinct(StringComparer.Ordinal).Count());
        Assert.True(
            listed[^1] == line,
            $"The last line of {DigestList} is the shipped package's, version {version}. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
    }
}
