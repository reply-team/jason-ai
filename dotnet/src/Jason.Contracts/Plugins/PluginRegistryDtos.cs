using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Jason.Contracts.Api;
using Jason.Contracts.Harness;

namespace Jason.Contracts.Plugins;

/// <summary>
/// One thing wrong with a candidate, named where it is wrong. <c>Path</c> is the place inside the manifest
/// (<c>kind</c>, <c>capabilities.exec.executables[0].name</c>) with no file name in front of it — the only
/// exception is a YAML syntax error, which has no field to point at and reads <c>plugin.yaml#line:column</c>.
/// Whoever renders a problem adds the package directory and the file once, so it is never named twice.
/// </summary>
public sealed record PluginProblemDto(string Code, string Path, string Message);

/// <summary>
/// A declared executable as the machine answered for it: the path it resolved to, the version it reported when
/// the user granted it (an ungranted one is never run, so its version stays null), and the minimum asked for.
/// <c>Launch</c> is what goes on the command line before anything a plugin asks for — absent for an ordinary
/// program, and the entry script, after the one node option a shim may carry, where a Windows npm shim resolved to an
/// interpreter plus that script, so a person reading a listing sees which file will actually run.
/// </summary>
public sealed record ExecutableDto(string Name, string? Path, string? Version, string? MinVersion, IReadOnlyList<string>? Launch = null);

public sealed record ExecCapabilityDto(IReadOnlyList<ExecutableDto> Requested, IReadOnlyList<string> Granted);

public sealed record ListCapabilityDto(IReadOnlyList<string> Requested, IReadOnlyList<string> Granted);

/// <summary>
/// The one capability with nothing to list on the request side: a manifest asks to append and names no place, and the
/// directories are the person's.
/// </summary>
public sealed record FilesCapabilityDto(bool Append, IReadOnlyList<string> Granted);

