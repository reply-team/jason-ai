namespace Jason.Runtime.Plugins.Manifest;

/// <summary>
/// Everything that can be wrong with a candidate package, spelled exactly once. The vocabulary is part of the
/// contract with a plugin author: it is what <c>plugin.list</c> shows, what a rejected reload answers with, and
/// what the guide explains — so a rule without a code of its own would be a rule nobody could act on.
/// </summary>
public static class ProblemCodes
{
    /// <summary>A directory under <c>plugins/</c> with no <c>plugin.yaml</c>: not a plugin, never a rejection.</summary>
    public const string ManifestMissing = "manifest_missing";

    public const string YamlInvalid = "yaml_invalid";
    public const string ManifestVersionUnsupported = "manifest_version_unsupported";
    public const string FieldRequired = "field_required";
    public const string FieldInvalid = "field_invalid";
    public const string UnknownField = "unknown_field";
    public const string IdMismatch = "id_mismatch";
    public const string VersionInvalid = "version_invalid";
    public const string KindInvalid = "kind_invalid";
    public const string ContractUnsupported = "contract_unsupported";
    public const string OperationInvalid = "operation_invalid";
    public const string OperationDuplicate = "operation_duplicate";
    public const string OperationsNotAllowed = "operations_not_allowed";

    /// <summary>
    /// An entry of <c>arguments</c> names what the claim could never read it against: an operation the plugin does not
    /// implement or this build publishes no document for, an argument the operation's document does not name per
    /// channel, a channel its arguments do not take, or any entry at all on a notification plugin.
    /// </summary>
    public const string ArgumentInvalid = "argument_invalid";

    /// <summary>
    /// An entry of <c>templates</c> names what the claim could never read it against: an operation the plugin does not
    /// implement, one this build publishes no document for, one whose document names no channel its message may be a
    /// template on, a channel the document does not name there, or any entry at all on a notification plugin.
    /// </summary>
    public const string TemplateInvalid = "template_invalid";

    /// <summary>
    /// An entry of <c>settles_by_key</c> names what no repeat would read it for: an operation the plugin does not
    /// implement, one this build publishes no document for, one whose document's recovery read does not rest on the work
    /// item's key, or any entry at all on a notification plugin.
    /// </summary>
    public const string SettlesByKeyInvalid = "settles_by_key_invalid";

    /// <summary>
    /// <c>operations</c> lists <c>audience.search</c> without <c>audience.search_status</c>: a search the provider keeps
    /// running would be started with no way to read what it found.
    /// </summary>
    public const string AudienceFamilyIncomplete = "audience_family_incomplete";

    /// <summary>A declared subscription names a kind the runtime does not write to its journal.</summary>
    public const string SubscriptionKindUnknown = "subscription_kind_unknown";

    /// <summary>A declared subscription names a kind the runtime writes that no plugin may subscribe to.</summary>
    public const string SubscriptionKindNotSubscribable = "subscription_kind_not_subscribable";

    /// <summary>A notification plugin declares the events contract: it delivers pointers and reads no account.</summary>
    public const string EventsNotAllowed = "events_not_allowed";

    /// <summary>
    /// The <c>config</c> section is not a list of at most 64 mappings, or an entry is malformed: a <c>key</c> or a
    /// <c>label</c> missing, a field of the wrong type or outside its bounds, a key outside its grammar, a list of
    /// <c>values</c> that is not 2 to 16 distinct texts, or <c>values</c> on a secret.
    /// </summary>
    public const string ConfigInvalid = "config_invalid";

    /// <summary>Two entries of <c>config</c> declare one key, compared without regard to case as a configuration key is.</summary>
    public const string ConfigKeyDuplicate = "config_key_duplicate";

    /// <summary>
    /// An entry of <c>config</c> whose key, or the fixed text of whose <c>destination_key</c>, reads like a credential is
    /// not declared <c>secret: true</c>: a page would show its value again.
    /// </summary>
    public const string ConfigSecretUndeclared = "config_secret_undeclared";

    /// <summary>
    /// An entry's <c>variable</c> is not one the manifest requests under <c>capabilities.env.variables</c>, so no grant could
    /// ever hand it to the plugin, or two entries name the same one.
    /// </summary>
    public const string ConfigVariableUndeclared = "config_variable_undeclared";

