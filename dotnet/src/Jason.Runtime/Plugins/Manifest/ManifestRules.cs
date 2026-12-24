using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts;
using Jason.Contracts.Api;
using Jason.Contracts.Events;
using Jason.Contracts.Feedback;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Subscriptions;

namespace Jason.Runtime.Plugins.Manifest;

/// <summary>
/// Every rule a <c>plugin.yaml</c> is held to, applied to the plain JSON the document converted into. Each rule
/// appends its own problem and carries on, so an author who got three things wrong is told all three at once
/// rather than made to fix them one reload at a time.
/// </summary>
internal sealed partial class ManifestRules(JsonObject root, string directoryName, string packageRoot, ManifestBounds bounds, PatternTiming timing, SubscribableKinds kinds, IReadOnlySet<string>? walked = null)
{
    private const int MaxNameLength = 100;
    private const int MaxDescriptionLength = 1000;
    private const int MaxExecutables = 16;
    private const int MaxHosts = 32;
    private const int MaxVariables = 32;
    private const int MinTimeoutMs = 1000;
    private const int MinMemoryMb = 16;

    private static readonly string[] TopLevelFields =
    [
        "manifest_version", "id", "version", "kind", "name", "description", "homepage",
        "contracts", "operations", "entry", "capabilities", "limits", "binding", "arguments",
        "settles_by_key", "templates", "subscriptions", "audience_definition", "config",
    ];

    private const string ConfigField = "config";
    private const int MaxConfigEntries = 64;
    private const int MaxConfigLabelLength = 64;
    private const int MaxConfigHelpLength = 400;
    private const int MinConfigValues = 2;
    private const int MaxConfigValues = 16;
    private const int MaxConfigValueLength = 64;

    private static readonly string[] ConfigEntryFields =
        ["key", "label", "help", "secret", "required", "variable", "destination_key", "values"];

    /// <summary>Where a schema problem is, spelled as the document and a pointer into it.</summary>
    private const string BindingField = "binding";

    private const string AudienceDefinitionField = "audience_definition";
    private const string AudienceSearch = "audience.search";
    private const string AudienceSearchStatus = "audience.search_status";
    private const string AudienceSearchCancel = "audience.search_cancel";
    private const string AudiencePreview = "audience.preview";
    private const int MaxDefinitionDescriptionLength = 500;

    private readonly List<ManifestProblem> _problems = [];

    public IReadOnlyList<ManifestProblem> Problems => _problems;

    /// <summary>
    /// Reads the whole document. The record it answers with is only meaningful when no problem was appended;
    /// the reader discards it otherwise, which is why the placeholders below never reach anyone.
    /// </summary>
    public PluginManifest Build()
    {
        UnknownKeys(root, string.Empty, TopLevelFields);
        ReadManifestVersion();
        var id = ReadId();
        var version = ReadVersion();
        var kind = ReadKind();
        var name = ReadText("name", MaxNameLength);
        var description = ReadText("description", MaxDescriptionLength);
        var homepage = ReadHomepage();
        var contracts = ReadContracts(kind);
        var operations = ReadOperations(kind);
        var entry = ReadEntry();
        var capabilities = ReadCapabilities();
        var limits = ReadLimits();
        var binding = ReadBinding();

        return new PluginManifest(
            id ?? directoryName,
            version ?? "0.0.0",
            kind ?? PluginKind.Provider,
            name,
            description,
            homepage,
            contracts,
            operations,
            entry,
            capabilities,
            limits,
            binding)
        {
            Arguments = ReadArguments(kind, operations),
            Templates = ReadTemplates(kind, operations),
            KeyedOperations = ReadSettlesByKey(kind, operations),
            Subscriptions = ReadSubscriptions(kind),
            AudienceDefinition = ReadAudienceDefinition(kind, operations),
            Config = ReadConfig(kind, capabilities, binding),
        };
    }

    /// <summary>
    /// The settings the plugin reads with <c>host.config</c>, one mapping each, in the order a page shows them. The section
    /// is optional, and <c>config: []</c> is a declaration too: the plugin reads no setting. A key is what the settings and
    /// the environment can both spell, so it holds no <c>__</c>, which a variable of the environment reads as a separator;
    /// a key or a template that reads like a credential is a secret, so a page masks it; a variable that stands in for a
    /// setting is one the manifest requests, since no grant could hand it over otherwise, and stands in for one setting
    /// only. A template is read against the destination a notification channel's binding names, so it is allowed only where
    /// the binding declares a destination as text held to a pattern and nothing beyond that property holds it, and only
    /// where no key could be read for two settings: no template's suffix ends another's, and a bare <c>{destination}</c>
    /// stands alone. A setting may list the texts it accepts, never where it is a secret, since a page would show every
    /// text it may hold, and never beside a variable, since a text a variable gives is never said. A label, a help and a
    /// text are a stranger's words a page shows beside its own, so none holds a control character or a format character,
    /// which could turn or hide what stands beside it, the two joiners some scripts write a word with aside.
    /// </summary>
    private List<ConfigEntry>? ReadConfig(PluginKind? kind, CapabilityRequests capabilities, JsonObject? binding)
    {
        if (!Has(root, ConfigField))
        {
            return null;
        }

        if (root[ConfigField] is not JsonArray listed || listed.Count > MaxConfigEntries)
        {
            Add(
                ProblemCodes.ConfigInvalid,
                ConfigField,
                string.Create(CultureInfo.InvariantCulture, $"{ConfigField} is a list of at most {MaxConfigEntries} settings, each a mapping with a key and a label."));
            return null;
        }

        var requested = capabilities.Env?.Variables ?? [];
        var destination = ConfigKeys.TextDestination(binding);
        var heldElsewhere = destination is null ? null : ConfigKeys.HeldElsewhere(binding!, destination);
        var declared = new List<ConfigEntry>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var variables = new HashSet<string>(StringComparer.Ordinal);
        var suffixes = new List<string>();
        for (var index = 0; index < listed.Count; index++)
        {
            var at = string.Create(CultureInfo.InvariantCulture, $"{ConfigField}[{index}]");
            if (listed[index] is not JsonObject item)
            {
                Add(ProblemCodes.ConfigInvalid, at, "a setting is a mapping with a key and a label.");
                continue;
            }

            UnknownKeys(item, at, ConfigEntryFields);
            var key = ReadConfigKey(item, at, keys);
            var label = ReadConfigText(item, at, "label", MaxConfigLabelLength, required: true);
            var help = ReadConfigText(item, at, "help", MaxConfigHelpLength, required: false);
            var secret = ReadConfigFlag(item, at, "secret");
            var required = ReadConfigFlag(item, at, "required");
            var variable = ReadConfigVariable(item, at, requested, variables);
            var template = ReadDestinationKey(item, at, kind, destination, heldElsewhere, suffixes);
            var values = ReadConfigValues(item, at, secret);

            // A malformed key or flag has its own problem already; a second one about the same setting helps nobody.
            if (key is not null && secret == false)
            {
                var credential = SecretLikeNames.Matches(key) ? key
                    : template is not null && SecretLikeNames.Matches(template[ConfigKeys.DestinationPlaceholder.Length..]) ? template
                    : null;
                if (credential is not null)
                {
                    Add(
                        ProblemCodes.ConfigSecretUndeclared,
                        Join(at, "secret"),
                        $"'{credential}' reads like a credential, so the setting is declared secret: true, and a page masks its value.");
                }
            }

            if (key is not null && label is not null)
            {
                declared.Add(new ConfigEntry(key, label, help, secret == true, required == true, variable, template, values));
            }
        }

        return declared;
    }

    /// <summary>A setting's key: required, in its grammar, and declared once without regard to case, as a configuration key is read.</summary>
    private string? ReadConfigKey(JsonObject item, string at, HashSet<string> keys)
    {
        var path = Join(at, "key");
        if (!Has(item, "key"))
        {
            Add(ProblemCodes.ConfigInvalid, path, "a setting names its key: the name host.config reads its value by.");
            return null;
        }

        if (!TryText(item["key"], out var key) || !ConfigKeyName().IsMatch(key) || key.Contains("__", StringComparison.Ordinal))
        {
            Add(
                ProblemCodes.ConfigInvalid,
                path,
                "a key is 1 to 64 lowercase letters, digits, '_' and '-', starting with a letter, and never holds '__', which a variable of the environment reads as a separator.");
            return null;
        }

        if (!keys.Add(key))
        {
            Add(ProblemCodes.ConfigKeyDuplicate, path, $"'{key}' is declared twice: a configuration key is read without regard to case.");
            return null;
        }

        return key;
    }

