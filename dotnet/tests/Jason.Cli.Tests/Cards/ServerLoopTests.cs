using System.Net;
using System.Text.Json.Nodes;
using Jason.Cli.Cards;
using Jason.Cli.Tests.Human;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// The server's loop against what a host or an installation can hand it that is not well formed: no message ends the
/// server, an installation it cannot ask is said plainly by what is wrong with it, a walk for an item that waits is
/// bounded, and the inert rule and the arguments a tool takes are held as the rest of the tree holds them.
/// </summary>
public sealed class ServerLoopTests
{
    private const string Ping = "{\"jsonrpc\":\"2.0\",\"id\":99,\"method\":\"ping\"}";

    private static string Call(int id, string tool, string arguments = "{}") =>
        "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}}";

    /// <summary>
    /// A member named twice cannot be read as one object. The message is refused with the id where it was read, the next
    /// line is answered, and stderr says one fixed sentence that holds no text of the message.
    /// </summary>
    [Theory]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"id\":2,\"method\":\"ping\",\"SENTINEL_TOP\":1,\"SENTINEL_TOP\":2}", null)]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"show_today\",\"SENTINEL_PARAMS\":1,\"SENTINEL_PARAMS\":2}}", 4)]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"tools/call\",\"params\":{\"name\":\"show_needs\",\"arguments\":{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"SENTINEL_ARGS\":1,\"SENTINEL_ARGS\":2}}}", 6)]
    public async Task A_member_named_twice_is_refused_and_the_next_line_is_answered(string line, int? id)
    {
        using var runtime = new CardsRuntime();

        var answers = await runtime.TranscriptAsync(line, Ping);

        Assert.Equal(2, answers.Count);
        Assert.Equal(-32600, answers[0]["error"]!["code"]!.GetValue<int>());
        Assert.Equal(id, answers[0]["id"]?.GetValue<int>());
        Assert.Equal(99, answers[1]["id"]!.GetValue<int>());
        Assert.NotNull(answers[1]["result"]);
        Assert.DoesNotContain("SENTINEL", runtime.Error.ToString(), StringComparison.Ordinal);
        Assert.Contains("mcp-server: a message that could not be read was refused.", runtime.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A descriptor that holds no usable address is no runtime to ask: the tool says so plainly, and the next line is answered.</summary>
    [Theory]
    [InlineData("{\"api_version\":\"v1\"}")]
    [InlineData("{\"api_version\":\"v1\",\"runtime_version\":\"0.1.0\",\"instance_id\":\"rt_1\",\"pid\":7,\"base_url\":\"not an address\",\"token\":\"t\",\"started_at\":\"2026-10-16T09:00:00Z\"}")]
    public async Task A_descriptor_with_no_usable_address_is_not_running(string descriptor)
    {
        using var runtime = new CardsRuntime(descriptor: false);
        runtime.WriteRawDescriptor(descriptor);

        var answers = await runtime.TranscriptAsync(Call(1, "show_today"), Ping);

        Assert.True(answers[0]["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal(CardTools.NotRunning, answers[0]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.NotNull(answers[1]["result"]);
    }

    [Fact]
    public async Task A_descriptor_this_account_may_not_read_has_its_own_sentence()
    {
        using var runtime = new CardsRuntime();
        runtime.DenyDescriptor();
        try
        {
            var result = (await runtime.TranscriptAsync(Call(1, "show_today")))[0]["result"]!;

            Assert.True(result["isError"]!.GetValue<bool>());
            Assert.Equal(CardTools.DescriptorDenied, result["content"]![0]!["text"]!.GetValue<string>());
            Assert.Empty(runtime.Requests);
        }
        finally
        {
            runtime.AllowDescriptor();
        }
    }

    [Fact]
    public async Task A_token_the_runtime_refuses_has_its_own_sentence()
    {
        using var runtime = new CardsRuntime();
        runtime.Refuse("approval.list", HttpStatusCode.Unauthorized, "unauthorized");

        var result = (await runtime.TranscriptAsync(Call(1, "show_needs")))[0]["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Equal(CardTools.TokenRefused, result["content"]![0]!["text"]!.GetValue<string>());
    }

    /// <summary>With no item named, at most the first five rows are read to find one that still waits.</summary>
    [Fact]
    public async Task With_no_item_named_at_most_five_rows_are_read()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.list", Many(12));
        runtime.Answer("decision.list", "{\"items\":[],\"next_cursor\":null}");
        var decided = JsonNode.Parse(CopyPromptTests.Fixture("approval.get", "card-needs-decided"))!;
        runtime.Answer("approval.get", decided.ToJsonString());

        var card = (await runtime.TranscriptAsync(Call(1, "show_needs")))[0]["result"]!["structuredContent"]!;

        Assert.Equal(5, runtime.Bodies("approval.get").Count);
        Assert.Null(card["opened"]);
        Assert.Contains("None of the first items listed still waits", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>A read that times out ends the walk at once, and the card says the item could not be read.</summary>
    [Fact]
    public async Task With_no_item_named_a_read_that_times_out_ends_the_walk()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.list", Many(12));
        runtime.Answer("decision.list", "{\"items\":[],\"next_cursor\":null}");
        runtime.TimeOut("approval.get");

        var card = (await runtime.TranscriptAsync(Call(1, "show_needs")))[0]["result"]!["structuredContent"]!;

        Assert.Single(runtime.Bodies("approval.get"));
        Assert.Null(card["opened"]);
        Assert.Contains("could not be read", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>The three variables make the server inert by one rule, present and not empty: white space is present.</summary>
    [Theory]
    [InlineData("JASON_CHAT_TURN")]
    [InlineData("JASON_ATTEMPT_ID")]
    [InlineData("JASON_CONFINED")]
    public async Task Each_variable_present_and_not_empty_makes_it_inert(string variable)
    {
        using var runtime = new CardsRuntime(variables: new Dictionary<string, string> { [variable] = " " });

        var tools = (await runtime.TranscriptAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}"))[0]["result"]!["tools"]!.AsArray();

        Assert.Empty(tools);
    }

    [Theory]
    [InlineData("[\"apr_2\"]")]
    [InlineData("\"apr_2\"")]
    [InlineData("{\"item_id\":\"apr_01ARZ3NDEKTSV4RRFFQ69G5F02\",\"SENTINEL_UNLISTED\":\"x\"}")]
    public async Task Arguments_that_are_no_object_or_name_what_the_tool_does_not_take_are_invalid_params(string arguments)
    {
        using var runtime = new CardsRuntime();

        var answer = (await runtime.TranscriptAsync(Call(1, "show_needs", arguments)))[0];

        Assert.Equal(-32602, answer["error"]!["code"]!.GetValue<int>());
        Assert.DoesNotContain("SENTINEL", answer.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty(runtime.Requests);
    }

    private static string Many(int count) =>
        new JsonObject
        {
            ["items"] = new JsonArray(Enumerable.Range(1, count).Select(at => (JsonNode)new JsonObject
            {
                ["id"] = "apr_" + at,
                ["operation"] = "message.send",
                ["contact_name"] = "Someone",
                ["campaign_id"] = "cmp_1",
                ["campaign_name"] = "Autumn",
                ["requested_at"] = "2026-10-16T08:00:00Z",
            }).ToArray()),
            ["next_cursor"] = null,
        }.ToJsonString();
}
