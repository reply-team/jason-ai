using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Cli.Cards;
using Jason.Cli.Tests.Human;
using Jason.Contracts.Discovery;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// <c>show_start</c> from the side of the agent host: the Start card draws Jason's own facts, every one from an operation a
/// verb has, against a stand-in runtime that answers with the exchanges the runtime's own tests recorded, or with a
/// refusal of the runtime's shape where a test says so. The provider's own program is never read and never named.
/// </summary>
public sealed class StartCardTests
{
    private const string Campaign = "cmp_1";

    [Fact]
    public async Task With_no_campaign_it_names_the_plugin_each_channel_sends_through_and_reads_no_account()
    {
        using var runtime = new StartRuntime();

        var result = await runtime.CallAsync("{\"who\":\"Heads of sales\",\"offer\":\"A pilot\",\"written_as\":\"Ada\",\"channels\":\"Email and LinkedIn\"}");
        var card = result["structuredContent"]!;

        Assert.False(result["isError"]!.GetValue<bool>());
        Assert.Equal("start", card["card"]!.GetValue<string>());
        Assert.Equal("Heads of sales", card["plan"]!["who"]!.GetValue<string>());
        Assert.Equal(["email", "linkedin"], card["channels"]!.AsArray().Select(each => each!.GetValue<string>()));
        Assert.Null(card["campaign"]);
        Assert.Null(card["accounts"]);
        var email = card["sending"]![0]!;
        Assert.Equal("email", email["channel"]!.GetValue<string>());
        Assert.Equal("reply", email["plugin"]!["id"]!.GetValue<string>());
        Assert.True(email["usable"]!.GetValue<bool>());
        var summary = card["summary"]!.GetValue<string>();
        Assert.Contains("Accounts are read for an agent", summary, StringComparison.Ordinal);
        Assert.Contains("Every message waits for the person's yes.", summary, StringComparison.Ordinal);
        Assert.Equal(summary, result["content"]![0]!["text"]!.GetValue<string>());
        Assert.Empty(runtime.Bodies("sender.list"));
        Assert.Empty(runtime.Bodies("route.resolve"));
        Assert.Single(runtime.Bodies("route.list"));
    }

