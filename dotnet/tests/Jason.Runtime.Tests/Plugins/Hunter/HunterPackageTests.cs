using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Execution;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Documentation;
using Jason.Runtime.Tests.Integration;
using Jason.Runtime.Tests.Plugins.Invocation;
using Jason.Runtime.Tests.Plugins.Reply;
using Jason.Runtime.Tests.Routing;

namespace Jason.Runtime.Tests.Plugins.Hunter;

/// <summary>
/// The Hunter provider through the real plugin host, against <see cref="FakeHunter"/>, a stand-in shaped from Hunter's
/// published reference, https://hunter.io/api-documentation/v2. The package is copied with its one host and its API's base
/// replaced by the stand-in's.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class HunterPackageTests
{
    private const string Id = "hunter";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Key = "hunter-jason-test-key-0123456789abcdef";

    private const string Search = "audience.search";
    private const string Preview = "audience.preview";
    private const string Availability = "audience.availability";
    private const string Cancel = "audience.search_cancel";
    private const string Status = "audience.search_status";
    private const string WorkItem = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRH";
    private const string First = "northwind.example";
    private const string Second = "kavali.example";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FakeHunter TwoCompanies() => new FakeHunter()
        .With(First, "lena.novak", "Lena", "Novak", linkedin: "lena-novak", phone: "+13125550118")
        .With(First, "ivo.marek", "Ivo", "Marek", "Controller", "finance")
        .With(Second, "ada.okafor", "Ada", "Okafor");

    /// <summary>
    /// A search asks each company in the definition's order, for people and not shared mailboxes, with the filters in Hunter's
    /// own names and the key in the X-API-KEY header alone, and answers every person in the one shape: Hunter's record without
    /// its sources, and an identifier that is no address (https://hunter.io/api-documentation/v2, Domain Search).
    /// </summary>
    [Fact]
    public async Task A_search_asks_each_company_and_answers_its_people_finished()
    {
        using var hunter = TwoCompanies();
        await using var api = await StartAsync(hunter);
        var definition = Definition(First, Second);
        definition["department"] = new JsonArray("operations", "finance");
        definition["job_titles"] = new JsonArray("Head of Operations", "Controller");
        definition["decision_maker"] = true;

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(definition, 10, perCompany: 2))));

        Assert.Equal(("finished", 3), ((string?)item["status"], (int)item["found"]!));
        Assert.Null(item["reference"]);
        var people = item["people"]!.AsArray();
        Assert.Equal(["Lena", "Ivo", "Ada"], people.Select(person => (string?)person!["first_name"]));
        var lena = people[0]!;
        Assert.Equal(
            ["email lena.novak@northwind.example", "phone +13125550118", "linkedin https://www.linkedin.com/in/lena-novak"],
            lena["channels"]!.AsArray().Select(channel => (string?)channel!["channel"] + " " + (string?)channel["value"]));
        Assert.Equal(
            ("Head of Operations", "Company of " + First, First),
            ((string?)lena["title"], (string?)lena["company"]!["name"], (string?)lena["company"]!["domain"]));
        Assert.Matches("^email-[0-9a-f]{28}$", (string?)lena["external_id"]);
        Assert.Equal(3, people.Select(person => (string?)person!["external_id"]).Distinct().Count());
        var raw = JsonNode.Parse((string)lena["raw"]!)!.AsObject();
        Assert.Equal(92, (int)raw["confidence"]!);
        Assert.False(raw.ContainsKey("sources"));

        Assert.Equal([First, Second], hunter.Requests.Select(request => request.Parameters["domain"]));
        Assert.All(hunter.Requests, request =>
        {
            Assert.Equal("/v2/domain-search", request.Path);
            Assert.Equal(Key, request.Headers["X-API-KEY"]);
            Assert.DoesNotContain(Key, request.Query, StringComparison.Ordinal);
            Assert.Equal(
                ("personal", "operations,finance", "Head of Operations,Controller", "true"),
                (request.Parameters["type"], request.Parameters["department"], request.Parameters["job_titles"], request.Parameters["decision_maker"]));
        });
    }

    /// <summary>
    /// The count bounds the spending: one person of a company where nothing else is said, no more asked for than are still
    /// wanted, and no company asked once the count is reached.
    /// </summary>
    [Theory]
    [InlineData(1, null, "1", 1)]
    [InlineData(5, null, "1 1", 2)]
    [InlineData(3, 2, "2 1", 3)]
    public async Task The_count_and_the_people_per_company_bound_what_is_asked(int count, int? perCompany, string limits, int found)
    {
        using var hunter = TwoCompanies();
        await using var api = await StartAsync(hunter);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(Definition(First, Second), count, perCompany))));

        Assert.Equal(limits, string.Join(' ', hunter.Requests.Select(request => request.Parameters["limit"])));
        Assert.Equal(found, item["people"]!.AsArray().Count);
    }

    /// <summary>A free plan refuses more than ten of one company (pagination_error), so ten are asked for instead, from there on.</summary>
    [Fact]
    public async Task A_free_plan_is_asked_for_ten_of_a_company()
    {
        using var hunter = TwoCompanies();
        hunter.Free = true;
        await using var api = await StartAsync(hunter);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(Definition(First, Second), 100, perCompany: 50))));

        Assert.Equal(["50", "10", "10"], hunter.Requests.Select(request => request.Parameters["limit"]));
        Assert.Equal(3, item["people"]!.AsArray().Count);
    }

    /// <summary>
    /// A thousand people with their records pass what the runtime accepts as one result: nobody paid for is dropped, and the
    /// records are left out from the last person back.
    /// </summary>
    [Fact]
    public async Task A_thousand_people_fit_one_result()
    {
        using var hunter = new FakeHunter();
        var domains = Enumerable.Range(0, 10).Select(at => string.Create(CultureInfo.InvariantCulture, $"company{at}.example")).ToArray();
        foreach (var domain in domains)
        {
            for (var at = 0; at < 100; at++)
            {
                hunter.With(domain, "person" + at.ToString(CultureInfo.InvariantCulture), "Zoë", "Müller", "Größte Führungskraft", sources: 20);
            }
        }

        await using var api = await StartAsync(hunter);

        var result = await InvokeAsync(api, Search, SearchInput(Definition(domains), 1000, perCompany: 100));

        var people = Item(ReplyOperations.Succeeded(Search, result))["people"]!.AsArray();
        Assert.Equal(1000, people.Count);
        Assert.NotNull(people[0]!["raw"]);
        Assert.Null(people[999]!["raw"]);
    }

    /// <summary>
    /// The largest search a definition and a count allow, fifty companies and a thousand people with twenty sources each, on a
    /// repeat that reads the account first and a plan that refuses the first page, ends inside the memory the package asks for:
    /// the plugin host counts every answer read against it.
    /// </summary>
    [Fact]
    public async Task The_largest_search_ends_inside_the_package_s_memory()
    {
        using var hunter = new FakeHunter();
        var domains = Enumerable.Range(0, 50).Select(at => string.Create(CultureInfo.InvariantCulture, $"company{at}.example")).ToArray();
        foreach (var domain in domains)
        {
            for (var at = 0; at < 20; at++)
            {
                hunter.With(domain, "person" + at.ToString(CultureInfo.InvariantCulture), "Zoë", "Müller", sources: 20);
            }
        }

        await using var api = await StartAsync(hunter);

        var result = await InvokeAsync(api, Search, SearchInput(Definition(domains), 1000, perCompany: 20), attempt: 2, unsettledSince: DateTimeOffset.UtcNow);

        Assert.Equal(20 * 50, Item(ReplyOperations.Succeeded(Search, result))["people"]!.AsArray().Count);
    }

    /// <summary>
    /// Each way Hunter's first answer can go wrong, in the contract's code: by Hunter's reference 401 is a key it does not
    /// accept, 403 its rate limit and 429 its usage limit (https://hunter.io/api-documentation/v2, Errors). Hunter's own
    /// words, which may quote the request, reach no message.
    /// </summary>
    [Theory]
    [InlineData(401, "authentication_failed", "provider_blocked", FailureClass.Blocked, "credential")]
    [InlineData(429, "usage_limit", "provider_blocked", FailureClass.Blocked, "billing")]
    [InlineData(429, null, "rate_limited", FailureClass.Transient, null)]
    [InlineData(403, "rate_limited", "rate_limited", FailureClass.Transient, null)]
    [InlineData(500, null, "provider_unavailable", FailureClass.Transient, null)]
    [InlineData(400, "invalid_department", "definition_rejected", FailureClass.Validation, null)]
    [InlineData(404, "not_found", "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(302, null, "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(200, null, "provider_answer_lost", FailureClass.Ambiguous, null)]
    [InlineData(-1, null, "provider_answer_lost", FailureClass.Ambiguous, null)]
    public async Task A_refusal_is_the_contract_s(int status, string? id, string code, FailureClass failure, string? block)
    {
        using var hunter = TwoCompanies();
        hunter.Override = (_, _) => status == -1 ? FakeHunter.Reply.Lost
            : id is null ? new FakeHunter.Reply(status, "<html>not Hunter's</html>")
            : FakeHunter.Error(status, id, "about lena.novak@northwind.example");
        await using var api = await StartAsync(hunter);

        foreach (var (operation, input) in new[] { (Search, SearchInput(Definition(First), 5)), (Preview, PreviewInput(Definition(First))) })
        {
            var error = ReplyOperations.Failed(operation, await InvokeAsync(api, operation, input));

            Assert.Equal((code, failure), (error.Code, error.Class));
            Assert.DoesNotContain("lena.novak", error.Message, StringComparison.Ordinal);
            if (block is not null)
            {
                Assert.Equal($$"""{"scope":"account","reason":"{{block}}"}""", ReplyOperations.Blocked(error));
            }
        }

        Assert.Equal(2, hunter.Requests.Count);
    }

    /// <summary>
    /// The first answer lost says the search may have happened; the repeat makes the same requests, which Hunter does not
    /// charge for again, and answers everyone.
    /// </summary>
    [Fact]
    public async Task A_repeat_after_a_lost_answer_finds_the_same_people_and_spends_nothing_twice()
    {
        using var hunter = TwoCompanies();
        hunter.Override = (_, number) => number == 1 ? FakeHunter.Reply.Lost : null;
        await using var api = await StartAsync(hunter);
        var before = DateTimeOffset.UtcNow;

        var lost = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(Definition(First, Second), 5)));
        var repeat = await InvokeAsync(api, Search, SearchInput(Definition(First, Second), 5), attempt: 2, unsettledSince: before);

        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous), (lost.Code, lost.Class));
        var people = Item(ReplyOperations.Succeeded(Search, repeat))["people"]!.AsArray();
        Assert.Equal(["Lena", "Ada"], people.Select(person => (string?)person!["first_name"]));
        Assert.Equal(2, hunter.Spent);
        Assert.Equal(
            ["/v2/domain-search", "/v2/account", "/v2/domain-search", "/v2/domain-search"],
            hunter.Requests.Select(request => request.Path));
    }

    /// <summary>Where the billing period may have renewed since the lost answer, the repeat could be charged, so nothing is searched.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-3, 5)]
    [InlineData(15, 40)]
    public async Task A_repeat_that_could_be_charged_again_searches_nothing(int resetInDays, int lostDaysAgo)
    {
        using var hunter = TwoCompanies();
        hunter.ResetDate = DateTime.UtcNow.AddDays(resetInDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await using var api = await StartAsync(hunter);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(
            api, Search, SearchInput(Definition(First), 5), attempt: 2, unsettledSince: DateTimeOffset.UtcNow.AddDays(-lostDaysAgo)));

        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous), (error.Code, error.Class));
        Assert.Contains("charged again", error.Message, StringComparison.Ordinal);
        Assert.Equal(["/v2/account"], hunter.Requests.Select(request => request.Path));
    }

    /// <summary>
    /// Whatever goes wrong once a company was charged for, the search ends with the people already paid for: the credits spent,
    /// an answer lost or unreadable, a limit, Hunter down, the key refused. One company Hunter refuses is passed over.
    /// </summary>
    [Theory]
    [InlineData(429, "usage_limit", 2, "Lena")]
    [InlineData(-1, null, 2, "Lena")]
    [InlineData(200, null, 2, "Lena")]
    [InlineData(403, "rate_limited", 2, "Lena")]
    [InlineData(503, null, 2, "Lena")]
    [InlineData(401, "authentication_failed", 2, "Lena")]
    [InlineData(400, "wrong_params", 3, "Lena Ada")]
    public async Task People_already_paid_for_are_kept(int status, string? id, int requests, string names)
    {
        using var hunter = TwoCompanies();
        hunter.Override = (_, number) => number != 2 ? null
            : status == -1 ? FakeHunter.Reply.Lost
            : id is null ? new FakeHunter.Reply(status, "<html>not Hunter's</html>")
            : FakeHunter.Error(status, id);
        await using var api = await StartAsync(hunter);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(Definition(First, "refused.example", Second), 5))));

        Assert.Equal(names, string.Join(' ', item["people"]!.AsArray().Select(person => (string?)person!["first_name"])));
        Assert.Equal(requests, hunter.Requests.Count);
    }

    /// <summary>A search whose time runs out after a company was charged for ends with the people it has, and asks for no more.</summary>
    [Fact]
    public async Task People_already_paid_for_are_kept_when_the_time_runs_out()
    {
        using var hunter = TwoCompanies();
        hunter.Override = (_, _) =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(11));
            return null;
        };
        await using var api = await StartAsync(hunter);

        var result = await InvokeAsync(api, Search, SearchInput(Definition(First, Second), 5), timeout: TimeSpan.FromSeconds(30));

        var person = Assert.Single(Item(ReplyOperations.Succeeded(Search, result))["people"]!.AsArray());
        Assert.Equal("Lena", (string?)person!["first_name"]);
        Assert.Single(hunter.Requests);
    }

    /// <summary>
    /// A preview is the free count and never a search: whole, or by one of the two breakdowns Hunter gives; a definition the
    /// free count cannot answer has no estimate (https://hunter.io/api-documentation/v2, Email Count).
    /// </summary>
    [Theory]
    [InlineData(null, null, 5, 3, 2)]
    [InlineData(null, null, null, 2, 2)]
    [InlineData("department", "finance", 5, 1, 1)]
    [InlineData("seniority", "senior", 5, 3, 2)]
    [InlineData("job_titles", "Controller", 5, null, null)]
    public async Task A_preview_counts_for_free(string? filter, string? value, int? perCompany, int? count, int? companies)
    {
        using var hunter = TwoCompanies();
        await using var api = await StartAsync(hunter);
        var definition = Definition(First, Second, "nobody.example");
        if (filter is not null)
        {
            definition[filter] = new JsonArray(value);
        }

        var result = ReplyOperations.Succeeded(Preview, await InvokeAsync(api, Preview, PreviewInput(definition, perCompany)));

        Assert.Equal((count, companies), ((int?)result["count"], (int?)result["companies"]));
        Assert.Empty(result["sample"]!.AsArray());
        Assert.All(hunter.Requests, request => Assert.Equal("/v2/email-count", request.Path));
        Assert.Equal(0, hunter.Spent);
    }

    /// <summary>The credits left, of one pool or of the searches counted apart; less than one is an account that cannot search.</summary>
    [Theory]
    [InlineData(true, 12.5, true, "credits")]
    [InlineData(true, 0.5, false, "credits")]
    [InlineData(false, 7, true, "searches")]
    public async Task Availability_says_the_credits_left(bool onePool, double left, bool available, string unit)
    {
        using var hunter = new FakeHunter { OnePool = onePool, Remaining = left };
        await using var api = await StartAsync(hunter);

        var result = ReplyOperations.Succeeded(
            Availability, await InvokeAsync(api, Availability, new JsonObject { ["args"] = new JsonObject(), ["campaign"] = Campaign() }));

        Assert.Equal((available, available ? null : "no_credits"), ((bool)result["available"]!, (string?)result["reason"]));
        Assert.Equal((left, unit), ((double)result["credits"]!["balance"]!, (string?)result["credits"]!["currency"]));
    }

    /// <summary>
    /// A search ends inside its call, so there is none to read or stop, and Hunter's API lists no values for its filters:
    /// each is answered without a request, as its contract says.
    /// </summary>
    [Fact]
    public async Task The_operations_hunter_has_nothing_for_ask_it_nothing()
    {
        using var hunter = new FakeHunter();
        await using var api = await StartAsync(hunter);
        var read = new JsonObject
        {
            ["args"] = new JsonObject { ["search"] = WorkItem, ["limit"] = 10 },
            ["search"] = new JsonObject { ["work_item"] = WorkItem, ["reference"] = "r", ["cursor"] = null },
            ["campaign"] = Campaign(),
        };
        var stop = new JsonObject
        {
            ["args"] = new JsonObject { ["search"] = WorkItem },
            ["search"] = new JsonObject { ["work_item"] = WorkItem, ["reference"] = "r" },
            ["campaign"] = Campaign(),
        };
        var values = new JsonObject
        {
            ["args"] = new JsonObject { ["filter"] = "department", ["query"] = string.Empty, ["limit"] = 10 },
            ["campaign"] = Campaign(),
        };

        Assert.Equal("search_not_found", ReplyOperations.Failed(Status, await InvokeAsync(api, Status, read)).Code);
        Assert.Equal("search_not_found", ReplyOperations.Failed(Cancel, await InvokeAsync(api, Cancel, stop)).Code);
        Assert.Equal(
            """{"items":[{"status":"already_ended","ended_as":null}]}""",
            ReplyOperations.Succeeded(Cancel, await InvokeAsync(api, Cancel, stop, attempt: 2)).ToJsonString());
        Assert.Equal(
            "capability_not_offered",
            ReplyOperations.Failed("audience.filter_values", await InvokeAsync(api, "audience.filter_values", values)).Code);
        Assert.Empty(hunter.Requests);
    }

    /// <summary>Without a key nothing is asked, and the failure says where one goes.</summary>
    [Fact]
    public async Task Without_a_key_nothing_is_asked()
    {
        using var hunter = TwoCompanies();
        await using var api = await StartAsync(hunter, key: null);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(Definition(First), 5)));

        Assert.Equal(("unauthorized", FailureClass.Permanent), (error.Code, error.Class));
        Assert.Contains("api_key", error.Message, StringComparison.Ordinal);
        Assert.Empty(hunter.Requests);
    }

    /// <summary>
    /// The key, a person's address, name and number, and the companies asked about reach no file a run writes: not the plugin
    /// host's lines, which are there and name the requests by their path, nor the runtime's log.
    /// </summary>
    [Fact]
    public async Task No_key_and_no_person_reaches_a_log()
    {
        using var hunter = TwoCompanies();
        hunter.Override = (_, number) => number == 3 ? FakeHunter.Error(400, "wrong_params", "lena.novak@northwind.example " + Key) : null;
        await using var api = await StartAsync(hunter);

        ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(Definition(First, Second), 5, perCompany: 2)));
        ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(Definition(First), 5)));

        var written = Files(api.Resolve<JasonPaths>().PluginWorkDirectory);
        Assert.Contains("/v2/domain-search", written, StringComparison.Ordinal);
        Assert.Contains("searched Hunter", written, StringComparison.Ordinal);
        var logs = Files(api.Paths.LogsDirectory);
        Assert.NotEmpty(logs);
        foreach (var text in new[] { written, logs })
        {
            foreach (var secret in new[] { Key, "lena.novak", "Lena", "Novak", "ada.okafor", "3125550118", First })
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>
    /// The definition is held to the package's schema before Hunter is asked, through the Runtime API over the one route a
    /// person sets, and a definition of the shape is previewed over the same route.
    /// </summary>
    [Theory]
    [InlineData("""{"domains":["northwind.example"]}""", null)]
    [InlineData("{}", "/definition/domains")]
    [InlineData("""{"domains":["https://northwind.example/"]}""", "/definition/domains/0")]
    [InlineData("""{"domains":["northwind.example"],"department":["finances"]}""", "/definition/department/0")]
    [InlineData("""{"domains":["northwind.example"],"job_titles":["Head, Sales"]}""", "/definition/job_titles/0")]
    [InlineData("""{"domains":["northwind.example"],"industry":["Logistics"]}""", "/definition/industry")]
    public async Task A_definition_is_held_to_the_schema_over_the_route(string definition, string? pointer)
    {
        using var hunter = TwoCompanies();
        await using var api = await StartAsync(
            hunter, prepare: paths => TestRoutes.WriteGlobal(paths, """{"Operations":{"audience.search":{"Plugin":"hunter"}}}"""));
        var campaign = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Q3 founders" }, Ct)).Id;
        var body = new { campaign_id = campaign, definition = JsonNode.Parse(definition) };

        if (pointer is null)
        {
            Assert.Equal(1, (await api.PostOkAsync<AudiencePreviewResponse>(Operations.AudiencePreview, body, Ct)).Count);
            return;
        }

        var refused = await api.PostErrorAsync(Operations.AudiencePreview, body, HttpStatusCode.BadRequest, Ct);
        Assert.Equal(AttemptErrors.DefinitionInvalid, refused.Code);
        Assert.Contains(pointer, refused.Details!.Select(detail => detail.Field));
        Assert.Empty(hunter.Requests);
    }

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

        var listed = File.ReadAllLines(Path.Combine(root, "plugins", Id + ".digests"))
            .Where(entry => entry.Length > 0 && !entry.StartsWith('#'))
            .ToList();

        Assert.All(listed, entry => Assert.Matches(new Regex("^[0-9]+\\.[0-9]+\\.[0-9]+ sha256:[0-9a-f]{64}$"), entry));
        Assert.StartsWith("1.0.0 sha256:", listed[0], StringComparison.Ordinal);
        Assert.Equal(listed.Count, listed.Select(entry => entry.Split(' ')[0]).Distinct(StringComparer.Ordinal).Count());
        Assert.True(listed[^1] == line, $"Append this line to plugins/{Id}.digests, after the last edit to the package:{Environment.NewLine}{line}");
    }

    private static Task<RuntimeApiFixture> StartAsync(FakeHunter hunter, string? key = Key, Action<JasonPaths>? prepare = null) =>
        PluginInvokerTests.StartAsync(paths =>
        {
            var root = paths.PluginPackageDirectory(Id);
            TestPlugins.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id), root);
            Replace(Path.Combine(root, "plugin.yaml"), "hosts: [api.hunter.io]", $"hosts: [{hunter.HostKey}]");
            Replace(Path.Combine(root, "main.js"), "\"https://api.hunter.io/v2\"", $"\"http://{hunter.HostKey}/v2\"");
            TestPlugins.Grant(paths, Id, http: [hunter.HostKey]);
            if (key is not null)
            {
                var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
                settings["Plugins"]!["Config"] = new JsonObject { [Id] = new JsonObject { ["api_key"] = key } };
                File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
            }

            prepare?.Invoke(paths);
        });

    private static void Replace(string file, string from, string to)
    {
        var text = File.ReadAllText(file);
        var edited = text.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(text, edited);
        File.WriteAllText(file, edited);
    }

    /// <summary>One invocation, its input held to the operation's document first, as the claim holds it.</summary>
    private static Task<PluginInvocationResult> InvokeAsync(
        RuntimeApiFixture api, string operation, JsonObject input, int attempt = 1, DateTimeOffset? unsettledSince = null, TimeSpan? timeout = null)
    {
        Assert.Empty(OperationCatalog.Find(operation)!.CheckInput(input, PatternTiming.Default));
        return PluginInvokerTests.InvokeAsync(
            api,
            new PluginInvocationRequest(
                Id,
                operation,
                input,
                null,
                CorrelationId: "att_01K0HUNTEREVERYOPERATION",
                AttemptId: "att_01K0HUNTEREVERYOPERATION",
                AttemptNumber: attempt,
                WorkItemId: WorkItem,
                CampaignId: "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
                Timeout: timeout,
                UnsettledSince: unsettledSince),
            Ct);
    }

    private static JsonObject Item(JsonObject result) => result["items"]![0]!.AsObject();

    private static JsonObject Definition(params string[] domains) =>
        new() { ["domains"] = new JsonArray([.. domains.Select(domain => (JsonNode)domain)]) };

    private static JsonObject Campaign() => new()
    {
        ["id"] = "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
        ["name"] = "Q3 founders",
        ["status"] = "active",
        ["external_ids"] = new JsonObject(),
    };

    private static JsonObject SearchInput(JsonObject definition, int count, int? perCompany = null)
    {
        var input = PreviewInput(definition, perCompany);
        input["args"]!["count"] = count;
        input["idempotency_key"] = WorkItem;
        return input;
    }

    private static JsonObject PreviewInput(JsonObject definition, int? perCompany = null)
    {
        var args = new JsonObject { ["definition"] = definition.DeepClone() };
        if (perCompany is { } most)
        {
            args["people_per_company"] = most;
        }

        return new JsonObject { ["args"] = args, ["definition"] = definition.DeepClone(), ["campaign"] = Campaign() };
    }

    private static string Files(string directory) =>
        Directory.Exists(directory)
            ? string.Concat(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
            : string.Empty;
}
