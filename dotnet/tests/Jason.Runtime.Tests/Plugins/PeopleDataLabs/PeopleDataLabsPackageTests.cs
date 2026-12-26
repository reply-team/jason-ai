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

namespace Jason.Runtime.Tests.Plugins.PeopleDataLabs;

/// <summary>
/// The People Data Labs provider through the real plugin host, against <see cref="FakePeopleDataLabs"/>, a stand-in shaped from
/// the published reference, https://docs.peopledatalabs.com/docs/reference-person-search-api. The package is copied with its
/// one host and its API's base replaced by the stand-in's. Nothing here has met the real service; the README says so.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class PeopleDataLabsPackageTests
{
    private const string Id = "people-data-labs";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Key = "pdl-jason-test-key-0123456789abcdef";

    private const string Search = "audience.search";
    private const string Availability = "audience.availability";
    private const string Values = "audience.filter_values";
    private const string Cancel = "audience.search_cancel";
    private const string Status = "audience.search_status";
    private const string WorkItem = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRH";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FakePeopleDataLabs ThreePeople() => new FakePeopleDataLabs()
        .With("lena-novak", "Lena", "Novak", "northwind", phone: "+13125550118")
        .With("ivo-marek", "Ivo", "Marek", "northwind", "senior head of operations")
        .With("ada-okafor", "Ada", "Okafor", "kavali");

    /// <summary>
    /// A search writes every filter as a query of the types the reference accepts, asks for the fields Jason keeps and no
    /// others, sends the key in the X-Api-Key header alone, and answers every person in the one shape
    /// (https://docs.peopledatalabs.com/docs/input-parameters-person-search-api).
    /// </summary>
    [Fact]
    public async Task A_search_asks_by_the_definition_and_answers_its_people_finished()
    {
        using var pdl = ThreePeople()
            .With("no-title", "Per", "Lund", "kavali", "accountant")
            .With("no-place", "Per", "Lund", "kavali", country: "norway")
            .With("no-industry", "Per", "Lund", "kavali", industry: "dairy")
            .With("no-size", "Per", "Lund", "kavali", size: "1-10")
            .With("no-email", "Per", "Lund", "kavali", email: null);
        await using var api = await StartAsync(pdl);
        var definition = JsonNode.Parse(
            """
            {"job_titles":["Head of Operations"," head of operations "],"seniorities":["director","vp"],"industries":["Computer Software"],
             "company_sizes":["51-200"],"places":["France","california"]}
            """)!.AsObject();

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(definition, 10, perCompany: 5))));

        Assert.Equal(("finished", 3), ((string?)item["status"], (int)item["found"]!));
        Assert.Null(item["reference"]);
        var people = item["people"]!.AsArray();
        Assert.Equal(["lena-novak", "ivo-marek", "ada-okafor"], people.Select(person => (string?)person!["external_id"]));
        var lena = people[0]!;
        Assert.Equal(
            ["email lena-novak@northwind.example", "linkedin https://www.linkedin.com/in/lena-novak"],
            lena["channels"]!.AsArray().Select(channel => (string?)channel!["channel"] + " " + (string?)channel["value"]));
        Assert.Equal(
            ("northwind", "northwind.example", "51-200", "computer software"),
            ((string?)lena["company"]!["name"], (string?)lena["company"]!["domain"], (string?)lena["company"]!["size"], (string?)lena["company"]!["industry"]));
        Assert.Equal(("Lena", "Novak", "paris, ile-de-france, france"), ((string?)lena["first_name"], (string?)lena["last_name"], (string?)lena["location"]));
        Assert.Equal("lena-novak", (string?)JsonNode.Parse((string)lena["raw"]!)!["id"]);

        Assert.Equal(3, pdl.Spent);
        var asked = JsonNode.Parse(
            """
            {"bool":{"must":[
              {"bool":{"should":[{"match_phrase":{"job_title.text":"head of operations"}}],"minimum_should_match":1}},
              {"terms":{"job_title_levels":["director","vp"]}},
              {"terms":{"job_company_industry":["computer software"]}},
              {"terms":{"job_company_size":["51-200"]}},
              {"bool":{"should":[
                {"terms":{"location_country":["france","california"]}},
                {"terms":{"location_region":["france","california"]}},
                {"terms":{"location_name":["france","california"]}}],"minimum_should_match":1}},
              {"exists":{"field":"work_email"}}]}}
            """);
        Assert.True(JsonNode.DeepEquals(asked, pdl.Requests[0].Json["query"]), pdl.Requests[0].Body);
        Assert.All(pdl.Requests, request =>
        {
            Assert.Equal(("POST", "/v5/person/search", string.Empty), (request.Method, request.Path, request.Query));
            Assert.Equal(Key, request.Headers["X-Api-Key"]);
            Assert.DoesNotContain(Key, request.Body, StringComparison.Ordinal);
            Assert.True((bool)request.Json["titlecase"]!);
            Assert.DoesNotContain("phone", (string)request.Json["data_include"]!, StringComparison.Ordinal);
            Assert.DoesNotContain("personal", (string)request.Json["data_include"]!, StringComparison.Ordinal);
        });
    }

    /// <summary>A value that looks like a query is a value: it is sent as one string of the body and matches nobody.</summary>
    [Fact]
    public async Task A_value_is_never_read_as_a_query()
    {
        const string Hostile = """x"}},{"match_all":{}} or 1=1 * \""";
        using var pdl = ThreePeople();
        await using var api = await StartAsync(pdl);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(
            api, Search, SearchInput(new JsonObject { ["job_titles"] = new JsonArray(Hostile) }, 10))));

        Assert.Equal(0, (int)item["found"]!);
        var must = pdl.Requests.Single().Json["query"]!["bool"]!["must"]!;
        Assert.Equal(Hostile, (string?)must[0]!["bool"]!["should"]![0]!["match_phrase"]!["job_title.text"]);
        Assert.Equal(0, pdl.Spent);
    }

    /// <summary>
    /// The count bounds what is bought, and each request leaves out the people bought and the companies full, so nobody is
    /// bought twice and a full company is not asked about again.
    /// </summary>
    [Fact]
    public async Task The_count_bounds_the_credits_and_a_full_company_is_left_out()
    {
        using var pdl = new FakePeopleDataLabs();
        for (var at = 0; at < 30; at++)
        {
            pdl.With("crowd-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "northwind");
        }

        for (var at = 0; at < 30; at++)
        {
            pdl.With("lone-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "company" + at.ToString(CultureInfo.InvariantCulture));
        }

        await using var api = await StartAsync(pdl);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 25))));

        // The first person fills the first company, which no later request asks about.
        Assert.Equal([1, 10, 10, 4], pdl.Requests.Select(request => request.Size));
        Assert.Equal((25, 25), (pdl.Spent, (int)item["found"]!));
        var ids = item["people"]!.AsArray().Select(person => (string?)person!["external_id"]).ToList();
        Assert.Equal(25, ids.Distinct().Count());
        Assert.Equal(["crowd-0"], ids.Where(id => id!.StartsWith("crowd", StringComparison.Ordinal)));
    }

    /// <summary>People over a company's limit in one answer are paid for, so they count toward the count, and are left out.</summary>
    [Fact]
    public async Task People_over_the_limit_are_left_out_and_not_replaced_past_the_count()
    {
        using var pdl = new FakePeopleDataLabs().With("first", "Per", "Lund", "kavali");
        for (var at = 0; at < 10; at++)
        {
            pdl.With("crowd-" + at.ToString(CultureInfo.InvariantCulture), "Per", "Lund", "northwind");
        }

        await using var api = await StartAsync(pdl);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 6))));

        Assert.Equal((6, 2), (pdl.Spent, (int)item["found"]!));
    }

    /// <summary>Named companies are asked one by one, in order, each for no more people than are taken of it.</summary>
    [Fact]
    public async Task Named_companies_are_asked_in_order_for_no_more_than_are_taken()
    {
        using var pdl = ThreePeople().With("eva-lind", "Eva", "Lind", "northwind");
        await using var api = await StartAsync(pdl);
        var definition = new JsonObject { ["company_domains"] = new JsonArray("Kavali.example", "nobody.example", "northwind.example") };

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(definition, 10, perCompany: 2))));

        Assert.Equal(["ada-okafor", "lena-novak", "ivo-marek"], item["people"]!.AsArray().Select(person => (string?)person!["external_id"]));
        Assert.Equal(3, pdl.Spent);
        Assert.Equal(
            ["kavali.example 1", "kavali.example 1", "nobody.example 2", "northwind.example 2"],
            pdl.Requests.Select(request => string.Create(
                CultureInfo.InvariantCulture,
                $"{(string?)request.Json["query"]!["bool"]!["must"]![0]!["term"]!["job_company_website"]} {request.Size}")));
    }

    /// <summary>
    /// A plan without contact data answers true where an address would stand (https://docs.peopledatalabs.com/docs/fields): an
    /// ordinary search is stopped after one credit, saying so, and one that takes people without an address takes them.
    /// </summary>
    [Fact]
    public async Task A_plan_that_withholds_addresses_costs_one_credit_to_find_out()
    {
        using var pdl = ThreePeople();
        pdl.Free = true;
        await using var api = await StartAsync(pdl);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 100, perCompany: 5)));

        Assert.Equal(("feature_unavailable", FailureClass.Permanent), (error.Code, error.Class));
        Assert.Contains("after 1 credit", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, pdl.Spent);

        var input = SearchInput(HeadsOfOperations(), 100, perCompany: 5);
        input["args"]!["include_without_email"] = true;
        input["args"]!["find_phones"] = true;
        var people = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, input)))["people"]!.AsArray();
        Assert.Equal(3, people.Count);
        Assert.All(people, person => Assert.Equal("linkedin", (string?)person!["channels"]!.AsArray().Single()!["channel"]));
    }

    /// <summary>Only a search that takes people without an address is given them, and only one that asks for phones is given those.</summary>
    [Fact]
    public async Task People_without_an_address_and_phones_come_where_asked_for()
    {
        using var pdl = ThreePeople().With("per-lund", "Per", "Lund", "elsewhere", email: null);
        await using var api = await StartAsync(pdl);
        var input = SearchInput(HeadsOfOperations(), 10, perCompany: 5);
        input["args"]!["include_without_email"] = true;
        input["args"]!["find_phones"] = true;

        var people = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, input)))["people"]!.AsArray();

        Assert.Equal(
            ["email phone linkedin", "email linkedin", "email linkedin", "linkedin"],
            people.Select(person => string.Join(' ', person!["channels"]!.AsArray().Select(channel => (string?)channel!["channel"]))));
        Assert.DoesNotContain("personal.example", people.ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A thousand people with their records pass what the runtime accepts as one result: nobody paid for is dropped, and the
    /// records are left out from the last person back.
    /// </summary>
    [Fact]
    public async Task A_thousand_people_fit_one_result()
    {
        using var pdl = new FakePeopleDataLabs();
        for (var at = 0; at < 1100; at++)
        {
            pdl.With("person-" + at.ToString(CultureInfo.InvariantCulture), "Zoë", "Müller", "größe" + at.ToString(CultureInfo.InvariantCulture));
        }

        await using var api = await StartAsync(pdl);

        var people = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 1000))))["people"]!.AsArray();

        Assert.Equal((1000, 1000), (people.Count, pdl.Spent));
        Assert.NotNull(people[0]!["raw"]);
        Assert.Null(people[999]!["raw"]);
    }

    /// <summary>
    /// Each way the first answer can go wrong, in the contract's code (https://docs.peopledatalabs.com/docs/errors). The
    /// provider's own words, which may quote the request, reach no message.
    /// </summary>
    [Theory]
    [InlineData(401, "authentication_error", "provider_blocked", FailureClass.Blocked, "credential")]
    [InlineData(402, "payment_required", "provider_blocked", FailureClass.Blocked, "billing")]
    [InlineData(429, "rate_limit_error ", "rate_limited", FailureClass.Transient, null)]
    [InlineData(500, "api_error", "provider_unavailable", FailureClass.Transient, null)]
    [InlineData(400, "invalid_request_error", "definition_rejected", FailureClass.Validation, null)]
    [InlineData(405, "invalid_request_error", "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(404, null, "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(200, null, "provider_answer_lost", FailureClass.Ambiguous, null)]
    [InlineData(-1, null, "provider_answer_lost", FailureClass.Ambiguous, null)]
    public async Task A_refusal_is_the_contract_s(int status, string? type, string code, FailureClass failure, string? block)
    {
        using var pdl = ThreePeople();
        pdl.Override = (_, _) => status == -1 ? FakePeopleDataLabs.Reply.Lost
            : type is null ? new FakePeopleDataLabs.Reply(status, "<html>not People Data Labs'</html>")
            : FakePeopleDataLabs.Error(status, type, "about lena-novak@northwind.example");
        await using var api = await StartAsync(pdl);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5)));

        Assert.Equal((code, failure), (error.Code, error.Class));
        Assert.DoesNotContain("lena-novak", error.Message, StringComparison.Ordinal);
        if (block is not null)
        {
            Assert.Equal($$"""{"scope":"account","reason":"{{block}}"}""", ReplyOperations.Blocked(error));
        }

        Assert.Single(pdl.Requests);

        if (status == 400)
        {
            // An operation that takes no definition has none to refuse.
            Assert.Equal("provider_call_failed", ReplyOperations.Failed(Availability, await InvokeAsync(api, Availability, ReadInput())).Code);
            Assert.Equal("provider_call_failed", ReplyOperations.Failed(Values, await InvokeAsync(api, Values, ValuesInput("places", "fr"))).Code);
        }
    }

    /// <summary>
    /// The records of an answer that never arrived were charged for, and would be again: the repeat asks People Data Labs
    /// nothing and says the same.
    /// </summary>
    [Fact]
    public async Task A_repeat_after_a_lost_answer_spends_nothing()
    {
        using var pdl = ThreePeople();
        pdl.Override = (_, number) => number == 1 ? FakePeopleDataLabs.Reply.Lost : null;
        await using var api = await StartAsync(pdl);
        var before = DateTimeOffset.UtcNow;

        var lost = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5)));
        var repeat = ReplyOperations.Failed(
            Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5), attempt: 2, unsettledSince: before));

        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous), (lost.Code, lost.Class));
        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous), (repeat.Code, repeat.Class));
        Assert.Contains("charged again", repeat.Message, StringComparison.Ordinal);
        Assert.Single(pdl.Requests);
        Assert.Equal(1, pdl.Spent);
    }

    /// <summary>Once people were bought, whatever stops the search keeps them, and no request is made a second time.</summary>
    [Theory]
    [InlineData(-1, null)]
    [InlineData(200, null)]
    [InlineData(402, "payment_required")]
    [InlineData(429, "rate_limit_error")]
    [InlineData(503, "api_error")]
    public async Task People_already_paid_for_are_kept(int status, string? type)
    {
        using var pdl = ThreePeople();
        pdl.Override = (_, number) => number != 2 ? null
            : status == -1 ? FakePeopleDataLabs.Reply.Lost
            : type is null ? new FakePeopleDataLabs.Reply(status, "{") : FakePeopleDataLabs.Error(status, type);
        await using var api = await StartAsync(pdl);

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5, perCompany: 5))));

        Assert.Equal(["lena-novak"], item["people"]!.AsArray().Select(person => (string?)person!["external_id"]));
        Assert.Equal(2, pdl.Requests.Count);
        Assert.Contains("already bought", Files(api.Resolve<JasonPaths>().PluginWorkDirectory), StringComparison.Ordinal);
    }

    /// <summary>A provider that gives the people it was asked to leave out is not paid for them over and over.</summary>
    [Fact]
    public async Task The_same_people_again_end_the_search()
    {
        using var pdl = ThreePeople();
        pdl.Override = (_, _) => new FakePeopleDataLabs.Reply(200, """{"status":200,"data":[{"id":"same","work_email":"a@b.example"}],"total":9}""");
        await using var api = await StartAsync(pdl);
        var definition = new JsonObject { ["company_domains"] = new JsonArray("northwind.example", "kavali.example") };

        var item = Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(definition, 50, perCompany: 5))));

        Assert.Equal(1, (int)item["found"]!);
        Assert.Equal(2, pdl.Requests.Count);
    }

    /// <summary>
    /// The credits left come from a header of the answer to a search that matches nobody, which is free
    /// (https://docs.peopledatalabs.com/docs/usage-limits).
    /// </summary>
    [Theory]
    [InlineData(342, true, true, 342)]
    [InlineData(0, true, false, 0)]
    [InlineData(342, false, true, null)]
    public async Task Availability_says_the_credits_left_for_free(int left, bool says, bool available, int? balance)
    {
        using var pdl = ThreePeople();
        (pdl.Remaining, pdl.SaysCredits) = (left, says);
        await using var api = await StartAsync(pdl);

        var result = ReplyOperations.Succeeded(Availability, await InvokeAsync(api, Availability, ReadInput()));

        Assert.Equal((available, available ? null : "no_credits"), ((bool)result["available"]!, (string?)result["reason"]));
        Assert.Equal(
            (balance, 1, "credits"),
            ((int?)result["credits"]!["balance"], (int)result["credits"]!["price_per_person"]!, (string?)result["credits"]!["currency"]));
        Assert.Equal(0, pdl.Spent);
    }

    /// <summary>
    /// A filter's values are the free autocomplete's, by its own field names, none twice and none the definition would refuse
    /// (https://docs.peopledatalabs.com/docs/input-parameters-autocomplete-api).
    /// </summary>
    [Theory]
    [InlineData("industries", "computer", "industry", "computer software|computer games")]
    [InlineData("places", "france", "all_location", "france|france, texas, united states")]
    [InlineData("company_domains", "", "website", "northwind.example")]
    [InlineData("job_titles", "head of", "title", "head of operations")]
    [InlineData("seniorities", "", null, null)]
    public async Task A_filter_s_values_are_listed_for_free(string filter, string query, string? field, string? values)
    {
        using var pdl = ThreePeople();
        await using var api = await StartAsync(pdl);

        var result = await InvokeAsync(api, Values, ValuesInput(filter, query));

        if (field is null)
        {
            Assert.Equal("filter_unknown", ReplyOperations.Failed(Values, result).Code);
            Assert.Empty(pdl.Requests);
            return;
        }

        Assert.Equal(values, string.Join('|', ReplyOperations.Succeeded(Values, result)["values"]!.AsArray().Select(value => (string?)value)));
        var request = pdl.Requests.Single();
        Assert.Equal(("GET", "/v5/autocomplete"), (request.Method, request.Path));
        Assert.StartsWith("?field=" + field + "&text=", request.Query, StringComparison.Ordinal);
        Assert.Equal(Key, request.Headers["X-Api-Key"]);
    }

    /// <summary>
    /// A search ends inside its call, so there is none to read or stop: each is answered without a request.
    /// </summary>
    [Fact]
    public async Task The_operations_there_is_nothing_for_ask_nothing()
    {
        using var pdl = ThreePeople();
        await using var api = await StartAsync(pdl);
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
        Assert.Empty(pdl.Requests);
    }

    /// <summary>Without a key nothing is asked, and the failure says where one goes.</summary>
    [Fact]
    public async Task Without_a_key_nothing_is_asked()
    {
        using var pdl = ThreePeople();
        await using var api = await StartAsync(pdl, key: null);

        var error = ReplyOperations.Failed(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 5)));

        Assert.Equal(("unauthorized", FailureClass.Permanent), (error.Code, error.Class));
        Assert.Contains("api_key", error.Message, StringComparison.Ordinal);
        Assert.Empty(pdl.Requests);
    }

    /// <summary>
    /// The key, a person's address, name, number and identifier, and the words of a definition or a typed filter reach no file
    /// a run writes: not the plugin host's lines, which are there and name the requests by their path, nor the runtime's log.
    /// </summary>
    [Fact]
    public async Task No_key_and_no_person_reaches_a_log()
    {
        using var pdl = ThreePeople();
        await using var api = await StartAsync(pdl);
        var input = SearchInput(HeadsOfOperations(), 5, perCompany: 5);
        input["args"]!["find_phones"] = true;

        ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, input));
        ReplyOperations.Succeeded(Values, await InvokeAsync(api, Values, ValuesInput("company_domains", "northwind")));
        pdl.Override = (_, _) => FakePeopleDataLabs.Error(400, "invalid_request_error", "lena-novak@northwind.example " + Key);
        ReplyOperations.Failed(Search, await InvokeAsync(api, Search, input));

        var written = Files(api.Resolve<JasonPaths>().PluginWorkDirectory);
        Assert.Contains("/v5/person/search", written, StringComparison.Ordinal);
        Assert.Contains("/v5/autocomplete", written, StringComparison.Ordinal);
        Assert.Contains("searched People Data Labs", written, StringComparison.Ordinal);
        var logs = Files(api.Paths.LogsDirectory);
        Assert.NotEmpty(logs);
        foreach (var text in new[] { written, logs })
        {
            foreach (var secret in new[] { Key, "lena", "novak", "okafor", "3125550118", "northwind", "head of operations" })
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>
    /// The package loads without a preview, since a count is charged for: over the one route a person sets, a preview is
    /// refused with nothing asked, the values of every filter the declaration names a typeahead for are listed, and a search
    /// finds people.
    /// </summary>
    [Fact]
    public async Task The_package_searches_over_its_route_and_performs_no_preview()
    {
        using var pdl = ThreePeople();
        await using var api = await StartAsync(pdl, prepare: Routed);
        var campaign = await CampaignAsync(api);

        var refused = await api.PostErrorAsync(
            Operations.AudiencePreview, new { campaign_id = campaign, definition = HeadsOfOperations() }, HttpStatusCode.Conflict, Ct);
        Assert.Equal(AttemptErrors.PluginOperationUnsupported, refused.Code);
        Assert.Empty(pdl.Requests);

        var typeaheads = (await DefinitionAsync(api, campaign))["keys"]!.AsObject().Select(key => (string?)key.Value!["typeahead"]).OfType<string>().ToList();
        Assert.Equal(["company_domains", "industries", "job_titles", "places"], typeaheads.Order(StringComparer.Ordinal));
        foreach (var typeahead in typeaheads)
        {
            var values = await api.PostOkAsync<AudienceFilterValuesResponse>(
                Operations.AudienceFilterValues, new { campaign_id = campaign, filter = typeahead, query = string.Empty, limit = 5 }, Ct);
            Assert.NotEmpty(values.Values);
        }

        Assert.Equal(1, (int)Item(ReplyOperations.Succeeded(Search, await InvokeAsync(api, Search, SearchInput(HeadsOfOperations(), 1))))["found"]!);
    }

    /// <summary>The schema a search's definition is held to at the claim, as a campaign routed here is told it.</summary>
    [Theory]
    [InlineData("""{"job_titles":["head of operations"]}""", null)]
    [InlineData("""{"company_sizes":["10001+"],"seniorities":["cxo"],"places":["france"]}""", null)]
    [InlineData("{}", "")]
    [InlineData("""{"company_domains":["https://northwind.example/"]}""", "/company_domains/0")]
    [InlineData("""{"seniorities":["chief"]}""", "/seniorities/0")]
    [InlineData("""{"company_sizes":["51-100"]}""", "/company_sizes/0")]
    [InlineData("""{"job_titles":[" "]}""", "/job_titles/0")]
    [InlineData("""{"job_titles":["ceo"],"query":{"match_all":{}}}""", "/query")]
    public async Task A_definition_is_held_to_the_declared_schema(string definition, string? pointer)
    {
        using var pdl = ThreePeople();
        await using var api = await StartAsync(pdl, prepare: Routed);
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
        TestRoutes.WriteGlobal(paths, """{"Operations":{"audience.search":{"Plugin":"people-data-labs"}}}""");

    private static async Task<string> CampaignAsync(RuntimeApiFixture api) =>
        (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Q3 founders" }, Ct)).Id;

    private static async Task<JsonObject> DefinitionAsync(RuntimeApiFixture api, string campaign) =>
        (await api.PostOkAsync<OperationDescriptionDto>(Operations.OperationDescribe, new { campaign_id = campaign, operation = Search }, Ct)).Definition!;

    private static Task<RuntimeApiFixture> StartAsync(FakePeopleDataLabs pdl, string? key = Key, Action<JasonPaths>? prepare = null) =>
        PluginInvokerTests.StartAsync(paths =>
        {
            var root = paths.PluginPackageDirectory(Id);
            TestPlugins.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id), root);
            Replace(Path.Combine(root, "plugin.yaml"), "hosts: [api.peopledatalabs.com]", $"hosts: [{pdl.HostKey}]");
            Replace(Path.Combine(root, "main.js"), "\"https://api.peopledatalabs.com/v5\"", $"\"http://{pdl.HostKey}/v5\"");
            TestPlugins.Grant(paths, Id, http: [pdl.HostKey]);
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
                CorrelationId: "att_01K0PDLEVERYOPERATION",
                AttemptId: "att_01K0PDLEVERYOPERATION",
                AttemptNumber: attempt,
                WorkItemId: WorkItem,
                CampaignId: "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
                UnsettledSince: unsettledSince),
            Ct);
    }

    private static JsonObject Item(JsonObject result) => result["items"]![0]!.AsObject();

    private static JsonObject HeadsOfOperations() => new() { ["job_titles"] = new JsonArray("head of operations") };

    private static JsonObject ReadInput() => new() { ["args"] = new JsonObject(), ["campaign"] = Campaign() };

    private static JsonObject ValuesInput(string filter, string query) => new()
    {
        ["args"] = new JsonObject { ["filter"] = filter, ["query"] = query, ["limit"] = 10 },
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

    private static string Files(string directory) =>
        Directory.Exists(directory)
            ? string.Concat(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
            : string.Empty;
}
