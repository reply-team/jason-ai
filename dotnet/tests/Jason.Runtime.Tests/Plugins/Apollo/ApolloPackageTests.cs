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

namespace Jason.Runtime.Tests.Plugins.Apollo;

/// <summary>
/// The Apollo provider through the real plugin host, against <see cref="FakeApollo"/>, a stand-in shaped from
/// the published reference, https://docs.apollo.io/reference/people-api-search. The package is copied with its
/// one host and its API's base replaced by the stand-in's.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class ApolloPackageTests
{
    private const string Id = "apollo";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Key = "apollo-jason-test-key-0123456789abcdef";

    private const string Search = "audience.search";
    private const string Availability = "audience.availability";
    private const string Preview = "audience.preview";
    private const string Cancel = "audience.search_cancel";
    private const string Status = "audience.search_status";
    private const string WorkItem = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRH";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FakeApollo ThreePeople() => new FakeApollo()
        .With("lena-novak", "Lena", "Novak", "northwind")
        .With("ivo-marek", "Ivo", "Marek", "northwind")
        .With("ada-okafor", "Ada", "Okafor", "kavali");

    /// <summary>
    /// A search sends every filter as the reference names it, reveals the people it chose, sends the key in the x-api-key
    /// header alone, asks for no phone and no personal address, and answers every person in the one shape
    /// (https://docs.apollo.io/reference/people-api-search, https://docs.apollo.io/reference/bulk-people-enrichment).
    /// </summary>
    [Fact]
    public async Task A_search_asks_by_the_definition_and_answers_its_people_finished()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo);
        var definition = JsonNode.Parse(
            """
            {"job_titles":["Head of Operations"," head of operations "],"seniorities":["head","c_suite"],"places":["France","chicago"],
             "company_domains":["www.Northwind.example","kavali.example"],"industries":["Information Technology & Services"],
             "company_sizes":["51-200","10001+"],"company_places":["Ireland"]}
            """)!.AsObject();

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(definition, 10, perCompany: 5))));

        Assert.Equal(("finished", 3), ((string?)item["status"], (int)item["found"]!));
        Assert.Null(item["reference"]);
        var people = item["people"]!.AsArray();
        Assert.Equal(["lena-novak", "ivo-marek", "ada-okafor"], people.Select(person => (string?)person!["external_id"]));
        var lena = people[0]!;
        Assert.Equal(
            ["email lena-novak@northwind.example", "linkedin http://www.linkedin.com/in/lena-novak"],
            lena["channels"]!.AsArray().Select(channel => (string?)channel!["channel"] + " " + (string?)channel["value"]));
        Assert.Equal(
            ("northwind", "northwind.example", "160", "information technology & services"),
            ((string?)lena["company"]!["name"], (string?)lena["company"]!["domain"], (string?)lena["company"]!["size"], (string?)lena["company"]!["industry"]));
        Assert.Equal(("Lena", "Novak", "Paris, Ile-de-France, France"), ((string?)lena["first_name"], (string?)lena["last_name"], (string?)lena["location"]));
        var raw = JsonNode.Parse((string)lena["raw"]!)!.AsObject();
        Assert.Equal("lena-novak", (string?)raw["id"]);
        Assert.False(raw.ContainsKey("account"), "the workspace's own data on the company is not kept");

        Assert.Equal([FakeApollo.SearchPath, FakeApollo.RevealPath], apollo.Requests.Select(request => request.Path));
        var asked = apollo.Requests[0].Filters;
        Assert.Equal(
            [
                "contact_email_status[]=verified",
                "include_similar_titles=false",
                "organization_industries[]=information technology & services",
                "organization_locations[]=ireland",
                "organization_num_employees_ranges[]=51,200|10001,10000000",
                "page=1",
                "per_page=100",
                "person_locations[]=france|chicago",
                "person_seniorities[]=head|c_suite",
                "person_titles[]=head of operations",
                "q_organization_domains_list[]=northwind.example|kavali.example",
            ],
            asked.AllKeys.Order(StringComparer.Ordinal).Select(name => name + "=" + string.Join('|', asked.GetValues(name)!)));
        Assert.Equal(string.Empty, apollo.Requests[1].Query);
        Assert.Equal(
            """{"details":[{"id":"lena-novak"},{"id":"ivo-marek"},{"id":"ada-okafor"}]}""", apollo.Requests[1].Body);
        Assert.All(apollo.Requests, request =>
        {
            Assert.Equal(("POST", Key), (request.Method, request.Headers["x-api-key"]));
            Assert.DoesNotContain(Key, request.Query + request.Body, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// The limits are applied to the free answer: nobody over a company's limit, nobody without an address and nobody past
    /// the count is ever revealed, so each credit is a person taken.
    /// </summary>
    [Fact]
    public async Task Only_people_the_audience_takes_are_paid_for()
    {
        using var apollo = new FakeApollo();
        for (var at = 0; at < 130; at++)
        {
            apollo.With("crowd-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "northwind");
        }

        apollo.With("no-email", "Per", "Lund", "silent", email: null, hasEmail: false);
        for (var at = 0; at < 40; at++)
        {
            apollo.With("lone-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "company" + at.ToString(CultureInfo.InvariantCulture));
        }

        await using var api = await StartAsync(apollo);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 25))));

        Assert.Equal((25, 25), (apollo.Spent, (int)item["found"]!));
        Assert.Equal([10, 10, 5], apollo.Reveals.Select(request => request.Ids.Count));
        Assert.Equal(2, apollo.Searches.Count);
        var revealed = apollo.Reveals.SelectMany(request => request.Ids).ToList();
        Assert.Equal(revealed.Count, revealed.Distinct().Count());
        Assert.Equal(["crowd-0"], revealed.Where(id => id.StartsWith("crowd", StringComparison.Ordinal)));
        Assert.DoesNotContain("no-email", revealed);
    }

    /// <summary>A search whose pages shift and name somebody again does not pay for them again.</summary>
    [Fact]
    public async Task Nobody_is_revealed_twice()
    {
        using var apollo = new FakeApollo();
        for (var at = 0; at < 100; at++)
        {
            apollo.With("person-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "company" + at.ToString(CultureInfo.InvariantCulture));
        }

        string? first = null;
        await using var api = await StartAsync(apollo);
        apollo.Override = (request, number) =>
        {
            if (request.Path != FakeApollo.SearchPath)
            {
                return null;
            }

            first ??= PageOfAll(apollo);
            return number <= 2 ? new FakeApollo.Reply(200, first) : new FakeApollo.Reply(200, """{"total_entries":100,"people":[]}""");
        };

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 150))));

        Assert.Equal((100, 100, 3), (apollo.Spent, (int)item["found"]!, apollo.Searches.Count));
    }

    /// <summary>
    /// Somebody Apollo cannot match is null in its answer and free, so another is asked for in their place; two names of one
    /// company are found out by its identifier, and the second person is paid for and left out.
    /// </summary>
    [Fact]
    public async Task Somebody_unmatched_is_replaced_and_one_company_under_two_names_is_held_to_its_limit()
    {
        using var apollo = new FakeApollo()
            .With("gone", "Per", "Lund", "elsewhere", matched: false)
            .With("lena-novak", "Lena", "Novak", "northwind")
            .With("ivo-marek", "Ivo", "Marek", "northwind-group", organizationId: "org-northwind")
            .With("ada-okafor", "Ada", "Okafor", "kavali");
        await using var api = await StartAsync(apollo);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 3))));

        Assert.Equal(["lena-novak", "ada-okafor"], item["people"]!.AsArray().Select(person => (string?)person!["external_id"]));
        Assert.Equal([3, 1], apollo.Reveals.Select(request => request.Ids.Count));
        Assert.Equal(3, apollo.Spent);
    }

    /// <summary>Only a search that takes people without an address is given them, by their LinkedIn profile.</summary>
    [Fact]
    public async Task People_without_an_address_come_where_asked_for()
    {
        using var apollo = ThreePeople().With("per-lund", "Per", "Lund", "elsewhere", email: null);
        await using var api = await StartAsync(apollo);
        var input = SearchInput(HeadsOfOperations(), 10);
        input["args"]!["include_without_email"] = true;

        var people = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, input)))["people"]!.AsArray();

        Assert.Null(apollo.Searches[0].Filters["contact_email_status[]"]);
        Assert.Equal(
            ["email linkedin", "email linkedin", "linkedin"],
            people.Select(person => string.Join(' ', person!["channels"]!.AsArray().Select(channel => (string?)channel!["channel"]))));
    }

    /// <summary>
    /// Apollo sends a phone number to a web hook after its answer, so a search that asks for phones is refused before
    /// anything is asked (https://docs.apollo.io/reference/bulk-people-enrichment).
    /// </summary>
    [Fact]
    public async Task A_search_for_phones_is_refused_and_spends_nothing()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo);
        var input = SearchInput(HeadsOfOperations(), 10);
        input["args"]!["find_phones"] = true;

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, input));

        Assert.Equal(("capability_not_offered", FailureClass.Permanent), (error.Code, error.Class));
        Assert.Empty(apollo.Requests);
    }

    /// <summary>An account that is charged and given no addresses is found out by the first ten people, and the failure says so.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("email_not_unlocked@domain.com")]
    public async Task Addresses_withheld_stop_the_search_after_ten_people(string? email)
    {
        using var apollo = new FakeApollo();
        for (var at = 0; at < 40; at++)
        {
            apollo.With("person-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "company" + at.ToString(CultureInfo.InvariantCulture), email: email, hasEmail: true);
        }

        await using var api = await StartAsync(apollo);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 40)));

        Assert.Equal(("feature_unavailable", FailureClass.Permanent), (error.Code, error.Class));
        Assert.Contains("10 credit(s)", error.Message, StringComparison.Ordinal);
        Assert.Equal(10, apollo.Spent);
    }

    /// <summary>
    /// A large search stops at the requests one invocation may make, with everybody it paid for, and its people fit one result.
    /// </summary>
    [Fact]
    public async Task A_large_search_ends_with_everybody_it_paid_for()
    {
        using var apollo = new FakeApollo();
        for (var at = 0; at < 1100; at++)
        {
            apollo.With("person-" + at.ToString(CultureInfo.InvariantCulture), "Zoë", "Müller", "größe" + at.ToString(CultureInfo.InvariantCulture));
        }

        await using var api = await StartAsync(apollo);

        var people = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 1000))))["people"]!.AsArray();

        Assert.Equal(apollo.Spent, people.Count);
        Assert.InRange(people.Count, 500, 600);
        Assert.InRange(apollo.Requests.Count, 1, 64);
    }

    /// <summary>
    /// Each way the free search can go wrong, in the contract's code (https://docs.apollo.io/reference/status-codes). Nothing
    /// was spent, so even an answer that never arrived is only a search to make again. Apollo's own words, which may quote
    /// the request, reach no message.
    /// </summary>
    [Theory]
    [InlineData(401, "AUTH.AUTHENTICATION.API_KEY_INVALID", "provider_blocked", FailureClass.Blocked, "credential")]
    [InlineData(403, "AUTH.AUTHORIZATION.ENDPOINT_ACCESS_DENIED", "provider_blocked", FailureClass.Blocked, "credential")]
    [InlineData(429, "USAGE.RATE_LIMIT.API_RATE_LIMIT_EXCEEDED", "rate_limited", FailureClass.Transient, null)]
    [InlineData(500, null, "provider_unavailable", FailureClass.Transient, null)]
    [InlineData(422, null, "definition_rejected", FailureClass.Validation, null)]
    [InlineData(404, null, "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(200, null, "provider_unavailable", FailureClass.Transient, null)]
    [InlineData(-1, null, "provider_unavailable", FailureClass.Transient, null)]
    public async Task A_refused_search_is_the_contract_s(int status, string? id, string code, FailureClass failure, string? block)
    {
        using var apollo = ThreePeople();
        apollo.Override = (_, _) => status == -1 ? FakeApollo.Reply.Lost
            : id is null ? new FakeApollo.Reply(status, """{"error":"about lena-novak@northwind.example"}""")
            : FakeApollo.Error(status, id, "about lena-novak@northwind.example");
        await using var api = await StartAsync(apollo);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5)));

        Assert.Equal((code, failure), (error.Code, error.Class));
        Assert.DoesNotContain("lena-novak", error.Message, StringComparison.Ordinal);
        if (id is not null)
        {
            Assert.Contains(id, error.Message, StringComparison.Ordinal);
        }

        if (block is not null)
        {
            Assert.Equal($$"""{"scope":"account","reason":"{{block}}"}""", ReplyOperations.Blocked(error));
        }

        Assert.Single(apollo.Requests);

        // The two reads say the same, and an operation that takes no definition has none to refuse.
        ReplyOperations.Failed(Preview, await InvokeAsync(api, Preview, PreviewInput(HeadsOfOperations())));
        var credits = ReplyOperations.Failed(Availability, await InvokeAsync(api, Availability, ReadInput()));
        Assert.NotEqual("definition_rejected", credits.Code);
    }

    /// <summary>
    /// Each way the first enrichment can go wrong. One that may follow a charge is a lost answer, whatever its status; one
    /// Apollo refused is told from spent credits by the credits left, for which its reference names no error.
    /// </summary>
    [Theory]
    [InlineData(-1, 5000, "provider_answer_lost", FailureClass.Ambiguous, null)]
    [InlineData(200, 5000, "provider_answer_lost", FailureClass.Ambiguous, null)]
    [InlineData(502, 5000, "provider_answer_lost", FailureClass.Ambiguous, null)]
    [InlineData(422, 5000, "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(422, 0, "provider_blocked", FailureClass.Blocked, "billing")]
    [InlineData(403, 5000, "provider_blocked", FailureClass.Blocked, "credential")]
    [InlineData(429, 5000, "rate_limited", FailureClass.Transient, null)]
    public async Task A_refused_enrichment_is_the_contract_s(int status, int left, string code, FailureClass failure, string? block)
    {
        using var apollo = ThreePeople();
        apollo.Remaining = left;
        apollo.Override = (request, _) => request.Path != FakeApollo.RevealPath ? null
            : status == -1 ? FakeApollo.Reply.Lost
            : new FakeApollo.Reply(status, """{"status":"failed","error_code":"UNKNOWN_ERROR","error_message":"about lena-novak"}""");
        await using var api = await StartAsync(apollo);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5)));

        Assert.Equal((code, failure), (error.Code, error.Class));
        Assert.DoesNotContain("lena-novak", error.Message, StringComparison.Ordinal);
        if (block is not null)
        {
            Assert.Equal($$"""{"scope":"account","reason":"{{block}}"}""", ReplyOperations.Blocked(error));
        }

        Assert.Single(apollo.Reveals);
    }

    /// <summary>The people of an answer that never arrived may have been charged for: the repeat asks Apollo nothing and says the same.</summary>
    [Fact]
    public async Task A_repeat_after_a_lost_answer_spends_nothing()
    {
        using var apollo = ThreePeople();
        apollo.Override = (request, _) => request.Path == FakeApollo.RevealPath ? FakeApollo.Reply.Lost : null;
        await using var api = await StartAsync(apollo);
        var before = DateTimeOffset.UtcNow;

        var lost = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5)));
        var asked = apollo.Requests.Count;
        var repeat = ReplyOperations.Failed(
            Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5), attempt: 2, unsettledSince: before));

        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous), (lost.Code, lost.Class));
        Assert.Contains("up to 2 credits", lost.Message, StringComparison.Ordinal);
        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous), (repeat.Code, repeat.Class));
        Assert.Equal((asked, 2), (apollo.Requests.Count, apollo.Spent));
    }

    /// <summary>Once people were paid for, whatever stops the search keeps them, and no enrichment is made a second time.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(200)]
    [InlineData(422)]
    [InlineData(429)]
    [InlineData(503)]
    public async Task People_already_paid_for_are_kept(int status)
    {
        using var apollo = new FakeApollo();
        for (var at = 0; at < 30; at++)
        {
            apollo.With("person-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "company" + at.ToString(CultureInfo.InvariantCulture));
        }

        apollo.Override = (request, number) => request.Path != FakeApollo.RevealPath || number != 2 ? null
            : status == -1 ? FakeApollo.Reply.Lost : new FakeApollo.Reply(status, "{}");
        await using var api = await StartAsync(apollo);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 30))));

        Assert.Equal((10, 2), ((int)item["found"]!, apollo.Reveals.Count));
        Assert.Contains("already paid for", Files(api.Resolve<JasonPaths>().PluginWorkDirectory), StringComparison.Ordinal);
    }

    /// <summary>
    /// A preview is one free search of those an ordinary search chooses from: the count, and a sample that reaches nobody.
    /// </summary>
    [Fact]
    public async Task A_preview_counts_and_shows_a_sample_for_free()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo);

        var result = ReplyOperations.Succeeded(Preview, await InvokeAsync(api, Preview, PreviewInput(HeadsOfOperations())));

        Assert.Equal(3, (int)result["count"]!);
        Assert.Null(result["companies"]);
        var lena = result["sample"]![0]!;
        Assert.Equal(
            ("lena-novak", "Lena", null, "Head of Operations", "northwind"),
            ((string?)lena["external_id"], (string?)lena["first_name"], (string?)lena["last_name"], (string?)lena["title"], (string?)lena["company"]!["name"]));
        Assert.DoesNotContain("@", result.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal((1, 0), (apollo.Requests.Count, apollo.Spent));
        Assert.Equal(("verified", "25"), (apollo.Requests[0].Filters["contact_email_status[]"], apollo.Requests[0].Filters["per_page"]));
    }

    /// <summary>The credits left are `lead_credit` of the free usage read (https://docs.apollo.io/reference/view-credit-usage-stats).</summary>
    [Theory]
    [InlineData(342, true, 342)]
    [InlineData(0, false, 0)]
    [InlineData(-3, false, 0)]
    public async Task Availability_says_the_credits_left_for_free(int left, bool available, int balance)
    {
        using var apollo = ThreePeople();
        apollo.Remaining = left;
        await using var api = await StartAsync(apollo);

        var result = ReplyOperations.Succeeded(Availability, await InvokeAsync(api, Availability, ReadInput()));

        Assert.Equal((available, available ? null : "no_credits"), ((bool)result["available"]!, (string?)result["reason"]));
        Assert.Equal(
            (balance, 1, "credits"),
            ((int)result["credits"]!["balance"]!, (int)result["credits"]!["price_per_person"]!, (string?)result["credits"]!["currency"]));
        Assert.Equal((1, 0), (apollo.Requests.Count, apollo.Spent));
    }

    /// <summary>A definition too long for one URL is refused before anything is asked.</summary>
    [Fact]
    public async Task A_definition_too_long_for_one_request_is_refused()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo);
        var titles = Enumerable.Range(10, 25).Select(at => (JsonNode)(at.ToString(CultureInfo.InvariantCulture) + new string('x', 190))).ToArray();
        var definition = new JsonObject { ["job_titles"] = new JsonArray(titles) };

        Assert.Equal("definition_rejected", ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(definition, 5))).Code);
        Assert.Equal("definition_rejected", ReplyOperations.Failed(Preview, await InvokeAsync(api, Preview, PreviewInput(definition))).Code);
        Assert.Empty(apollo.Requests);
    }

    /// <summary>
    /// A search ends inside its call, so there is none to read or stop: each is answered without a request.
    /// </summary>
    [Fact]
    public async Task The_operations_there_is_nothing_for_ask_nothing()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo);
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

        Assert.Equal("search_not_found", ReplyOperations.Failed(Status, await InvokeAsync(api, Status, read)).Code);
        Assert.Equal("search_not_found", ReplyOperations.Failed(Cancel, await InvokeAsync(api, Cancel, stop)).Code);
        Assert.Equal(
            """{"items":[{"status":"already_ended","ended_as":null}]}""",
            ReplyOperations.Succeeded(Cancel, await InvokeAsync(api, Cancel, stop, attempt: 2)).ToJsonString());
        Assert.Empty(apollo.Requests);
    }

    /// <summary>Without a key nothing is asked, and the failure says where one goes.</summary>
    [Fact]
    public async Task Without_a_key_nothing_is_asked()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo, key: null);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5)));

        Assert.Equal(("unauthorized", FailureClass.Permanent), (error.Code, error.Class));
        Assert.Contains("api_key", error.Message, StringComparison.Ordinal);
        Assert.Empty(apollo.Requests);
    }

    /// <summary>
    /// The key, a person's address, name and identifier, and the words of a definition reach no file a run writes: not the
    /// plugin host's lines, which are there and name the requests by their path, nor the runtime's log.
    /// </summary>
    [Fact]
    public async Task No_key_and_no_person_reaches_a_log()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo);
        var definition = HeadsOfOperations();
        definition["company_domains"] = new JsonArray("northwind.example", "kavali.example");

        ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(definition, 5, perCompany: 5)));
        ReplyOperations.Succeeded(Preview, await InvokeAsync(api, Preview, PreviewInput(definition)));
        ReplyOperations.Succeeded(Availability, await InvokeAsync(api, Availability, ReadInput()));
        apollo.Override = (_, _) => FakeApollo.Error(422, "lena-novak@northwind.example", "lena-novak@northwind.example " + Key);
        ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(definition, 5)));

        var written = Files(api.Resolve<JasonPaths>().PluginWorkDirectory);
        foreach (var said in new[] { FakeApollo.SearchPath, FakeApollo.RevealPath, FakeApollo.CreditsPath, "searched Apollo" })
        {
            Assert.Contains(said, written, StringComparison.Ordinal);
        }

        var logs = Files(api.Paths.LogsDirectory);
        Assert.NotEmpty(logs);
        foreach (var text in new[] { written, logs })
        {
            foreach (var secret in new[] { Key, "lena", "novak", "okafor", "northwind", "kavali", "head of operations", "head%20of" })
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>
    /// The package loads, and over the one route a person sets, a preview counts, the credits are read and a filter's values,
    /// which Apollo does not list, are refused.
    /// </summary>
    [Fact]
    public async Task The_package_serves_a_campaign_over_its_route()
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo, prepare: Routed);
        var campaign = await CampaignAsync(api);

        var preview = await api.PostOkAsync<JsonObject>(
            Operations.AudiencePreview, new { campaign_id = campaign, definition = HeadsOfOperations() }, Ct);
        Assert.Contains("\"count\":3", preview.ToJsonString(), StringComparison.Ordinal);
        var refused = await api.PostErrorAsync(
            Operations.AudienceFilterValues, new { campaign_id = campaign, filter = "industries", query = "software", limit = 5 }, HttpStatusCode.Conflict, Ct);
        Assert.Equal(AttemptErrors.PluginOperationUnsupported, refused.Code);
        Assert.Equal(0, apollo.Spent);
    }

    /// <summary>The schema a search's definition is held to at the claim, as a campaign routed here is told it.</summary>
    [Theory]
    [InlineData("""{"job_titles":["head of operations"]}""", null)]
    [InlineData("""{"company_sizes":["10001+"],"seniorities":["c_suite"],"company_places":["ireland"]}""", null)]
    [InlineData("{}", "")]
    [InlineData("""{"company_domains":["https://northwind.example/"]}""", "/company_domains/0")]
    [InlineData("""{"seniorities":["chief"]}""", "/seniorities/0")]
    [InlineData("""{"company_sizes":["51-100"]}""", "/company_sizes/0")]
    [InlineData("""{"job_titles":[" "]}""", "/job_titles/0")]
    [InlineData("""{"job_titles":["ceo"],"q_keywords":"anything"}""", "/q_keywords")]
    public async Task A_definition_is_held_to_the_declared_schema(string definition, string? pointer)
    {
        using var apollo = ThreePeople();
        await using var api = await StartAsync(apollo, prepare: Routed);
        var schema = (await DefinitionAsync(api, await CampaignAsync(api)))["schema"]!.AsObject();

        Assert.Equal(pointer is null ? [] : [pointer], SchemaValidator.Validate(JsonNode.Parse(definition), schema).Select(problem => problem.Pointer));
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

    private static void Routed(JasonPaths paths) =>
        TestRoutes.WriteGlobal(paths, """{"Operations":{"audience.search":{"Plugin":"apollo"}}}""");

    private static async Task<string> CampaignAsync(RuntimeApiFixture api) =>
        (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Q3 founders" }, Ct)).Id;

    private static async Task<JsonObject> DefinitionAsync(RuntimeApiFixture api, string campaign) =>
        (await api.PostOkAsync<OperationDescriptionDto>(Operations.OperationDescribe, new { campaign_id = campaign, operation = Search }, Ct)).Definition!;

    private static Task<RuntimeApiFixture> StartAsync(FakeApollo apollo, string? key = Key, Action<JasonPaths>? prepare = null) =>
        PluginInvokerTests.StartAsync(paths =>
        {
            var root = paths.PluginPackageDirectory(Id);
            TestPlugins.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id), root);
            Replace(Path.Combine(root, "plugin.yaml"), "hosts: [api.apollo.io]", $"hosts: [{apollo.HostKey}]");
            Replace(Path.Combine(root, "main.js"), "\"https://api.apollo.io/api/v1\"", $"\"http://{apollo.HostKey}/api/v1\"");
            TestPlugins.Grant(paths, Id, http: [apollo.HostKey]);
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
        RuntimeApiFixture api, string operation, JsonObject input, int attempt = 1, DateTimeOffset? unsettledSince = null)
    {
        Assert.Empty(OperationCatalog.Find(operation)!.CheckInput(input, PatternTiming.Default));
        return PluginInvokerTests.InvokeAsync(
            api,
            new PluginInvocationRequest(
                Id,
                operation,
                input,
                null,
                CorrelationId: "att_01K0APOLLOEVERYOPERATION",
                AttemptId: "att_01K0APOLLOEVERYOPERATION",
                AttemptNumber: attempt,
                WorkItemId: WorkItem,
                CampaignId: "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
                UnsettledSince: unsettledSince),
            Ct);
    }

    private static JsonObject Item(JsonObject result) => result["items"]![0]!.AsObject();

    private static JsonObject HeadsOfOperations() => new() { ["job_titles"] = new JsonArray("head of operations") };

    private static JsonObject ReadInput() => new() { ["args"] = new JsonObject(), ["campaign"] = Campaign() };

    private static JsonObject PreviewInput(JsonObject definition) => new()
    {
        ["args"] = new JsonObject { ["definition"] = definition.DeepClone() },
        ["definition"] = definition.DeepClone(),
        ["campaign"] = Campaign(),
    };

    private static JsonObject Campaign() => new()
    {
        ["id"] = "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
        ["name"] = "Q3 founders",
        ["status"] = "active",
        ["external_ids"] = new JsonObject(),
    };

    private static JsonObject SearchInput(JsonObject definition, int count, int? perCompany = null)
    {
        var args = new JsonObject { ["definition"] = definition.DeepClone(), ["count"] = count };
        if (perCompany is { } most)
        {
            args["people_per_company"] = most;
        }

        return new JsonObject
        {
            ["args"] = args,
            ["definition"] = definition.DeepClone(),
            ["campaign"] = Campaign(),
            ["idempotency_key"] = WorkItem,
        };
    }

    /// <summary>The first page of the free search as the stand-in answers it, everybody on it.</summary>
    private static string PageOfAll(FakeApollo apollo) => apollo.SearchBody("?page=1&per_page=100");

    private static string Files(string directory) =>
        Directory.Exists(directory)
            ? string.Concat(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
            : string.Empty;
}
