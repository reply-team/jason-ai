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
    private const string Campaign = "cmp_01ARZ3NDEKTSV4RRFFQ69G5F01";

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

        // A route that names no profile, to a plugin whose binding takes one: its sends go through whichever of its accounts
        // is current, which the card never reads, so it names none. Breaks if such a route is drawn as no account, or as a
        // profile of the card's guess.
        Assert.NotNull(email["account"]);
        Assert.Null(email["account"]!["profile"]);
        Assert.Contains("Sends on email go through reply (whichever of its accounts is current), which can send now.", summary, StringComparison.Ordinal);

        // A route that names no profile, to a plugin whose binding takes none, names no account; where plugin.list was not
        // read, nothing says what the binding takes, so none either. Breaks if every route that names no profile is given an
        // account line whatever its plugin's binding takes.
        runtime.Answer("route.list", CopyPromptTests.Fixture("route.list", "card-plan-global-channels"));
        runtime.Answer("plugin.list", PluginsWithOtherTool(takesProfile: false));
        var channels = (await runtime.CallAsync("{}"))["structuredContent"]!;
        Assert.Equal("other-tool", channels["sending"]![1]!["plugin"]!["id"]!.GetValue<string>());
        Assert.Null(channels["sending"]![1]!["account"]);
        Assert.NotNull(channels["sending"]![0]!["account"]);
        Assert.Contains("Sends on LinkedIn go through other-tool, which", channels["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        runtime.Answer("plugin.list", (HttpStatusCode.InternalServerError, "{\"error\":{\"code\":\"internal_error\",\"message\":\"Not read.\",\"retryable\":true}}"));
        var unlisted = (await runtime.CallAsync("{}"))["structuredContent"]!;
        Assert.Equal([true, true], unlisted["sending"]!.AsArray().Select(each => each!["account"] is null));

        // The account is the route's, for any plugin, never a vendor's id: a plugin other than reply whose binding takes a
        // profile is named by the profile its route names, and with none named its line says whichever of its accounts is
        // current. Breaks if the card tells an account only for one plugin it knows by id.
        runtime.Answer("plugin.list", PluginsWithOtherTool(takesProfile: true));
        var other = (await runtime.CallAsync("{}"))["structuredContent"]!;
        Assert.NotNull(other["sending"]![1]!["account"]);
        Assert.Null(other["sending"]![1]!["account"]!["profile"]);
        Assert.Contains("Sends on LinkedIn go through other-tool (whichever of its accounts is current), which", other["summary"]!.GetValue<string>(), StringComparison.Ordinal);

        // Each channel names the profile of the route that names its plugin: the default's for email, LinkedIn's own route's
        // for LinkedIn, and the model is told each by its plain name. Breaks if every channel takes the default's binding, if
        // the card reads no binding at all, or if the summary goes back to saying only that the card names the account.
        var named = JsonNode.Parse(CopyPromptTests.Fixture("route.list", "card-plan-global-channels"))!;
        named["global"]!["default"]!["binding"] = new JsonObject { ["profile"] = "work" };
        named["global"]!["default"]!["binding_identity"] = "sha256:recorded-work";
        var linkedin = named["global"]!["channels"]!["message.send"]!["linkedin"]!;
        linkedin["binding"] = new JsonObject { ["profile"] = "li" };
        linkedin["binding_identity"] = "sha256:recorded-li";
        runtime.Answer("route.list", named.ToJsonString());
        var accounts = (await runtime.CallAsync("{}"))["structuredContent"]!;
        Assert.Equal(["work", "li"], accounts["sending"]!.AsArray().Select(each => each!["account"]?["profile"]?.GetValue<string>()));
        var told = accounts["summary"]!.GetValue<string>();
        Assert.Contains("Sends on email go through reply (account \"work\"), which can send now.", told, StringComparison.Ordinal);
        Assert.Contains("Sends on LinkedIn go through other-tool (account \"li\"), which can send now.", told, StringComparison.Ordinal);
        Assert.DoesNotContain("the card names", told, StringComparison.Ordinal);
    }

    /// <summary>
    /// plugin.list as recorded, with other-tool listed beside the recorded plugin: a copy of its entry under that id and
    /// name, whose binding schema takes a profile or, with that property removed, takes none.
    /// </summary>
    private static string PluginsWithOtherTool(bool takesProfile)
    {
        var plugins = JsonNode.Parse(CopyPromptTests.Fixture("plugin.list", "card-accounts-reply"))!;
        var other = plugins["plugins"]![0]!.DeepClone();
        other["id"] = "other-tool";
        other["name"] = "Other Tool";
        if (!takesProfile)
        {
            other["binding_schema"]!["properties"]!.AsObject().Remove("profile");
        }

        plugins["plugins"]!.AsArray().Add(other);
        plugins["snapshot"]!["plugin_count"] = 2;
        return plugins.ToJsonString();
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
        // The summary names the plugin by its id: the manifest's name is its author's text, drawn on the card alone.
        Assert.Contains("go through " + card["sending"]![0]!["plugin"]!["id"]!.GetValue<string>(), card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("Acme Mail", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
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
        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"email\"}"))["structuredContent"]!;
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
        var summary = card["summary"]!.GetValue<string>();
        Assert.Contains("cannot send now (executable_incompatible)", summary, StringComparison.Ordinal);
        // A route that names a plugin which cannot be used now is not the state before set-up. Breaks if the model is told
        // that no provider is connected and sent to wire a plugin and a route, which would write over the route there is.
        Assert.Contains("Before Go: reply is routed but cannot be used now;", summary, StringComparison.Ordinal);
        Assert.Contains("Next: the route already names reply, which cannot be used now (executable_incompatible): `jason plugin list` says what to fix, and you write no route over it.", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("no provider is connected", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("wire its plugin", summary, StringComparison.Ordinal);

        // A probe that did not finish at a start holds the plugin back too, under a code of no executable: its state says so.
        var probed = JsonNode.Parse(CopyPromptTests.Fixture("plugin.list", "reply-unavailable"))!;
        probed["plugins"]![0]!["problems"]![0]!["code"] = "probe_timed_out";
        runtime.Answer("plugin.list", probed.ToJsonString());
        var timedOut = (await runtime.CallAsync("{\"channels\":\"email\"}"))["structuredContent"]!["summary"]!.GetValue<string>();
        Assert.Contains("Next: the route already names reply, which cannot be used now (probe_timed_out): `jason plugin list` says what to fix, and you write no route over it.", timedOut, StringComparison.Ordinal);

        // A plugin that is valid and does not send messages is not held back by the machine: the route that names it is
        // what to fix, and with no agent no resolve can be asked. Breaks if the model is sent to `jason plugin list` to
        // repair a plugin that is fine, or told to write no route where a route is the fix.
        runtime.Answer("plugin.list", ReplyNotSending());
        var silent =(await runtime.CallAsync("{\"channels\":\"email\"}"))["structuredContent"]!["summary"]!.GetValue<string>();
        Assert.Contains("Before Go: the route to reply cannot send now;", silent, StringComparison.Ordinal);
        Assert.Contains("Next: the route names reply, which cannot send now: `jason route list` shows the route and `jason plugin list` what reply performs.", silent, StringComparison.Ordinal);
        Assert.DoesNotContain("write no route", silent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task For_a_campaign_the_route_says_whether_it_can_send_and_the_problems_it_would_name()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("plugin.list", ReplyNotSending());
        runtime.Answer("route.resolve", Refusing("plugin_operation_unsupported"));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"email\"}"))["structuredContent"]!;
        var email = card["sending"]![0]!;

        Assert.False(email["usable"]!.GetValue<bool>());
        Assert.Equal("plugin_operation_unsupported", email["problems"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("Reply", email["plugin"]!["name"]!.GetValue<string>());
        var resolve = Assert.Single(runtime.Bodies("route.resolve"));
        Assert.Equal("message.send", resolve["operation"]!.GetValue<string>());
        Assert.Equal("email", resolve["channel"]!.GetValue<string>());
        Assert.Empty(runtime.Bodies("route.list"));

        // For a draft, the next step fits the cause. A hold of the machine: `jason plugin list` names the repair, and no
        // route is written over the one there is, while LinkedIn, which no route sends, is never told it may not get one.
        // Any other cause is the route's: its resolve, for this agent and this channel, says what to fix, and no route is
        // forbidden. Breaks if a cause the route holds is sent to `jason plugin list` or told to write no route, or if a
        // channel with no route is told it may not get one.
        var draft = JsonNode.Parse(CopyPromptTests.Fixture("campaign.get", "card-status"))!;
        draft["status"] = "draft";
        runtime.Answer("campaign.get", draft.ToJsonString());
        // Each cause as the runtime answers it: the plugins as plugin.list lists them beside that code. The machine's hold is
        // said by the plugin's state where plugin.list was read, and by the resolve's code alone where it was refused.
        var pluginsRefused = (HttpStatusCode.InternalServerError, "{\"error\":{\"code\":\"internal_error\",\"message\":\"The plugins could not be listed.\",\"retryable\":true}}");
        foreach (var (code, plugins) in new (string, (HttpStatusCode, string))[]
        {
            ("plugin_unavailable", StartRuntime.Recorded("plugin.list", "reply-unavailable")),
            ("plugin_unavailable", pluginsRefused),
            ("plugin_operation_unsupported", (HttpStatusCode.OK, ReplyNotSending())),
            ("binding_invalid", StartRuntime.Recorded("plugin.list", "card-accounts-reply")),
            ("plugin_not_loaded", StartRuntime.Recorded("plugin.list", "none")),
            ("contract_incompatible", StartRuntime.Recorded("plugin.list", "card-accounts-reply")),
        })
        {
            runtime.Answer("plugin.list", plugins);
            runtime.Answer("route.resolve", asked => asked["channel"]!.GetValue<string>() == "email"
                ? (HttpStatusCode.OK, Refusing(code))
                : NoRouteOn(asked["channel"]!.GetValue<string>()));

            var summary = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"Email and LinkedIn\"}"))["structuredContent"]!["summary"]!.GetValue<string>();

            Assert.Contains("No plugin is routed to send LinkedIn for this agent yet.", summary, StringComparison.Ordinal);
            Assert.DoesNotContain("you write no route.", summary, StringComparison.Ordinal);
            if (code == "plugin_unavailable")
            {
                Assert.Contains("Before Go: reply is routed but cannot be used now;", summary, StringComparison.Ordinal);
                Assert.Contains("Next: the route already names reply, which cannot be used now (plugin_unavailable): `jason plugin list` says what to fix, and you write no route over it.", summary, StringComparison.Ordinal);
            }
            else
            {
                Assert.Contains("Before Go: the route to reply cannot send now;", summary, StringComparison.Ordinal);
                Assert.Contains($"Next: the route names reply, which cannot send now ({code}): `jason route resolve --campaign cmp_1 --operation message.send --channel email` says what to fix.", summary, StringComparison.Ordinal);
                Assert.DoesNotContain("write no route", summary, StringComparison.Ordinal);
                Assert.DoesNotContain("jason plugin list", summary, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// The accounts: one read of sender.list for every channel, the person's own, with no sender_channel, so that a
    /// channel the provider account lacks is said under channels; each account with Jason's four status words and the
    /// provider's own word as data.
    /// </summary>
    [Fact]
    public async Task For_a_campaign_it_reads_every_channels_own_accounts_at_once_with_their_four_states()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", body => body.ContainsKey("sender_channel")
            ? (HttpStatusCode.BadGateway, FeatureUnavailable)
            : (HttpStatusCode.OK, Page(
                Account("email", "Ada Example", "ada@example.test", "active", "connected"),
                Account("email", null, "old@example.test", "inactive", "paused"),
                Account("email", "Lost", "lost@example.test", "disconnected", "disconnected"),
                Account("linkedin", "Ada on LinkedIn", null, "other", "dailyLimitReached"))));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}"))["structuredContent"]!;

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

        var asked = Assert.Single(runtime.Bodies("sender.list"));
        Assert.False(asked.ContainsKey("sender_channel"));
        Assert.Equal(Campaign, asked["campaign_id"]!.GetValue<string>());
        Assert.Equal("own", asked["owners"]!.GetValue<string>());
        Assert.Equal(100, asked["limit"]!.GetValue<int>());
        Assert.Equal(0, asked["offset"]!.GetValue<int>());

        // The recorded route's binding names no profile, and the plugin's binding takes one: the sends go through whichever
        // of its accounts is current, said as that.
        Assert.NotNull(card["sending"]![0]!["account"]);
        Assert.Null(card["sending"]![0]!["account"]!["profile"]);
        Assert.Contains("Sends on email go through reply (whichever of its accounts is current), which can send now.", summary, StringComparison.Ordinal);
    }

    /// <summary>A provider account with email alone: the read names no channel, so LinkedIn comes back as not_included and draws its own line, never a failure.</summary>
    [Fact]
    public async Task A_channel_the_provider_account_does_not_include_is_said_so()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", body => body.ContainsKey("sender_channel")
            ? (HttpStatusCode.BadGateway, FeatureUnavailable)
            : (HttpStatusCode.OK, Page(Account("email", "Ada Example", "ada@example.test", "active", "connected")).Replace("\"linkedin\":\"listed\"", "\"linkedin\":\"not_included\"", StringComparison.Ordinal)));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"Email and LinkedIn\"}"))["structuredContent"]!;

        var linkedin = card["accounts"]![1]!;
        Assert.Equal("not_included", linkedin["state"]!.GetValue<string>());
        Assert.Null(linkedin["said"]);
        Assert.Equal("listed", card["accounts"]![0]!["state"]!.GetValue<string>());
        Assert.Contains("does not include LinkedIn", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("could not be read", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>The provider says it holds more: the next page is read from where the last one ended.</summary>
    [Fact]
    public async Task A_provider_with_more_accounts_is_read_page_after_page()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", body => body["offset"]!.GetValue<int>() == 0
            ? (HttpStatusCode.OK, Page(Account("email", "One", "one@example.test", "active", null)).Replace("\"has_more\":false", "\"has_more\":true", StringComparison.Ordinal))
            : (HttpStatusCode.OK, Page(Account("email", "Two", "two@example.test", "active", null))));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"email\"}"))["structuredContent"]!;

        Assert.Equal(["One", "Two"], card["accounts"]![0]!["items"]!.AsArray().Select(each => each!["name"]!.GetValue<string>()));
        Assert.Equal([0, 1], runtime.Bodies("sender.list").Select(body => body["offset"]!.GetValue<int>()));
    }

    /// <summary>
    /// Each page is a provider program's run, so the card reads three at most: a provider that still says it holds more
    /// after them leaves has_more set, and the card says there are more accounts than it lists.
    /// </summary>
    [Fact]
    public async Task The_accounts_are_read_three_pages_at_most()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", body => (HttpStatusCode.OK, Page(Account("email", "Page " + body["offset"]!.GetValue<int>(), "p@example.test", "active", null)).Replace("\"has_more\":false", "\"has_more\":true", StringComparison.Ordinal)));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"email\"}"))["structuredContent"]!;

        Assert.Equal([0, 1, 2], runtime.Bodies("sender.list").Select(body => body["offset"]!.GetValue<int>()));
        Assert.Equal(3, card["accounts"]![0]!["items"]!.AsArray().Count);
        Assert.True(card["accounts"]![0]!["has_more"]!.GetValue<bool>());
    }

    /// <summary>
    /// Where sender.list fails, the card carries the failure's code and retryable as the runtime gave them (never the plugin's words), and the
    /// class the operation's own contract declares for that code: one case per class the card can meet.
    /// </summary>
    [Theory]
    [InlineData("unauthorized", false, "permanent", "asking again gives the same answer until what it names changes")]
    [InlineData("rate_limited", true, "transient", "asking again later may work")]
    [InlineData("provider_answer_lost", false, "ambiguous", "no answer arrived, and a read changes nothing, so asking again simply reads again")]
    [InlineData("provider_blocked", false, "blocked", "the provider refuses it until a person clears what it names")]
    public async Task A_failed_read_of_the_accounts_carries_the_class_its_contract_declares(string code, bool retryable, string failure, string meaning)
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", _ => (HttpStatusCode.BadGateway, "{\"error\":{\"code\":\"" + code + "\",\"message\":\"The provider said no.\",\"retryable\":" + (retryable ? "true" : "false") + "}}"));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"email\"}"))["structuredContent"]!;
        var said = card["accounts"]![0]!["said"]!;

        Assert.Equal(code, said["code"]!.GetValue<string>());
        // A plugin's words may quote its provider: the code, retryable and class ride, and its message does not.
        Assert.False(said.AsObject().ContainsKey("message"));
        Assert.Equal(retryable, said["retryable"]!.GetValue<bool>());
        Assert.Equal(failure, said["class"]!.GetValue<string>());
        Assert.Empty(card["accounts"]![0]!["items"]!.AsArray());
        var summary = card["summary"]!.GetValue<string>();
        Assert.Contains($"The email accounts could not be read: {code}, class {failure}: {meaning}.", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("final", summary, StringComparison.Ordinal);
    }

    /// <summary>A code the contract does not declare, the runtime's own, has no class: its code and retryable alone.</summary>
    [Fact]
    public async Task A_failure_the_contract_does_not_declare_carries_its_code_and_retryable_alone()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("sender.list", _ => (HttpStatusCode.BadGateway, "{\"error\":{\"code\":\"provider_read_failed\",\"message\":\"The plugin ended outside the protocol.\",\"retryable\":false}}"));

        var card = (await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\",\"channels\":\"email\"}"))["structuredContent"]!;
        var said = card["accounts"]![0]!["said"]!;

        Assert.Null(said["class"]);
        Assert.False(said["retryable"]!.GetValue<bool>());
        Assert.Contains("The email accounts could not be read: provider_read_failed, not retryable.", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_campaign_this_installation_does_not_hold_is_a_tool_error()
    {
        using var runtime = new StartRuntime();
        runtime.Answer("campaign.get", _ => (HttpStatusCode.NotFound, "{\"error\":{\"code\":\"campaign_not_found\",\"message\":\"No campaign.\",\"retryable\":false}}"));

        var result = await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F09\"}");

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

        await runtime.CallAsync("{\"campaign_id\":\"cmp_01ARZ3NDEKTSV4RRFFQ69G5F01\"}");

        Assert.Equal(["campaign.get", "plugin.list", "route.resolve", "sender.list"], runtime.Requests.Select(request => request.Operation).Distinct().Order());
    }

    /// <summary>
    /// route.resolve's answer to message.send on email where the claim refuses with <paramref name="code"/>: the recorded
    /// answer to that request, with the plugin's state the runtime gives beside that code (unavailable for a plugin held
    /// back, none for one not loaded) and the claim's own words. Only values change, so the members are the recording's.
    /// </summary>
    private static string Refusing(string code)
    {
        var answer = JsonNode.Parse(CopyPromptTests.Fixture("route.resolve", "card-plan-email"))!;
        answer["usable"] = false;
        answer["plugin_status"] = code switch { "plugin_unavailable" => "unavailable", "plugin_not_loaded" => null, _ => "valid" };
        if (code == "plugin_not_loaded")
        {
            answer["plugin_version"] = null;
            answer["digest"] = null;
        }

        answer["problems"] = new JsonArray(new JsonObject
        {
            ["field"] = "Routes:Default",
            ["code"] = code,
            ["message"] = code switch
            {
                "plugin_unavailable" => "Plugin 'reply' is installed but unavailable on this machine; reload after repairing what it needs.",
                "plugin_operation_unsupported" => "Plugin 'reply' does not perform 'message.send', and work is never handed to a plugin the route did not name.",
                "binding_invalid" => "The binding of the route to plugin 'reply' does not satisfy the schema that plugin declares.",
                "plugin_not_loaded" => "The route for 'message.send' names plugin 'reply', which the active plugin set does not hold.",
                "contract_incompatible" => "Plugin 'reply' speaks no version of the 'message.send' contract that this runtime publishes, which is version 1.",
                _ => throw new ArgumentOutOfRangeException(nameof(code), code, "a code the claim's route checks do not give."),
            },
        });
        return answer.ToJsonString();
    }

    /// <summary>plugin.list as recorded with the Reply package valid, but performing every operation except message.send.</summary>
    private static string ReplyNotSending()
    {
        var plugins = JsonNode.Parse(CopyPromptTests.Fixture("plugin.list", "card-accounts-reply"))!;
        plugins["plugins"]![0]!["operations"] = new JsonArray(plugins["plugins"]![0]!["operations"]!.AsArray()
            .Where(each => each!.GetValue<string>() != "message.send").Select(each => each!.DeepClone()).ToArray());
        return plugins.ToJsonString();
    }

    /// <summary>route.resolve's refusal where no route sends message.send on the channel asked: the recorded one, its words naming that channel.</summary>
    private static (HttpStatusCode, string) NoRouteOn(string channel)
    {
        var (status, body) = StartRuntime.Recorded("route.resolve", "card-plan-no-route-email");
        return (status, body.Replace("on 'email'", $"on '{channel}'", StringComparison.Ordinal));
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

    /// <summary>What sender.list answers when sender_channel names a channel the provider account lacks: the card never asks that.</summary>
    private const string FeatureUnavailable = "{\"error\":{\"code\":\"feature_unavailable\",\"message\":\"The channel is not in the plan.\",\"retryable\":false}}";

    /// <summary>One page of sender.list asked with no sender_channel: every channel listed.</summary>
    private static string Page(params string[] items) =>
        new JsonObject
        {
            ["plugin_id"] = "reply",
            ["items"] = new JsonArray(items.Select(each => JsonNode.Parse(each)).ToArray()),
            ["has_more"] = false,
            ["channels"] = new JsonObject { ["email"] = "listed", ["linkedin"] = "listed" },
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
        ["system.info"] = _ => (HttpStatusCode.OK, CopyPromptTests.Fixture("system.info", "without-ui")),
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

    /// <summary>
    /// route.resolve's answer to a message.send read: the recorded answer for the channel asked, or for none; given a
    /// profile, the binding is the Reply package's naming it, with an identity of its own. Only values change, so the
    /// members are the recording's.
    /// </summary>
    public static (HttpStatusCode, string) Route(JsonObject asked, string? profile = null)
    {
        var channel = asked["channel"]?.GetValue<string>();
        var answer = JsonNode.Parse(CopyPromptTests.Fixture("route.resolve", channel is null ? "card-plan-message-send" : "card-plan-" + channel))!;
        if (profile is not null)
        {
            answer["binding"] = new JsonObject { ["profile"] = profile };
            answer["binding_identity"] = "sha256:recorded-" + profile;
        }

        return (HttpStatusCode.OK, answer.ToJsonString());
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
