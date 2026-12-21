using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Manifest;

namespace Jason.Runtime.Plugins.Registry;

/// <summary>
/// The registry as the API answers it. Requested is shown next to granted for every capability, because
/// declaration is not permission and the difference is the thing a person needs to see.
/// </summary>
public static class PluginMapper
{
    /// <summary>The prefix a problem's path carries when it is about the file rather than a field in it.</summary>
    public const string ManifestPrefix = "plugin.yaml#";

    /// <summary>The bindings of an installation where no plugin is named as a notification channel.</summary>
    public static Func<string, JsonNode?> Unnamed { get; } = _ => null;

    /// <param name="channelBinding">
    /// The binding each plugin is named with as a notification channel, by its id, as the settings hold it now; null for
    /// one that is not named. What a plugin will miss, and which of a setting's texts it holds, are read against it at each
    /// answer, so naming a channel again needs no reload to be said.
    /// </param>
    public static PluginRegistryDto ToDto(PluginSnapshot snapshot, string routingSnapshotId, ReloadReport? lastReload, bool activated, Func<string, JsonNode?> channelBinding)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(channelBinding);
        return new PluginRegistryDto(
            new SnapshotDto(snapshot.Id, Utc(snapshot.LoadedAt), snapshot.Source, snapshot.Plugins.Count),
            routingSnapshotId,
            [.. snapshot.Plugins.Select(plugin => ToDto(plugin, channelBinding(plugin.Manifest.Id)))],
            lastReload is null ? null : ToDto(lastReload),
            activated);
    }

    /// <summary>A plugin as the registry answers for it where it is not named as a notification channel.</summary>
    public static PluginDto ToDto(LoadedPlugin plugin) => ToDto(plugin, channelBinding: null);

    /// <param name="plugin">The plugin as its load left it.</param>
    /// <param name="channelBinding">The binding it is named with as a notification channel; null where it is not named.</param>
    public static PluginDto ToDto(LoadedPlugin plugin, JsonNode? channelBinding)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        var manifest = plugin.Manifest;
        return new PluginDto(
            manifest.Id,
            manifest.Version,
            manifest.Kind,
            manifest.Name,
            manifest.Description,
            manifest.Homepage,
            plugin.Root,
            plugin.Digest,
            new PluginContractsDto(manifest.Contracts.Protocol, manifest.Contracts.Operations, manifest.Contracts.Events),
            manifest.Operations,
            manifest.Entry,
            new PluginCapabilitiesDto(
                manifest.Capabilities.Exec is null
                    ? null
                    : new ExecCapabilityDto(
                        [.. plugin.Executables.Select(executable => new ExecutableDto(
                            executable.Name,
                            executable.Path,
                            executable.Version,
                            executable.MinVersion,
                            executable.Launch.Count == 0 ? null : executable.Launch))],
                        plugin.Grants.Exec),
                manifest.Capabilities.Http is null ? null : new ListCapabilityDto(manifest.Capabilities.Http.Hosts, plugin.Grants.Http),
                manifest.Capabilities.Env is null ? null : new ListCapabilityDto(manifest.Capabilities.Env.Variables, plugin.Grants.Env),
                manifest.Capabilities.Api is null ? null : new ListCapabilityDto(manifest.Capabilities.Api.Families, plugin.Grants.Api))
            {
                Subscriptions = manifest.Subscriptions.Count == 0 ? null : new ListCapabilityDto(manifest.Subscriptions, plugin.Grants.Subscriptions),
                AnyGrantedHost = manifest.Capabilities.Http?.AnyGrantedHost == true ? true : null,
                Files = manifest.Capabilities.Files is null ? null : new FilesCapabilityDto(manifest.Capabilities.Files.Append, plugin.Grants.Files),
            },
            new PluginLimitsDto(plugin.Limits.TimeoutMs, plugin.Limits.MemoryMb),

            // A copy, because the DTO is serialized on another thread than the snapshot it came from and a
            // JsonNode belongs to exactly one parent.
            manifest.Binding?.DeepClone().AsObject(),
            plugin.Status,
            [.. plugin.Problems.Select(ToDto)])
        {
            AudienceDefinition = manifest.AudienceDefinition?.ToJson(),
            Config = ToDto(plugin.DeclaredConfig, plugin.Config, plugin.ConfigVariables, ConfigKeys.NamedDestination(manifest, channelBinding, PatternTiming.Default)),
        };
    }

    /// <summary>
    /// A plugin's settings as names: what the manifest declares, with the one of a setting's own texts in force, the keys
    /// that hold text, the variables that stand in, and the keys of required settings the plugin will read and that nothing
    /// gives it, read for the destination the channel is named with where the check a key is resolved by admits it. No
    /// text a person typed passes through here as a value.
    /// </summary>
    private static PluginConfigDto ToDto(IReadOnlyList<ConfigEntry>? declared, IReadOnlyDictionary<string, string> config, IReadOnlyList<string> variables, string? destination) =>
        new(
            declared?.Select(entry => new PluginConfigEntryDto(
                entry.Key,
                entry.Label,
                entry.Secret,
                entry.Required,
                entry.Help,
                entry.Variable,
                entry.DestinationKey,
                entry.Values)
            {
                Value = ConfigKeys.Chosen(entry, config, destination),
            }).ToList(),
            ConfigKeys.Set(config),
            variables,
            ConfigKeys.Missing(declared, config, variables, destination));

    public static ReloadReportDto ToDto(ReloadReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new ReloadReportDto(
            Utc(report.At),
            report.Source,
            report.Activated,
            [.. report.Candidates.Select(candidate => new CandidateDto(
                candidate.Directory,
                candidate.Id,
                candidate.Status,
                [.. candidate.Problems.Select(ToDto)]))],
            [.. report.Routes.Select(route => new RouteProblemDto(route.Field, route.Code, route.Message))])
        {
            Subscriptions = [.. report.Subscriptions.Select(problem => new SubscriptionProblemDto(problem.Field, problem.Code, problem.Message))],
        };
    }

    /// <summary>
    /// The problems of a rejected reload, each located for a person: a package problem by the candidate's
    /// directory, the manifest and the place inside it — the file is named exactly once, whichever half the path
    /// already carries — and a route problem by the route, which already names itself.
    /// </summary>
    public static IReadOnlyList<ErrorDetail> ToDetails(ReloadReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return
        [
            .. report.Candidates
                .Where(candidate => candidate.Status == CandidateStatus.Invalid)
                .SelectMany(candidate => candidate.Problems.Select(problem =>
                    new ErrorDetail(Field(candidate.Directory, problem.Path), problem.Code, problem.Message))),
            .. report.Routes,
            .. report.Subscriptions,
            .. report.Settings ?? [],
        ];
    }

    public static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static PluginProblemDto ToDto(ManifestProblem problem) => new(problem.Code, problem.Path, problem.Message);

    private static string Field(string directory, string path) =>
        path.StartsWith(ManifestPrefix, StringComparison.Ordinal)
            ? $"{directory}/{path}"
            : $"{directory}/{ManifestPrefix}{path}";
}