/// <summary>
/// Requested against granted, for every capability: declaration is not permission, and it shows. <c>Subscriptions</c> is
/// the journal kinds the manifest declares against the kinds the settings grant, null when it declares none.
/// <c>AnyGrantedHost</c> is true where the manifest lets a person grant a host it does not declare, and absent otherwise.
/// <c>Files</c> is absent where the manifest does not ask to write a file.
/// </summary>
public sealed record PluginCapabilitiesDto(ExecCapabilityDto? Exec, ListCapabilityDto? Http, ListCapabilityDto? Env, ListCapabilityDto? Api = null)
{
    public ListCapabilityDto? Subscriptions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AnyGrantedHost { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FilesCapabilityDto? Files { get; init; }
}

/// <summary>
/// The contract versions a plugin declares: the plugin-host protocol, the canonical operations (for a notification
/// plugin, the delivery contract), and the events contract, empty for a plugin that does not read its accounts' events.
/// </summary>
public sealed record PluginContractsDto(IReadOnlyList<int> Protocol, IReadOnlyList<int> Operations, IReadOnlyList<int> Events);

public sealed record PluginLimitsDto(int TimeoutMs, int MemoryMb);

/// <summary>
/// One plugin as the registry answers for it. <c>BindingSchema</c> is the schema a route to this plugin must
/// satisfy, exactly as the manifest declared it, so an operator can see what a route has to carry before writing
/// one; it is null when the plugin asks a route for nothing. <c>AudienceDefinition</c> is the same for an audience's
/// definition: the schema and keys the manifest declares under <c>audience_definition</c>, null where it declares none.
/// </summary>
public sealed record PluginDto(
    string Id,
    string Version,
    PluginKind Kind,
    string? Name,
    string? Description,
    string? Homepage,
    string Root,
    string Digest,
    PluginContractsDto Contracts,
    IReadOnlyList<string> Operations,
    PluginEntry Entry,
    PluginCapabilitiesDto Capabilities,
    PluginLimitsDto Limits,
    JsonObject? BindingSchema,
    PluginStatus Status,
    IReadOnlyList<PluginProblemDto> Problems)
{
    public JsonObject? AudienceDefinition { get; init; }

    /// <summary>The plugin's settings by name: what its manifest declares, which hold a value, and which it will miss.</summary>
    public PluginConfigDto Config { get; init; } = PluginConfigDto.None;
}

/// <summary>
/// One setting a plugin's manifest declares under <c>config</c>, as the manifest wrote it: the key <c>host.config</c> reads,
/// what to call it, whether it is a secret a page masks and whether the plugin cannot work without it, a line of help, the
/// variable that stands in for it, the template of the key read for a named destination, and the texts it accepts. The
/// label, the help and the texts are the package's own words, a stranger's: shown as text, never as markup, and never a
/// link. No member holds a text a person typed as a value: <see cref="Value"/> is one of the manifest's own texts.
/// </summary>
public sealed record PluginConfigEntryDto(
    string Key,
    string Label,
    bool Secret,
    bool Required,
    string? Help,
    string? Variable,
    string? DestinationKey,
    IReadOnlyList<string>? Values)
{
    /// <summary>
    /// Which of <see cref="Values"/> the key the plugin will read holds, said as the manifest spells it; null where the
    /// setting lists no texts, where that key holds nothing, and where it holds a text that equals none of them exactly.
    /// </summary>
    public string? Value { get; init; }
}

/// <summary>
/// A plugin's settings, as names, and a value only as one of the manifest's own texts. <c>Declared</c> is the manifest's
/// <c>config</c> in its order, null where the manifest has no section. <c>Set</c> names the keys under <c>Plugins:Config:&lt;id&gt;</c> that held text at
/// the load, declared or not, sorted without regard to case. <c>Variables</c> names the declared settings' variables that
/// were granted and held text in the runtime's environment at the load. <c>Missing</c> names the keys of the required
/// settings the plugin will read and that neither gives, worked out at each read against the binding a notification
/// channel is named with; null where <c>Declared</c> is.
/// </summary>
public sealed record PluginConfigDto(
    IReadOnlyList<PluginConfigEntryDto>? Declared,
    IReadOnlyList<string> Set,
    IReadOnlyList<string> Variables,
    IReadOnlyList<string>? Missing)
{
    /// <summary>A plugin that declares no section and has nothing set: what an answer without the member reads as.</summary>
    public static PluginConfigDto None { get; } = new(null, [], [], null);
}

public sealed record SnapshotDto(string Id, DateTimeOffset LoadedAt, SnapshotSource Source, int PluginCount);

public sealed record CandidateDto(string Directory, string? Id, CandidateStatus Status, IReadOnlyList<PluginProblemDto> Problems);

/// <summary>
/// One route the last load refused, named the way an operator edits it: <c>Routes:Default</c>,
/// <c>Routes:Operations:&lt;operation&gt;</c> or <c>campaign:&lt;cmp_id&gt;/routes/&lt;operation|default&gt;</c>.
/// </summary>
public sealed record RouteProblemDto(string Route, string Code, string Message);

/// <summary>
/// One thing the last load refused in the order of a journal kind's subscribers, named by the setting as an operator
/// edits it: <c>Subscriptions:Order:&lt;kind&gt;[i]</c>, or the part of the section its validator refused.
/// </summary>
public sealed record SubscriptionProblemDto(string Setting, string Code, string Message);

/// <summary>
/// What the last load made of every candidate, whether or not it ended in a swap. <c>Routes</c> is its own list
/// rather than a candidate named "routes": a candidate is a package, and a reader of this report should not have
/// to know that one entry in a list of packages is a different kind of thing. <c>Subscriptions</c> is the same again
/// for the order of each journal kind's subscribers.
/// </summary>
public sealed record ReloadReportDto(
    DateTimeOffset At,
    SnapshotSource Source,
    bool Activated,
    IReadOnlyList<CandidateDto> Candidates,
    IReadOnlyList<RouteProblemDto> Routes)
{
    public IReadOnlyList<SubscriptionProblemDto> Subscriptions { get; init; } = [];
}

/// <summary>
/// The whole registry: a small thing, answered in one piece and never paged. <c>RoutingSnapshotId</c> is the
/// route snapshot that was frozen against this plugin snapshot — the two travel together, because which plugin
/// performs an operation is only answerable from both.
/// </summary>
public sealed record PluginRegistryDto(
    SnapshotDto Snapshot,
    string RoutingSnapshotId,
    IReadOnlyList<PluginDto> Plugins,
    ReloadReportDto? LastReload,
    bool Activated);

public sealed record PluginListRequest();

public sealed record PluginReloadRequest(ActorRef? Actor, string? Reason);

/// <summary>
/// A folder of this machine to hold to the checks a reload makes of one package, and to hash: an absolute path, named
/// exactly as the plugin's id as a package in the plugins directory is. Nothing is loaded, placed or written, and no
/// program is started; the answer is the plugin as a reload would load it (<see cref="PluginDto"/>), or the problems a
/// reload would give the package and the validation's own refusals, which a reload does not make.
/// </summary>
public sealed record PluginValidateRequest(string? Path);

/// <summary>
/// The capabilities a person grants a plugin, each the list of that name under <c>Plugins:Grants:&lt;id&gt;</c> in the settings
/// file: programs, hosts, environment variables by name, Runtime API families, directories to append lines in, and
/// journal kinds.
/// </summary>
public enum PluginGrantCapability
{
    Exec,
    Http,
    Env,
    Api,
    Files,
    Subscriptions,
}

/// <summary>
/// How two entries of one capability's grant list are told apart, written once for the runtime, which edits the list, and
/// for the CLI, which says what the answer holds: a host without regard to case, a directory with or without a separator
/// at its end and as the platform's file systems compare names (<see cref="FolderPaths.Comparison"/>), and a program, a
/// variable, an API family or a journal kind exactly.
/// </summary>
public static class PluginGrantEntries
{
    public static IEqualityComparer<string> Comparer(PluginGrantCapability capability) => capability switch
    {
        PluginGrantCapability.Http => StringComparer.OrdinalIgnoreCase,
        PluginGrantCapability.Files => Directories.Instance,
        _ => StringComparer.Ordinal,
    };

