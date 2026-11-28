using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Runtime.Routing;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Plugins.Reply;
using Jason.Runtime.Tests.Routing;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// What the Accounts card reads when the plugin is the official Reply package: its real manifest as <c>plugin.list</c>
/// lists it, the global route to it, and the accounts <c>sender.list</c> answers by running the package's own code in
/// the plugin host against the Reply test harness's fake command-line tool, with invented accounts. No network and no
/// real account is reached (<see cref="ReplyPlugins.StartAsync"/> holds the resolved program to the test tree). The
/// older <c>card-accounts</c> pair, recorded in <see cref="CardExchangesTests"/>, holds a bare test plugin instead.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class CardAccountsReplyExchangesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_accounts_of_the_reply_package_are_listed_with_its_own_manifest_and_its_senders()
    {
        using var account = new ReplyAccount()
            .WithSender(12, "email", "Owner Example", "owner@example.test")
            .WithSender(13, "email", "Colleague Example", "colleague@example.test", owner: 502);
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);

        // The route is in the settings the runtime starts with, so the plugin list and the clock is fixed, so the list's own load moment is the same on every run.
        await using var api = await ReplyPlugins.StartAsync(Ct, prepare: paths => TestRoutes.WriteGlobal(paths, TestRoutes.GlobalDefault(ReplyPlugins.PluginId)), clock: new FixedClock(new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero)));

        var plugins = await api.RecordAsync<JsonObject>(Operations.PluginList, "card-accounts-reply", new { }, Ct);
        var listed = Assert.Single(plugins["plugins"]!.AsArray())!;
        Assert.Equal(ReplyPlugins.PluginId, (string?)listed["id"]);
        Assert.NotNull(listed["name"]);

        var routes = await api.RecordAsync<JsonObject>(Operations.RouteList, "card-accounts-reply", new { }, Ct);
        Assert.Equal(ReplyPlugins.PluginId, (string?)routes["global"]!["default"]!["plugin_id"]);

        var campaign = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Spring launch" }, Ct)).Id;
        var senders = await api.RecordAsync<SenderListResponse>(
            Operations.SenderList, "card-accounts-reply", new { campaign_id = campaign, owners = "team", sender_channel = "email", limit = 100 }, Ct);
        Assert.Equal(["12", "13"], senders.Items.Select(item => (string?)item!["external_id"]));
    }

    /// <summary>
    /// Where each channel's sends of three campaigns go, as the Accounts card in a campaign's chat asks it, with no global
    /// route: the first sends email through one Reply account by its default route and LinkedIn through another by a
    /// channel's route; the second has a route that names no profile and one that names a team; the third sends email
    /// through another plugin and LinkedIn nowhere. The campaigns and their routes are made through the runtime's own
    /// operations, and each channel's sends are asked of <c>route.resolve</c>.
    /// </summary>
    [Fact]
    public async Task The_routes_of_a_campaign_name_the_reply_accounts_each_channel_sends_through()
    {
        using var account = new ReplyAccount();
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct, prepare: paths => TestPlugins.Write(paths, "other-tool", OtherSender, "export function invoke() {}"), clock: new FixedClock(new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero)));

        var spring = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Spring launch" }, Ct)).Id;
        var autumn = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Autumn" }, Ct)).Id;
        var winter = (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Winter" }, Ct)).Id;
        await TestRoutes.SetCampaignAsync(api, spring, operation: null, ReplyPlugins.PluginId, new JsonObject { ["profile"] = "outbound" }, Ct);
        await api.PostOkAsync<RoutesDto>(Operations.RouteSet, new { campaign_id = spring, operation = "message.send", channel = "linkedin", plugin = ReplyPlugins.PluginId, binding = new { profile = "social" } }, Ct);
        await api.PostOkAsync<RoutesDto>(Operations.RouteSet, new { campaign_id = autumn, operation = "message.send", channel = "email", plugin = ReplyPlugins.PluginId }, Ct);
        await api.PostOkAsync<RoutesDto>(Operations.RouteSet, new { campaign_id = autumn, operation = "message.send", channel = "linkedin", plugin = ReplyPlugins.PluginId, binding = new { profile = "outbound", team_id = "2002" } }, Ct);
        await api.PostOkAsync<RoutesDto>(Operations.RouteSet, new { campaign_id = winter, operation = "message.send", channel = "email", plugin = "other-tool" }, Ct);

        var plugins = await api.RecordAsync<JsonObject>(Operations.PluginList, "card-accounts-routes", new { }, Ct);
        Assert.Equal(["other-tool", ReplyPlugins.PluginId], plugins["plugins"]!.AsArray().Select(each => (string?)each!["id"]).Order());

        async Task<RouteResolutionDto> Sends(string campaign, string @case, string channel) =>
            await api.RecordAsync<RouteResolutionDto>(Operations.RouteResolve, @case, new { campaign_id = campaign, operation = "message.send", channel }, Ct);

        var springEmail = await Sends(spring, "card-accounts-spring-email", "email");
        var springLinkedIn = await Sends(spring, "card-accounts-spring-linkedin", "linkedin");
        Assert.Equal((RouteScope.CampaignDefault, "outbound"), (springEmail.Scope, (string?)springEmail.Binding!["profile"]));
        Assert.Equal((RouteScope.CampaignChannel, "social"), (springLinkedIn.Scope, (string?)springLinkedIn.Binding!["profile"]));

        var autumnEmail = await Sends(autumn, "card-accounts-autumn-email", "email");
        var autumnLinkedIn = await Sends(autumn, "card-accounts-autumn-linkedin", "linkedin");
        Assert.Equal(ReplyPlugins.PluginId, autumnEmail.PluginId);
        Assert.Null(autumnEmail.Binding);
        Assert.Equal("2002", (string?)autumnLinkedIn.Binding!["team_id"]);

        var winterEmail = await Sends(winter, "card-accounts-winter-email", "email");
        Assert.Equal("other-tool", winterEmail.PluginId);
        var nowhere = await api.RecordErrorAsync(Operations.RouteResolve, "card-accounts-winter-linkedin", new { campaign_id = winter, operation = "message.send", channel = "linkedin" }, System.Net.HttpStatusCode.NotFound, Ct);
        Assert.Equal("no_route", nowhere.Code);
    }

    /// <summary>A bare package that sends messages and reads its accounts' events, as a channel's route needs.</summary>
    private const string OtherSender =
        """
        manifest_version: 1
        id: other-tool
        version: 1.0.0
        kind: provider
        contracts:
          protocol: [1]
          operations: [1]
          events: [1]
        operations: [message.send]

        """;

    /// <summary>
    /// The Reply package held back by a Reply CLI older than its manifest asks for: listed <c>unavailable</c> with the
    /// one environmental problem, whose message ends on the runtime's own repair, while the global route still names it.
    /// </summary>
    [Fact]
    public async Task The_reply_package_is_listed_unavailable_while_its_cli_is_older_than_it_asks_for()
    {
        using var account = new ReplyAccount().WithCliVersion("0.23.0");
        using var found = new ProcessVariable(ReplyAccount.ConfigHomeVariable, account.ConfigHome);
        await using var api = await ReplyPlugins.StartAsync(Ct, prepare: paths => TestRoutes.WriteGlobal(paths, TestRoutes.GlobalDefault(ReplyPlugins.PluginId)), clock: new FixedClock(new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero)));

        var plugins = await api.RecordAsync<JsonObject>(Operations.PluginList, "reply-unavailable", new { }, Ct);
        var listed = Assert.Single(plugins["plugins"]!.AsArray())!;
        Assert.Equal("unavailable", (string?)listed["status"]);
        var problem = Assert.Single(listed["problems"]!.AsArray())!;
        Assert.Equal("executable_incompatible", (string?)problem["code"]);
        Assert.Equal(
            "'reply' reports 0.23.0; the manifest asks for 0.23.2 or later. Install 'reply' 0.23.2 or later where the runtime can see it and run `jason plugin reload`.",
            (string?)problem["message"]);
    }
}
