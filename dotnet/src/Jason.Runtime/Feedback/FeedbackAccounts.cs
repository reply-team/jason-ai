using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Plugins;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Routing;

namespace Jason.Runtime.Feedback;

/// <summary>One account an item can go under: the plugin that sends it and the binding a route names.</summary>
public sealed record FeedbackAccount(LoadedPlugin Plugin, JsonObject? Binding, string BindingIdentity)
{
    public FeedbackAccountDto ToDto() =>
        new(Plugin.Manifest.Id, Plugin.Manifest.Name, Plugin.Manifest.Version, Binding?.DeepClone().AsObject(), BindingIdentity);
}

/// <summary>
/// Which accounts an item can go under: every distinct plugin and binding a route names — the global routes first, the
/// default before the overrides, then each campaign's — whose plugin is loaded, valid and sends feedback. The first is the
/// one an item goes under unless the person names another: the global default route's where its plugin sends feedback,
/// else the first account a route binds at one that does.
/// </summary>
public static class FeedbackAccounts
{
    public static IReadOnlyList<FeedbackAccount> Bound(RouteSnapshot routes, PluginSnapshot plugins)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(plugins);
        var bound = new List<FeedbackAccount>();
        var seen = new HashSet<(string, string)>();
        foreach (var route in routes.EveryRoute())
        {
            if (plugins.Find(route.PluginId) is not { Status: PluginStatus.Valid } plugin || !plugin.Manifest.SendsFeedback)
            {
                continue;
            }

            var identity = route.BindingIdentity ?? EventSource.NoBinding;
            if (seen.Add((route.PluginId, identity)))
            {
                bound.Add(new FeedbackAccount(plugin, route.Binding, identity));
            }
        }

        return bound;
    }
}

/// <summary>
/// How the runtime invokes a plugin to send an item: the plugin host through <see cref="PluginInvoker"/> in the runtime, and
/// a test's own answers in a test, which is what lets the send's rules be held without a child.
/// </summary>
public interface IFeedbackInvoker
{
    Task<PluginInvocationResult> InvokeAsync(PluginInvocationRequest request, CancellationToken cancellationToken);
}

/// <summary>The runtime's invoker: one child of the plugin host per send, made at the one door every child is made at.</summary>
public sealed class PluginFeedbackInvoker(PluginInvoker invoker) : IFeedbackInvoker
{
    public Task<PluginInvocationResult> InvokeAsync(PluginInvocationRequest request, CancellationToken cancellationToken) =>
        invoker.InvokeAsync(request, cancellationToken);
}
