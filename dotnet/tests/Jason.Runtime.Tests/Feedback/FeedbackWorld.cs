using System.Text.Json.Nodes;
using Jason.Contracts.Ids;
using Jason.Contracts.Plugins;
using Jason.Runtime.Feedback;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Routing;
using Jason.Runtime.Tests.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Feedback;

/// <summary>
/// A runtime with two plugins, <see cref="Sender"/>, which sends feedback, and <see cref="Other"/>, which does not, and
/// its provider in <see cref="FakeFeedbackInvoker"/>. With routes, the global default binds <see cref="Other"/> and two
/// operation overrides bind <see cref="Sender"/> at <see cref="Work"/> and at <see cref="Home"/>, so the account a preview
/// takes is the first a route binds at a plugin that sends feedback, not the default's. <see cref="Sender"/> holds
/// <see cref="ConfiguredSecret"/> under its configuration and is granted the variable <see cref="GrantedVariable"/>, which a
/// test sets for as long as it needs it.
/// </summary>
internal static class FeedbackWorld
{
    public const string Sender = "sender";
    public const string Other = "other";

    public const string ConfiguredSecret = "Quillon-Basalt-7719";
    public const string GrantedVariable = "FEEDBACK_WORLD_GRANTED_VALUE";

    public static JsonObject Work => new() { ["profile"] = "work" };

    public static JsonObject Home => new() { ["profile"] = "home" };

    public static async Task<RuntimeApiFixture> StartAsync(FixedClock clock, CancellationToken cancellationToken, bool routes = true)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var api = await RuntimeApiFixture.StartAsync(
            cancellationToken,
            clock: clock,
            configureServices: services => services.AddSingleton<FakeFeedbackInvoker>().AddSingleton<IFeedbackInvoker>(provider => provider.GetRequiredService<FakeFeedbackInvoker>()));
        var now = clock.GetUtcNow().UtcDateTime;
        var plugins = new PluginSnapshot(
            PublicId.New(PluginProtocol.SnapshotIdPrefix),
            now,
            SnapshotSource.Startup,
            [Configured(TestPlugins.Loaded(Sender, operations: ["campaign.get"], feedback: [1])), TestPlugins.Loaded(Other, operations: ["campaign.get"])]);
        api.Resolve<PluginRegistry>().Replace(plugins, new ReloadReport(now, SnapshotSource.Startup, Activated: true, [], []));
        if (routes)
        {
            var global = new RouteSet(
                new Route(Other, Work, BindingIdentity.Of(Work)),
                new Dictionary<string, Route>(StringComparer.Ordinal)
                {
                    ["campaign.get"] = new Route(Sender, Work, BindingIdentity.Of(Work)),
                    ["conversation.list"] = new Route(Sender, Home, BindingIdentity.Of(Home)),
                });
            api.Resolve<RouteRegistry>().Replace(new RouteSnapshot(
                PublicId.New(RouteSnapshot.IdPrefix),
                now,
                plugins.Id,
                global,
                new Dictionary<string, RouteSet>(StringComparer.Ordinal)));
        }

        return api;
    }

    private static LoadedPlugin Configured(LoadedPlugin plugin) =>
        plugin with
        {
            Manifest = plugin.Manifest with { Capabilities = new CapabilityRequests(null, null, new EnvRequestSpec([GrantedVariable])) },
            Grants = new ResolvedGrants([], [], [GrantedVariable], []),
            Config = new Dictionary<string, string>(StringComparer.Ordinal) { ["token"] = ConfiguredSecret },
        };
}
