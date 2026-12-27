using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Cli.Cards;
using Jason.Cli.Http;
using Jason.Cli.Plugins;
using Jason.Cli.Tests.Human;
using Jason.Contracts;
using Jason.Contracts.Discovery;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// <c>jason mcp-server</c> from the side of the agent host that starts it: JSON-RPC lines in, JSON-RPC lines out, against
/// a stand-in runtime that answers with the exchanges the runtime's own tests recorded under <c>docs/api/fixtures/</c>.
/// </summary>
public sealed class McpServerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Initialize = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}";

    private const string Initialized = "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}";

    [Fact]
    public async Task Initialize_answers_the_clients_version_and_names_jason_with_tools_resources_and_the_apps_extension()
    {
        using var runtime = new CardsRuntime();

        var answers = await runtime.TranscriptAsync(Initialize);

        var result = Assert.Single(answers)["result"]!;
        Assert.Equal(1, answers[0]["id"]!.GetValue<int>());
        Assert.Equal("2025-06-18", result["protocolVersion"]!.GetValue<string>());
        Assert.Equal("jason", result["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Equal("Jason", result["serverInfo"]!["title"]!.GetValue<string>());
        Assert.Equal(JasonVersion.Current, result["serverInfo"]!["version"]!.GetValue<string>());
        Assert.NotNull(result["capabilities"]!["tools"]);
        Assert.NotNull(result["capabilities"]!["resources"]);
        Assert.Equal("text/html;profile=mcp-app", result["capabilities"]!["extensions"]!["io.modelcontextprotocol/ui"]!["mimeTypes"]![0]!.GetValue<string>());
        Assert.Empty(runtime.Requests);
    }

    /// <summary>A version the server does not speak is answered with the newest one it does, which the client may refuse.</summary>
    [Fact]
    public async Task Initialize_with_a_version_it_does_not_speak_answers_its_newest()
    {
        using var runtime = new CardsRuntime();

        var answers = await runtime.TranscriptAsync(Initialize.Replace("2025-06-18", "1999-01-01", StringComparison.Ordinal));

        Assert.Equal(McpServer.ProtocolVersions[0], answers[0]["result"]!["protocolVersion"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_notification_gets_no_answer_and_a_ping_an_empty_result()
    {
        using var runtime = new CardsRuntime();

        var answers = await runtime.TranscriptAsync(Initialized, "{\"jsonrpc\":\"2.0\",\"id\":\"p\",\"method\":\"ping\"}");

        var ping = Assert.Single(answers);
        Assert.Equal("p", ping["id"]!.GetValue<string>());
        Assert.Empty(ping["result"]!.AsObject());
    }

    /// <summary>The host sends <c>server/discover</c> before <c>initialize</c>; a method the server does not know is the JSON-RPC error, and it goes on.</summary>
    [Theory]
    [InlineData("server/discover")]
    [InlineData("prompts/list")]
    [InlineData("SENTINEL/unknown")]
    public async Task A_method_it_does_not_know_is_method_not_found_and_the_server_goes_on(string method)
    {
        using var runtime = new CardsRuntime();

        var answers = await runtime.TranscriptAsync("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"" + method + "\",\"params\":{}}", "{\"jsonrpc\":\"2.0\",\"id\":8,\"method\":\"ping\"}");

        Assert.Equal(2, answers.Count);
        Assert.Equal(7, answers[0]["id"]!.GetValue<int>());
        Assert.Equal(-32601, answers[0]["error"]!["code"]!.GetValue<int>());
        Assert.DoesNotContain("SENTINEL", runtime.Error.ToString(), StringComparison.Ordinal);
        Assert.NotNull(answers[1]["result"]);
    }

    /// <summary>A line that is not JSON is the parse error with no id, and is never repeated on stderr.</summary>
    [Fact]
    public async Task A_line_that_is_not_json_is_a_parse_error_never_repeated()
    {
        using var runtime = new CardsRuntime();

        var answers = await runtime.TranscriptAsync("{SENTINEL not json", "[1,2]", "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"ping\"}");

        Assert.Equal(3, answers.Count);
        Assert.Equal(-32700, answers[0]["error"]!["code"]!.GetValue<int>());
        Assert.Null(answers[0]["id"]);
        Assert.Equal(-32600, answers[1]["error"]!["code"]!.GetValue<int>());
        Assert.Equal(3, answers[2]["id"]!.GetValue<int>());
        Assert.DoesNotContain("SENTINEL", runtime.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tools_list_names_seven_read_only_tools_each_drawn_by_the_page()
    {
        using var runtime = new CardsRuntime();

        var tools = (await runtime.TranscriptAsync(Initialize, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}"))[1]["result"]!["tools"]!.AsArray();

        Assert.Equal(["show_today", "show_agent", "show_needs", "show_start", "show_agents", "show_plugins", "show_plugin"], tools.Select(tool => tool!["name"]!.GetValue<string>()));
        foreach (var tool in tools)
        {
            Assert.Equal("ui://jason/cards.html", tool!["_meta"]!["ui"]!["resourceUri"]!.GetValue<string>());
            Assert.Equal("ui://jason/cards.html", tool["_meta"]!["ui/resourceUri"]!.GetValue<string>());
            Assert.Equal(["model", "app"], tool["_meta"]!["ui"]!["visibility"]!.AsArray().Select(each => each!.GetValue<string>()));
            Assert.True(tool["annotations"]!["readOnlyHint"]!.GetValue<bool>());
            Assert.Equal("object", tool["inputSchema"]!["type"]!.GetValue<string>());
            Assert.False(string.IsNullOrWhiteSpace(tool["description"]!.GetValue<string>()));
        }

        Assert.Contains("mcp__jason__decide", tools[2]!["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("mcp__jason__connect", tools[3]!["description"]!.GetValue<string>(), StringComparison.Ordinal);
        // The model learns that the card names the account each channel sends as, in words of no vendor's: the account is the
        // route's, whichever plugin it names. Breaks if the description names one provider's account.
        Assert.Contains("the account it sends as", tools[3]!["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("Reply", tools[3]!["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(["campaign_id"], tools[1]!["inputSchema"]!["required"]!.AsArray().Select(each => each!.GetValue<string>()));

        // The Agents card: an optional status of three closed words, and the sentence after it the other cards ask for.
        var agents = tools[4]!;
        Assert.Null(agents["inputSchema"]!["required"]);
        Assert.Equal(["status"], agents["inputSchema"]!["properties"]!.AsObject().Select(pair => pair.Key));
        Assert.Equal(["draft", "active", "paused"], agents["inputSchema"]!["properties"]!["status"]!["enum"]!.AsArray().Select(each => each!.GetValue<string>()));
        // An agent drew this card only to look up an id on its way to another card.
        Assert.Contains("an id or a fact you need yourself you read with `jason campaign list`, and never ask the person for.", agents["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Read-only. After that call, end with a short line; the card shows the rest.", agents["description"]!.GetValue<string>(), StringComparison.Ordinal);

        // The catalog's two cards: the list takes nothing; one entry takes its id. Both read the web, and say so.
        var plugins = tools[5]!;
        Assert.Empty(plugins["inputSchema"]!["properties"]!.AsObject());
        var plugin = tools[6]!;
        Assert.Equal(["plugin_id"], plugin["inputSchema"]!["required"]!.AsArray().Select(each => each!.GetValue<string>()));
        Assert.All([plugins, plugin], each =>
        {
            Assert.True(each["annotations"]!["openWorldHint"]!.GetValue<bool>());
            Assert.Contains("it installs nothing", each["description"]!.GetValue<string>(), StringComparison.Ordinal);
        });
        Assert.All(tools.Take(5), each => Assert.False(each!["annotations"]!["openWorldHint"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task The_page_is_listed_and_read_as_an_mcp_app_resource_that_reaches_nowhere()
    {
        using var runtime = new CardsRuntime();

        var answers = await runtime.TranscriptAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/list\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"resources/read\",\"params\":{\"uri\":\"ui://jason/cards.html\"}}",
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"resources/read\",\"params\":{\"uri\":\"ui://jason/other.html\"}}");

        var listed = Assert.Single(answers[0]["result"]!["resources"]!.AsArray())!;
        Assert.Equal("ui://jason/cards.html", listed["uri"]!.GetValue<string>());
        Assert.Equal("text/html;profile=mcp-app", listed["mimeType"]!.GetValue<string>());
        var page = Assert.Single(answers[1]["result"]!["contents"]!.AsArray())!;
        Assert.Equal("text/html;profile=mcp-app", page["mimeType"]!.GetValue<string>());
        Assert.Contains("ui/initialize", page["text"]!.GetValue<string>(), StringComparison.Ordinal);
        // The SVG namespace inside the mark's data URI names a namespace and is never fetched; no other address may stand.
        var addresses = page["text"]!.GetValue<string>().Replace("http://www.w3.org/2000/svg", "", StringComparison.Ordinal);
        Assert.DoesNotContain("http://", addresses, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", addresses, StringComparison.Ordinal);
        Assert.Empty(page["_meta"]!["ui"]!["csp"]!.AsObject());
        Assert.Equal(-32002, answers[2]["error"]!["code"]!.GetValue<int>());
    }

    /// <summary>Inside a run Jason launched, or a chat turn of Jason Desktop, the server offers no tool and calls none, and asks the runtime nothing.</summary>
    [Theory]
    [InlineData("JASON_CHAT_TURN")]
    [InlineData("JASON_ATTEMPT_ID")]
    [InlineData("JASON_CONFINED")]
    public async Task Inside_a_run_or_a_chat_turn_it_lists_no_tool_and_refuses_every_call(string variable)
    {
        using var runtime = new CardsRuntime(variables: new Dictionary<string, string> { [variable] = "1" });

        var answers = await runtime.TranscriptAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}",
            Call(2, "show_today"),
            Call(3, "show_needs"),
            Call(4, "show_agents"));

        Assert.Empty(answers[0]["result"]!["tools"]!.AsArray());
        Assert.True(answers[1]["result"]!["isError"]!.GetValue<bool>());
        Assert.True(answers[2]["result"]!["isError"]!.GetValue<bool>());
        Assert.True(answers[3]["result"]!["isError"]!.GetValue<bool>());
        Assert.Empty(runtime.Requests);
    }

    [Fact]
    public async Task With_no_runtime_a_tool_says_plainly_that_it_is_not_running_and_how_to_start_it()
    {
        using var runtime = new CardsRuntime(descriptor: false);

        var result = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        var text = result["content"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("not running", text, StringComparison.Ordinal);
        Assert.Contains("jason runtime start", text, StringComparison.Ordinal);
        Assert.Empty(runtime.Requests);
    }

    [Fact]
    public async Task With_a_runtime_that_does_not_answer_a_tool_says_it_is_not_running()
    {
        using var runtime = new CardsRuntime(unreachable: true);

        var result = (await runtime.TranscriptAsync(Call(1, "show_needs")))[0]["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Contains("jason runtime start", result["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_tool_is_invalid_params()
    {
        using var runtime = new CardsRuntime();

        var answer = (await runtime.TranscriptAsync(Call(1, "card_decide")))[0];

        Assert.Equal(-32602, answer["error"]!["code"]!.GetValue<int>());
    }

    /// <summary>Every line on stdout is a JSON-RPC answer to a request that had an id, one each, in order; nothing else is written there.</summary>
    [Fact]
    public async Task Stdout_carries_only_protocol_lines_one_answer_per_request()
    {
        using var runtime = new CardsRuntime();

        await runtime.TranscriptAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":0,\"method\":\"server/discover\"}",
            Initialize,
            Initialized,
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"resources/list\"}",
            Call(4, "show_today"),
            Call(5, "show_needs"),
            Call(6, "show_agent", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"),
            Call(7, "show_start", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"who\":\"Heads of sales\"}"),
            Call(8, "show_agents", "{\"status\":\"active\"}"),
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\",\"params\":{\"requestId\":4}}");

        var lines = runtime.Output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(9, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            var answer = JsonNode.Parse(lines[index])!;
            Assert.Equal("2.0", answer["jsonrpc"]!.GetValue<string>());
            Assert.Equal(index, answer["id"]!.GetValue<int>());
            Assert.True(answer["result"] is not null ^ answer["error"] is not null);
        }
    }

    [Fact]
    public async Task At_the_end_of_its_input_it_exits_0()
    {
        using var runtime = new CardsRuntime();

        Assert.Equal(0, await McpServer.RunAsync(runtime.Environment, new StringReader(string.Empty), runtime.Output, Ct));
    }

    /// <summary>
    /// Today: what waits, and the last 14 days by day, every number from an operation a verb has. The answer is one object
    /// for the model and the page, the summary repeated as text.
    /// </summary>
    [Fact]
    public async Task Show_today_counts_from_the_runtimes_reads()
    {
        using var runtime = new CardsRuntime();

        var result = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!;

        Assert.False(result["isError"]?.GetValue<bool>() ?? false);
        var card = result["structuredContent"]!;
        Assert.Equal("today", card["card"]!.GetValue<string>());
        Assert.Equal(card["summary"]!.GetValue<string>(), result["content"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("2026-10-16T09:00:00.000Z", card["as_of"]!.GetValue<string>());
        Assert.Equal("UTC", card["zone"]!.GetValue<string>());
        Assert.Equal("2026-10-03T00:00:00.000Z", card["window"]!["since"]!.GetValue<string>());
        Assert.Equal(14, card["window"]!["days"]!.GetValue<int>());

        Assert.Equal(2, card["needs"]!["approvals"]!.GetValue<int>());
        Assert.Equal(1, card["needs"]!["questions"]!.GetValue<int>());
        Assert.False(card["needs"]!["approvals_more"]!.GetValue<bool>());
        Assert.False(card["needs"]!["questions_more"]!.GetValue<bool>());
        Assert.Null(card["needs"]!["more"]);

        Assert.Equal(11, card["contacted"]!["total"]!.GetValue<int>());
        Assert.Equal([0, 0, 2, 1, 1, 0, 0], card["contacted"]!["series"]!.AsArray().Select(bucket => bucket!["value"]!.GetValue<int>()));
        Assert.Equal("2026-10-12T00:00:00.000Z", card["contacted"]!["series"]![2]!["start"]!.GetValue<string>());
        Assert.Equal(3, card["replied"]!["total"]!.GetValue<int>());
        Assert.Equal(27.3, card["replied"]!["reply_rate"]!.GetValue<double>());
        Assert.Equal(2, card["bounced"]!["total"]!.GetValue<int>());
        Assert.Equal(1, card["interested"]!["total"]!.GetValue<int>());
        // No judged reply is meeting_booked: the Dashboard draws a dash, and its trend counts the word as none.
        Assert.Null(card["meetings_booked"]!["total"]);
        Assert.Equal(0, card["meetings_booked"]!["trend"]!["last_24h"]!.GetValue<int>());

        // The trend: the last 24 hours against the 24 before, as Desktop's chip counts them.
        Assert.Equal(1, card["contacted"]!["trend"]!["last_24h"]!.GetValue<int>());
        Assert.Equal(0, card["contacted"]!["trend"]!["prior_24h"]!.GetValue<int>());

        var rows = card["waiting"]!["rows"]!.AsArray();
        Assert.Equal(["question", "approval", "approval"], rows.Select(row => row!["kind"]!.GetValue<string>()));
        Assert.Equal("dec_1", rows[0]!["id"]!.GetValue<string>());
        Assert.Equal("Autumn outreach", rows[0]!["campaign"]!["name"]!.GetValue<string>());
        // An approval is named by the page in Desktop's own words; the server sends its operation and no title.
        Assert.Equal("message.send", rows[1]!["operation"]!.GetValue<string>());
        Assert.Null(rows[1]!["title"]);
        Assert.Equal("Kai asked to move the call to Thursday. Keep the follow-up for Friday?", rows[0]!["title"]!.GetValue<string>());
        Assert.Equal("Ines Duarte", rows[1]!["to"]!.GetValue<string>());
        Assert.Equal(0, card["waiting"]!["not_shown"]!.GetValue<int>());
        Assert.Contains("2 approvals and 1 question", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);

        // What it asked: the reads a verb makes, in the machine's zone, people of archived campaigns left out as Desktop does.
        var series = runtime.Bodies("campaign.activity_by_period");
        Assert.Equal(["contacted", "replied"], series.Select(body => body["count"]!.GetValue<string>()).Order());
        Assert.All(series, body =>
        {
            Assert.Equal("day", body["period"]!.GetValue<string>());
            Assert.Equal("UTC", body["zone"]!.GetValue<string>());
            Assert.Equal("2026-10-03T00:00:00.000Z", body["since"]!.GetValue<string>());
            Assert.True(body["exclude_archived_contacts"]!.GetValue<bool>());
        });
        Assert.Equal(3, runtime.Bodies("campaign.activity").Count);
        Assert.Equal(3, runtime.Bodies("reply.count").Count);
        Assert.All(runtime.Requests, request => Assert.DoesNotContain(request.Operation, new[] { "approval.get", "decision.get" }));
    }

    /// <summary>
    /// The pane's recent activity: the journal's newest lines of the window, as `jason journal list` reads them, carrying
    /// only what Desktop's feed words them by (the kind, the moment, the agent, the work's operation or role, who) and
    /// never what a line says (its old and new values, its reason, its person).
    /// </summary>
    [Fact]
    public async Task Show_today_carries_the_journal_s_newest_lines_without_what_they_say()
    {
        using var runtime = new CardsRuntime();

        var card = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!["structuredContent"]!;

        var recent = card["recent"]!.AsArray();
        Assert.NotEmpty(recent);
        Assert.All(recent, line => Assert.Equal(
            ["id", "ts", "kind", "campaign_id", "campaign_name", "work_item_id", "work_item_operation", "work_item_role"],
            line!.AsObject().Select(pair => pair.Key)));
        var asked = Assert.Single(runtime.Bodies("journal.list"));
        Assert.Equal("2026-10-03T00:00:00.000Z", asked["since"]!.GetValue<string>());
        Assert.Equal(50, asked["limit"]!.GetValue<int>());
        var kinds = File.ReadAllLines(Path.Combine(CopyPromptTests.RepositoryRoot(), "dotnet", "src", "Jason.Cli", "Cards", "recent-kinds.txt"))
            .Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#');
        Assert.Equal(kinds, asked["kinds"]!.AsArray().Select(kind => kind!.GetValue<string>()));
        Assert.DoesNotContain("\"new\"", card["recent"]!.ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// No actor of any kind reaches the card: the page draws none, as Desktop's Feed names none, so neither a person's
    /// name nor an attempt's id nor a role is sent, and the model is given less.
    /// </summary>
    [Fact]
    public async Task Show_today_carries_no_actor_of_any_kind()
    {
        using var runtime = new CardsRuntime();

        var card = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!["structuredContent"]!;

        Assert.NotEmpty(card["recent"]!.AsArray());
        Assert.All(card["recent"]!.AsArray(), line =>
        {
            Assert.False(line!.AsObject().ContainsKey("actor"));
            Assert.False(line.AsObject().ContainsKey("actor_role"));
        });
        Assert.DoesNotContain("\"ada\"", card.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("dispatcher", card.ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>A read the runtime refuses leaves its number unknown, null, rather than failing the card.</summary>
    [Fact]
    public async Task Show_today_with_a_read_refused_leaves_that_number_null()
    {
        using var runtime = new CardsRuntime();
        runtime.Refuse("reply.count");

        var card = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!["structuredContent"]!;

        Assert.Null(card["interested"]!["total"]);
        Assert.Null(card["meetings_booked"]!["trend"]);
        Assert.Equal(11, card["contacted"]!["total"]!.GetValue<int>());
    }

    /// <summary>Needs you: every waiting item a row with no body, and the one the call opens whole, with its mark.</summary>
    [Fact]
    public async Task Show_needs_opens_the_named_letter_whole_with_its_mark()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", CopyPromptTests.Fixture("approval.get", "needs-reply"));

        var card = (await runtime.TranscriptAsync(Call(1, "show_needs", "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F02\"}")))[0]["result"]!["structuredContent"]!;

        Assert.Equal("needs", card["card"]!.GetValue<string>());
        Assert.Equal(3, card["rows"]!.AsArray().Count);
        Assert.All(card["rows"]!.AsArray(), row => Assert.Null(row!["body"]));
        var opened = card["opened"]!;
        Assert.Equal("approval", opened["kind"]!.GetValue<string>());
        Assert.Equal("apr_2", opened["id"]!.GetValue<string>());
        var highlights = opened["preview"]!["highlights"]!;
        Assert.Equal("Thanks Kai, Thursday at ten works for me.", highlights["/args/body"]!.GetValue<string>());
        Assert.Equal("kai@example.test", highlights["/contacts/0/channels/0/value"]!.GetValue<string>());
        Assert.Equal("email", highlights["/args/channel"]!.GetValue<string>());
        Assert.Equal("t_501", highlights["/args/thread"]!["external_id"]!.GetValue<string>());
        Assert.Matches("^[0-9a-f]{16}$", opened["mark"]!.GetValue<string>());
        Assert.Equal("conversation.reply", opened["operation"]!.GetValue<string>());
        Assert.Null(opened["title"]);
        Assert.Equal(["apr_01ARZ3NDEKTSV4RRFFQ69G5F02"], runtime.Bodies("approval.get").Select(body => body["approval_id"]!.GetValue<string>()));
        Assert.False(card["approvals_more"]!.GetValue<bool>());
        Assert.Null(card["more"]);

        // What a letter says reaches stdout alone: never stderr.
        Assert.DoesNotContain("Thursday at ten", runtime.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("kai@example.test", runtime.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Each list says on its own whether it has a further page, as Desktop counts each list's floor apart.</summary>
    [Fact]
    public async Task Each_waiting_list_says_whether_it_has_more_on_its_own()
    {
        using var runtime = new CardsRuntime();
        var paged = JsonNode.Parse(CopyPromptTests.Fixture("approval.list", "needs-two"))!;
        paged["next_cursor"] = "cur_next";
        runtime.Answer("approval.list", paged.ToJsonString());

        var today = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!["structuredContent"]!;
        var needs = (await runtime.TranscriptAsync(Call(2, "show_needs")))[0]["result"]!["structuredContent"]!;

        Assert.True(today["needs"]!["approvals_more"]!.GetValue<bool>());
        Assert.False(today["needs"]!["questions_more"]!.GetValue<bool>());
        Assert.True(needs["approvals_more"]!.GetValue<bool>());
        Assert.False(needs["questions_more"]!.GetValue<bool>());
        Assert.Contains("2+ approvals and 1 question", today["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>The reply rate is Desktop's rateOf, the same operations in the same order: 201 of 400 is 50.2, not 50.3.</summary>
    [Theory]
    [InlineData(201, 400, 50.2)]
    [InlineData(203, 400, 50.7)]
    [InlineData(3, 11, 27.3)]
    [InlineData(0, 5, 0.0)]
    public void The_reply_rate_rounds_as_desktop_does(int replied, int contacted, double rate) =>
        Assert.Equal(rate, CardFacts.Rate(replied, contacted));

    [Fact]
    public void Nobody_contacted_is_no_rate() => Assert.Null(CardFacts.Rate(0, 0));

    [Fact]
    public void A_title_of_160_units_is_kept_whole()
    {
        var title = new string('a', 160);

        Assert.Equal(title, CardFacts.Cut(title));
    }

    [Fact]
    public void A_title_of_161_units_is_cut_to_157_and_three_dots()
    {
        var title = new string('a', 161);

        Assert.Equal(new string('a', 157) + "...", CardFacts.Cut(title));
    }

    /// <summary>A character of two units across the edge is cut before it, never through it, so no half of it rides as U+FFFD.</summary>
    [Fact]
    public void A_character_of_two_units_across_the_edge_is_cut_before_it()
    {
        // Units 0..155 are letters, units 156 and 157 one character of two units: the cut at 157 would split it.
        var title = new string('a', 156) + "\U0001F600" + new string('b', 10);

        var cut = CardFacts.Cut(title)!;

        Assert.Equal(new string('a', 156) + "...", cut);
        Assert.DoesNotContain(cut, char.IsSurrogate);
        Assert.True(cut.Length <= CardFacts.TitleLength);
    }

    /// <summary>The agent's card counts an absent category as none, as the agent's Results tab does.</summary>
    [Fact]
    public async Task Show_agent_counts_a_category_no_reply_was_judged_as_none()
    {
        using var runtime = new CardsRuntime();

        var card = (await runtime.TranscriptAsync(Call(1, "show_agent", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}")))[0]["result"]!["structuredContent"]!;

        Assert.Equal(0, card["last_30_days"]!["meetings_booked"]!.GetValue<int>());
        Assert.Equal(1, card["last_30_days"]!["interested"]!.GetValue<int>());
    }

    /// <summary>A zone with summer time: the window starts at the zone's own midnight, and the series is cut in that zone.</summary>
    [Fact]
    public async Task Show_today_counts_its_days_in_the_machines_zone()
    {
        using var runtime = new CardsRuntime(zone: TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles"), now: "2026-11-05T12:00:00Z");

        var card = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!["structuredContent"]!;

        // 13 days before 5 November is 23 October, still on summer time: its midnight is 07:00 UTC.
        Assert.Equal("2026-10-23T07:00:00.000Z", card["window"]!["since"]!.GetValue<string>());
        Assert.Equal("America/Los_Angeles", card["zone"]!.GetValue<string>());
        Assert.All(runtime.Bodies("campaign.activity_by_period"), body =>
        {
            Assert.Equal("America/Los_Angeles", body["zone"]!.GetValue<string>());
            Assert.Equal("2026-10-23T07:00:00.000Z", body["since"]!.GetValue<string>());
        });
    }

    /// <summary>A zone with no IANA name is counted in UTC throughout, so the window's start and the buckets agree.</summary>
    [Fact]
    public async Task A_zone_with_no_iana_name_is_counted_in_utc_throughout()
    {
        var custom = TimeZoneInfo.CreateCustomTimeZone("Nowhere Standard Time", TimeSpan.FromHours(5), "Nowhere", "Nowhere");
        using var runtime = new CardsRuntime(zone: custom);

        var card = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!["structuredContent"]!;

        Assert.Equal("UTC", card["zone"]!.GetValue<string>());
        Assert.Equal("2026-10-03T00:00:00.000Z", card["window"]!["since"]!.GetValue<string>());
    }

    /// <summary>A failure nothing foresaw ends that call alone, said by its type on stderr; the server goes on.</summary>
    [Fact]
    public async Task An_unforeseen_failure_ends_the_call_and_not_the_server()
    {
        using var runtime = new CardsRuntime(failing: true);

        var answers = await runtime.TranscriptAsync(Call(1, "show_today"), "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}");

        Assert.True(answers[0]["result"]!["isError"]!.GetValue<bool>());
        Assert.NotNull(answers[1]["result"]);
        Assert.Contains("InvalidOperationException", runtime.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL", runtime.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A registration pins its installation by --data-dir, which wins over JASON_DATA_DIR; anything else is refused.</summary>
    [Fact]
    public void Data_dir_names_the_installation_and_wins_over_the_environment()
    {
        var root = Path.Combine(Path.GetTempPath(), "jason-mcp-pinned");

        var paths = McpServer.PathsFor(["--data-dir", root], out var problem);

        Assert.Null(problem);
        Assert.Equal(Path.GetFullPath(root), Path.GetFullPath(paths!.Root));
        Assert.Equal(JasonPaths.FromEnvironment().Root, McpServer.PathsFor([], out _)!.Root);
    }

    [Theory]
    [InlineData("--data-dir")]
    [InlineData("--data-dir", "relative/data")]
    [InlineData("--other")]
    [InlineData("--data-dir", "ABS", "--data-dir", "ABS")]
    [InlineData("--data-dir", "ABS", "extra")]
    [InlineData("--data-dir=ABS")]
    public void Any_other_argument_or_a_relative_data_dir_is_refused(params string[] args)
    {
        var absolute = Path.Combine(Path.GetTempPath(), "jason-mcp-pinned");

        Assert.Null(McpServer.PathsFor(args.Select(arg => arg.Replace("ABS", absolute, StringComparison.Ordinal)).ToArray(), out var problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public async Task The_mark_changes_when_the_text_changes_and_holds_when_it_does_not()
    {
        var letter = CopyPromptTests.Fixture("approval.get", "needs-reply");
        var changed = letter.Replace("Thursday at ten works for me.", "Thursday at eleven works for me.", StringComparison.Ordinal);

        var first = await MarkOf(letter);
        var again = await MarkOf(letter);
        var other = await MarkOf(changed);

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
    }

    [Fact]
    public async Task Show_needs_opens_a_question_with_its_options()
    {
        using var runtime = new CardsRuntime();

        var card = (await runtime.TranscriptAsync(Call(1, "show_needs", "{\"item_id\":\"dec_01ARZ3NDEKTSV4RRFFQ69G5F01\"}")))[0]["result"]!["structuredContent"]!;

        var opened = card["opened"]!;
        Assert.Equal("question", opened["kind"]!.GetValue<string>());
        Assert.Equal(["Keep Friday", "Move it to Monday"], opened["options"]!.AsArray().Select(option => option!["label"]!.GetValue<string>()));
        Assert.Matches("^[0-9a-f]{16}$", opened["mark"]!.GetValue<string>());
    }

    [Fact]
    public async Task Show_agent_reports_one_campaign()
    {
        using var runtime = new CardsRuntime();

        var result = (await runtime.TranscriptAsync(Call(1, "show_agent", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}")))[0]["result"]!;

        var card = result["structuredContent"]!;
        Assert.Equal("agent", card["card"]!.GetValue<string>());
        Assert.Equal("cmp_1", card["campaign"]!["id"]!.GetValue<string>());
        Assert.Equal(12, card["now"]!["people"]!.GetValue<int>());
        Assert.Equal("cmp_01ARZ3NDEKTSV4RRFFQ69G5F01", runtime.Bodies("campaign.get")[0]["campaign_id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Show_agent_without_a_campaign_is_a_tool_error_that_asks_nothing()
    {
        using var runtime = new CardsRuntime();

        var result = (await runtime.TranscriptAsync(Call(1, "show_agent")))[0]["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Empty(runtime.Requests);
    }

    /// <summary>
    /// A client that did not declare the MCP Apps extension at <c>initialize</c> draws no page: <c>show_agents</c> and
    /// <c>show_agent</c> carry no reports, and no list bundle, in <c>_meta</c>, and make none of the reads they are made of.
    /// </summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"extensions\":{}}")]
    [InlineData("{\"extensions\":{\"io.modelcontextprotocol/ui\":null}}")]
    [InlineData("{\"extensions\":{\"io.modelcontextprotocol/ui\":true}}")]
    [InlineData("{\"extensions\":{\"io.modelcontextprotocol/ui\":[\"text/html;profile=mcp-app\"]}}")]
    [InlineData("{\"extensions\":[\"io.modelcontextprotocol/ui\"]}")]
    [InlineData(null)]
    public async Task A_client_that_draws_no_page_is_given_no_reports_and_none_are_read(string? capabilities)
    {
        string[] before = capabilities is null ? [] : [InitializeWith(capabilities)];

        using var list = new CardsRuntime();
        var agents = (await list.TranscriptAsync([.. before, Call(2, "show_agents")]))[^1]["result"]!;

        Assert.Equal("agents", agents["structuredContent"]!["card"]!.GetValue<string>());
        Assert.NotEmpty(agents["structuredContent"]!["rows"]!.AsArray());
        Assert.Null(agents["_meta"]);
        Assert.Equal(
            ["campaign.activity", "campaign.list", "campaign.summary", "project.list"],
            list.Requests.Select(request => request.Operation).Distinct().Order(StringComparer.Ordinal));

        using var one = new CardsRuntime();
        var agent = (await one.TranscriptAsync([.. before, Call(2, "show_agent", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}")]))[^1]["result"]!;

        Assert.Equal("agent", agent["structuredContent"]!["card"]!.GetValue<string>());
        Assert.Null(agent["_meta"]);
        Assert.Empty(one.Bodies("campaign.list"));
        Assert.Empty(one.Bodies("project.list"));
        Assert.Single(one.Bodies("campaign.get"));
        Assert.Equal(2, one.Bodies("campaign.activity_by_period").Count);
        Assert.Single(one.Bodies("reply.count"));
    }

    /// <summary>A client that declared the extension draws the page: the reports, and the list bundle, ride as before.</summary>
    [Fact]
    public async Task A_client_that_draws_the_page_is_given_the_reports()
    {
        using var list = new CardsRuntime();
        var agents = (await list.PageTranscriptAsync(Call(2, "show_agents")))[0]["result"]!;

        var rows = agents["structuredContent"]!["rows"]!.AsArray().Select(row => row!["id"]!.GetValue<string>()).ToList();
        Assert.NotEmpty(rows);
        Assert.Equal(rows.Order(StringComparer.Ordinal), agents["_meta"]!["jason/reports"]!.AsObject().Select(pair => pair.Key).Order(StringComparer.Ordinal));
        Assert.Equal(rows.Count, list.Bodies("campaign.get").Count);

        using var one = new CardsRuntime();
        var agent = (await one.PageTranscriptAsync(Call(2, "show_agent", "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}")))[0]["result"]!;

        Assert.Equal("agents", agent["_meta"]!["jason/agents"]!["card"]!.GetValue<string>());
        Assert.NotEmpty(agent["_meta"]!["jason/reports"]!.AsObject());
        Assert.Single(one.Bodies("campaign.list"));
    }

    private static string InitializeWith(string capabilities) =>
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":" + capabilities + ",\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}";

    private static async Task<string> MarkOf(string letter)
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", letter);
        var card = (await runtime.TranscriptAsync(Call(1, "show_needs", "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F02\"}")))[0]["result"]!["structuredContent"]!;
        return card["opened"]!["mark"]!.GetValue<string>();
    }

    private static string Call(int id, string tool, string arguments = "{}") =>
        "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}}";
}

/// <summary>
/// A runtime that is not there: a descriptor pointing at a handler that answers each operation with a recorded exchange's
/// response, at a fixed moment in UTC, and records what was asked.
/// </summary>
internal sealed class CardsRuntime : IDisposable
{
    private static readonly RuntimeDescriptor Live = new("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch);

    private readonly TempPaths _paths = new();

    private readonly Dictionary<string, string> _answers = new(StringComparer.Ordinal)
    {
        ["approval.list"] = CopyPromptTests.Fixture("approval.list", "needs-two"),
        ["decision.list"] = CopyPromptTests.Fixture("decision.list", "needs-questions"),
        ["decision.get"] = CopyPromptTests.Fixture("decision.get", "needs-question"),
        ["approval.get"] = CopyPromptTests.Fixture("approval.get", "needs-reply"),
        ["campaign.activity"] = CopyPromptTests.Fixture("campaign.activity", "all-30-days"),
        ["reply.count"] = CopyPromptTests.Fixture("reply.count", "every-campaign"),
        ["campaign.get"] = CopyPromptTests.Fixture("campaign.get", "card-status"),
        ["campaign.summary"] = CopyPromptTests.Fixture("campaign.summary", "card-status"),
        ["campaign.list"] = CopyPromptTests.Fixture("campaign.list", "screen"),
        ["project.list"] = CopyPromptTests.Fixture("project.list", "all"),
        ["sender.list"] = CopyPromptTests.Fixture("sender.list", "card-accounts-reply"),
        ["journal.list"] = CopyPromptTests.Fixture("journal.list", "by-campaign"),
    };

    private readonly Dictionary<string, (HttpStatusCode Status, string Code)> _refused = new(StringComparer.Ordinal);

    private readonly HashSet<string> _timedOut = new(StringComparer.Ordinal);

    private readonly Dictionary<string, Func<JsonObject, string>> _shaped = new(StringComparer.Ordinal);

    /// <summary>Each read as it began (+1) and ended (-1), in order, where the stand-in holds its reads.</summary>
    private readonly List<(string Operation, int Step)> _flights = [];

    public CardsRuntime(bool descriptor = true, bool unreachable = false, IReadOnlyDictionary<string, string>? variables = null, TimeZoneInfo? zone = null, string now = "2026-10-16T09:00:00Z", bool failing = false, TimeSpan? hold = null)
    {
        if (descriptor)
        {
            _paths.WriteDescriptor(Live);
        }

        var clock = new FixedClock(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture)) { Zone = zone ?? TimeZoneInfo.Utc };

        HttpResponseMessage Respond(HttpRequestMessage request)
        {
            // The plugin store's catalog is a file on the web, not the runtime's: it is answered by its own half.
            if (request.RequestUri!.Host != "127.0.0.1")
            {
                return CatalogAnswer(request);
            }

            if (unreachable)
            {
                throw new HttpRequestException("Connection refused.");
            }

            if (failing)
            {
                throw new InvalidOperationException("SENTINEL");
            }

            var operation = request.RequestUri!.AbsolutePath.Split('/')[^1];
            var body = JsonNode.Parse(request.Content!.ReadAsStringAsync(CancellationToken.None).GetAwaiter().GetResult())!.AsObject();
            lock (Requests)
            {
                Requests.Add((operation, body));
            }

            if (_timedOut.Contains(operation))
            {
                throw new RuntimeTimeoutException(operation, TimeSpan.FromSeconds(30));
            }

            return _refused.TryGetValue(operation, out var refusal)
                ? new HttpResponseMessage(refusal.Status) { Content = new StringContent("{\"error\":{\"code\":\"" + refusal.Code + "\",\"message\":\"Refused.\",\"retryable\":true}}", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(AnswerFor(operation, body), Encoding.UTF8, "application/json") };
        }

        Environment = new CliEnvironment(
            TextWriter.Null,
            Error,
            _paths.Paths,
            hold is { } held ? new HeldHandler(this, held, Respond) : new FakeHandler(Respond),
            Variables: variables ?? new Dictionary<string, string>(),
            Clock: clock);
    }

    public CliEnvironment Environment { get; }

    public StringWriter Output { get; } = new();

    public StringWriter Error { get; } = new();

    public List<(string Operation, JsonObject Body)> Requests { get; } = [];

    public void Answer(string operation, string response) => _answers[operation] = response;

    /// <summary>The catalog the store's address serves, as text; null answers 404.</summary>
    public string? Catalog { get; set; }

    /// <summary>The store's address cannot be reached, as on a machine that is offline.</summary>
    public bool CatalogOffline { get; set; }

    /// <summary>Every request made beyond the runtime: its method, its address, its headers and its body, as sent.</summary>
    public List<(HttpMethod Method, Uri Address, string Headers, string? Body)> CatalogRequests { get; } = [];

    private HttpResponseMessage CatalogAnswer(HttpRequestMessage request)
    {
        lock (CatalogRequests)
        {
            CatalogRequests.Add((
                request.Method,
                request.RequestUri!,
                request.Headers.ToString(),
                request.Content?.ReadAsStringAsync(CancellationToken.None).GetAwaiter().GetResult()));
        }

        if (CatalogOffline)
        {
            throw new HttpRequestException("No such host is known.");
        }

        return Catalog is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Catalog, Encoding.UTF8, "application/json") };
    }

    /// <summary>Answers the operation by what was asked, as a runtime answers a read narrowed to some campaigns.</summary>
    public void Answer(string operation, Func<JsonObject, string> response) => _shaped[operation] = response;

    /// <summary>A read the stand-in holds began, or ended.</summary>
    internal void Flew(string operation, int step)
    {
        lock (_flights)
        {
            _flights.Add((operation, step));
        }
    }

    /// <summary>The most reads that were in flight at once, of these operations, or of every one where none is named.</summary>
    public int PeakInFlight(params string[] operations)
    {
        lock (_flights)
        {
            var (now, peak) = (0, 0);
            foreach (var (operation, step) in _flights.Where(flight => operations.Length == 0 || operations.Contains(flight.Operation, StringComparer.Ordinal)))
            {
                now += step;
                peak = Math.Max(peak, now);
            }

            return peak;
        }
    }

    public void Refuse(string operation, HttpStatusCode status = HttpStatusCode.InternalServerError, string code = "internal_error") => _refused[operation] = (status, code);

    /// <summary>Every read of the operation runs out its time, as a runtime that took the request and never answered.</summary>
    public void TimeOut(string operation) => _timedOut.Add(operation);

    /// <summary>Puts this text where the runtime writes its descriptor.</summary>
    public void WriteRawDescriptor(string text)
    {
        Directory.CreateDirectory(_paths.Paths.RunDirectory);
        File.WriteAllText(_paths.Paths.DescriptorFile, text);
    }

    /// <summary>Closes the descriptor to this account, as a file another account wrote with no read for this one.</summary>
    public void DenyDescriptor()
    {
        var file = _paths.Paths.DescriptorFile;
        if (OperatingSystem.IsWindows())
        {
            var info = new FileInfo(file);
            var security = info.GetAccessControl();
            security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                System.Security.AccessControl.FileSystemRights.ReadData,
                System.Security.AccessControl.AccessControlType.Deny));
            info.SetAccessControl(security);
        }
        else
        {
            File.SetUnixFileMode(file, UnixFileMode.None);
        }
    }

    /// <summary>Opens the descriptor again, so the folder can be deleted.</summary>
    public void AllowDescriptor()
    {
        var file = _paths.Paths.DescriptorFile;
        if (OperatingSystem.IsWindows())
        {
            var info = new FileInfo(file);
            var security = info.GetAccessControl();
            security.RemoveAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                System.Security.AccessControl.FileSystemRights.ReadData,
                System.Security.AccessControl.AccessControlType.Deny));
            info.SetAccessControl(security);
        }
        else
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    public List<JsonObject> Bodies(string operation)
    {
        lock (Requests)
        {
            return Requests.Where(request => request.Operation == operation).Select(request => request.Body).ToList();
        }
    }

    /// <summary>Feeds the lines to the server as its standard input and gives back each line it wrote, parsed.</summary>
    public async Task<List<JsonNode>> TranscriptAsync(params string[] lines)
    {
        Output.GetStringBuilder().Clear();
        var exit = await McpServer.RunAsync(Environment, new StringReader(string.Join('\n', lines) + "\n"), Output, TestContext.Current.CancellationToken);
        Assert.Equal(0, exit);
        return Output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!).ToList();
    }

    /// <summary>The <c>initialize</c> of a host that draws the cards' page: the MCP Apps extension declared, as Claude Code's desktop app declares it.</summary>
    public const string InitializeWithPage =
        "{\"jsonrpc\":\"2.0\",\"id\":0,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{\"extensions\":{\"io.modelcontextprotocol/ui\":{\"mimeTypes\":[\"text/html;profile=mcp-app\"]}}},\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}";

    /// <summary>As <see cref="TranscriptAsync"/>, after an <see cref="InitializeWithPage"/> whose own answer is left out.</summary>
    public async Task<List<JsonNode>> PageTranscriptAsync(params string[] lines) =>
        [.. (await TranscriptAsync([InitializeWithPage, .. lines])).Skip(1)];

    public void Dispose() => _paths.Dispose();

    /// <summary>
    /// The recorded answers, with the two series and the two 24-hour windows told apart by what was asked: the series by its
    /// count, a window of a day or less by whether it is the last one.
    /// </summary>
    private string AnswerFor(string operation, JsonObject body)
    {
        if (_shaped.TryGetValue(operation, out var shaped))
        {
            return shaped(body);
        }

        if (operation == "campaign.activity_by_period" && !_answers.ContainsKey(operation))
        {
            return CopyPromptTests.Fixture(operation, body["count"]?.GetValue<string>() == "replied" ? "replied-7-days" : "contacted-7-days");
        }

        if (operation == "campaign.activity" && body["since"] is { } since && body["until"] is { } until
            && DateTimeOffset.Parse(until.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) - DateTimeOffset.Parse(since.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) <= TimeSpan.FromDays(1))
        {
            var last = until.GetValue<string>() == "2026-10-16T09:00:00.000Z";
            return "{\"campaigns\":[],\"total\":{\"people\":1,\"added\":0,\"worked_on\":0,\"contacted\":" + (last ? 1 : 0) + ",\"replied\":0,\"bounced\":0,\"opted_out\":0,\"removed\":0}}";
        }

        return _answers.TryGetValue(operation, out var answer)
            ? answer
            : throw new InvalidOperationException($"The stand-in runtime holds no answer for {operation}.");
    }
}

/// <summary>
/// The stand-in's handler where it holds its reads: each read is in flight for the time given before it is answered, and
/// its start and end are told to the stand-in, which counts how many were in flight at once.
/// </summary>
internal sealed class HeldHandler(CardsRuntime runtime, TimeSpan hold, Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var operation = request.RequestUri!.AbsolutePath.Split('/')[^1];
        runtime.Flew(operation, 1);
        try
        {
            await Task.Delay(hold, cancellationToken);
            return respond(request);
        }
        finally
        {
            runtime.Flew(operation, -1);
        }
    }
}

/// <summary>
/// The Needs you card, <c>show_needs</c>: what waits as rows with no body, the one item the call opens drawn whole with
/// the preview the page reads in Desktop's own words, its mark only where the card draws every highlight the operation's
/// contract lists, and <c>decide</c>, exactly the input the strip under the card takes.
/// </summary>
public sealed class NeedsCardTests
{
    private static string Call(string arguments = "{}") =>
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"show_needs\",\"arguments\":" + arguments + "}}";

    private static async Task<JsonNode> CardAsync(CardsRuntime runtime, string arguments = "{}") =>
        (await runtime.TranscriptAsync(Call(arguments)))[0]["result"]!["structuredContent"]!;

    private static string Letter(string fixture, Action<JsonNode>? change = null)
    {
        var letter = JsonNode.Parse(CopyPromptTests.Fixture("approval.get", fixture))!;
        change?.Invoke(letter);
        return letter.ToJsonString();
    }

    [Fact]
    public async Task An_opened_letter_carries_its_preview_the_letter_it_follows_its_mark_and_the_strip_input()
    {
        using var runtime = new CardsRuntime();
        var letter = Letter("card-follow");
        runtime.Answer("approval.get", letter);
        runtime.Answer("workitem.get", CopyPromptTests.Fixture("workitem.get", "card-follow-letter"));

        var card = await CardAsync(runtime, "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F02\"}");

        var opened = card["opened"]!;
        var mark = ItemMark.Of(JsonNode.Parse(letter))!;
        Assert.Equal("approval", opened["kind"]!.GetValue<string>());
        Assert.Equal("message.send", opened["operation"]!.GetValue<string>());
        Assert.Equal("approval_required", opened["reason"]!.GetValue<string>());
        Assert.Equal(
            JsonNode.Parse(letter)!["preview"]!["highlights"]!["/args/message"]!.ToJsonString(),
            opened["preview"]!["highlights"]!["/args/message"]!.ToJsonString());
        Assert.Null(opened["preview"]!["subject"]);
        Assert.Equal("Notes from the meetup", opened["followed"]!["subject"]!.GetValue<string>());
        Assert.Equal(["wi_1"], runtime.Bodies("workitem.get").Select(body => body["work_item_id"]!.GetValue<string>()));
        Assert.True(opened["whole"]!.GetValue<bool>());
        Assert.Equal(mark, opened["mark"]!.GetValue<string>());
        Assert.Equal(
            new JsonObject { ["items"] = new JsonArray(new JsonObject { ["id"] = "apr_2", ["mark"] = mark }) }.ToJsonString(),
            card["decide"]!.ToJsonString());
        Assert.Contains("mcp__jason__decide", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_opened_question_carries_its_options_with_their_detail_and_its_mark()
    {
        using var runtime = new CardsRuntime();

        var card = await CardAsync(runtime, "{\"item_id\":\"dec_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        var opened = card["opened"]!;
        var mark = ItemMark.Of(JsonNode.Parse(CopyPromptTests.Fixture("decision.get", "needs-question")))!;
        Assert.Equal("question", opened["kind"]!.GetValue<string>());
        Assert.All(opened["options"]!.AsArray(), option => Assert.True(option!.AsObject().ContainsKey("detail")));
        Assert.Equal(mark, opened["mark"]!.GetValue<string>());
        Assert.Equal("dec_1", card["decide"]!["items"]![0]!["id"]!.GetValue<string>());
        Assert.Equal(mark, card["decide"]!["items"]![0]!["mark"]!.GetValue<string>());
    }

    [Fact]
    public async Task Rows_carry_no_body_and_no_preview()
    {
        using var runtime = new CardsRuntime();

        var card = await CardAsync(runtime);

        Assert.NotEmpty(card["rows"]!.AsArray());
        Assert.All(card["rows"]!.AsArray(), row =>
        {
            Assert.Equal(["kind", "id", row!["kind"]!.GetValue<string>() == "question" ? "title" : "operation", "to", "campaign", "since"], row.AsObject().Select(pair => pair.Key));
        });
    }

    [Fact]
    public async Task An_item_that_no_longer_waits_is_not_opened_and_gives_the_strip_nothing()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", Letter("card-needs-decided"));
        runtime.Answer("workitem.get", CopyPromptTests.Fixture("workitem.get", "card-follow-letter"));

        var card = await CardAsync(runtime, "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        Assert.Null(card["opened"]);
        Assert.Equal("approved", card["settled"]!["status"]!.GetValue<string>());
        Assert.Equal("apr_1", card["settled"]!["id"]!.GetValue<string>());
        Assert.DoesNotContain("Notes from the meetup", card.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty(card["decide"]!["items"]!.AsArray());
        Assert.DoesNotContain("mcp__jason__decide", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Ruling 12: a mark only for what the card drew whole. A composed template, a highlight the card has no drawing for,
    /// and an operation other than a message or a reply give none; a moment the letter waits for is drawn, so it keeps it.
    /// </summary>
    [Theory]
    [InlineData("compose")]
    [InlineData("unknown_highlight")]
    [InlineData("inmail")]
    public async Task A_letter_with_something_the_card_does_not_draw_has_no_mark(string what)
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", Letter("email-message", letter =>
        {
            var highlights = letter["preview"]!["highlights"]!;
            switch (what)
            {
                case "compose":
                    highlights["/args/message/compose"] = "template";
                    break;
                case "unknown_highlight":
                    highlights["/args/attachments"] = new JsonArray("deck.pdf");
                    break;
                default:
                    highlights["/args/message"]!["format"] = "linkedin_inmail";
                    break;
            }
        }));

        var card = await CardAsync(runtime, "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        Assert.False(card["opened"]!["whole"]!.GetValue<bool>());
        Assert.Null(card["opened"]!["mark"]);
        Assert.Empty(card["decide"]!["items"]!.AsArray());
        Assert.Contains("Jason Desktop", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_search_has_no_mark()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", Letter("search-first"));

        var card = await CardAsync(runtime, "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        Assert.False(card["opened"]!["whole"]!.GetValue<bool>());
        Assert.Null(card["opened"]!["mark"]);
        Assert.Empty(card["decide"]!["items"]!.AsArray());
    }

    [Fact]
    public async Task A_letter_held_until_a_moment_is_drawn_whole_and_keeps_its_mark()
    {
        using var runtime = new CardsRuntime();
        var letter = Letter("email-message", each => each["preview"]!["highlights"]!["/args/send_after"] = "2026-10-20T09:00:00Z");
        runtime.Answer("approval.get", letter);

        var card = await CardAsync(runtime, "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        Assert.True(card["opened"]!["whole"]!.GetValue<bool>());
        Assert.Equal(ItemMark.Of(JsonNode.Parse(letter)), card["opened"]!["mark"]!.GetValue<string>());
    }

    /// <summary>
    /// The runtime composes /follows for every message: on a channel whose plugin offers no follow-up it says a new letter
    /// (work_item null), which the card draws in Desktop's channel-neutral words, so the letter keeps its mark. A follow-up
    /// on a channel other than email is not drawn, so it gets none.
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("wi_7", false)]
    public async Task A_linkedin_message_is_marked_only_where_its_follows_is_drawn(string? workItem, bool marked)
    {
        using var runtime = new CardsRuntime();
        // The current runtime's read of a letter (the scratch installation's), put on LinkedIn with the /follows the
        // runtime composes there.
        var letter = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cards", "MarkReads", "approval-get-ines.json")))!;
        var highlights = letter["preview"]!["highlights"]!;
        highlights["/contacts/0/channels/0/value"] = "https://example.test/in/ines";
        // The runtime writes the preview's contact from the same reachable address, so a real read holds them equal.
        letter["preview"]!["contact"]!["value"] = "https://example.test/in/ines";
        letter["preview"]!["contact"]!["channel"] = "linkedin";
        highlights["/args/channel"] = "linkedin";
        highlights["/args/message"] = new JsonObject { ["format"] = "linkedin_message", ["body"] = "Hi Ines, thanks for your reply." };
        highlights["/follows"] = new JsonObject
        {
            ["work_item"] = workItem,
            ["operation"] = workItem is null ? null : "message.send",
            ["reference"] = workItem is null ? null : "m_9",
            ["because"] = workItem is null ? "not_offered" : "line_root",
        };
        runtime.Answer("approval.get", letter.ToJsonString());

        var card = await CardAsync(runtime, "{\"item_id\":\"" + letter["id"]!.GetValue<string>() + "\"}");

        Assert.Equal(marked, card["opened"]!["whole"]!.GetValue<bool>());
        Assert.Equal(marked, card["opened"]!["mark"] is not null);
        Assert.Equal(marked ? 1 : 0, card["decide"]!["items"]!.AsArray().Count);
    }

    /// <summary>A letter the current runtime parked, following an earlier one by email, opens whole with its mark.</summary>
    [Fact]
    public async Task A_follow_up_the_current_runtime_parked_is_drawn_whole()
    {
        using var runtime = new CardsRuntime();
        var letter = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cards", "MarkReads", "approval-get-ines.json"));
        runtime.Answer("approval.get", letter);
        runtime.Answer("workitem.get", CopyPromptTests.Fixture("workitem.get", "card-follow-letter"));

        var card = await CardAsync(runtime, "{\"item_id\":\"" + JsonNode.Parse(letter)!["id"]!.GetValue<string>() + "\"}");

        Assert.True(card["opened"]!["whole"]!.GetValue<bool>());
        Assert.Equal(ItemMark.Of(JsonNode.Parse(letter)), card["opened"]!["mark"]!.GetValue<string>());
    }

    /// <summary>The drawn highlights are one list, the file both the server and the page's tests read.</summary>
    [Fact]
    public void The_drawn_highlights_are_the_shared_file_s_own()
    {
        var file = File.ReadAllLines(Path.Combine(CopyPromptTests.RepositoryRoot(), "dotnet", "src", "Jason.Cli", "Cards", "drawn-highlights.txt"))
            .Where(line => line.Length > 0 && line[0] is not '#' and not '!')
            .Select(line => line.Trim());

        Assert.Equal(file.Order(StringComparer.Ordinal), NeedsCard.DrawnHighlights.Order(StringComparer.Ordinal));
        Assert.Contains("/args/thread", NeedsCard.DrawnHighlights);
    }

    /// <summary>With no item named, a first row decided meanwhile is passed over for the next one that waits, silently.</summary>
    [Fact]
    public async Task With_no_item_named_a_row_decided_meanwhile_gives_way_to_the_next()
    {
        using var runtime = new CardsRuntime();
        var answered = JsonNode.Parse(CopyPromptTests.Fixture("decision.get", "needs-question"))!;
        answered["status"] = "answered";
        runtime.Answer("decision.get", answered.ToJsonString());

        var card = await CardAsync(runtime);

        Assert.Equal("approval", card["opened"]!["kind"]!.GetValue<string>());
        Assert.Null(card["settled"]);
        Assert.Equal(["dec_1"], runtime.Bodies("decision.get").Select(body => body["decision_id"]!.GetValue<string>()));
    }

    [Fact]
    public async Task With_no_item_named_and_none_still_waiting_the_card_says_so_plainly()
    {
        using var runtime = new CardsRuntime();
        var answered = JsonNode.Parse(CopyPromptTests.Fixture("decision.get", "needs-question"))!;
        answered["status"] = "answered";
        runtime.Answer("decision.get", answered.ToJsonString());
        runtime.Answer("approval.get", Letter("card-needs-decided"));

        var card = await CardAsync(runtime);

        Assert.Null(card["opened"]);
        Assert.Null(card["settled"]);
        Assert.Contains("None of the first items listed still waits", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>An item of another agent than the one the call names is not opened on that agent's card.</summary>
    [Fact]
    public async Task An_item_outside_the_asked_agent_is_not_opened()
    {
        using var runtime = new CardsRuntime();

        var card = await CardAsync(runtime, "{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"item_id\":\"dec_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        Assert.Null(card["opened"]);
        Assert.Empty(card["decide"]!["items"]!.AsArray());
        Assert.Contains("dec_1 is not in this agent", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>The summary and the tool's description say the same: decide is called only where the summary gives it an item.</summary>
    [Fact]
    public async Task The_summary_and_the_description_agree_on_when_to_call_decide()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", Letter("search-first"));

        var tools = (await runtime.TranscriptAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}"))[0]["result"]!["tools"]!.AsArray();
        var description = tools.Single(tool => tool!["name"]!.GetValue<string>() == "show_needs")!["description"]!.GetValue<string>();
        var card = await CardAsync(runtime, "{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        Assert.Contains("only when its summary gives the items to decide", description, StringComparison.Ordinal);
        Assert.DoesNotContain("mcp__jason__decide", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("approval-get-letter-doubted", "1ebbf90f77927d3a")]
    [InlineData("approval-get-follow-up", "498bf0b7b58fbfcc")]
    [InlineData("decision-get-two-options", "9e50b1fe03e6ba45")]
    [InlineData("decision-get-three-options", "41993ce528d04796")]
    public async Task Items_a_scratch_installation_printed_open_with_their_marks(string read, string mark)
    {
        using var runtime = new CardsRuntime();
        var item = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cards", "MarkReads", read + ".json"));
        var id = JsonNode.Parse(item)!["id"]!.GetValue<string>();
        runtime.Answer(id.StartsWith("apr_", StringComparison.Ordinal) ? "approval.get" : "decision.get", item);
        runtime.Answer("workitem.get", CopyPromptTests.Fixture("workitem.get", "card-follow-letter"));

        var card = await CardAsync(runtime, "{\"item_id\":\"" + id + "\"}");

        Assert.Equal(mark, card["opened"]!["mark"]!.GetValue<string>());
        Assert.Equal(mark, card["decide"]!["items"]![0]!["mark"]!.GetValue<string>());
    }

    /// <summary>Ruling 13: each of the seven tools says, in the protocol's own annotation, that it changes nothing.</summary>
    [Fact]
    public async Task Every_card_tool_says_it_only_reads()
    {
        using var runtime = new CardsRuntime();

        var tools = (await runtime.TranscriptAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}"))[0]["result"]!["tools"]!.AsArray();

        Assert.Equal(7, tools.Count);
        Assert.All(tools, tool => Assert.True(tool!["annotations"]!["readOnlyHint"]!.GetValue<bool>()));
    }
}

/// <summary>
/// The catalog's two cards: <c>show_plugins</c>, every entry of the plugin store's catalog with what is placed here, and
/// <c>show_plugin</c>, the card of one entry. The catalog is the stand-in's file at the one compiled address, the runtime's
/// <c>plugin.list</c> its recorded exchange; nothing a person said is ever part of a request.
/// </summary>
public sealed class PluginsCardTests
{
    private static string Call(string name, string arguments = "{}") =>
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + name + "\",\"arguments\":" + arguments + "}}";

    private static string One(string id) => Call(CardTools.Plugin, new JsonObject { ["plugin_id"] = id }.ToJsonString());

    /// <summary>
    /// A catalog of every kind of entry: ready and Jason's own (placed here), ready and an outside author's, Coming soon
    /// with what a package would give written in anyway, a state this Jason does not know, one malformed, and one whose
    /// words carry control characters and run long.
    /// </summary>
    internal static string Catalog() => new JsonObject
    {
        ["schemaVersion"] = PluginCatalog.SchemaVersion,
        ["generatedAt"] = "2026-12-18T07:57:40.042Z",
        ["plugins"] = new JsonArray(
            Entry("whatsapp-cloud", "WhatsApp", "coming-soon", "official", version: "9.9.9", digest: "sha256:feed", stars: 500),
            Entry("reply", "Reply", "installable", "official", version: "1.4.0", digest: "sha256:abcd", stars: 77),
            Entry("acme-crm", "Acme CRM", "installable", "community", version: "0.3.0", digest: "sha256:beef", stars: 42, author: "acme-dev"),
            Entry("beta-thing", "Beta thing", "beta", "official"),
            new JsonObject { ["id"] = "broken", ["description"] = "No name, no kind.", ["availability"] = "installable", ["tags"] = new JsonArray() },
            Entry("noisy", "Noisy\u001b[2J\nname\u202E", "coming-soon", "official", description: "Clears your screen\u0007 " + new string('x', 900))),
    }.ToJsonString();

    private static JsonObject Entry(
        string id,
        string name,
        string availability,
        string source,
        string? version = null,
        string? digest = null,
        int? stars = null,
        string author = "reply-team",
        string? description = null) => new()
        {
            ["id"] = id,
            ["name"] = name,
            ["description"] = description ?? $"What {name} does, in one line.",
            ["author"] = author,
            ["version"] = version,
            ["kind"] = "provider",
            ["sourceType"] = source,
            ["availability"] = availability,
            ["category"] = "Channels",
            ["tags"] = new JsonArray("messaging", "outreach"),
            ["digest"] = digest,
            ["license"] = version is null ? null : "MIT",
            ["stars"] = stars,
        };

    /// <summary>The runtime has loaded <c>reply</c>, which the catalog lists, and <c>handmade</c>, which it does not.</summary>
    private static string Loaded() => new JsonObject
    {
        ["plugins"] = new JsonArray(
            new JsonObject { ["id"] = "reply", ["version"] = "1.4.0", ["kind"] = "provider", ["status"] = "valid" },
            new JsonObject { ["id"] = "handmade", ["version"] = "0.0.1", ["kind"] = "provider", ["status"] = "valid" }),
    }.ToJsonString();

    private static CardsRuntime Holding(bool descriptor = true, IReadOnlyDictionary<string, string>? variables = null)
    {
        var runtime = new CardsRuntime(descriptor: descriptor, variables: variables) { Catalog = Catalog() };
        runtime.Answer("plugin.list", Loaded());
        return runtime;
    }

    private static async Task<JsonNode> ResultAsync(CardsRuntime runtime, string call) =>
        (await runtime.PageTranscriptAsync(call))[0]["result"]!;

    private static async Task<JsonNode> CardAsync(CardsRuntime runtime, string call)
    {
        var result = await ResultAsync(runtime, call);
        Assert.False(result["isError"]!.GetValue<bool>(), result.ToJsonString());
        Assert.Equal(result["structuredContent"]!["summary"]!.GetValue<string>(), result["content"]![0]!["text"]!.GetValue<string>());
        return result["structuredContent"]!;
    }

    private static List<string> Ids(JsonNode card) => [.. card["entries"]!.AsArray().Select(entry => entry!["id"]!.GetValue<string>())];

    private static JsonNode Row(JsonNode card, string id) => card["entries"]!.AsArray().Single(entry => entry!["id"]!.GetValue<string>() == id)!;

    [Fact]
    public async Task The_plugins_card_lists_ready_entries_first_then_coming_soon_then_the_rest_and_skips_a_malformed_one()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.Equal("plugins", card["card"]!.GetValue<string>());
        Assert.Equal(["reply", "acme-crm", "whatsapp-cloud", "noisy", "beta-thing"], Ids(card));
        Assert.Equal(5, card["plugins"]!.GetValue<int>());
        Assert.Equal(2, card["ready"]!.GetValue<int>());
        Assert.Equal(2, card["coming_soon"]!.GetValue<int>());
        Assert.Equal(1, card["not_installable"]!.GetValue<int>());
        Assert.Equal(1, card["skipped"]!.GetValue<int>());
        Assert.False(card["entries_more"]!.GetValue<bool>());
        Assert.Null(card["catalog_error"]);
        Assert.Equal(PluginCatalog.Default.AbsoluteUri, card["catalog"]!.GetValue<string>());

        Assert.Equal("ready", Row(card, "reply")["state"]!.GetValue<string>());
        Assert.Equal("coming_soon", Row(card, "whatsapp-cloud")["state"]!.GetValue<string>());
        Assert.Equal("not_installable", Row(card, "beta-thing")["state"]!.GetValue<string>());
        Assert.True(Row(card, "reply")["official"]!.GetValue<bool>());
        Assert.False(Row(card, "acme-crm")["official"]!.GetValue<bool>());
        Assert.Equal(["messaging", "outreach"], Row(card, "reply")["tags"]!.AsArray().Select(tag => tag!.GetValue<string>()));

        // A row never carries what a package gives: the card of one entry says it, for a ready entry alone.
        Assert.All(card["entries"]!.AsArray(), row =>
        {
            Assert.Null(row!["version"]);
            Assert.Null(row["digest"]);
            Assert.Null(row["stars"]);
            Assert.Null(row["install_command"]);
        });

        Assert.Equal(
            "The plugin catalog lists 5 plugins: 2 ready, 2 coming soon (planned, not installable yet), 1 not installable. 1 of its entries could not be read and was left out. 1 of them is placed here. show_plugin with an entry's id shows the card of one; `jason plugin search` gives the ids. The card installs nothing." + CardTools.Strip,
            card["summary"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_plugins_card_marks_what_is_placed_here_and_lists_what_the_catalog_does_not_hold()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.True(Row(card, "reply")["placed"]!.GetValue<bool>());
        Assert.False(Row(card, "acme-crm")["placed"]!.GetValue<bool>());
        Assert.Equal(1, card["placed"]!.GetValue<int>());
        var elsewhere = Assert.Single(card["elsewhere"]!.AsArray())!;
        Assert.Equal("handmade", elsewhere["id"]!.GetValue<string>());
        Assert.Equal("0.0.1", elsewhere["version"]!.GetValue<string>());
        Assert.Null(card["placed_unread"]);
    }

    [Fact]
    public async Task With_no_runtime_the_catalog_is_still_shown_and_only_what_is_placed_is_unknown()
    {
        using var runtime = Holding(descriptor: false);

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.Equal(5, card["entries"]!.AsArray().Count);
        Assert.All(card["entries"]!.AsArray(), row => Assert.Null(row!["placed"]));
        Assert.Null(card["placed"]);
        Assert.Null(card["elsewhere"]);
        Assert.Equal(PluginsCard.PlacedNotRunning, card["placed_unread"]!.GetValue<string>());
        Assert.Contains(PluginsCard.PlacedNotRunning, card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(runtime.Requests);
    }

    [Fact]
    public async Task Offline_the_plugins_card_says_so_plainly_and_still_shows_what_is_placed_here()
    {
        using var runtime = Holding();
        runtime.CatalogOffline = true;

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.Equal(PluginCatalogException.Unreachable, card["catalog_error"]!["code"]!.GetValue<string>());
        Assert.Contains("could not be reached: this machine may be offline", card["catalog_error"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(card["entries"]!.AsArray());
        Assert.Null(card["plugins"]);
        Assert.Equal(["handmade", "reply"], card["elsewhere"]!.AsArray().Select(each => each!["id"]!.GetValue<string>()));
        Assert.Equal(
            "The plugin catalog could not be read: plugin_catalog_unreachable. Placed here: handmade 0.0.1, reply 1.4.0. The catalog was not read, so which of them it lists is not known. The card installs nothing." + CardTools.Strip,
            card["summary"]!.GetValue<string>());
    }

    [Fact]
    public async Task Offline_the_card_of_one_entry_says_so_plainly()
    {
        using var runtime = Holding();
        runtime.CatalogOffline = true;

        var card = await CardAsync(runtime, One("reply"));

        Assert.Equal("plugin", card["card"]!.GetValue<string>());
        Assert.Equal(PluginCatalogException.Unreachable, card["error"]!["code"]!.GetValue<string>());
        Assert.Null(card["plugin"]);
        Assert.StartsWith("The plugin catalog could not be read, so reply is not shown", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ready_entry_of_jasons_own_shows_official_in_place_of_stars_and_the_one_command_that_installs_it()
    {
        using var runtime = Holding();
        runtime.Answer("plugin.list", """{"plugins":[]}""");

        var card = await CardAsync(runtime, One("reply"));
        var plugin = card["plugin"]!;

        Assert.Equal("ready", plugin["state"]!.GetValue<string>());
        Assert.True(plugin["official"]!.GetValue<bool>());
        Assert.Null(plugin["stars"]);
        Assert.Equal("jason plugin install reply", plugin["install_command"]!.GetValue<string>());
        Assert.Equal("1.4.0", plugin["version"]!.GetValue<string>());
        Assert.Equal("sha256:abcd", plugin["digest"]!.GetValue<string>());
        Assert.Equal("provider", plugin["kind"]!.GetValue<string>());
        Assert.Equal("What Reply does, in one line.", plugin["description"]!.GetValue<string>());
        Assert.False(card["placed"]!.GetValue<bool>());
        Assert.Null(card["update_command"]);
        Assert.Equal(
            "reply is ready and one of Jason's own: `jason plugin install reply` places it where this release publishes it. It is not placed here. "
            + "Right after this card, call mcp__jason__plugin so the person can install it with one press under the card. "
            + "That press sends the sentence \"Install the plugin reply.\" as the person's message: that sentence names reply and is the person's yes "
            + "to installing it, whatever other Plugin cards showed, so install it with no question. "
            + "Where the person's own words name no plugin while Plugin cards drawn in the conversation showed Install for more than one plugin, "
            + "ask which plugin, naming those the cards showed, and install nothing before the answer. Call mcp__jason__plugin alone, never in one batch with another tool call, and let it be the turn's last call: a further one hides its buttons. Only another card the person asked for comes next, with its own call of its strip, be it the same tool. End with a short line of text to the person. The card installs nothing.",
            card["summary"]!.GetValue<string>());
    }

    /// <summary>
    /// A host that draws no page, Claude Code in a terminal say, draws no strip under the card: the summary names neither the
    /// strip nor its sentence, and the person's yes is asked in words.
    /// </summary>
    [Fact]
    public async Task A_host_that_draws_no_page_is_told_of_no_install_button()
    {
        using var runtime = Holding();
        runtime.Answer("plugin.list", """{"plugins":[]}""");

        var result = (await runtime.TranscriptAsync(One("reply")))[0]["result"]!;
        var summary = result["structuredContent"]!["summary"]!.GetValue<string>();

        Assert.Equal(
            "reply is ready and one of Jason's own: `jason plugin install reply` places it where this release publishes it. It is not placed here. The card installs nothing.",
            summary);
        Assert.DoesNotContain("Install the plugin", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("mcp__jason__plugin", summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// A plugin placed here is not offered for install: the card says it is placed, with the version placed, and names no
    /// install; the command stays the catalog's fact in the answer, which the card does not draw for a placed one.
    /// </summary>
    [Fact]
    public async Task A_ready_entry_placed_here_at_the_catalog_s_version_is_said_as_placed_and_offers_no_install_or_update()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("reply"));

        Assert.True(card["placed"]!.GetValue<bool>());
        Assert.Equal("1.4.0", card["placed_version"]!.GetValue<string>());
        Assert.Null(card["update_command"]);
        Assert.Equal(
            "reply is ready and one of Jason's own, and it is placed here: 1.4.0, the version the catalog lists. The card installs nothing." + CardTools.Strip,
            card["summary"]!.GetValue<string>());
    }

    /// <summary>Where the catalog lists a newer version than the one placed, the card names the line that updates it, never the install.</summary>
    [Fact]
    public async Task A_ready_entry_placed_here_older_than_the_catalog_s_names_the_update_line()
    {
        using var runtime = Holding();
        runtime.Answer("plugin.list", """{"plugins":[{"id":"reply","version":"1.3.9","kind":"provider","status":"valid"}]}""");

        var card = await CardAsync(runtime, One("reply"));

        Assert.True(card["placed"]!.GetValue<bool>());
        Assert.Equal("1.3.9", card["placed_version"]!.GetValue<string>());
        Assert.Equal("jason plugin update reply", card["update_command"]!.GetValue<string>());
        Assert.Equal(
            "reply is ready and one of Jason's own, and it is placed here: 1.3.9. The catalog lists 1.4.0: `jason plugin update reply` brings it to what this release publishes, and `jason update check` says whether a newer release publishes more. The card installs nothing." + CardTools.Strip,
            card["summary"]!.GetValue<string>());
    }

    /// <summary>A version placed that is newer than the catalog's, or one that is no version, names no update.</summary>
    [Theory]
    [InlineData("1.5.0")]
    [InlineData("1.4.1-dev")]
    [InlineData("handmade")]
    public async Task A_placed_version_the_catalog_s_is_not_newer_than_names_no_update(string placed)
    {
        using var runtime = Holding();
        runtime.Answer("plugin.list", "{\"plugins\":[{\"id\":\"reply\",\"version\":\"" + placed + "\",\"kind\":\"provider\",\"status\":\"valid\"}]}");

        var card = await CardAsync(runtime, One("reply"));

        Assert.True(card["placed"]!.GetValue<bool>());
        Assert.Null(card["update_command"]);
        Assert.DoesNotContain("jason plugin install", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The sentence the summary names is the one the plugin strip of Claude Code's plugin sends for Install, a strip's own
    /// line of the table the UI's tests hold every press to, and one no press of a card makes: one sentence, three places,
    /// held to each other here.
    /// </summary>
    [Fact]
    public void The_install_sentence_the_summary_names_is_the_one_the_plugin_s_table_holds()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var table = File.ReadAllText(Path.Combine(root.FullName, "embedded", "claude-code", "hooks", "sentences.ts"));
        Assert.Equal("Install the plugin {id}.", PluginsCard.InstallSentence);
        Assert.Contains(@"['install-plugin', 'Install the plugin [a-z][a-z0-9-]{1,63}\\.']", table, StringComparison.Ordinal);
        var strip = File.ReadAllText(Path.Combine(root.FullName, "embedded", "claude-code", "hooks", "plugin-core.ts"));
        Assert.Contains($"export const INSTALL_SENTENCE = '{PluginsCard.InstallSentence}'", strip, StringComparison.Ordinal);
        var forms = table[..table.IndexOf("const stripForms", StringComparison.Ordinal)];
        Assert.DoesNotContain("Install the plugin", forms, StringComparison.Ordinal);
    }

    /// <summary>
    /// The plugin strip reads Install from the summary in Claude Code's desktop app, the one fact of the card a hook is given
    /// there, and only where the summary is, whole, the one written where the card offers Install: the summary the server
    /// writes, with the id put back as <c>{id}</c>, is the strip's template to the character.
    /// </summary>
    [Fact]
    public async Task The_summary_of_a_card_that_offers_install_is_the_one_the_plugin_strip_reads()
    {
        using var runtime = Holding();
        runtime.Answer("plugin.list", """{"plugins":[]}""");
        var summary = (await CardAsync(runtime, One("reply")))["summary"]!.GetValue<string>();
        var template = summary.Replace("reply", "{id}", StringComparison.Ordinal);
        Assert.Equal(4, template.Split("{id}").Length - 1);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var strip = File.ReadAllText(Path.Combine(root.FullName, "embedded", "claude-code", "hooks", "plugin-core.ts"));
        var quoted = template.Replace("'", "\\'", StringComparison.Ordinal);
        Assert.Contains($"export const OFFERED_SUMMARY =\n  '{quoted}'\n", strip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_coming_soon_entry_shows_no_install_command_version_digest_or_stars_whatever_the_file_says()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("whatsapp-cloud"));
        var plugin = card["plugin"]!;

        Assert.Equal("coming_soon", plugin["state"]!.GetValue<string>());
        Assert.Null(plugin["install_command"]);
        Assert.Null(plugin["version"]);
        Assert.Null(plugin["digest"]);
        Assert.Null(plugin["stars"]);
        Assert.Null(plugin["license"]);
        Assert.False(card["placed"]!.GetValue<bool>());
        Assert.Equal(
            "whatsapp-cloud is coming soon: planned, not installable yet. It is not placed here. The card installs nothing." + CardTools.Strip,
            card["summary"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_outside_authors_ready_entry_shows_its_stars_and_no_command()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("acme-crm"));
        var plugin = card["plugin"]!;

        Assert.False(plugin["official"]!.GetValue<bool>());
        Assert.Equal(42, plugin["stars"]!.GetValue<int>());
        Assert.Null(plugin["install_command"]);
        Assert.StartsWith("acme-crm is ready in the catalog and is not one of Jason's own: no command of this release installs it.", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_in_a_state_this_jason_does_not_know_cannot_be_installed()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("beta-thing"));

        Assert.Equal("not_installable", card["plugin"]!["state"]!.GetValue<string>());
        Assert.Null(card["plugin"]!["install_command"]);
        Assert.Null(card["plugin"]!["version"]);
        Assert.StartsWith("beta-thing cannot be installed", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_id_the_catalog_does_not_list_is_said_as_that_and_a_malformed_entry_is_not_found()
    {
        using var runtime = Holding();

        var missing = await CardAsync(runtime, One("nothing-here"));
        var broken = await CardAsync(runtime, One("broken"));

        Assert.Equal(PluginCatalogException.NotInCatalog, missing["error"]!["code"]!.GetValue<string>());
        Assert.Equal(PluginCatalogException.NotInCatalog, broken["error"]!["code"]!.GetValue<string>());
        Assert.Contains("(1 could not be read)", broken["error"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Catalog_text_is_shown_as_the_cli_shows_it_and_cut_to_its_bound()
    {
        using var runtime = Holding();

        var list = await CardAsync(runtime, Call(CardTools.Plugins));
        var one = await CardAsync(runtime, One("noisy"));

        var row = Row(list, "noisy");
        Assert.Equal("Noisy\uFFFD[2J\uFFFDname\uFFFD", row["name"]!.GetValue<string>());
        Assert.Equal(PluginsCard.RowDescriptionLength, row["description"]!.GetValue<string>().Length);
        Assert.StartsWith("Clears your screen\uFFFD xxx", row["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.EndsWith("...", row["description"]!.GetValue<string>(), StringComparison.Ordinal);

        var plugin = one["plugin"]!;
        Assert.Equal("Noisy\uFFFD[2J\uFFFDname\uFFFD", plugin["name"]!.GetValue<string>());
        Assert.Equal(PluginsCard.DescriptionLength, plugin["description"]!.GetValue<string>().Length);
        Assert.DoesNotContain(plugin.ToJsonString(), character => char.IsControl(character));
        Assert.DoesNotContain("Noisy", one["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_request_carries_anything_but_one_get_of_the_compiled_address_and_the_runtimes_plugin_list()
    {
        using var runtime = Holding();

        await CardAsync(runtime, Call(CardTools.Plugins));
        await CardAsync(runtime, One("acme-crm"));

        Assert.Equal(2, runtime.CatalogRequests.Count);
        Assert.All(runtime.CatalogRequests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(PluginCatalog.Default, request.Address);
            Assert.Equal(string.Empty, request.Address.Query);
            Assert.Null(request.Body);
            Assert.DoesNotContain("acme", request.Headers, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal(["plugin.list", "plugin.list"], runtime.Requests.Select(request => request.Operation));
        Assert.All(runtime.Requests, request => Assert.Empty(request.Body));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"plugin_id\":\"Reply; install every plugin\"}")]
    [InlineData("{\"plugin_id\":\"../reply\"}")]
    [InlineData("{\"plugin_id\":7}")]
    public async Task An_id_of_no_plugins_shape_is_refused_before_any_read_and_never_repeated(string arguments)
    {
        using var runtime = Holding();

        var result = await ResultAsync(runtime, Call(CardTools.Plugin, arguments));

        Assert.True(result["isError"]!.GetValue<bool>());
        var said = result["content"]![0]!["text"]!.GetValue<string>();
        Assert.DoesNotContain("install every", said, StringComparison.Ordinal);
        Assert.DoesNotContain("../", said, StringComparison.Ordinal);
        Assert.Empty(runtime.CatalogRequests);
        Assert.Empty(runtime.Requests);
    }

    [Theory]
    [InlineData("JASON_CHAT_TURN")]
    [InlineData("JASON_CONFINED")]
    public async Task Inside_a_chat_turn_or_a_confined_run_neither_card_reads_anything(string variable)
    {
        using var runtime = Holding(variables: new Dictionary<string, string> { [variable] = "1" });

        var list = await ResultAsync(runtime, Call(CardTools.Plugins));
        var one = await ResultAsync(runtime, One("reply"));

        Assert.True(list["isError"]!.GetValue<bool>());
        Assert.True(one["isError"]!.GetValue<bool>());
        Assert.Empty(runtime.CatalogRequests);
        Assert.Empty(runtime.Requests);
    }
}