    private sealed class Directories : IEqualityComparer<string>
    {
        public static Directories Instance { get; } = new();

        public bool Equals(string? x, string? y) =>
            x is null || y is null ? ReferenceEquals(x, y) : string.Equals(Path.TrimEndingDirectorySeparator(x), Path.TrimEndingDirectorySeparator(y), FolderPaths.Comparison);

        public int GetHashCode(string obj) => string.GetHashCode(Path.TrimEndingDirectorySeparator(obj), FolderPaths.Comparison);
    }
}

/// <summary>
/// One grant given or taken back by <c>plugin.grant</c> or <c>plugin.revoke</c>: one entry of one capability's list, a
/// program's name, a host, a variable's name, an API family, a directory or a journal kind, or <c>*</c> for everything the
/// manifest requests of a capability that names things. Never a secret: a variable is granted by its name, and its value
/// stays in the runtime's environment. A grant is refused where the manifest does not request the entry; it is written to
/// the settings file and in force when the request answers, which answers as <c>plugin.reload</c> does.
/// </summary>
public sealed record PluginGrantRequest(string? PluginId, PluginGrantCapability? Capability, string? Entry, ActorRef? Actor, string? Reason);

/// <summary>
/// One setting a plugin's manifest declares, given a value by <c>plugin.set_config</c>: the key <c>host.config</c> reads, its
/// own or the one its template makes for a destination the plugin's binding admits, and the text it holds, written under
/// <c>Plugins:Config:&lt;id&gt;</c> in the settings file and in force when the request answers, which answers as
/// <c>plugin.reload</c> does. A key the manifest does not declare is refused. The value is a secret of the invocation: no
/// answer, refusal, journal line or log holds it, and the line the act writes names the declared setting, never the key a
/// destination shaped.
/// </summary>
public sealed record PluginSetConfigRequest(string? PluginId, string? Key, string? Value, ActorRef? Actor, string? Reason);

/// <summary>
/// One setting a plugin's manifest declares, taken out of <c>Plugins:Config:&lt;id&gt;</c> by <c>plugin.unset_config</c>, by
/// the key <c>plugin.set_config</c> takes, and out of force when the request answers.
/// </summary>
public sealed record PluginUnsetConfigRequest(string? PluginId, string? Key, ActorRef? Actor, string? Reason);
