using System.Globalization;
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
/// The Notion subscriber, through the real plugin host and the real Runtime API, against <see cref="FakeNotion"/>, a stand-in
/// shaped from Notion's published reference (each exchange names its page there). The package is copied with its one host and
/// its API's base replaced by the stand-in's. No row has run against a real Notion workspace, and the README says so first.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class NotionPackageTests
{
    private const string Id = "notion";
    private const string TokenVariable = "NOTION_TOKEN";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Token = "ntn_jason_notion_test_0123456789";

    private const string Email = "ada.okafor@kavali.example";
    private const string Moment = "2026-12-18T10:15:00.000Z";
    private const string Verdict = "Jason's verdict on the reply of 2026-12-18 10:15 UTC in the campaign Spring outreach: ";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    private static void Install(JasonPaths paths, string? host, string? token = Token, string? database = FakeNotion.Database, string? doorFails = null)
    {
        var root = paths.PluginPackageDirectory(Id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        if (host is not null)
        {
            Replace(Path.Combine(root, "plugin.yaml"), "hosts: [api.notion.com]", $"hosts: [{host}]");
            Replace(Path.Combine(root, "main.js"), "https://api.notion.com/v1", $"http://{host}/v1");
        }

        if (doorFails is not null)
        {
            Replace(Path.Combine(root, "main.js"), "host.call(\"contact.get\", { contact_id: contactId })", HubSpotPackageTests.AmbiguousDoor(doorFails));
        }

        TestPlugins.Grant(paths, Id, http: [host ?? "api.notion.com"], env: [TokenVariable], api: [OperationFamilies.Read]);
        var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
        settings["Plugins"]!["Grants"]![Id]!["Subscriptions"] = new JsonArray("*");
        var configuration = new JsonObject();
        if (token is not null)
        {
            configuration["token"] = token;
        }

        if (database is not null)
        {
            configuration["database"] = database;
        }

        settings["Plugins"]!["Config"] = new JsonObject { [Id] = configuration };
        File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
    }

    private static void Replace(string file, string from, string to)
    {
        var text = File.ReadAllText(file);
        var edited = text.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(text, edited);
        File.WriteAllText(file, edited);
    }

    private static Task<RuntimeApiFixture> StartAsync(FakeNotion notion, string? token = Token, string? database = FakeNotion.Database, string? doorFails = null) =>
        PluginInvokerTests.StartAsync(paths => Install(paths, notion.HostKey, token, database, doorFails));

    private static async Task<string> PersonAsync(RuntimeApiFixture api, string? email = Email)
    {
        var channels = email is null
            ? new object[] { new { channel = "phone", value = "+13125550118", primary = true } }
            : [new { channel = "email", value = email, primary = true }];
        var contact = await api.PostOkAsync<ContactDto>(
            Operations.ContactCreate,
            new { first_name = "Ada", last_name = "Okafor", company = "Kavali", title = "CTO", channels },
            Ct);
        return contact.Id;
    }

    /// <summary>A verdict on a reply, shaped by <c>docs/contracts/journal/reply_classified.json</c>.</summary>
    private static JsonObject Reply(string? contact, string category = "interested", double confidence = 0.87, string? nature = "person", Action<JsonObject>? edit = null)
    {
        var line = Line("reply_classified", contact, new JsonObject
        {
            ["plugin"] = "reply",
            ["thread"] = "thr-9",
            ["message_id"] = "msg-4480",
            ["message_at"] = Moment,
            ["contact_id"] = contact,
            ["category"] = category,
            ["confidence"] = confidence,
            ["reaction"] = "draft",
            ["goal_id"] = null,
            ["goal_kind"] = null,
            ["decision_id"] = null,
            ["answered_by"] = null,
            ["nature"] = nature,
        });
        edit?.Invoke(line);
        return line;
    }

    /// <summary>An address put on the do-not-contact register, shaped by <c>docs/contracts/journal/suppression_added.json</c>.</summary>
    private static JsonObject OptOut(string channel = "email", string value = Email) =>
        Line("suppression_added", null, new JsonObject { ["channel"] = channel, ["value"] = value });

    private static JsonObject Line(string kind, string? contact, JsonObject body) => new()
    {
        ["id"] = PublicId.New("jrn"),
        ["ts"] = "2026-12-18T10:20:00.000Z",
        ["actor"] = new JsonObject { ["type"] = "system", ["id"] = "runtime" },
        ["kind"] = kind,
        ["campaign_id"] = contact is null ? null : "cmp_01K0CAMPAIGN0000000000001",
        ["work_item_id"] = null,
        ["attempt_id"] = null,
        ["key"] = "sha256:" + new string('c', 64),
        ["old"] = null,
        ["new"] = body,
        ["reason"] = null,
        ["contact_id"] = contact,
        ["campaign_name"] = contact is null ? null : "Spring outreach",
        ["contact_name"] = contact is null ? null : "Ada Okafor",
    };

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

    private static string Outcome(PluginInvocationResult result) => Envelope(result)["notion"]!["outcome"]!.GetValue<string>();

    private static OutcomeError Failure(PluginInvocationResult result) =>
        Assert.IsType<InvocationOutcome.Failed>(result.Outcome).Error;

    private static string Files(string directory) => Directory.Exists(directory)
        ? string.Concat(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
        : string.Empty;

    private static string Marker(JsonObject line) => $"jason:line:{line["id"]!.GetValue<string>()}";

    /// <summary>
    /// A positive verdict about a person the database does not hold makes their one page, with the name, the address and who
    /// they are, and puts the verdict on it as a comment. Every request carries the pinned version and the token as a header,
    /// and names no address and no person in its URL.
    /// </summary>
    [Theory]
    [InlineData("interested", "Positive reply.")]
    [InlineData("meeting_requested", "Positive reply: asks for a meeting.")]
    [InlineData("meeting_booked", "Meeting booked.")]
    public async Task A_positive_verdict_makes_the_persons_page_and_its_first_comment(string category, string opening)
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion);
        var line = Reply(await PersonAsync(api), category);

        var envelope = Envelope(await HandAsync(api, line, envelope: new JsonObject { ["before"] = "kept" }));

        var page = Assert.Single(notion.Pages);
        Assert.Equal(("Ada Okafor", Email), (page.Title, page.Email));
        Assert.Equal(
            ["Added by Jason after a reply in the campaign Spring outreach. What Jason noted is in this page's comments.", "Company: Kavali", "Title: CTO"],
            page.Paragraphs);
        var comment = Assert.Single(notion.Comments);
        Assert.Equal(page.Id, comment.PageId);
        Assert.Equal($"{opening}\n{Verdict}{category}, a person's answer, confidence 87%, to do: a draft to review.\n{Marker(line)}", comment.Text);
        Assert.Equal(["database", "schema", "find", "newest", "page", "comment"], notion.Steps);
        Assert.All(notion.Requests, request =>
        {
            Assert.Equal($"Bearer {Token}", request.Headers["Authorization"]);
            Assert.Equal(FakeNotion.Version, request.Headers["Notion-Version"]);
            Assert.DoesNotMatch("(?i)@|%40|okafor|kavali", request.Path + request.Query);
        });
        Assert.Equal(
            new JsonObject { ["before"] = "kept", ["notion"] = new JsonObject { ["outcome"] = "written", ["page"] = page.Id, ["comment"] = comment.Id } }.ToJsonString(),
            envelope.ToJsonString());
    }

    /// <summary>One page per person: whatever comes later about them is a comment on the page there is, which nothing changes.</summary>
    [Fact]
    public async Task Later_facts_are_comments_on_the_one_page()
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion);
        var contact = await PersonAsync(api);
        Envelope(await HandAsync(api, Reply(contact)));
        var made = Assert.Single(notion.Pages);

        Envelope(await HandAsync(api, Reply(contact, "meeting_booked")));
        Envelope(await HandAsync(api, Reply(contact, "objection", nature: null)));
        Envelope(await HandAsync(api, OptOut()));

        Assert.Same(made, Assert.Single(notion.Pages));
        Assert.Equal(4, notion.Comments.Count);
        Assert.All(notion.Comments, comment => Assert.Equal(made.Id, comment.PageId));
        Assert.StartsWith("Meeting booked.\n", notion.Comments[1].Text, StringComparison.Ordinal);
        Assert.StartsWith(Verdict + "objection, confidence 87%", notion.Comments[2].Text, StringComparison.Ordinal);
        Assert.StartsWith("Put on Jason's do-not-contact list for email on 2026-12-18 10:20 UTC: Jason will not write to this address.\n", notion.Comments[3].Text, StringComparison.Ordinal);
        Assert.Single(notion.Steps, step => step == "page");
    }

    /// <summary>What is not a positive reply makes no page: another category, a guess, a machine's answer, an opt-out.</summary>
    [Theory]
    [InlineData("objection", 0.9, "person")]
    [InlineData("toString", 0.9, "person")]
    [InlineData("interested", 0.69, "person")]
    [InlineData("interested", 0.9, "automatic")]
    [InlineData(null, 0, null)]
    public async Task What_is_not_a_positive_reply_makes_no_page(string? category, double confidence, string? nature)
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion);
        var contact = await PersonAsync(api);

        var envelope = Envelope(await HandAsync(api, category is null ? OptOut() : Reply(contact, category, confidence, nature)));

        Assert.Equal("""{"notion":{"outcome":"skipped","reason":"person_not_in_notion"}}""", envelope.ToJsonString());
        Assert.Equal(["database", "schema", "find"], notion.Steps);
        Assert.Empty(notion.Pages);
    }

    /// <summary>A page a person made is used, an archived one is asked for too, and of several the oldest, every time.</summary>
    [Fact]
    public async Task A_page_the_person_made_is_used_and_of_several_the_oldest()
    {
        using var notion = new FakeNotion();
        var oldest = notion.AddPage(Email);
        notion.AddPage(Email);
        await using var api = await StartAsync(notion);
        var contact = await PersonAsync(api);

        Envelope(await HandAsync(api, Reply(contact)));
        Envelope(await HandAsync(api, Reply(contact, "meeting_booked")));

        Assert.Equal(2, notion.Pages.Count);
        Assert.Equal([oldest, oldest], notion.Comments.Select(comment => comment.PageId));
        Assert.Equal("all", notion.Requests[2].Json["archive_status"]!.GetValue<string>());
    }

    /// <summary>Notion's <c>equals</c> may mind case, so a page whose address differs in case alone is found before a create.</summary>
    [Fact]
    public async Task An_address_in_another_case_among_the_newest_pages_gets_no_second_page()
    {
        using var notion = new FakeNotion();
        var held = notion.AddPage("Ada.Okafor@Kavali.example");
        await using var api = await StartAsync(notion);

        Assert.Equal("written", Outcome(await HandAsync(api, Reply(await PersonAsync(api)))));

        Assert.Equal(held, Assert.Single(notion.Comments).PageId);
        Assert.Single(notion.Pages);
    }

    /// <summary>
    /// A line handed again, on a retry or after a rewind, finds its comment, on a later page of long ones too; a comment that
    /// holds the marker as part of something longer is another's.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(230)]
    public async Task A_line_handed_again_writes_nothing_more(int others)
    {
        using var notion = new FakeNotion();
        var page = notion.AddPage(Email);
        for (var i = 0; i < others; i++)
        {
            notion.AddComment(page, new string('x', 2000));
        }

        await using var api = await StartAsync(notion);
        var line = Reply(await PersonAsync(api));
        notion.AddComment(page, Marker(line) + "0");
        notion.AddComment(page, "x " + Marker(line));

        Assert.Equal("written", Outcome(await HandAsync(api, line)));
        var again = Envelope(await HandAsync(api, line, attempt: 2));

        Assert.Equal(new JsonObject { ["notion"] = new JsonObject { ["outcome"] = "already_written", ["page"] = page } }.ToJsonString(), again.ToJsonString());
        Assert.Equal(others + 3, notion.Comments.Count);
        Assert.Single(notion.Steps, step => step == "comment");
    }

    /// <summary>A check that cannot read every comment writes nothing. Its five pages of the longest texts fit in the memory asked for.</summary>
    [Fact]
    public async Task More_comments_than_the_check_reads_is_an_error_and_writes_nothing()
    {
        using var notion = new FakeNotion();
        var page = notion.AddPage(Email);
        for (var i = 0; i < 501; i++)
        {
            notion.AddComment(page, new string('x', 2000));
        }

        await using var api = await StartAsync(notion);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "notion_check_incomplete"), (failure.Class, failure.Code));
        Assert.Equal(5, notion.Steps.Count(step => step == "comments"));
        Assert.DoesNotContain("comment", notion.Steps);
    }

    /// <summary>
    /// A page was made and its comment refused for the rate, and the filter does not show the page yet: the line handed again
    /// finds the page among the newest and makes no second.
    /// </summary>
    [Fact]
    public async Task A_page_the_filter_does_not_show_yet_is_found_among_the_newest_and_not_doubled()
    {
        using var notion = new FakeNotion { FilterLags = true };
        notion.Override = request => request.Step == "comment" ? FakeNotion.Error(429, "rate_limited", "You have been rate limited.") : null;
        await using var api = await StartAsync(notion);
        var line = Reply(await PersonAsync(api));

        var limited = Failure(await HandAsync(api, line));
        notion.Override = null;
        Assert.Equal("written", Outcome(await HandAsync(api, line, attempt: 2)));

        Assert.Equal((FailureClass.Transient, "notion_rate_limited"), (limited.Class, limited.Code));
        Assert.Equal(Assert.Single(notion.Pages).Id, Assert.Single(notion.Comments).PageId);
    }

    /// <summary>
    /// A create that may have made the page and did not say so is never repeated by the runtime: it ends permanent, and the
    /// line handed again by the person's rewind finds the page that landed.
    /// </summary>
    [Theory]
    [InlineData(-1, "")]
    [InlineData(500, """{"object":"error","status":500,"code":"internal_server_error"}""")]
    [InlineData(503, """{"object":"error","status":503,"code":"service_unavailable"}""")]
    [InlineData(504, "")]
    [InlineData(200, "<html>Sign in</html>")]
    [InlineData(202, """{"object":"async_task","id":"task"}""")]
    public async Task A_create_that_was_not_confirmed_is_permanent_and_a_rewind_makes_no_second_page(int status, string body)
    {
        using var notion = new FakeNotion();
        notion.Override = request => Landed(notion, request, "page", status, body);
        await using var api = await StartAsync(notion);
        var line = Reply(await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        notion.Override = null;

        Assert.Equal((FailureClass.Permanent, "notion_create_unconfirmed"), (failure.Class, failure.Code));
        Assert.Equal("written", Outcome(await HandAsync(api, line)));
        Assert.Single(notion.Pages);
        Assert.Single(notion.Comments);
    }

    /// <summary>The write of the step is done and answered by the status and body given, or not answered at all for -1.</summary>
    private static FakeNotion.Reply? Landed(FakeNotion notion, FakeNotion.Received request, string step, int status, string body)
    {
        if (request.Step != step)
        {
            return null;
        }

        if (status == -1)
        {
            return FakeNotion.Reply.Lost;
        }

        notion.Answer(request);
        return new FakeNotion.Reply(status, body);
    }

    /// <summary>
    /// "When the request created a page or a database, additional_data.committed_resource_id holds the ID of the new object"
    /// (https://developers.notion.com/reference/request-limits): the page saved is used, and none is made again.
    /// </summary>
    [Fact]
    public async Task A_503_that_names_the_page_it_saved_is_a_page_made()
    {
        using var notion = new FakeNotion();
        notion.Override = request =>
        {
            if (request.Step != "page")
            {
                return null;
            }

            notion.Answer(request);
            return FakeNotion.Error(503, "service_unavailable", "The change was saved.", new JsonObject { ["committed_resource_id"] = notion.Pages[0].Id });
        };
        await using var api = await StartAsync(notion);

        Assert.Equal("written", Outcome(await HandAsync(api, Reply(await PersonAsync(api)))));

        Assert.Equal(Assert.Single(notion.Pages).Id, Assert.Single(notion.Comments).PageId);
    }

    /// <summary>A comment that landed and was not confirmed is retried, and the retry finds it.</summary>
    [Theory]
    [InlineData(-1, "notion_unavailable")]
    [InlineData(503, "notion_unavailable")]
    [InlineData(200, "notion_answer_unreadable")]
    public async Task A_comment_not_confirmed_is_transient_and_the_retry_writes_no_second(int status, string code)
    {
        using var notion = new FakeNotion();
        notion.Override = request => Landed(notion, request, "comment", status, "{}");
        await using var api = await StartAsync(notion);
        var line = Reply(await PersonAsync(api));

        var failure = Failure(await HandAsync(api, line));
        notion.Override = null;

        Assert.Equal((FailureClass.Transient, code), (failure.Class, failure.Code));
        Assert.Equal("already_written", Outcome(await HandAsync(api, line, attempt: 2)));
        Assert.Single(notion.Pages);
        Assert.Single(notion.Comments);
    }

    /// <summary>
    /// Each refusal ends in its class and code (https://developers.notion.com/reference/status-codes), and Notion's own words
    /// reach no record. A 403 on a comment names the comment capabilities, any other the content ones.
    /// </summary>
    [Theory]
    [InlineData("database", 401, null, "permanent", "notion_unauthorized")]
    [InlineData("database", 404, null, "permanent", "notion_not_found")]
    [InlineData("schema", 403, null, "permanent", "notion_forbidden")]
    [InlineData("page", 403, null, "permanent", "notion_forbidden")]
    [InlineData("page", 400, null, "permanent", "notion_refused")]
    [InlineData("page", 409, null, "transient", "notion_unavailable")]
    [InlineData("page", 429, "public_api_request_rate_limit", "transient", "notion_rate_limited")]
    [InlineData("page", 529, null, "transient", "notion_unavailable")]
    [InlineData("find", 429, "public_api_endpoint_rate_limit", "transient", "notion_rate_limited")]
    [InlineData("find", 429, "public_api_request_blocked", "permanent", "notion_blocked")]
    [InlineData("find", 503, null, "transient", "notion_unavailable")]
    [InlineData("newest", 504, null, "transient", "notion_unavailable")]
    [InlineData("comment", 403, null, "permanent", "notion_comments_forbidden")]
    public async Task Each_refusal_ends_in_its_class_and_code(string step, int status, string? limit, string failureClass, string code)
    {
        const string Words = "notion words that stay with notion";
        using var notion = new FakeNotion();
        notion.Override = request => request.Step == step
            ? FakeNotion.Error(status, "error", Words, limit is null ? null : new JsonObject { ["rate_limit_reason"] = limit })
            : null;
        await using var api = await StartAsync(notion);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((failureClass, code), (failure.Class.ToString().ToLowerInvariant(), failure.Code));
        Assert.Empty(notion.Comments);
        Assert.Equal(step == "comment" ? 1 : 0, notion.Pages.Count);
        Assert.DoesNotContain(Words, Files(api.Resolve<JasonPaths>().PluginWorkDirectory) + failure.Message, StringComparison.Ordinal);
        if (status == 403)
        {
            Assert.Contains(step == "comment" ? "Insert comments" : "Insert content", failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Reading comments is a capability too, needed before a comment on a page there already is.</summary>
    [Fact]
    public async Task Comments_the_connection_may_not_read_are_a_plain_error_and_nothing_is_written()
    {
        using var notion = new FakeNotion();
        notion.AddPage(Email);
        notion.Override = request => request.Step == "comments" ? FakeNotion.Error(403, "restricted_resource", "no") : null;
        await using var api = await StartAsync(notion);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "notion_comments_forbidden"), (failure.Class, failure.Code));
        Assert.Contains("Read comments", failure.Message, StringComparison.Ordinal);
        Assert.Empty(notion.Comments);
    }

    /// <summary>A database without the property gives one plain error that names it, before anybody is looked for.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("rich_text")]
    public async Task A_database_without_the_property_is_an_error_that_names_it(string? type)
    {
        using var notion = new FakeNotion();
        notion.Properties.Remove("Email");
        if (type is not null)
        {
            notion.Properties["Email"] = type;
        }

        await using var api = await StartAsync(notion);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "notion_property_missing"), (failure.Class, failure.Code));
        Assert.Contains("no property named Email of the type Email", failure.Message, StringComparison.Ordinal);
        Assert.Equal(["database", "schema"], notion.Steps);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task A_database_that_does_not_hold_exactly_one_data_source_is_an_error(int sources)
    {
        using var notion = new FakeNotion { DataSources = sources };
        await using var api = await StartAsync(notion);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, "notion_database_unsupported"), (failure.Class, failure.Code));
        Assert.Equal(["database"], notion.Steps);
    }

    /// <summary>
    /// A 200 that is not the documented answer is never read as "none": nothing is made and nothing written. A page the filter
    /// did not ask for is such an answer.
    /// </summary>
    [Theory]
    [InlineData("database", "<html>Sign in</html>")]
    [InlineData("schema", "{}")]
    [InlineData("find", """{"object":"list"}""")]
    [InlineData("find", """{"object":"list","results":[{"object":"page","id":"p","properties":{}}]}""")]
    [InlineData("find", """{"object":"list","results":[{"object":"page","id":"p","properties":{"Email":{"type":"email","email":"someone.else@kavali.example"}}}]}""")]
    [InlineData("newest", """{"object":"list","results":[null]}""")]
    public async Task An_answer_that_is_not_the_documented_one_is_unreadable_and_makes_nothing(string step, string body)
    {
        using var notion = new FakeNotion();
        notion.Override = request => request.Step == step ? new FakeNotion.Reply(200, body) : null;
        await using var api = await StartAsync(notion);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, "notion_answer_unreadable"), (failure.Class, failure.Code));
        Assert.DoesNotContain("page", notion.Steps);
        Assert.DoesNotContain("comment", notion.Steps);
    }

    /// <summary>The database is named by its link as the browser shows it, or by its id with dashes or without.</summary>
    [Theory]
    [InlineData("https://app.notion.com/p/Positive-replies-1a44be1209534631b4989e5817518db8?v=2b55be1209534631b4989e5817518db9")]
    [InlineData("https://www.notion.so/kavali/1a44be1209534631b4989e5817518db8?v=2b55be1209534631b4989e5817518db9")]
    [InlineData("1a44be12-0953-4631-b498-9e5817518db8")]
    public async Task The_database_is_named_by_its_link_or_its_id(string written)
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion, database: written);

        Assert.Equal("written", Outcome(await HandAsync(api, Reply(await PersonAsync(api)))));
    }

    [Theory]
    [InlineData(null, FakeNotion.Database, "notion_token_missing")]
    [InlineData(Token, null, "notion_database_missing")]
    [InlineData(Token, "Positive replies", "notion_database_invalid")]
    public async Task A_setting_missing_or_unusable_is_permanent_and_nothing_is_sent(string? token, string? database, string code)
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion, token, database);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((FailureClass.Permanent, code), (failure.Class, failure.Code));
        Assert.Empty(notion.Requests);
    }

    /// <summary>Each line that names nobody Notion could hold is skipped before any request, by its own reason.</summary>
    [Theory]
    [InlineData("no contact on the line", "no_contact_on_line")]
    [InlineData("a contact Jason does not hold", "contact_not_in_jason")]
    [InlineData("a contact with no email", "no_email")]
    [InlineData("an opt-out of a phone number", "channel_not_email")]
    public async Task A_line_with_no_address_to_find_is_skipped_by_its_reason(string shape, string reason)
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion);
        var line = shape switch
        {
            "no contact on the line" => Reply(null),
            "a contact Jason does not hold" => Reply("cnt_01K0NOBODY000000000000001"),
            "a contact with no email" => Reply(await PersonAsync(api, email: null)),
            _ => OptOut("phone", "+13125550118"),
        };

        var envelope = Envelope(await HandAsync(api, line));

        Assert.Equal($$$"""{"notion":{"outcome":"skipped","reason":"{{{reason}}}"}}""", envelope.ToJsonString());
        Assert.Empty(notion.Requests);
    }

    /// <summary>A read of the person whose answer was lost or late is safe to repeat: transient, under the door's own code.</summary>
    [Theory]
    [InlineData("runtime_answer_lost")]
    [InlineData("runtime_timeout")]
    public async Task A_read_of_the_person_whose_answer_did_not_come_is_transient(string code)
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion, doorFails: code);

        var failure = Failure(await HandAsync(api, Reply(await PersonAsync(api))));

        Assert.Equal((FailureClass.Transient, code), (failure.Class, failure.Code));
        Assert.Empty(notion.Requests);
    }

    /// <summary>A verdict says whose it is: a person's only where the actor is one and the chat marker is not on it.</summary>
    [Theory]
    [InlineData(false, "A verdict recorded by a person on the reply")]
    [InlineData(true, "Jason's verdict on the reply")]
    public async Task A_verdict_says_whose_it_is(bool confined, string opening)
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion);
        var line = Reply(await PersonAsync(api), edit: line =>
        {
            line["actor"] = new JsonObject { ["type"] = "human", ["id"] = "somebody" };
            if (confined)
            {
                line["new"]!["confined"] = true;
            }
        });

        Envelope(await HandAsync(api, line));

        var lines = Assert.Single(notion.Comments).Text.Split('\n');
        Assert.StartsWith(opening, lines[1], StringComparison.Ordinal);
        Assert.Equal(confined, lines.Contains("Recorded under Jason's chat marker, not as a person's own verdict."));
    }

    /// <summary>A comment longer than Notion's 2000 characters for a text is cut, and its marker stays whole.</summary>
    [Fact]
    public async Task A_text_past_notions_limit_is_cut_and_the_marker_is_kept()
    {
        using var notion = new FakeNotion();
        await using var api = await StartAsync(notion);
        var line = Reply(await PersonAsync(api), edit: line => line["campaign_name"] = new string('n', 3000));

        Assert.Equal("written", Outcome(await HandAsync(api, line)));

        var text = Assert.Single(notion.Comments).Text;
        Assert.Equal(2000, text.Length);
        Assert.EndsWith("\n" + Marker(line), text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Through the real subscription runner, a verdict recorded through the API makes the page and its comment, and a rewind
    /// writes nothing more. The token, given by the environment, the address, the name and the company are in no line of the
    /// invocations' stderr, no log file, no run record, no envelope and no URL, where the host's own lines about the requests are.
    /// </summary>
    [Fact]
    public async Task Through_the_runner_a_verdict_is_written_once_and_no_secret_and_no_person_is_in_any_record()
    {
        using var notion = new FakeNotion();
        Environment.SetEnvironmentVariable(TokenVariable, Token);
        try
        {
            await using var api = await StartAsync(notion, token: null);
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
                    category = "meeting_booked",
                    confidence = 0.9,
                    reaction = "none",
                    actor = new { type = "human", id = "somebody" },
                },
                Ct);

            var first = await TakeAsync(api);
            await api.PostOkAsync<JsonObject>(Operations.SubscriptionRewind, new { kind = "reply_classified", line = verdict.Id, actor = new { type = "human", id = "somebody" } }, Ct);
            var second = await TakeAsync(api);

            Assert.Equal((SubscriptionRunStatus.Succeeded, "written"), (first.Status, first.Envelope!["notion"]!["outcome"]!.GetValue<string>()));
            Assert.Equal((SubscriptionRunStatus.Succeeded, "already_written"), (second.Status, second.Envelope!["notion"]!["outcome"]!.GetValue<string>()));
            Assert.Equal("Ada Okafor", Assert.Single(notion.Pages).Title);
            Assert.StartsWith("Meeting booked.\nA verdict recorded by a person on the reply", Assert.Single(notion.Comments).Text, StringComparison.Ordinal);

            var stderr = Files(api.Resolve<JasonPaths>().PluginWorkDirectory);
            Assert.Contains("\"http\"", stderr, StringComparison.Ordinal);
            Assert.Contains("/v1/comments", stderr, StringComparison.Ordinal);
            Assert.Contains("already written", stderr, StringComparison.Ordinal);
            var logs = Files(api.Paths.LogsDirectory);
            Assert.NotEmpty(logs);
            var records = stderr + logs + first.Handlers.ToJsonString() + second.Handlers.ToJsonString() + first.Envelope.ToJsonString() + second.Envelope.ToJsonString()
                + string.Concat(notion.Requests.Select(request => request.Path + request.Query));
            Assert.All([Token, Email, "kavali", "Okafor"], secret => Assert.DoesNotContain(secret, records, StringComparison.OrdinalIgnoreCase));
            Assert.All(notion.Requests, request =>
            {
                Assert.Equal($"Bearer {Token}", request.Headers["Authorization"]);
                Assert.DoesNotContain(Token, request.Body, StringComparison.Ordinal);
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, null);
        }
    }

    private static async Task<SubscriptionRun> TakeAsync(RuntimeApiFixture api)
    {
        await api.Resolve<SubscriptionRunner>().RunNextAsync("reply_classified", Ct);
        using var scope = api.Runtime.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return await db.SubscriptionRuns.AsNoTracking().OrderBy(run => run.Id).LastAsync(Ct);
    }

    /// <summary>
    /// The shipped package asks for Notion's one host, its token's variable, the read family and its two kinds, and nothing
    /// else; and the most requests one line takes fit within its time.
    /// </summary>
    [Fact]
    public async Task The_shipped_package_asks_only_for_what_its_code_uses()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(PluginKind.Subscriber, plugin.Manifest.Kind);
        Assert.Equal("1.0.0", plugin.Manifest.Version);
        Assert.Equal(["api.notion.com"], plugin.Manifest.Capabilities.Http!.Hosts);
        Assert.False(plugin.Manifest.Capabilities.Http.AnyGrantedHost);
        Assert.Equal([TokenVariable], plugin.Manifest.Capabilities.Env!.Variables);
        Assert.Equal([OperationFamilies.Read], plugin.Manifest.Capabilities.Api!.Families);
        Assert.Null(plugin.Manifest.Capabilities.Exec);
        Assert.Null(plugin.Manifest.Capabilities.Files);
        Assert.Equal(["reply_classified", "suppression_added"], plugin.Manifest.Subscriptions);

        var code = File.ReadAllText(Path.Combine(Shipped, "main.js"));
        Assert.Single(Regex.Matches(code, "host\\.http\\("));
        Assert.Equal(["contact.get"], Regex.Matches(code, "host\\.call\\(\"([a-z_.]+)\"").Select(match => match.Groups[1].Value).Distinct());

        // The database, its properties, two queries, every page of the comments and the comment.
        var perCall = int.Parse(Assert.Single(Regex.Matches(code, "timeout_ms: ([0-9]+)")).Groups[1].Value, CultureInfo.InvariantCulture);
        var pages = int.Parse(Regex.Match(code, "const PAGES = ([0-9]+);").Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True((4 + pages + 1) * perCall < plugin.Manifest.Limits.TimeoutMs);
    }

    /// <summary>
    /// The README says first that nothing has run against Notion itself, names the property, the capabilities and the version,
    /// every failure code and every skip reason, and gives each unproven fact its step.
    /// </summary>
    [Fact]
    public void The_readme_says_what_is_unproven_what_to_grant_and_every_code_and_reason()
    {
        var root = Path.Combine(RepositoryTree.Root(), "plugins", Id);
        var readme = File.ReadAllText(Path.Combine(root, "README.md")).ReplaceLineEndings("\n");
        var code = File.ReadAllText(Path.Combine(root, "main.js"));

        var opening = readme[..readme.IndexOf("\n## ", StringComparison.Ordinal)];
        Assert.Contains("**Proven against Notion's documentation only, not yet against the real service.**", opening, StringComparison.Ordinal);
        Assert.All(
            ["Read content", "Insert content", "Read comments", "Insert comments", "`Email`", "`2026-12-01`", "https://developers.notion.com/reference/versioning", "jason plugin install notion"],
            word => Assert.Contains(word, readme, StringComparison.Ordinal));
        Assert.Contains("const VERSION = \"2026-12-01\";", code, StringComparison.Ordinal);
        var codes = Regex.Matches(code, "\"(notion_[a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        var reasons = Regex.Matches(code, "skip(?:ped\\(input, |: )\"([a-z_]+)\"").Select(match => match.Groups[1].Value).Distinct().ToList();
        Assert.Equal((16, 5), (codes.Count, reasons.Count));
        Assert.All(codes.Concat(reasons), word => Assert.Contains($"`{word}`", readme, StringComparison.Ordinal));
        var unproven = readme[readme.IndexOf("\n## Not yet proven against Notion\n", StringComparison.Ordinal)..];
        var items = Regex.Matches(unproven, "\n[0-9]+\\. \\*\\*").Count;
        Assert.True(items >= 6, unproven);
        Assert.Equal(items, Regex.Matches(unproven, "Step: ").Count);
    }

    /// <summary>A package's version is its content: the shipped package's digest is the last line of the list beside it.</summary>
    [Fact]
    [Critical(Family.R1, "a package's version is its content")]
    public void The_package_is_the_digest_its_version_has_on_the_list()
    {
        var root = RepositoryTree.Root();
        var package = Path.Combine(root, "plugins", Id);
        var version = YamlToJson.Convert(File.ReadAllText(Path.Combine(package, "plugin.yaml")))!["version"]!.GetValue<string>();
        var line = $"{version} {PackageDigest.Compute(package).Digest}";

        var path = Path.Combine(root, "plugins", "notion.digests");
        var listed = File.Exists(path) ? File.ReadAllLines(path).Where(entry => entry.Length > 0 && !entry.StartsWith('#')).ToList() : [];

        Assert.All(listed, entry => Assert.Matches("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*) sha256:[0-9a-f]{64}$", entry));
        Assert.True(
            listed.Count > 0 && listed[^1] == line,
            $"The last line of plugins/notion.digests is the shipped package's. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
        Assert.StartsWith("1.0.0 sha256:", listed[0], StringComparison.Ordinal);
        Assert.Equal(listed.Count, listed.Select(entry => entry.Split(' ')[0]).Distinct(StringComparer.Ordinal).Count());
    }
}