    /// <summary>A setting's label or help: text of a bounded length with no control or format character, since a page shows it as written.</summary>
    private string? ReadConfigText(JsonObject item, string at, string name, int maxLength, bool required)
    {
        var path = Join(at, name);
        if (!Has(item, name))
        {
            if (required)
            {
                Add(ProblemCodes.ConfigInvalid, path, $"a setting carries a {name}: what a page and jason plugin list call it.");
            }

            return null;
        }

        if (!TryText(item[name], out var text) || text.Length == 0 || text.Length > maxLength || HiddenText.IsIn(text))
        {
            Add(ProblemCodes.ConfigInvalid, path, string.Create(CultureInfo.InvariantCulture, $"{name} is text of 1 to {maxLength} characters with no control character and no format character but a joiner."));
            return null;
        }

        return text;
    }

    /// <summary>A setting's <c>secret</c> or <c>required</c>: false where it is not written, and null where it is written as anything but true or false.</summary>
    private bool? ReadConfigFlag(JsonObject item, string at, string name)
    {
        if (!Has(item, name))
        {
            return false;
        }

        if (item[name] is JsonValue value && value.TryGetValue<bool>(out var flag))
        {
            return flag;
        }

        Add(ProblemCodes.ConfigInvalid, Join(at, name), $"{name} is true or false.");
        return null;
    }

    /// <summary>The variable of the environment that stands in for a setting: one the manifest requests, standing in for one setting only.</summary>
    private string? ReadConfigVariable(JsonObject item, string at, IReadOnlyList<string> requested, HashSet<string> named)
    {
        var path = Join(at, "variable");
        if (!Has(item, "variable"))
        {
            return null;
        }

        if (!TryText(item["variable"], out var variable))
        {
            Add(ProblemCodes.ConfigInvalid, path, "variable is the name of a variable the manifest requests under capabilities.env.variables.");
            return null;
        }

        if (!requested.Contains(variable, StringComparer.Ordinal))
        {
            Add(ProblemCodes.ConfigVariableUndeclared, path, $"'{variable}' is not requested under capabilities.env.variables, so no grant could hand it to the plugin.");
            return null;
        }

        if (!named.Add(variable))
        {
            Add(ProblemCodes.ConfigVariableUndeclared, path, $"'{variable}' already stands in for another setting: a variable stands in for one setting.");
            return null;
        }

        return variable;
    }

    /// <summary>
    /// The template of the key a setting is read by for a named destination. <paramref name="suffixes"/> holds the suffixes
    /// of the templates read before this one, and gains this one's.
    /// </summary>
    private string? ReadDestinationKey(JsonObject item, string at, PluginKind? kind, JsonObject? destination, string? heldElsewhere, List<string> suffixes)
    {
        var path = Join(at, "destination_key");
        if (!Has(item, "destination_key"))
        {
            return null;
        }

        if (!TryText(item["destination_key"], out var template))
        {
            Add(ProblemCodes.ConfigInvalid, path, "destination_key is text: {destination}, followed by nothing or by a suffix such as _token.");
            return null;
        }

        if (kind != PluginKind.Notification)
        {
            Add(ProblemCodes.ConfigDestinationInvalid, path, $"a {Word(kind)} plugin is never named as a notification channel, so no binding names a destination to read a key for.");
            return null;
        }

        if (destination is null)
        {
            Add(ProblemCodes.ConfigDestinationInvalid, path, "binding declares no destination of type string held to a pattern, so no key can be read for one.");
            return null;
        }

        if (heldElsewhere is not null)
        {
            Add(
                ProblemCodes.ConfigDestinationInvalid,
                path,
                $"{heldElsewhere}, so the destination is held beyond its own property, and a key read for a destination that property admits could be one no channel reads.");
            return null;
        }

        if (!DestinationTemplate().IsMatch(template) || template.Contains("__", StringComparison.Ordinal))
        {
            Add(
                ProblemCodes.ConfigDestinationInvalid,
                path,
                "destination_key is {destination}, followed by nothing or by '_' or '-' and up to 47 lowercase letters, digits, '_' and '-', and never holds '__', which a variable of the environment reads as a separator.");
            return null;
        }

        var suffix = template[ConfigKeys.DestinationPlaceholder.Length..];
        if (suffixes.FirstOrDefault(other => other.EndsWith(suffix, StringComparison.Ordinal) || suffix.EndsWith(other, StringComparison.Ordinal)) is { } clash)
        {
            Add(
                ProblemCodes.ConfigDestinationInvalid,
                path,
                suffix.Length == 0 || clash.Length == 0
                    ? "a bare {destination} stands beside another template, so a key could be read for two settings."
                    : $"'{template}' and '{ConfigKeys.DestinationPlaceholder}{clash}' end alike, so a key could be read for two settings.");
            return null;
        }

        suffixes.Add(suffix);
        return template;
    }

    /// <summary>The texts a setting accepts: 2 to 16 distinct texts, never on a secret and never beside a variable.</summary>
    private List<string>? ReadConfigValues(JsonObject item, string at, bool? secret)
    {
        var path = Join(at, "values");
        if (!Has(item, "values"))
        {
            return null;
        }

        if (item["values"] is not JsonArray listed || listed.Count < MinConfigValues || listed.Count > MaxConfigValues)
        {
            Add(
                ProblemCodes.ConfigInvalid,
                path,
                string.Create(CultureInfo.InvariantCulture, $"values lists the {MinConfigValues} to {MaxConfigValues} texts the setting accepts, each written as text: \"true\", never true."));
            return null;
        }

        if (secret == true)
        {
            Add(ProblemCodes.ConfigInvalid, path, "a secret lists no values: a page would show every text it may hold.");
            return null;
        }

        if (Has(item, "variable"))
        {
            Add(ProblemCodes.ConfigInvalid, path, "a setting that lists its values names no variable: a text a variable gives is never said, so a page could not tell which one the plugin reads.");
            return null;
        }

        var values = new List<string>();
        var wellFormed = true;
        for (var index = 0; index < listed.Count; index++)
        {
            var itemPath = string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]");
            if (!TryText(listed[index], out var text) || text.Length == 0 || text.Length > MaxConfigValueLength || HiddenText.IsIn(text))
            {
                Add(
                    ProblemCodes.ConfigInvalid,
                    itemPath,
                    string.Create(CultureInfo.InvariantCulture, $"a value is text of 1 to {MaxConfigValueLength} characters with no control character and no format character but a joiner, written as text: \"true\", never true."));
                wellFormed = false;
            }
            else if (values.Contains(text, StringComparer.Ordinal))
            {
                Add(ProblemCodes.ConfigInvalid, itemPath, $"'{text}' is listed twice.");
                wellFormed = false;
            }
            else
            {
                values.Add(text);
            }
        }