    /// <summary>
    /// An entry's <c>destination_key</c> cannot be read against a destination: the plugin is no notification plugin, its
    /// binding declares no <c>destination</c> text with a <c>pattern</c>, the template is outside its grammar, one
    /// template's suffix ends another's, or a bare <c>{destination}</c> stands beside another template.
    /// </summary>
    public const string ConfigDestinationInvalid = "config_destination_invalid";
    public const string EntryModuleMissing = "entry_module_missing";
    public const string EntryModuleOutsidePackage = "entry_module_outside_package";
    public const string EntryFunctionInvalid = "entry_function_invalid";

    /// <summary>
    /// The binding schema declares a field named like a credential. A binding names which identity the plugin
    /// should act as; the credential itself never travels in it, so a field that invites one is refused here
    /// rather than after somebody has already pasted a key into a route.
    /// </summary>
    public const string BindingSecretLike = "binding_secret_like";

    /// <summary>Environmental: nothing on the search path answers to a declared executable's name.</summary>
    public const string ExecutableMissing = "executable_missing";

    /// <summary>Environmental: something answers, but starting it would mean handing arguments to a shell.</summary>
    public const string ExecutableNotRunnable = "executable_not_runnable";

    /// <summary>Environmental: the program is older than the manifest asks for.</summary>
    public const string ExecutableIncompatible = "executable_incompatible";

    /// <summary>Environmental: the version command did not answer with a version.</summary>
    public const string ExecutableVersionCheckFailed = "executable_version_check_failed";

    /// <summary>
    /// Environmental, and only at a start: a binding pattern did not finish its probe on a warm engine, twice, on the
    /// start's second load as on its first. Nobody is there to send a reload at a start, so the machine's state is not
    /// taken for the package's fault: the plugin loads <c>unavailable</c> and the rest of the load stands. A reload,
    /// where an operator is there to send it again, refuses the package as <c>field_invalid</c> instead.
    /// </summary>
    public const string ProbeTimedOut = "probe_timed_out";

    public const string HostInvalid = "host_invalid";
    public const string VariableNameInvalid = "variable_name_invalid";
    public const string VariableReserved = "variable_reserved";

    /// <summary>
    /// An entry of <c>capabilities.api</c> names no family of the Runtime API a handler's door may open: the families are
    /// <c>read</c> and the write families by noun, and an operation outside every family is opened by none.
    /// </summary>
    public const string ApiFamilyUnknown = "api_family_unknown";
    public const string PackageTooLarge = "package_too_large";
    public const string PackageUnreadable = "package_unreadable";

    /// <summary>
    /// Not a package's problem at all: the <c>Plugins</c> section a load reads its own ceilings from is invalid,
    /// so no package can be measured against it. Named the way the routes section names its own
    /// (<c>routes_settings_invalid</c>), because an operator meets both while repairing one file.
    /// </summary>
    public const string PluginsSettingsInvalid = "plugins_settings_invalid";

    /// <summary>
    /// Not a package's problem either: the settings file a reload resolves the grants and the global routes from is there
    /// and could not be read — it is not valid JSON, or another handle holds it — so nothing it says can be made true. A
    /// file that is not there is never this: it refuses nothing, and the settings in force stay.
    /// </summary>
    public const string SettingsFileUnreadable = "settings_file_unreadable";

    /// <summary>A warning: the settings grant something the manifest never asked for, so nothing was granted.</summary>
    public const string GrantUnrequested = "grant_unrequested";

    /// <summary>
    /// A package problem, of the settings rather than the files: a directory granted to a package that asks for files is
    /// not absolute, or leads to a place the runtime refuses, so the load that would freeze it is refused whole.
    /// </summary>
    public const string GrantPathRefused = "grant_path_refused";

    /// <summary>
    /// The problems that are about the machine rather than the package. An autostarted runtime sees a different
    /// search path than a shell does, so one uninstalled vendor tool holds its own plugin back and nothing else.
    /// </summary>
    public static IReadOnlySet<string> Environmental { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        ExecutableMissing,
        ExecutableNotRunnable,
        ExecutableIncompatible,
        ExecutableVersionCheckFailed,
        ProbeTimedOut,
    };

    public static bool IsEnvironmental(string code) => Environmental.Contains(code);
}