    /// <summary>The provider's name is data from its manifest as plugin.list answers it: a plugin named otherwise is drawn by that name.</summary>
    [Fact]
    public async Task The_plugins_name_is_the_one_its_manifest_gives()
    {
        using var runtime = new StartRuntime();
        var plugins = JsonNode.Parse(CopyPromptTests.Fixture("plugin.list", "card-accounts-reply"))!;
        plugins["plugins"]![0]!["name"] = "Acme Mail";
        runtime.Answer("plugin.list", plugins.ToJsonString());

        var card = (await runtime.CallAsync("{\"channels\":\"Email\"}"))["structuredContent"]!;

        Assert.Equal("Acme Mail", card["sending"]![0]!["plugin"]!["name"]!.GetValue<string>());
        Assert.Contains("go through Acme Mail", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(card["sending"]!.AsArray());
    }

    [Fact]
    public async Task With_no_route_it_says_no_plugin_is_routed_and_for_a_campaign_in_the_routes_own_words()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("route.list", CopyPromptTests.Fixture("route.list", "empty"));

        var none = (await runtime.CallAsync("{}"))["structuredContent"]!;
        Assert.Null(none["sending"]![0]!["plugin"]);
        Assert.Contains("No plugin is routed to send email yet.", none["summary"]!.GetValue<string>(), StringComparison.Ordinal);

        runtime.Answer("route.resolve", StartRuntime.Recorded("route.resolve", "card-plan-no-route-email"));
        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_1\",\"channels\":\"email\"}"))["structuredContent"]!;
        var email = card["sending"]![0]!;
        Assert.Null(email["plugin"]);
        Assert.Equal("no_route", email["said"]!["code"]!.GetValue<string>());
        Assert.StartsWith("No route sends 'message.send' on 'email'", email["said"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(email["said"]!["retryable"]!.GetValue<bool>());
    }

    [Fact]
    public async Task An_unusable_plugin_is_said_in_the_plugins_own_words()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("plugin.list", CopyPromptTests.Fixture("plugin.list", "reply-unavailable"));

        var card = (await runtime.CallAsync("{\"channels\":\"email\"}"))["structuredContent"]!;
        var email = card["sending"]![0]!;

        Assert.False(email["usable"]!.GetValue<bool>());
        Assert.Equal("unavailable", email["plugin"]!["status"]!.GetValue<string>());
        Assert.Equal("executable_incompatible", email["problems"]![0]!["code"]!.GetValue<string>());
        Assert.Contains("cannot send now (executable_incompatible)", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task For_a_campaign_the_route_says_whether_it_can_send_and_the_problems_it_would_name()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("route.resolve", StartRuntime.Recorded("route.resolve", "archive-pause-unusable"));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_1\",\"channels\":\"email\"}"))["structuredContent"]!;
        var email = card["sending"]![0]!;

        Assert.False(email["usable"]!.GetValue<bool>());
        Assert.Equal("plugin_operation_unsupported", email["problems"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("Reply", email["plugin"]!["name"]!.GetValue<string>());
        var resolve = Assert.Single(runtime.Bodies("route.resolve"));
        Assert.Equal("message.send", resolve["operation"]!.GetValue<string>());
        Assert.Equal("email", resolve["channel"]!.GetValue<string>());
        Assert.Empty(runtime.Bodies("route.list"));
    }

    /// <summary>The accounts: a page of sender.list per channel, the person's own, each with Jason's four status words and the provider's own word as data.</summary>
    [Fact]
    public async Task For_a_campaign_it_reads_each_channels_own_accounts_with_their_four_states()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", body => body["sender_channel"]!.GetValue<string>() == "email"
            ? (HttpStatusCode.OK, Page("email",
                Account("email", "Ada Example", "ada@example.test", "active", "connected"),
                Account("email", null, "old@example.test", "inactive", "paused"),
                Account("email", "Lost", "lost@example.test", "disconnected", "disconnected")))
            : (HttpStatusCode.OK, Page("linkedin", Account("linkedin", "Ada on LinkedIn", null, "other", "dailyLimitReached"))));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_1\"}"))["structuredContent"]!;

        Assert.Equal("Spring launch", card["campaign"]!["name"]!.GetValue<string>());
        Assert.Equal("active", card["campaign"]!["status"]!.GetValue<string>());
        var accounts = card["accounts"]!.AsArray();
        Assert.Equal(["email", "linkedin"], accounts.Select(each => each!["channel"]!.GetValue<string>()));
        Assert.Equal(["active", "inactive", "disconnected"], accounts[0]!["items"]!.AsArray().Select(each => each!["status"]!.GetValue<string>()));
        Assert.Equal("other", accounts[1]!["items"]![0]!["status"]!.GetValue<string>());
        Assert.Equal("dailyLimitReached", accounts[1]!["items"]![0]!["vendor_status"]!.GetValue<string>());
        Assert.Null(accounts[0]!["items"]![1]!["name"]);
        Assert.Equal("listed", accounts[0]!["state"]!.GetValue<string>());
        Assert.Null(accounts[0]!["said"]);
        var summary = card["summary"]!.GetValue<string>();
        Assert.Contains("3 email accounts, 1 active.", summary, StringComparison.Ordinal);
        Assert.Contains("1 LinkedIn account, 0 active.", summary, StringComparison.Ordinal);

        var asked = runtime.Bodies("sender.list");
        Assert.Equal(["email", "linkedin"], asked.Select(body => body["sender_channel"]!.GetValue<string>()).Order());
        Assert.All(asked, body =>
        {
            Assert.Equal(Campaign, body["campaign_id"]!.GetValue<string>());
            Assert.Equal("own", body["owners"]!.GetValue<string>());
            Assert.Equal(100, body["limit"]!.GetValue<int>());
            Assert.Equal(0, body["offset"]!.GetValue<int>());
        });
    }

    [Fact]
    public async Task A_channel_the_provider_account_does_not_include_is_said_so()
    {
        using var runtime = new StartRuntime();
        var page = JsonNode.Parse(Page("linkedin"))!;
        page["channels"]!["linkedin"] = "not_included";
        runtime.Answer("sender.list", _ => (HttpStatusCode.OK, page.ToJsonString()));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_1\",\"channels\":\"LinkedIn\"}"))["structuredContent"]!;

        Assert.Equal("not_included", card["accounts"]![0]!["state"]!.GetValue<string>());
        Assert.Contains("does not include LinkedIn", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>Where sender.list fails, the card carries the failure's own code and class as the runtime gives them, never a guess.</summary>
    [Fact]
    public async Task A_failed_read_of_the_accounts_carries_its_code_and_class_as_the_runtime_gave_them()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", body => body["sender_channel"]!.GetValue<string>() == "email"
            ? (HttpStatusCode.BadGateway, "{\"error\":{\"code\":\"auth_required\",\"message\":\"The provider's program is not signed in.\",\"retryable\":false}}")
            : (HttpStatusCode.BadGateway, "{\"error\":{\"code\":\"rate_limited\",\"message\":\"Try again in a minute.\",\"retryable\":true}}"));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_1\"}"))["structuredContent"]!;
        var email = card["accounts"]![0]!["said"]!;
        var linkedin = card["accounts"]![1]!["said"]!;

        Assert.Equal("auth_required", email["code"]!.GetValue<string>());
        Assert.Equal("The provider's program is not signed in.", email["message"]!.GetValue<string>());
        Assert.False(email["retryable"]!.GetValue<bool>());
        Assert.Equal("rate_limited", linkedin["code"]!.GetValue<string>());
        Assert.True(linkedin["retryable"]!.GetValue<bool>());
        Assert.Empty(card["accounts"]![0]!["items"]!.AsArray());
        var summary = card["summary"]!.GetValue<string>();
        Assert.Contains("The email accounts could not be read: auth_required, not retryable.", summary, StringComparison.Ordinal);
        Assert.Contains("The LinkedIn accounts could not be read: rate_limited, retryable.", summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_campaign_this_installation_does_not_hold_is_a_tool_error()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("campaign.get", _ => (HttpStatusCode.NotFound, "{\"error\":{\"code\":\"campaign_not_found\",\"message\":\"No campaign.\",\"retryable\":false}}"));

        var result = await runtime.CallAsync("{\"campaign_id\":\"cmp_9\"}");

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Empty(runtime.Bodies("sender.list"));
    }

    [Fact]
    public async Task Show_start_says_it_only_reads()
    {
        using var runtime = new StartRuntime();

        var lines = await runtime.TranscriptAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}");
        var tool = lines[0]["result"]!["tools"]!.AsArray().Single(each => each!["name"]!.GetValue<string>() == "show_start")!;

        Assert.True(tool["annotations"]!["readOnlyHint"]!.GetValue<bool>());
        Assert.Contains("mcp__jason__connect", tool["description"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>Nothing in what the server reads or says names the provider's program or its verbs.</summary>
    [Fact]
    public async Task The_card_reads_only_the_runtime()
    {
        using var runtime = new StartRuntime();

        await runtime.CallAsync("{\"campaign_id\":\"cmp_1\"}");

        Assert.Equal(["campaign.get", "plugin.list", "route.resolve", "sender.list"], runtime.Requests.Select(request => request.Operation).Distinct().Order());
    }

    private static string Account(string channel, string? name, string? address, string status, string? vendor) =>
        new JsonObject
        {
            ["external_id"] = "s_" + (address ?? name ?? "x").Length,
            ["channel"] = channel,
            ["name"] = name,
            ["address"] = address,
            ["status"] = status,
            ["owner"] = "own",
            ["vendor"] = new JsonObject { ["status"] = vendor },
        }.ToJsonString();

    private static string Page(string channel, params string[] items) =>
        new JsonObject
        {
            ["plugin_id"] = "reply",
            ["items"] = new JsonArray(items.Select(each => JsonNode.Parse(each)).ToArray()),
            ["has_more"] = false,
            ["channels"] = new JsonObject { ["email"] = channel == "email" ? "listed" : "not_asked", ["linkedin"] = channel == "linkedin" ? "listed" : "not_asked" },
            ["vendor"] = new JsonObject { ["ordering"] = "email_then_linkedin" },
        }.ToJsonString();
}

/// <summary>
/// A runtime that is not there, for the Start card: each operation answered from a recorded exchange, its status and its
/// response, or by a function of what was asked; what was asked is kept.
/// </summary>
internal sealed class StartRuntime : IDisposable
{
    private static readonly RuntimeDescriptor Live = new("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch);

    private readonly TempPaths _paths = new();

    private readonly Dictionary<string, Func<JsonObject, (HttpStatusCode Status, string Body)>> _answers = new(StringComparer.Ordinal)
    {
        ["campaign.get"] = _ => (HttpStatusCode.OK, CopyPromptTests.Fixture("campaign.get", "card-status")),
        ["plugin.list"] = _ => (HttpStatusCode.OK, CopyPromptTests.Fixture("plugin.list", "card-accounts-reply")),
        ["route.list"] = _ => (HttpStatusCode.OK, CopyPromptTests.Fixture("route.list", "card-accounts-reply")),
        ["route.resolve"] = _ => (HttpStatusCode.OK, CopyPromptTests.Fixture("route.resolve", "card-plan-email")),
        ["sender.list"] = _ => (HttpStatusCode.OK, CopyPromptTests.Fixture("sender.list", "card-accounts-reply")),
    };

    public StartRuntime()
    {
        _paths.WriteDescriptor(Live);
        Environment = new CliEnvironment(
            TextWriter.Null,
            TextWriter.Null,
            _paths.Paths,
            new FakeHandler(request =>
            {
                var operation = request.RequestUri!.AbsolutePath.Split('/')[^1];
                var body = JsonNode.Parse(request.Content!.ReadAsStringAsync(CancellationToken.None).GetAwaiter().GetResult())!.AsObject();
                lock (Requests)
                {
                    Requests.Add((operation, body));
                }

                var (status, answer) = _answers.TryGetValue(operation, out var answering)
                    ? answering(body)
                    : throw new InvalidOperationException($"The stand-in runtime holds no answer for {operation}.");
                return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
            }),
            Variables: new Dictionary<string, string>(),
            Clock: new FixedClock(DateTimeOffset.Parse("2026-10-16T09:00:00Z", System.Globalization.CultureInfo.InvariantCulture)) { Zone = TimeZoneInfo.Utc });
    }

    public CliEnvironment Environment { get; }

    public List<(string Operation, JsonObject Body)> Requests { get; } = [];

    /// <summary>A recorded exchange's status and response, as one answer.</summary>
    public static (HttpStatusCode, string) Recorded(string operation, string name)
    {
        var path = Path.Combine(CopyPromptTests.RepositoryRoot(), "docs", "api", "fixtures", operation, name + ".json");
        var exchange = JsonNode.Parse(File.ReadAllText(path))!;
        return ((HttpStatusCode)exchange["status"]!.GetValue<int>(), exchange["response"]!.ToJsonString());
    }

    public void Answer(string operation, string response) => _answers[operation] = _ => (HttpStatusCode.OK, response);

    public void Answer(string operation, (HttpStatusCode Status, string Body) answer) => _answers[operation] = _ => answer;

    public void Answer(string operation, Func<JsonObject, (HttpStatusCode Status, string Body)> answer) => _answers[operation] = answer;

    public List<JsonObject> Bodies(string operation)
    {
        lock (Requests)
        {
            return Requests.Where(request => request.Operation == operation).Select(request => request.Body).ToList();
        }
    }

    /// <summary>One call of show_start with these arguments: its result.</summary>
    public async Task<JsonNode> CallAsync(string arguments)
    {
        Requests.Clear();
        var lines = await TranscriptAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"show_start\",\"arguments\":" + arguments + "}}");
        return lines[0]["result"]!;
    }

    public async Task<List<JsonNode>> TranscriptAsync(params string[] lines)
    {
        using var output = new StringWriter();
        var exit = await McpServer.RunAsync(Environment, new StringReader(string.Join('\n', lines) + "\n"), output, TestContext.Current.CancellationToken);
        Assert.Equal(0, exit);
        return output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!).ToList();
    }

    public void Dispose() => _paths.Dispose();
}