        return wellFormed ? values : null;
    }

    /// <summary>
    /// The schema an audience's definition satisfies for this provider, and the annotations of its properties. The
    /// envelope of an audience operation is the contract's and the definition inside it the provider's, so the provider
    /// declares that half here and the runtime holds the definition to it at the claim and at the preview. It is held
    /// to the published dialect as a binding is, with every pattern probed now, and every property carries a bounded
    /// description of its own, which is manifest text: read by whoever writes a definition, never logged and never in a
    /// bundle. Required where the plugin performs an operation that carries a definition — no schema, no search — and
    /// refused where it performs none, since nothing would read it. A search a provider keeps running is read by its
    /// status and stopped by its stop, the one way to end its spending, so a plugin that searches performs both.
    /// </summary>
    private AudienceDefinition? ReadAudienceDefinition(PluginKind? kind, IReadOnlyList<string> operations)
    {
        var searches = operations.Contains(AudienceSearch, StringComparer.Ordinal);
        if (searches && !operations.Contains(AudienceSearchStatus, StringComparer.Ordinal))
        {
            Add(
                ProblemCodes.AudienceFamilyIncomplete,
                "operations",
                $"operations lists '{AudienceSearch}' without '{AudienceSearchStatus}': a search the provider keeps running is read by its status, so a plugin that searches reads the status too.");
        }
        else if (searches && !operations.Contains(AudienceSearchCancel, StringComparer.Ordinal))
        {
            Add(
                ProblemCodes.AudienceFamilyIncomplete,
                "operations",
                $"operations lists '{AudienceSearch}' without '{AudienceSearchCancel}': a search the provider keeps running spends until it is stopped, so a plugin that searches stops it too.");
        }

        var carriesDefinition = searches || operations.Contains(AudiencePreview, StringComparer.Ordinal);
        if (!Has(root, AudienceDefinitionField))
        {
            if (carriesDefinition)
            {
                Add(
                    ProblemCodes.FieldRequired,
                    AudienceDefinitionField,
                    $"{AudienceDefinitionField} is required: the plugin performs an operation that carries an audience's definition, and the definition is checked against the schema it declares here.");
            }

            return null;
        }

        if (kind != PluginKind.Provider)
        {
            Add(ProblemCodes.FieldInvalid, AudienceDefinitionField, $"a {Word(kind)} plugin performs no audience operation, so it declares no definition.");
            return null;
        }

        if (!carriesDefinition)
        {
            Add(
                ProblemCodes.FieldInvalid,
                AudienceDefinitionField,
                $"{AudienceDefinitionField} is declared and the plugin performs neither '{AudienceSearch}' nor '{AudiencePreview}', so nothing would read it.");
            return null;
        }

        if (root[AudienceDefinitionField] is not JsonObject declared)
        {
            Add(ProblemCodes.FieldInvalid, AudienceDefinitionField, $"{AudienceDefinitionField} is a mapping of `schema` and, optionally, `keys`.");
            return null;
        }

        UnknownKeys(declared, AudienceDefinitionField, "schema", "keys");
        var schema = ReadDefinitionSchema(declared);
        var keys = ReadDefinitionKeys(declared, schema);
        return schema is null || keys is null ? null : new AudienceDefinition(schema, keys);
    }

    private JsonObject? ReadDefinitionSchema(JsonObject declared)
    {
        var field = Join(AudienceDefinitionField, "schema");
        if (!Has(declared, "schema"))
        {
            Add(ProblemCodes.FieldRequired, field, "schema is required: the schema an audience's definition satisfies for this provider.");
            return null;
        }

        if (declared["schema"] is not JsonObject schema)
        {
            Add(ProblemCodes.FieldInvalid, field, "schema is a schema of `type: object` saying what an audience's definition carries.");
            return null;
        }

        var dialect = SchemaValidator.CheckDialect(schema);
        foreach (var problem in dialect)
        {
            Add(ProblemCodes.FieldInvalid, LocateInDefinition(problem.Pointer), problem.Message);
        }

        if (dialect.Count != 0)
        {
            return null;
        }

        // Probed here, as a binding's patterns are, so a pattern that cannot finish is the author's to fix at the reload
        // and never a claim's verdict on somebody's definition.
        foreach (var problem in SchemaValidator.ProbePatterns(schema, timing))
        {
            _problems.Add(new ManifestProblem(ProblemCodes.FieldInvalid, LocateInDefinition(problem.Pointer), problem.Message) { Unmeasured = true });
        }

        if (!TryText(schema["type"], out var type) || type != "object")
        {
            Add(ProblemCodes.FieldInvalid, field, "schema is a schema of `type: object`, because a definition is a mapping of the provider's filters.");
        }

        if (schema["properties"] is JsonObject properties)
        {
            foreach (var (name, property) in properties)
            {
                if (property is not JsonObject described
                    || !TryText(described["description"], out var description)
                    || description.Length is 0 or > MaxDefinitionDescriptionLength
                    || description.Any(char.IsControl))
                {
                    Add(
                        ProblemCodes.FieldInvalid,
                        LocateInDefinition(Pointer("/properties", name)),
                        string.Create(CultureInfo.InvariantCulture, $"'{name}' carries a description of 1 to {MaxDefinitionDescriptionLength} characters and no control character: it is what whoever writes a definition reads about the filter."));
                }
            }
        }

        return schema;
    }

    private Dictionary<string, DefinitionKey>? ReadDefinitionKeys(JsonObject declared, JsonObject? schema)
    {
        var field = Join(AudienceDefinitionField, "keys");
        var keys = new Dictionary<string, DefinitionKey>(StringComparer.Ordinal);
        if (!Has(declared, "keys"))
        {
            return keys;
        }

        if (declared["keys"] is not JsonObject listed)
        {
            Add(ProblemCodes.FieldInvalid, field, "keys is a mapping from a property of the schema to its annotations, `side` and `typeahead`.");
            return null;
        }

        var properties = schema?["properties"] as JsonObject;
        var valid = true;
        foreach (var (name, value) in listed)
        {
            var at = Join(field, name);
            if (schema is not null && properties?.ContainsKey(name) != true)
            {
                Add(ProblemCodes.FieldInvalid, at, $"'{name}' is not a property the schema declares, so nothing it annotates exists.");
                valid = false;
                continue;
            }

            if (value is not JsonObject annotation)
            {
                Add(ProblemCodes.FieldInvalid, at, "an annotation is a mapping of an optional `side` and an optional `typeahead`.");
                valid = false;
                continue;
            }

            UnknownKeys(annotation, at, "side", "typeahead");
            string? side = null;
            if (Has(annotation, "side"))
            {
                if (!TryText(annotation["side"], out var text) || text is not ("person" or "company"))
                {
                    Add(ProblemCodes.FieldInvalid, Join(at, "side"), "side is 'person' or 'company': the side of a person the property filters on.");
                    valid = false;
                }
                else
                {
                    side = text;
                }
            }

            string? typeahead = null;
            if (Has(annotation, "typeahead"))
            {
                if (!TryText(annotation["typeahead"], out var text) || !FilterName().IsMatch(text))
                {
                    Add(ProblemCodes.FieldInvalid, Join(at, "typeahead"), "typeahead names a filter whose values the provider lists, lowercase, such as 'industries'.");
                    valid = false;
                }
                else
                {
                    typeahead = text;
                }
            }

            keys[name] = new DefinitionKey(side, typeahead);
        }

        return valid ? keys : null;
    }

    /// <summary>A problem inside the declared schema, located the way a binding's is.</summary>
    private static string LocateInDefinition(string pointer) => AudienceDefinitionField + "#/schema" + pointer;

    /// <summary>
    /// The journal kinds the plugin handles: optional on a provider and a notification plugin, and what a subscriber is
    /// for, so required on one. Each is read against the catalog of the kinds the runtime writes, since a kind the runtime
    /// never writes, or one no plugin may subscribe to, would be a subscription nothing ever runs. Declaring a kind asks
    /// for it; the grant decides whether it is given.
    /// </summary>
    private List<string> ReadSubscriptions(PluginKind? kind)
    {
        const string Field = "subscriptions";
        var declared = new List<string>();
        if (!Has(root, Field))
        {
            if (kind == PluginKind.Subscriber)
            {
                Add(ProblemCodes.FieldRequired, Field, "subscriptions is required: a subscriber plugin names the journal kinds it handles.");
            }

            return declared;
        }

        if (root[Field] is not JsonArray listed || listed.Count == 0)
        {
            Add(ProblemCodes.FieldInvalid, Field, $"{Field} is a non-empty list of the journal kinds the plugin handles.");
            return declared;
        }

        for (var index = 0; index < listed.Count; index++)
        {
            var at = string.Create(CultureInfo.InvariantCulture, $"{Field}[{index}]");
            if (!TryText(listed[index], out var journalKind))
            {
                Add(ProblemCodes.FieldInvalid, at, "a subscription is a journal kind, such as 'workitem_failed'.");
            }
            else if (declared.Contains(journalKind, StringComparer.Ordinal)
                || listed.Take(index).Any(earlier => TryText(earlier, out var text) && string.Equals(text, journalKind, StringComparison.Ordinal)))
            {
                Add(ProblemCodes.FieldInvalid, at, $"'{journalKind}' is listed twice.");
            }
            else
            {
                switch (kinds.Of(journalKind))
                {
                    case KindStanding.Subscribable:
                        declared.Add(journalKind);
                        break;
                    case KindStanding.NotSubscribable:
                        Add(ProblemCodes.SubscriptionKindNotSubscribable, at, $"'{journalKind}' is a kind the runtime writes that no plugin may subscribe to.");
                        break;
                    default:
                        Add(ProblemCodes.SubscriptionKindUnknown, at, $"'{journalKind}' is not a kind the runtime writes to its journal.");
                        break;
                }
            }
        }

        return declared;
    }

    /// <summary>Whether a plugin of <paramref name="kind"/> implements no canonical operation: every kind but a provider.</summary>
    private static bool ImplementsNoOperations(PluginKind? kind) => kind is PluginKind.Notification or PluginKind.Subscriber;

    /// <summary>The kind as a manifest spells it, for a message.</summary>
    private static string Word(PluginKind? kind) => kind switch
    {
        PluginKind.Notification => "notification",
        PluginKind.Subscriber => "subscriber",
        _ => "provider",
    };

    /// <summary>
    /// The operations whose lost answer the plugin settles by the work item's key: it makes every attempt under the key,
    /// and repeats only under it, so the runtime may hand it a lost answer again. It is the package's own promise about
    /// its code, not something a person grants, so it is no capability; and each name is read against the operation's
    /// own document, since only a document whose recovery read rests on the key (<c>recovery_read.by_key</c>) asks for it.
    /// </summary>
    private List<string> ReadSettlesByKey(PluginKind? kind, IReadOnlyList<string> operations)
    {
        const string Field = "settles_by_key";
        var keyed = new List<string>();
        if (!Has(root, Field))
        {
            return keyed;
        }

        if (ImplementsNoOperations(kind))
        {
            Add(ProblemCodes.SettlesByKeyInvalid, Field, $"a {Word(kind)} plugin implements no canonical operations, so it settles none by a key.");
            return keyed;
        }

        if (root[Field] is not JsonArray listed || listed.Count == 0)
        {
            Add(ProblemCodes.FieldInvalid, Field, $"{Field} is a non-empty list of the operations the plugin settles a lost answer of by the work item's key.");
            return keyed;
        }

        for (var index = 0; index < listed.Count; index++)
        {
            var at = string.Create(CultureInfo.InvariantCulture, $"{Field}[{index}]");
            if (!TryText(listed[index], out var operation))
            {
                Add(ProblemCodes.FieldInvalid, at, "an operation is a name, such as 'message.send'.");
            }
            else if (keyed.Contains(operation, StringComparer.Ordinal))
            {
                Add(ProblemCodes.FieldInvalid, at, $"'{operation}' is listed twice.");
            }
            else if (!operations.Contains(operation, StringComparer.Ordinal))
            {
                Add(ProblemCodes.SettlesByKeyInvalid, at, $"'{operation}' is not among the operations this plugin implements.");
            }
            else if (OperationCatalog.Find(operation) is not { } contract)
            {
                Add(ProblemCodes.SettlesByKeyInvalid, at, $"this build publishes no document for '{operation}', so nothing says its lost answer is settled by a key.");
            }
            else if (!OutcomeContract.SettlesByKey(contract))
            {
                Add(ProblemCodes.SettlesByKeyInvalid, at, $"'{operation}' does not settle a lost answer by the work item's key: its document's recovery read says no `by_key`, so nothing would read the promise.");
            }
            else
            {
                keyed.Add(operation);
            }
        }

        return keyed;
    }

    /// <summary>
    /// The arguments the provider takes on some of an operation's channels and not on others: optional, additive, and
    /// read against each operation's own document, which names the arguments a plugin may take per channel and the
    /// channels its arguments take. It asks for nothing a person grants, so it is no capability.
    /// </summary>
    private ManifestArguments ReadArguments(PluginKind? kind, IReadOnlyList<string> operations)
    {
        if (!Has(root, "arguments"))
        {
            return ManifestArguments.None;
        }

        if (ImplementsNoOperations(kind))
        {
            Add(ProblemCodes.ArgumentInvalid, "arguments", $"a {Word(kind)} plugin implements no canonical operations, so it takes no argument of one.");
            return ManifestArguments.None;
        }

        if (root["arguments"] is not JsonObject byOperation)
        {
            Add(ProblemCodes.FieldInvalid, "arguments", "arguments is a mapping of operation names to the arguments the plugin takes per channel.");
            return ManifestArguments.None;
        }

        var read = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>(StringComparer.Ordinal);
        foreach (var (operation, node) in byOperation)
        {
            var path = Join("arguments", operation);
            var contract = OperationCatalog.Find(operation);
            if (!operations.Contains(operation, StringComparer.Ordinal))
            {
                Add(ProblemCodes.ArgumentInvalid, path, $"'{operation}' is not among the operations this plugin implements.");
                continue;
            }

            if (contract is null)
            {
                Add(ProblemCodes.ArgumentInvalid, path, $"this build publishes no document for '{operation}', so nothing names an argument of it per channel.");
                continue;
            }

            if (node is not JsonObject byArgument)
            {
                Add(ProblemCodes.FieldInvalid, path, $"{path} is a mapping of argument names to the channels the plugin takes each on.");
                continue;
            }

            var arguments = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var (argument, listed) in byArgument)
            {
                var channels = ReadArgumentChannels(contract, Join(path, argument), argument, listed);
                if (channels is not null)
                {
                    arguments[argument] = channels;
                }
            }

            read[operation] = arguments;
        }

        return new ManifestArguments(read);
    }

    /// <summary>
    /// The channels the provider writes an operation's message as a template on: optional, additive, and read against
    /// each operation's own document, which names the channels its message may be a template on. An absent key means
    /// none, so a template reaches only a plugin that says it writes one there. It asks for nothing a person grants, so it
    /// is no capability.
    /// </summary>
    private ManifestTemplates ReadTemplates(PluginKind? kind, IReadOnlyList<string> operations)
    {
        const string Field = "templates";
        if (!Has(root, Field))
        {
            return ManifestTemplates.None;
        }

        if (ImplementsNoOperations(kind))
        {
            Add(ProblemCodes.TemplateInvalid, Field, $"a {Word(kind)} plugin implements no canonical operations, so it writes no template of one.");
            return ManifestTemplates.None;
        }

        if (root[Field] is not JsonObject byOperation)
        {
            Add(ProblemCodes.FieldInvalid, Field, $"{Field} is a mapping of operation names to the channels the plugin writes a template on.");
            return ManifestTemplates.None;
        }

        var read = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (operation, node) in byOperation)
        {
            var path = Join(Field, operation);
            var contract = OperationCatalog.Find(operation);
            if (!operations.Contains(operation, StringComparer.Ordinal))
            {
                Add(ProblemCodes.TemplateInvalid, path, $"'{operation}' is not among the operations this plugin implements.");
                continue;
            }

            if (contract is null)
            {
                Add(ProblemCodes.TemplateInvalid, path, $"this build publishes no document for '{operation}', so nothing names a channel its message may be a template on.");
                continue;
            }

            if (contract.ChannelTemplates is not { } offered)
            {
                Add(ProblemCodes.TemplateInvalid, path, $"'{operation}' names no channel its message may be a template on.");
                continue;
            }

            if (node is not JsonArray listed || listed.Count == 0)
            {
                Add(ProblemCodes.FieldInvalid, path, $"{path} is a non-empty list of the channels the plugin writes a template of '{operation}' on.");
                continue;
            }

            var channels = new List<string>();
            for (var index = 0; index < listed.Count; index++)
            {
                var at = string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]");
                if (!TryText(listed[index], out var channel))
                {
                    Add(ProblemCodes.FieldInvalid, at, "a channel is a name, such as 'email'.");
                }
                else if (channels.Contains(channel, StringComparer.Ordinal))
                {
                    Add(ProblemCodes.FieldInvalid, at, $"channel '{channel}' is listed twice.");
                }
                else if (!offered.Contains(channel, StringComparer.Ordinal))
                {
                    Add(ProblemCodes.TemplateInvalid, at, $"'{operation}' offers no template on channel '{channel}'; its channels are {string.Join(", ", offered.Select(word => $"'{word}'"))}.");
                }
                else
                {
                    channels.Add(channel);
                }
            }

            read[operation] = channels;
        }

        return new ManifestTemplates(read);
    }

    private List<string>? ReadArgumentChannels(OperationContract contract, string path, string argument, JsonNode? listed)
    {
        if (contract.ChannelArguments is not { } named || !named.Contains(argument, StringComparer.Ordinal))
        {
            Add(ProblemCodes.ArgumentInvalid, path, $"'{contract.Id}' names no argument '{argument}' that a plugin takes per channel.");
            return null;
        }

        if (listed is not JsonArray array || array.Count == 0)
        {
            Add(ProblemCodes.FieldInvalid, path, $"{path} is a non-empty list of the channels the plugin takes '{argument}' on.");
            return null;
        }

        var offered = (contract.ArgumentSchema["properties"]?["channel"]?["enum"] as JsonArray)?
            .Select(channel => channel?.GetValue<string>())
            .ToList() ?? [];
        var channels = new List<string>();
        for (var index = 0; index < array.Count; index++)
        {
            var at = string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]");
            if (!TryText(array[index], out var channel))
            {
                Add(ProblemCodes.FieldInvalid, at, "a channel is a name, such as 'email'.");
            }
            else if (channels.Contains(channel, StringComparer.Ordinal))
            {
                Add(ProblemCodes.FieldInvalid, at, $"channel '{channel}' is listed twice.");
            }
            else if (!offered.Contains(channel, StringComparer.Ordinal))
            {
                Add(ProblemCodes.ArgumentInvalid, at, $"'{contract.Id}' takes no channel '{channel}'; its channels are {string.Join(", ", offered.Select(word => $"'{word}'"))}.");
            }
            else
            {
                channels.Add(channel);
            }
        }

        return channels;
    }

    /// <summary>
    /// The schema a route to this plugin must satisfy. It is optional, and adds nothing an older runtime would
    /// have to understand, so the manifest version stays where it is. The schema is held to the published dialect
    /// before anything will ever apply it: a keyword this runtime would silently ignore is a rule that does not
    /// run, and a pattern that cannot run in linear time is a stranger's chance to stall a reload.
    /// </summary>
    private JsonObject? ReadBinding()
    {
        if (!Has(root, BindingField))
        {
            return null;
        }

        if (root[BindingField] is not JsonObject binding)
        {
            Add(ProblemCodes.FieldInvalid, BindingField, "binding is a schema saying what a route to this plugin must carry.");
            return null;
        }

        var dialect = SchemaValidator.CheckDialect(binding);
        foreach (var problem in dialect)
        {
            Add(ProblemCodes.FieldInvalid, Locate(problem.Pointer), problem.Message);
        }

        // The dialect's time is a property of a stranger's pattern, so it is decided here, where its author can fix
        // it: each pattern is probed on a warm engine, once more past a timeout so a busy machine does not refuse a
        // good package, and one that still cannot finish refuses the package at the pattern. A timeout a route meets
        // against this schema later can then only be a cold engine's, and that is never a verdict on a binding.
        if (dialect.Count == 0)
        {
            foreach (var problem in SchemaValidator.ProbePatterns(binding, timing))
            {
                _problems.Add(new ManifestProblem(ProblemCodes.FieldInvalid, Locate(problem.Pointer), problem.Message) { Unmeasured = true });
            }
        }

        // A route carries a mapping of named fields, so a schema of any other type could never describe one. The
        // check waits for the dialect, which would otherwise report the same malformed `type` twice — and it reads
        // the name the way every other rule here reads a value, because the dialect allows the list form of `type`
        // and a typed read of a list is a throw rather than an answer.
        if (dialect.Count == 0 && (!TryText(binding["type"], out var type) || type != "object"))
        {
            Add(ProblemCodes.FieldInvalid, BindingField, "binding is a schema of `type: object`, because a route carries a mapping of named fields.");
        }

        RefuseSecretLikeNames(binding, string.Empty, 0);
        return binding;
    }

    /// <summary>
    /// Refuses a declared field whose name reads like a credential, wherever in the schema it is declared: under
    /// <c>properties</c> at any depth, or named by <c>required</c> with no schema of its own. Both say the same
    /// thing to whoever writes the route — put a value of this name here — and that is the thing being refused.
    /// </summary>
    private void RefuseSecretLikeNames(JsonNode? node, string pointer, int depth)
    {
        // The bound is the one on the document being walked, not the one on the schema it expresses. A schema
        // level costs about two nodes — `properties`, then the name under it — so measuring node depth against
        // the dialect's schema depth stopped the scan around halfway down a schema the dialect accepts, and the
        // rule stopped with it. Nothing could reach that because the reader refuses a deeper document first;
        // holding the scan to the reader's own limit means a later change to that limit widens the scan too.
        if (depth > YamlToJson.MaxDepth)
        {
            return;
        }

        switch (node)
        {
            case JsonObject map:
                foreach (var (key, value) in map)
                {
                    var at = Pointer(pointer, key);
                    if (key == "properties" && value is JsonObject declared)
                    {
                        foreach (var (name, _) in declared)
                        {
                            RefuseSecretLikeName(name, Pointer(at, name));
                        }
                    }
                    else if (key == "required" && value is JsonArray names)
                    {
                        for (var index = 0; index < names.Count; index++)
                        {
                            if (TryText(names[index], out var name))
                            {
                                RefuseSecretLikeName(name, Pointer(at, index.ToString(CultureInfo.InvariantCulture)));
                            }
                        }
                    }

                    RefuseSecretLikeNames(value, at, depth + 1);
                }

                break;

            case JsonArray branches:
                for (var index = 0; index < branches.Count; index++)
                {
                    RefuseSecretLikeNames(branches[index], Pointer(pointer, index.ToString(CultureInfo.InvariantCulture)), depth + 1);
                }

                break;

            default:
                break;
        }
    }

    private void RefuseSecretLikeName(string name, string pointer)
    {
        if (!SecretLikeNames.Matches(name))
        {
            return;
        }

        Add(
            ProblemCodes.BindingSecretLike,
            Locate(pointer),
            $"binding declares '{name}'. A binding selects an identity the plugin's own credential store already holds; it never carries the credential itself, so no field of a binding may be named like one.");
    }

    /// <summary>The manifest field and a pointer into the schema under it, the way a YAML error names line and column.</summary>
    private static string Locate(string pointer) => pointer.Length == 0 ? BindingField : BindingField + "#" + pointer;

    private static string Pointer(string parent, string segment) =>
        parent + "/" + segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

    private void ReadManifestVersion()
    {
        if (!Has(root, "manifest_version"))
        {
            Add(ProblemCodes.FieldRequired, "manifest_version", "manifest_version is required.");
            return;
        }

        if (!TryInteger(root["manifest_version"], out var declared) || declared != PluginProtocol.ManifestVersion)
        {
            Add(
                ProblemCodes.ManifestVersionUnsupported,
                "manifest_version",
                string.Create(CultureInfo.InvariantCulture, $"This runtime reads manifest_version {PluginProtocol.ManifestVersion}."));
        }
    }

    private string? ReadId()
    {
        if (!Has(root, "id"))
        {
            Add(ProblemCodes.FieldRequired, "id", "id is required.");
            return null;
        }

        if (!TryText(root["id"], out var id) || !PluginIds.IsWellFormed(id))
        {
            Add(ProblemCodes.FieldInvalid, "id", "id is 2 to 64 characters of lowercase letters, digits and hyphens, starting with a letter.");
            return null;
        }

        // Only a well-formed id can be compared to the directory: two problems about one field help nobody.
        if (!string.Equals(id, directoryName, StringComparison.Ordinal))
        {
            Add(ProblemCodes.IdMismatch, "id", $"id must equal the package directory name '{directoryName}'.");
            return null;
        }

        return id;
    }

    private string? ReadVersion()
    {
        if (!Has(root, "version"))
        {
            Add(ProblemCodes.FieldRequired, "version", "version is required.");
            return null;
        }

        if (!TryText(root["version"], out var version) || !IsSemanticVersion(version))
        {
            Add(ProblemCodes.VersionInvalid, "version", "version is SemVer 2 (major.minor.patch with an optional prerelease), without build metadata.");
            return null;
        }

        return version;
    }

    private PluginKind? ReadKind()
    {
        if (!Has(root, "kind"))
        {
            Add(ProblemCodes.FieldRequired, "kind", "kind is required.");
            return null;
        }

        if (TryText(root["kind"], out var kind))
        {
            switch (kind)
            {
                case "provider":
                    return PluginKind.Provider;
                case "notification":
                    return PluginKind.Notification;
                case "subscriber":
                    return PluginKind.Subscriber;
                default:
                    break;
            }
        }

        Add(ProblemCodes.KindInvalid, "kind", "kind is 'provider', 'notification' or 'subscriber'.");
        return null;
    }

    private string? ReadText(string name, int maxLength)
    {
        if (!Has(root, name))
        {
            return null;
        }

        if (!TryText(root[name], out var text) || text.Length > maxLength)
        {
            Add(ProblemCodes.FieldInvalid, name, string.Create(CultureInfo.InvariantCulture, $"{name} is text of at most {maxLength} characters."));
            return null;
        }

        return text;
    }

    private string? ReadHomepage()
    {
        if (!Has(root, "homepage"))
        {
            return null;
        }

        if (!TryText(root["homepage"], out var homepage)
            || !Uri.TryCreate(homepage, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
        {
            Add(ProblemCodes.FieldInvalid, "homepage", "homepage is an absolute https URL.");
            return null;
        }

        return homepage;
    }

    private ManifestContracts ReadContracts(PluginKind? kind)
    {
        if (!Has(root, "contracts"))
        {
            Add(ProblemCodes.FieldRequired, "contracts", "contracts is required: it says which protocol and operation contracts the plugin speaks.");
            return new ManifestContracts([], []);
        }

        if (root["contracts"] is not JsonObject contracts)
        {
            Add(ProblemCodes.FieldInvalid, "contracts", "contracts is a mapping of version lists.");
            return new ManifestContracts([], []);
        }

        UnknownKeys(contracts, "contracts", ["protocol", "operations", "events", "feedback"]);
        var protocol = ReadVersions(contracts, "contracts", "protocol", required: true, PluginProtocol.CurrentVersion);

        // A notification plugin implements no canonical operation, so it declares no contract for them either; what it
        // may declare there is the delivery contract's version. A subscriber implements none and delivers nothing.
        IReadOnlyList<int> operations = [];
        if (kind != PluginKind.Subscriber)
        {
            operations = ReadVersions(contracts, "contracts", "operations", !ImplementsNoOperations(kind), PluginProtocol.OperationContractVersion);
        }
        else if (Has(contracts, "operations"))
        {
            Add(ProblemCodes.FieldInvalid, "contracts.operations", "a subscriber plugin implements no canonical operations and delivers nothing, so it speaks no operation or delivery contract.");
        }

        return new ManifestContracts(protocol, operations) { Events = ReadEvents(contracts, kind), Feedback = ReadFeedback(contracts, kind) };
    }

    /// <summary>
    /// The feedback contract, which only a provider declares: an item goes under a person's account at a provider, and a
    /// notification plugin or a subscriber holds none.
    /// </summary>
    private IReadOnlyList<int> ReadFeedback(JsonObject contracts, PluginKind? kind)
    {
        if (ImplementsNoOperations(kind))
        {
            if (Has(contracts, "feedback"))
            {
                Add(ProblemCodes.FieldInvalid, "contracts.feedback", $"a {Word(kind)} plugin holds no person's account, so it sends no feedback.");
            }

            return [];
        }

        return ReadVersions(contracts, "contracts", "feedback", required: false, FeedbackContract.CurrentVersion);
    }

    /// <summary>
    /// The events contract, which only a provider declares: one that reads its accounts' events says so, and one that
    /// does not says nothing. A notification plugin reads no account, so a declaration on one is refused by a code of
    /// its own rather than read as a reader nothing would invoke.
    /// </summary>
    private IReadOnlyList<int> ReadEvents(JsonObject contracts, PluginKind? kind)
    {
        if (ImplementsNoOperations(kind))
        {
            if (Has(contracts, "events"))
            {
                Add(ProblemCodes.EventsNotAllowed, "contracts.events", $"a {Word(kind)} plugin reads no account's events.");
            }

            return [];
        }

        return ReadVersions(contracts, "contracts", "events", required: false, EventsContract.CurrentVersion);
    }

    private IReadOnlyList<int> ReadVersions(JsonObject parent, string parentPath, string name, bool required, int supported)
    {
        var path = Join(parentPath, name);
        if (!Has(parent, name))
        {
            if (required)
            {
                Add(ProblemCodes.FieldRequired, path, $"{path} is required.");
            }

            return [];
        }

        if (parent[name] is not JsonArray array || array.Count == 0)
        {
            Add(ProblemCodes.FieldInvalid, path, $"{path} is a non-empty list of version numbers.");
            return [];
        }

        var versions = new List<int>();
        var wellFormed = true;
        for (var index = 0; index < array.Count; index++)
        {
            if (TryInteger(array[index], out var version))
            {
                versions.Add(version);
            }
            else
            {
                Add(ProblemCodes.FieldInvalid, $"{path}[{index}]", "a contract version is a whole number.");
                wellFormed = false;
            }
        }

        if (wellFormed && !versions.Contains(supported))
        {
            Add(
                ProblemCodes.ContractUnsupported,
                path,
                string.Create(CultureInfo.InvariantCulture, $"This runtime speaks {name} version {supported}; the plugin declares none the runtime supports."));
        }

        return versions;
    }

    private IReadOnlyList<string> ReadOperations(PluginKind? kind)
    {
        if (ImplementsNoOperations(kind))
        {
            if (root["operations"] is JsonArray { Count: > 0 })
            {
                Add(ProblemCodes.OperationsNotAllowed, "operations", $"a {Word(kind)} plugin implements no canonical operations.");
            }

            return [];
        }

        if (!Has(root, "operations"))
        {
            Add(ProblemCodes.FieldRequired, "operations", "operations is required: a provider names the canonical operations it implements.");
            return [];
        }

        if (root["operations"] is not JsonArray array || array.Count == 0)
        {
            Add(ProblemCodes.FieldInvalid, "operations", "operations is a non-empty list of canonical operation names.");
            return [];
        }

        var operations = new List<string>();
        for (var index = 0; index < array.Count; index++)
        {
            var path = $"operations[{index}]";
            if (!TryText(array[index], out var operation) || !OperationName().IsMatch(operation))
            {
                Add(ProblemCodes.OperationInvalid, path, "an operation name is lowercase dotted, such as 'campaign.get'.");
            }
            else if (operations.Contains(operation, StringComparer.Ordinal))
            {
                Add(ProblemCodes.OperationDuplicate, path, $"operation '{operation}' is named twice.");
            }
            else
            {
                operations.Add(operation);
            }
        }

        return operations;
    }

    private PluginEntry ReadEntry()
    {
        var module = "main.js";
        var function = "invoke";

        if (Has(root, "entry"))
        {
            if (root["entry"] is not JsonObject entry)
            {
                Add(ProblemCodes.FieldInvalid, "entry", "entry is a mapping of module and function.");
                return new PluginEntry(module, function);
            }

            UnknownKeys(entry, "entry", ["module", "function"]);
            if (Has(entry, "module"))
            {
                if (TryText(entry["module"], out var declared))
                {
                    module = declared;
                }
                else
                {
                    Add(ProblemCodes.FieldInvalid, "entry.module", "entry.module is a path inside the package.");
                    return new PluginEntry(module, function);
                }
            }

            if (Has(entry, "function"))
            {
                if (TryText(entry["function"], out var declared))
                {
                    function = declared;
                }
                else
                {
                    Add(ProblemCodes.EntryFunctionInvalid, "entry.function", "entry.function is the name of an exported function.");
                    return new PluginEntry(module, function);
                }
            }
        }

        ValidateEntryModule(module);
        if (!FunctionName().IsMatch(function))
        {
            Add(ProblemCodes.EntryFunctionInvalid, "entry.function", "entry.function is a JavaScript identifier.");
        }

        return new PluginEntry(module, function);
    }

    private void ValidateEntryModule(string module)
    {
        if (!module.EndsWith(".js", StringComparison.Ordinal) && !module.EndsWith(".mjs", StringComparison.Ordinal))
        {
            Add(ProblemCodes.FieldInvalid, "entry.module", "entry.module is a .js or .mjs file inside the package.");
            return;
        }

        if (module.Split('/', '\\').Contains("..", StringComparer.Ordinal))
        {
            Add(ProblemCodes.FieldInvalid, "entry.module", "entry.module is a path inside the package, without '..' segments.");
            return;
        }

        // A validation's own refusal: a hidden name is left out of the digest, so code there would run unhashed. A reload
        // reads with no walked list and keeps such a module, as it always has.
        if (walked is not null && module.Split('/', '\\').Any(segment => segment.Length > 1 && segment[0] == '.'))
        {
            Add(
                ProblemCodes.FieldInvalid,
                "entry.module",
                "entry.module is under a name that starts with a dot, which the digest leaves out, so the code that ran would not be the code that was hashed; a validation refuses it: move the module to a name without a leading dot.");
            return;
        }

        string full;
        var enclosing = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packageRoot)) + Path.DirectorySeparatorChar;
        try
        {
            full = Path.GetFullPath(Path.Combine(packageRoot, module.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Add(ProblemCodes.FieldInvalid, "entry.module", "entry.module is not a usable path.");
            return;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(enclosing, comparison))
        {
            Add(ProblemCodes.EntryModuleOutsidePackage, "entry.module", "entry.module resolves outside the package.");
            return;
        }

        // A validation looks for the module among the files its walk listed, a walk that followed no link; a reload asks the disk.
        var present = walked is null
            ? File.Exists(full)
            : walked.Contains(Path.GetRelativePath(enclosing, full).Replace(Path.DirectorySeparatorChar, '/'));
        if (!present)
        {
            Add(ProblemCodes.EntryModuleMissing, "entry.module", $"entry.module '{module}' is not in the package.");
        }
    }

    private CapabilityRequests ReadCapabilities()
    {
        if (!Has(root, "capabilities"))
        {
            return new CapabilityRequests(null, null, null);
        }

        if (root["capabilities"] is not JsonObject capabilities)
        {
            Add(ProblemCodes.FieldInvalid, "capabilities", "capabilities is a mapping of exec, http, env, api and files.");
            return new CapabilityRequests(null, null, null);
        }

        UnknownKeys(capabilities, "capabilities", ["exec", "http", "env", "api", "files"]);
        return new CapabilityRequests(ReadExec(capabilities), ReadHttp(capabilities), ReadEnv(capabilities), ReadApi(capabilities), ReadFiles(capabilities));
    }

    /// <summary>
    /// The host's one file door: a package asks for it by a switch that is <c>true</c> or absent, and names no path, since
    /// which directories it may write in is a person's to say, in the grant.
    /// </summary>
    private FilesRequestSpec? ReadFiles(JsonObject capabilities)
    {
        if (!Has(capabilities, "files"))
        {
            return null;
        }

        if (capabilities["files"] is not JsonObject files)
        {
            Add(ProblemCodes.FieldInvalid, "capabilities.files", "capabilities.files is a mapping with append: true.");
            return null;
        }

        UnknownKeys(files, "capabilities.files", ["append"]);
        if (files["append"] is JsonValue value && value.TryGetValue<bool>(out var word) && word)
        {
            return new FilesRequestSpec(Append: true);
        }

        Add(ProblemCodes.FieldInvalid, "capabilities.files.append", "capabilities.files.append is true: appending a line is the only thing the door does.");
        return null;
    }

    /// <summary>
    /// The Runtime API families a handler of this plugin asks to reach through its door: a list of families, each named
    /// once. A name that is no family is a package problem of its own, since no grant could ever open it.
    /// </summary>
    private ApiRequestSpec? ReadApi(JsonObject capabilities)
    {
        if (!Has(capabilities, "api"))
        {
            return null;
        }

        const string path = "capabilities.api";
        if (capabilities["api"] is not JsonArray array || array.Count == 0 || array.Count > OperationFamilies.All.Count)
        {
            Add(ProblemCodes.FieldInvalid, path, string.Create(CultureInfo.InvariantCulture, $"{path} names 1 to {OperationFamilies.All.Count} families: {string.Join(", ", OperationFamilies.All)}."));
            return null;
        }

        var families = new List<string>();
        for (var index = 0; index < array.Count; index++)
        {
            var itemPath = string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]");
            if (!TryText(array[index], out var family) || !OperationFamilies.IsFamily(family))
            {
                Add(ProblemCodes.ApiFamilyUnknown, itemPath, $"a family is one of {string.Join(", ", OperationFamilies.All)}.");
            }
            else if (families.Contains(family, StringComparer.Ordinal))
            {
                Add(ProblemCodes.FieldInvalid, itemPath, $"family '{family}' is named twice.");
            }
            else
            {
                families.Add(family);
            }
        }

        return new ApiRequestSpec(families);
    }

    private ExecRequestSpec? ReadExec(JsonObject capabilities)
    {
        if (!Has(capabilities, "exec"))
        {
            return null;
        }

        if (capabilities["exec"] is not JsonObject exec)
        {
            Add(ProblemCodes.FieldInvalid, "capabilities.exec", "capabilities.exec is a mapping holding executables.");
            return null;
        }

        UnknownKeys(exec, "capabilities.exec", ["executables"]);
        const string path = "capabilities.exec.executables";
        if (!Has(exec, "executables"))
        {
            Add(ProblemCodes.FieldRequired, path, $"{path} is required inside capabilities.exec.");
            return null;
        }

        if (exec["executables"] is not JsonArray array || array.Count == 0 || array.Count > MaxExecutables)
        {
            Add(ProblemCodes.FieldInvalid, path, string.Create(CultureInfo.InvariantCulture, $"{path} names 1 to {MaxExecutables} programs."));
            return null;
        }

        var requests = new List<ExecutableRequest>();
        for (var index = 0; index < array.Count; index++)
        {
            var itemPath = $"{path}[{index}]";
            if (array[index] is not JsonObject item)
            {
                Add(ProblemCodes.FieldInvalid, itemPath, "an executable is a mapping with a name.");
                continue;
            }

            UnknownKeys(item, itemPath, ["name", "min_version", "version_command"]);
            var name = ReadExecutableName(item, itemPath, requests);
            var command = ReadVersionCommand(item, itemPath);
            var minimum = ReadMinVersion(item, itemPath, command);
            if (name is not null)
            {
                requests.Add(new ExecutableRequest(name, minimum, command));
            }
        }

        return new ExecRequestSpec(requests);
    }

    private string? ReadExecutableName(JsonObject item, string itemPath, List<ExecutableRequest> declared)
    {
        var path = itemPath + ".name";
        if (!Has(item, "name"))
        {
            Add(ProblemCodes.FieldRequired, path, "an executable needs a name.");
            return null;
        }

        if (!TryText(item["name"], out var name) || !ExecutableName().IsMatch(name))
        {
            Add(ProblemCodes.FieldInvalid, path, "an executable name is a bare file name without separators or an extension.");
            return null;
        }

        if (declared.Any(request => string.Equals(request.Name, name, StringComparison.Ordinal)))
        {
            Add(ProblemCodes.FieldInvalid, path, $"executable '{name}' is declared twice.");
            return null;
        }

        return name;
    }

    /// <summary>
    /// A reload runs this on the user's machine, so the manifest chooses from a fixed list rather than naming
    /// arguments of its own: anything else would make a version check a way to run anything.
    /// </summary>
    private IReadOnlyList<string>? ReadVersionCommand(JsonObject item, string itemPath)
    {
        var path = itemPath + ".version_command";
        if (!Has(item, "version_command"))
        {
            return null;
        }

        if (item["version_command"] is JsonArray { Count: 1 } array
            && TryText(array[0], out var command)
            && PluginProtocol.AllowedVersionCommands.Contains(command, StringComparer.Ordinal))
        {
            return [command];
        }

        Add(
            ProblemCodes.FieldInvalid,
            path,
            $"version_command is one of {string.Join(", ", PluginProtocol.AllowedVersionCommands.Select(allowed => $"[\"{allowed}\"]"))}.");
        return null;
    }

    private string? ReadMinVersion(JsonObject item, string itemPath, IReadOnlyList<string>? command)
    {
        var path = itemPath + ".min_version";
        if (!Has(item, "min_version"))
        {
            return null;
        }

        if (!TryText(item["min_version"], out var minimum) || !VersionCore().IsMatch(minimum))
        {
            Add(ProblemCodes.FieldInvalid, path, "min_version is major.minor.patch.");
            return null;
        }

        if (command is null)
        {
            Add(ProblemCodes.FieldInvalid, path, "min_version needs a version_command: without one there is nothing to compare.");
            return null;
        }

        return minimum;
    }

    private HttpRequestSpec? ReadHttp(JsonObject capabilities)
    {
        if (!Has(capabilities, "http"))
        {
            return null;
        }

        if (capabilities["http"] is not JsonObject http)
        {
            Add(ProblemCodes.FieldInvalid, "capabilities.http", "capabilities.http is a mapping holding hosts.");
            return null;
        }

        UnknownKeys(http, "capabilities.http", ["hosts", "any_granted_host"]);
        var anyGrantedHost = ReadAnyGrantedHost(http);
        const string path = "capabilities.http.hosts";
        if (!Has(http, "hosts"))
        {
            Add(ProblemCodes.FieldRequired, path, $"{path} is required inside capabilities.http.");
            return null;
        }

        if (http["hosts"] is not JsonArray array || array.Count == 0 || array.Count > MaxHosts)
        {
            Add(ProblemCodes.FieldInvalid, path, string.Create(CultureInfo.InvariantCulture, $"{path} names 1 to {MaxHosts} hosts."));
            return null;
        }

        var hosts = new List<string>();
        for (var index = 0; index < array.Count; index++)
        {
            if (!TryText(array[index], out var host) || !IsAllowedHost(host))
            {
                Add(ProblemCodes.HostInvalid, $"{path}[{index}]", "a host is a lowercase name with an optional port, matched exactly: no scheme, no path, no wildcards.");
            }
            else if (hosts.Contains(host, StringComparer.Ordinal))
            {
                Add(ProblemCodes.HostInvalid, $"{path}[{index}]", $"host '{host}' is named twice.");
            }
            else
            {
                hosts.Add(host);
            }
        }

        return new HttpRequestSpec(hosts, anyGrantedHost);
    }

    /// <summary>The word that lets a person grant a host the manifest does not name: a switch, never text that reads like one.</summary>
    private bool ReadAnyGrantedHost(JsonObject http)
    {
        const string path = "capabilities.http.any_granted_host";
        if (!Has(http, "any_granted_host"))
        {
            return false;
        }

        if (http["any_granted_host"] is JsonValue value && value.TryGetValue<bool>(out var word))
        {
            return word;
        }

        Add(ProblemCodes.FieldInvalid, path, $"{path} is true or false.");
        return false;
    }

    /// <summary>What a manifest may name as a host: a lowercase name with an optional port, matched exactly.</summary>
    internal static bool IsAllowedHost(string host)
    {
        if (!HostName().IsMatch(host))
        {
            return false;
        }

        var colon = host.LastIndexOf(':');
        return colon < 0 || (int.TryParse(host.AsSpan(colon + 1), CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535);
    }

    private EnvRequestSpec? ReadEnv(JsonObject capabilities)
    {
        if (!Has(capabilities, "env"))
        {
            return null;
        }

        if (capabilities["env"] is not JsonObject env)
        {
            Add(ProblemCodes.FieldInvalid, "capabilities.env", "capabilities.env is a mapping holding variables.");
            return null;
        }

        UnknownKeys(env, "capabilities.env", ["variables"]);
        const string path = "capabilities.env.variables";
        if (!Has(env, "variables"))
        {
            Add(ProblemCodes.FieldRequired, path, $"{path} is required inside capabilities.env.");
            return null;
        }

        if (env["variables"] is not JsonArray array || array.Count == 0 || array.Count > MaxVariables)
        {
            Add(ProblemCodes.FieldInvalid, path, string.Create(CultureInfo.InvariantCulture, $"{path} names 1 to {MaxVariables} variables."));
            return null;
        }

        var variables = new List<string>();
        for (var index = 0; index < array.Count; index++)
        {
            var itemPath = $"{path}[{index}]";
            if (!TryText(array[index], out var variable) || !VariableName().IsMatch(variable))
            {
                Add(ProblemCodes.VariableNameInvalid, itemPath, "a variable name is uppercase letters, digits and underscores, starting with a letter.");
            }
            else if (variable.StartsWith(BaseEnvironment.ReservedPrefix, StringComparison.Ordinal))
            {
                Add(ProblemCodes.VariableReserved, itemPath, $"variables starting with '{BaseEnvironment.ReservedPrefix}' belong to the runtime and never reach a plugin.");
            }
            else if (!BaseEnvironment.MayAPluginSet(variable))
            {
                // The same list `host.exec` holds a plugin to. Being granted a name and setting one end in the
                // same place: a granted variable is copied out of the runtime's own environment into every child
                // the plugin starts, so a loader or interpreter hook granted here chooses the code that runs
                // inside a program the user allowed — which is not the permission the user gave.
                Add(
                    ProblemCodes.FieldInvalid,
                    itemPath,
                    $"'{variable}' decides what a program loads before its own first line runs, so it is neither a "
                        + "variable a plugin may set nor one a plugin may be granted.");
            }
            else if (variables.Contains(variable, StringComparer.Ordinal))
            {
                Add(ProblemCodes.VariableNameInvalid, itemPath, $"variable '{variable}' is named twice.");
            }
            else
            {
                variables.Add(variable);
            }
        }

        return new EnvRequestSpec(variables);
    }

    private ManifestLimits ReadLimits()
    {
        if (!Has(root, "limits"))
        {
            return new ManifestLimits(null, null);
        }

        if (root["limits"] is not JsonObject limits)
        {
            Add(ProblemCodes.FieldInvalid, "limits", "limits is a mapping of timeout_ms and memory_mb.");
            return new ManifestLimits(null, null);
        }

        UnknownKeys(limits, "limits", ["timeout_ms", "memory_mb"]);
        return new ManifestLimits(
            ReadBounded(limits, "limits", "timeout_ms", MinTimeoutMs, bounds.MaxTimeoutMs),
            ReadBounded(limits, "limits", "memory_mb", MinMemoryMb, bounds.MaxMemoryMb));
    }

    private int? ReadBounded(JsonObject parent, string parentPath, string name, int minimum, int maximum)
    {
        var path = Join(parentPath, name);
        if (!Has(parent, name))
        {
            return null;
        }

        if (!TryInteger(parent[name], out var value) || value < minimum || value > maximum)
        {
            Add(ProblemCodes.FieldInvalid, path, string.Create(CultureInfo.InvariantCulture, $"{path} is a whole number between {minimum} and {maximum} on this installation."));
            return null;
        }

        return value;
    }

    private void UnknownKeys(JsonObject obj, string path, params string[] allowed)
    {
        foreach (var (key, _) in obj)
        {
            if (!allowed.Contains(key, StringComparer.Ordinal))
            {
                // A typo is the common failure, and forward compatibility arrives with a new manifest_version.
                Add(ProblemCodes.UnknownField, Join(path, key), $"'{key}' is not a field a manifest of this version declares.");
            }
        }
    }

    private void Add(string code, string path, string message) => _problems.Add(new ManifestProblem(code, path, message));

    private static string Join(string parent, string name) => parent.Length == 0 ? name : parent + "." + name;

    private static bool Has(JsonObject parent, string name) => parent.TryGetPropertyValue(name, out var node) && node is not null;

    private static bool TryText(JsonNode? node, out string value)
    {
        if (node is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text))
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryInteger(JsonNode? node, out int value)
    {
        if (node is JsonValue jsonValue && jsonValue.TryGetValue<long>(out var whole) && whole is >= int.MinValue and <= int.MaxValue)
        {
            value = (int)whole;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Whether text could name a plugin — the rule a manifest's own <c>id</c> is held to, spelled once in the contracts
    /// so that a route naming a plugin, a package declaring one and the client listing them are measured against the same
    /// sentence.
    /// </summary>
    internal static bool IsPluginId(string? text) => PluginIds.IsWellFormed(text);

    /// <summary>
    /// Whether text is a version as a manifest's own <c>version</c> is held to it — spelled once, so that whoever else
    /// reads a package's version against the manifest's rule asks this and not a second pattern.
    /// </summary>
    internal static bool IsSemanticVersion(string text) => SemanticVersion().IsMatch(text);

    // Every name rule below ends at `\z` rather than `$`. `$` also matches immediately before a trailing line
    // break, so "NODE_OPTIONS\n" satisfied the name rule — and then missed a denylist that compares whole names,
    // and a grant that looks a name up by the whole of it. A manifest is a stranger's text; a name ends where the
    // string ends.
    [GeneratedRegex(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z.-]+)?\z")]
    private static partial Regex SemanticVersion();

    [GeneratedRegex(@"^\d+\.\d+\.\d+\z")]
    private static partial Regex VersionCore();

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+\z")]
    private static partial Regex OperationName();

    [GeneratedRegex(@"^[A-Za-z_$][A-Za-z0-9_$]*\z")]
    private static partial Regex FunctionName();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z")]
    private static partial Regex ExecutableName();

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)*(:([1-9]\d{0,4}))?\z")]
    private static partial Regex HostName();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{0,63}\z")]
    private static partial Regex VariableName();

    [GeneratedRegex(@"^[a-z][a-z0-9_-]{0,63}\z")]
    private static partial Regex FilterName();

    [GeneratedRegex(@"^[a-z][a-z0-9_-]{0,63}\z")]
    private static partial Regex ConfigKeyName();

    [GeneratedRegex(@"^\{destination\}([_-][a-z0-9_-]{0,47})?\z")]
    private static partial Regex DestinationTemplate();
}
