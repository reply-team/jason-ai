using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Operations;
using Jason.Runtime.Plugins.Manifest;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// The settings a manifest declares under <c>config</c>: the keys <c>host.config</c> reads, what a page calls them, which
/// are secret and which the plugin cannot work without, the variable that stands in for one, the key read instead for a
/// destination a notification channel's binding names, and the texts one accepts. Each rule has a code of its own, and a
/// manifest without the section loads exactly as it did before there was one.
/// </summary>
public sealed class ManifestConfigTests : IDisposable
{
    private static readonly ManifestBounds Bounds = new(3_600_000, 512);

    /// <summary>A notification plugin that requests two variables, for a setting to name one of.</summary>
    private const string NotificationHead = """
        manifest_version: 1
        id: fake
        version: 1.0.0
        kind: notification
        contracts:
          protocol: [1]
          operations: [1]
        capabilities:
          env:
            variables: [FAKE_WEBHOOK_ID, FAKE_WEBHOOK_TOKEN]

        """;

    /// <summary>A binding that names a destination the way Discord's, Teams' and Resend's do.</summary>
    private const string DestinationBinding = """
        binding:
          type: object
          properties:
            destination:
              type: string
              pattern: "^[a-z][a-z0-9_-]{0,39}$"
          additionalProperties: false

        """;

    /// <summary>Discord's two settings as it will ship them: an id and a secret token, each read for a destination under a key of its own.</summary>
    private const string TwoTemplates = """
        config:
          - key: webhook_id
            label: Webhook id
            required: true
            variable: FAKE_WEBHOOK_ID
            destination_key: "{destination}_webhook_id"
            help: The number in the webhook's address after /webhooks/.
          - key: token
            label: Webhook token
            secret: true
            required: true
            variable: FAKE_WEBHOOK_TOKEN
            destination_key: "{destination}_token"

        """;

    /// <summary>Teams' one setting: a destination's name is the whole key read for it.</summary>
    private const string BareTemplate = """
        config:
          - key: url
            label: Flow address
            secret: true
            required: true
            destination_key: "{destination}"

        """;

    private readonly TempTree _tree = new();

    [Fact]
    public void A_manifest_without_the_section_loads_as_it_did_before_there_was_one()
    {
        var result = Read(TestPlugins.Manifest("fake"));

        Assert.True(result.IsValid, Problems(result));
        Assert.Null(result.Manifest!.Config);
    }

    [Fact]
    public void An_empty_section_declares_that_the_plugin_reads_no_setting()
    {
        var result = Read(TestPlugins.Manifest("fake", extra: "config: []\n"));

        Assert.True(result.IsValid, Problems(result));
        Assert.Empty(result.Manifest!.Config!);
    }

    [Fact]
    public void Every_field_of_a_setting_is_read_and_the_settings_keep_the_manifest_s_order()
    {
        var result = Read(Provider("""
            config:
              - key: token
                label: API token
                secret: true
                required: true
                variable: FAKE_TOKEN
                help: Settings, then API, then a new token.
              - key: create_contacts
                label: Create missing contacts
                values: ["true", "false"]

            """));

        Assert.True(result.IsValid, Problems(result));
        var config = result.Manifest!.Config!;
        Assert.Equal(["token", "create_contacts"], config.Select(entry => entry.Key));
        var token = config[0];
        Assert.Equal(
            ("API token", "Settings, then API, then a new token.", true, true, "FAKE_TOKEN", (string?)null, (IReadOnlyList<string>?)null),
            (token.Label, token.Help, token.Secret, token.Required, token.Variable, token.DestinationKey, token.Values));
        var create = config[1];
        Assert.Equal(
            ("Create missing contacts", (string?)null, false, false, (string?)null, (string?)null),
            (create.Label, create.Help, create.Secret, create.Required, create.Variable, create.DestinationKey));
        Assert.Equal(["true", "false"], create.Values);
    }

    /// <summary>Where a section or a setting is malformed, one problem names the place, as every list of a manifest does.</summary>
    public static TheoryData<string, string> Malformed => new()
    {
        { "config: {key: url, label: Address}", "config" },
        { "config: url", "config" },
        { "config: [" + string.Join(", ", Enumerable.Range(0, 65).Select(index => $"{{key: k{index}, label: Setting}}")) + "]", "config" },
        { "config: [url]", "config[0]" },
        { "config: [{key: url, label: Address}, 7]", "config[1]" },
        { "config: [{label: Address}]", "config[0].key" },
        { "config: [{key: Url, label: Address}]", "config[0].key" },
        { "config: [{key: 1url, label: Address}]", "config[0].key" },
        { "config: [{key: the__url, label: Address}]", "config[0].key" },
        { "config: [{key: 5, label: Address}]", "config[0].key" },
        { "config: [{key: " + new string('u', 65) + ", label: Address}]", "config[0].key" },
        { "config: [{key: url}]", "config[0].label" },
        { "config: [{key: url, label: \"\"}]", "config[0].label" },
        { "config: [{key: url, label: " + new string('A', 65) + "}]", "config[0].label" },
        { "config: [{key: url, label: \"Add\\tress\"}]", "config[0].label" },
        { "config: [{key: url, label: Address, help: \"\"}]", "config[0].help" },
        { "config: [{key: url, label: Address, help: " + new string('h', 401) + "}]", "config[0].help" },
        { "config: [{key: url, label: Address, help: \"One line\\nand another\"}]", "config[0].help" },
        { "config: [{key: url, label: Address, secret: \"true\"}]", "config[0].secret" },
        { "config: [{key: url, label: Address, required: 1}]", "config[0].required" },
        { "config: [{key: url, label: Address, variable: 5}]", "config[0].variable" },
        { "config: [{key: url, label: Address, destination_key: 5}]", "config[0].destination_key" },
        { "config: [{key: mode, label: Mode, values: fast}]", "config[0].values" },
        { "config: [{key: mode, label: Mode, values: [fast]}]", "config[0].values" },
        { "config: [{key: mode, label: Mode, values: [" + string.Join(", ", Enumerable.Range(0, 17).Select(index => $"v{index}")) + "]}]", "config[0].values" },
        { "config: [{key: mode, label: Mode, values: [fast, fast]}]", "config[0].values[1]" },
        { "config: [{key: mode, label: Mode, values: [fast, \"\"]}]", "config[0].values[1]" },
        { "config: [{key: mode, label: Mode, values: [fast, 5]}]", "config[0].values[1]" },
        { "config: [{key: mode, label: Mode, values: [\"true\", false]}]", "config[0].values[1]" },
        { "config: [{key: mode, label: Mode, values: [fast, " + new string('s', 65) + "]}]", "config[0].values[1]" },
        { "config: [{key: mode, label: Mode, values: [fast, \"sl\\tow\"]}]", "config[0].values[1]" },
        { "config: [{key: user, label: User, secret: true, values: [ann, bob]}]", "config[0].values" },
        { "config: [{key: mode, label: Mode, variable: FAKE_TOKEN, values: [fast, slow]}]", "config[0].values" },
        { "config: [{key: url, label: \"Add\\u202Eress\"}]", "config[0].label" },
        { "config: [{key: url, label: \"Add\\u200Bress\"}]", "config[0].label" },
        { "config: [{key: url, label: Address, help: \"Read \\u2066this\\u2069 first\"}]", "config[0].help" },
        { "config: [{key: mode, label: Mode, values: [fast, \"sl\\u2067ow\"]}]", "config[0].values[1]" },
    };

    /// <summary>
    /// The joiners some scripts write a word with are no format trick: a label, a help and a text may hold them, where any
    /// other format character, which could turn or hide what a page shows beside it, is refused.
    /// </summary>
    [Fact]
    public void A_joiner_a_script_writes_a_word_with_is_text_a_setting_may_hold()
    {
        var result = Read(Provider("config: [{key: mode, label: \"Mo\\u200Dde\", help: \"Ha\\u200Cnd\", values: [\"fa\\u200Dst\", slow]}]\n"));

        Assert.True(result.IsValid, Problems(result));
        var entry = Assert.Single(result.Manifest!.Config!);
        Assert.Equal(("Mo‍de", "Ha‌nd", "fa‍st"), (entry.Label, entry.Help, entry.Values![0]));
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void A_malformed_section_or_setting_is_config_invalid_at_its_place(string config, string path)
    {
        var problem = Assert.Single(Read(Provider(config + "\n")).Problems);

        Assert.Equal((ProblemCodes.ConfigInvalid, path), (problem.Code, problem.Path));
    }

    [Fact]
    public void A_field_no_setting_declares_is_unknown_as_anywhere_in_a_manifest()
    {
        var problem = Assert.Single(Read(Provider("config: [{key: url, label: Address, default: none}]\n")).Problems);

        Assert.Equal((ProblemCodes.UnknownField, "config[0].default"), (problem.Code, problem.Path));
    }

    [Fact]
    public void Two_settings_of_one_key_are_config_key_duplicate()
    {
        var problem = Assert.Single(Read(Provider("config: [{key: url, label: Address}, {key: url, label: Another address}]\n")).Problems);

        Assert.Equal((ProblemCodes.ConfigKeyDuplicate, "config[1].key"), (problem.Code, problem.Path));
    }

    [Theory]
    [InlineData("config: [{key: token, label: Token}]")]
    [InlineData("config: [{key: api_key, label: Key, secret: false}]")]
    [InlineData("config: [{key: x-api-key, label: Key}]")]
    [InlineData("config: [{key: bot_password, label: Password}]")]
    public void A_setting_whose_key_reads_like_a_credential_is_declared_secret(string config)
    {
        var problem = Assert.Single(Read(Provider(config + "\n")).Problems);

        Assert.Equal((ProblemCodes.ConfigSecretUndeclared, "config[0].secret"), (problem.Code, problem.Path));
    }

    [Fact]
    public void A_setting_whose_template_reads_like_a_credential_is_declared_secret_too()
    {
        var problem = Assert.Single(Read(Notifier("config: [{key: webhook, label: Webhook, destination_key: \"{destination}_token\"}]\n")).Problems);

        Assert.Equal((ProblemCodes.ConfigSecretUndeclared, "config[0].secret"), (problem.Code, problem.Path));
    }

    [Fact]
    public void A_setting_that_reads_like_nothing_secret_may_be_declared_secret_or_not()
    {
        var result = Read(Provider("config: [{key: user, label: User key, secret: true}, {key: url, label: Address}]\n"));

        Assert.True(result.IsValid, Problems(result));
        Assert.Equal([true, false], result.Manifest!.Config!.Select(entry => entry.Secret));
    }

    [Theory]
    [InlineData("config: [{key: url, label: Address, variable: FAKE_URL}]", "config[0].variable")]
    [InlineData("config: [{key: url, label: Address, variable: FAKE_TOKEN}, {key: uri, label: Another address, variable: FAKE_TOKEN}]", "config[1].variable")]
    public void A_variable_the_manifest_does_not_request_or_names_twice_is_config_variable_undeclared(string config, string path)
    {
        var problem = Assert.Single(Read(Provider(config + "\n")).Problems);

        Assert.Equal((ProblemCodes.ConfigVariableUndeclared, path), (problem.Code, problem.Path));
    }

    [Fact]
    public void A_variable_in_a_manifest_that_requests_none_is_config_variable_undeclared()
    {
        var problem = Assert.Single(Read(TestPlugins.Manifest("fake", extra: "config: [{key: url, label: Address, variable: FAKE_URL}]\n")).Problems);

        Assert.Equal((ProblemCodes.ConfigVariableUndeclared, "config[0].variable"), (problem.Code, problem.Path));
    }

    [Fact]
    public void A_notification_plugin_declares_the_key_it_reads_for_a_named_destination()
    {
        var result = Read(Notifier(TwoTemplates));

        Assert.True(result.IsValid, Problems(result));
        Assert.Equal(["{destination}_webhook_id", "{destination}_token"], result.Manifest!.Config!.Select(entry => entry.DestinationKey));
    }

    /// <summary>
    /// A template no destination can be read through: outside its grammar, on a plugin no binding names a destination for,
    /// against a binding with no destination of text with a pattern, or where a key could be read for two settings.
    /// </summary>
    public static TheoryData<string, string> BadTemplates => new()
    {
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"{destination}token\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"{dest}_token\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"token_{destination}\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"{destination}_Token\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"{destination}_" + new string('t', 48) + "\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: id, label: Id, destination_key: \"{destination}_id\"}, {key: webhook_id, label: Webhook id, destination_key: \"{destination}_webhook_id\"}]\n"), "config[1].destination_key" },
        { Notifier("config: [{key: webhook_id, label: Webhook id, destination_key: \"{destination}_webhook_id\"}, {key: id, label: Id, destination_key: \"{destination}_id\"}]\n"), "config[1].destination_key" },
        { Notifier("config: [{key: to, label: To, destination_key: \"{destination}_to\"}, {key: cc, label: Cc, destination_key: \"{destination}_to\"}]\n"), "config[1].destination_key" },
        { Notifier("config: [{key: url, label: Url, destination_key: \"{destination}\"}, {key: to, label: To, destination_key: \"{destination}_to\"}]\n"), "config[1].destination_key" },
        { Notifier("config: [{key: to, label: To, destination_key: \"{destination}_to\"}, {key: url, label: Url, destination_key: \"{destination}\"}]\n"), "config[1].destination_key" },
        { Notifier("config: [{key: url, label: Url, destination_key: \"{destination}\"}]\n", binding: string.Empty), "config[0].destination_key" },
        { Notifier("config: [{key: url, label: Url, destination_key: \"{destination}\"}]\n", binding: "binding:\n  type: object\n  properties:\n    destination:\n      type: string\n"), "config[0].destination_key" },
        { Notifier("config: [{key: url, label: Url, destination_key: \"{destination}\"}]\n", binding: "binding:\n  type: object\n  properties:\n    channel:\n      type: string\n      pattern: \"^[a-z]+$\"\n"), "config[0].destination_key" },
        { Provider("config: [{key: url, label: Url, destination_key: \"{destination}\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"{destination}__token\"}]\n"), "config[0].destination_key" },
        { Notifier("config: [{key: token, label: Token, secret: true, destination_key: \"{destination}_-__token\"}]\n"), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ConstrainedAtTheRoot("allOf:\n    - properties:\n        destination:\n          pattern: \"^[a-z]{1,20}$\"\n")), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ConstrainedAtTheRoot("anyOf:\n    - properties:\n        destination:\n          maxLength: 20\n")), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ConstrainedAtTheRoot("not:\n    properties:\n      destination:\n        const: sales\n")), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ConstrainedAtTheRoot(RootReference)), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ConstrainedAtTheRoot("enum:\n    - destination: sales\n")), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ConstrainedAtTheRoot("const:\n    destination: sales\n")), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ReferenceInTheProperty), "config[0].destination_key" },
        { Notifier(BareTemplate, binding: ReferenceInTheProperty.Replace("      $ref:", "      allOf:\n        - $ref:", StringComparison.Ordinal)), "config[0].destination_key" },
    };

    /// <summary>A root that names its whole shape by a reference to a definition beside it.</summary>
    private const string RootReference = "$defs:\n    named:\n      type: object\n  $ref: \"#/$defs/named\"\n";

    /// <summary>
    /// A destination property that holds a reference to a definition at the binding's root, which the property alone,
    /// read as a schema of its own, cannot resolve.
    /// </summary>
    private const string ReferenceInTheProperty = """
        binding:
          type: object
          $defs:
            short:
              maxLength: 20
          properties:
            destination:
              type: string
              pattern: "^[a-z][a-z0-9_-]{0,39}$"
              $ref: "#/$defs/short"

        """;

    /// <summary>
    /// The bindings a template is refused against are bindings in their own right: each loads in the same plugin with no
    /// template, so the refusal is the template's.
    /// </summary>
    [Theory]
    [MemberData(nameof(ConstrainingBindings))]
    public void A_binding_that_holds_its_destination_elsewhere_loads_where_no_template_reads_it(string binding)
    {
        var result = Read(Notifier("config: [{key: url, label: Url, secret: true}]\n", binding));

        Assert.True(result.IsValid, Problems(result));
    }

    public static TheoryData<string> ConstrainingBindings => new()
    {
        ConstrainedAtTheRoot("allOf:\n    - properties:\n        destination:\n          pattern: \"^[a-z]{1,20}$\"\n"),
        ConstrainedAtTheRoot("not:\n    properties:\n      destination:\n        const: sales\n"),
        ConstrainedAtTheRoot(RootReference),
        ReferenceInTheProperty,
    };

    /// <summary>The binding Discord's, Teams' and Resend's have, held to a looser pattern, with <paramref name="more"/> at its root.</summary>
    private static string ConstrainedAtTheRoot(string more) =>
        "binding:\n  type: object\n  properties:\n    destination:\n      type: string\n      pattern: \"^.+$\"\n  " + more;

    [Theory]
    [MemberData(nameof(BadTemplates))]
    public void A_template_no_destination_can_be_read_through_is_config_destination_invalid(string manifest, string path)
    {
        var problem = Assert.Single(Read(manifest).Problems);

        Assert.Equal((ProblemCodes.ConfigDestinationInvalid, path), (problem.Code, problem.Path));
    }

    [Theory]
    [InlineData("webhook_id", "webhook_id", null)]
    [InlineData("token", "token", null)]
    [InlineData("TOKEN", "token", null)]
    [InlineData("sales_token", "token", "sales")]
    [InlineData("sales_webhook_id", "webhook_id", "sales")]
    [InlineData("sales_TOKEN", "token", "sales")]
    [InlineData("eu-west_2_token", "token", "eu-west_2")]
    public void A_key_resolves_to_the_setting_it_is_read_for(string key, string entry, string? destination)
    {
        var resolution = ConfigKeys.Resolve(Valid(Notifier(TwoTemplates)), key, PatternTiming.Default);

        var resolved = resolution.Key;
        Assert.NotNull(resolved);
        Assert.False(resolution.Unmeasured);
        Assert.Equal((entry, destination, destination is not null), (resolved.Entry.Key, resolved.Destination, resolved.ThroughTemplate));
    }

    [Theory]
    [InlineData("other")]
    [InlineData("_token")]
    [InlineData("Sales_token")]
    [InlineData("1sales_token")]
    [InlineData("sales token")]
    [InlineData("")]
    [InlineData("sales__eu_token")]
    [InlineData("sales__token")]
    public void A_key_no_setting_is_read_by_resolves_to_nothing(string key)
    {
        var resolution = ConfigKeys.Resolve(Valid(Notifier(TwoTemplates)), key, PatternTiming.Default);

        Assert.Equal(((ResolvedConfigKey?)null, false), (resolution.Key, resolution.Unmeasured));
    }

    /// <summary>
    /// A key no variable of the environment could spell, or no settings file could hold, is read for no setting, whatever
    /// the binding admits: <c>__</c> is the environment's separator and <c>:</c> the configuration's.
    /// </summary>
    [Fact]
    public void A_key_holding_a_separator_resolves_to_nothing_whatever_the_binding_admits()
    {
        var manifest = Valid(Notifier(TwoTemplates, binding: "binding:\n  type: object\n  properties:\n    destination:\n      type: string\n      pattern: \"^[a-z_:]{1,40}$\"\n"));

        Assert.NotNull(ConfigKeys.Resolve(manifest, "sales_eu_token", PatternTiming.Default).Key);
        Assert.Null(ConfigKeys.Resolve(manifest, "sales:eu_token", PatternTiming.Default).Key);
        Assert.Null(ConfigKeys.Resolve(manifest, "sales__eu_token", PatternTiming.Default).Key);
        Assert.Null(ConfigKeys.Resolve(manifest, "sales__token", PatternTiming.Default).Key);
    }

    /// <summary>
    /// A destination whose match never finishes is a question the call could not answer, never a refusal of the key: the
    /// caller is told so, and can answer that the check timed out rather than that the key is undeclared. A setting's own
    /// key needs no match, and a destination the binding refuses is refused as before.
    /// </summary>
    [Fact]
    public void A_destination_whose_match_never_finishes_is_unmeasured_and_never_undeclared()
    {
        var manifest = Valid(Notifier(TwoTemplates));

        var unmeasured = ConfigKeys.Resolve(manifest, "sales_token", TimingOut.Always());
        var own = ConfigKeys.Resolve(manifest, "token", TimingOut.Always());
        var refused = ConfigKeys.Resolve(manifest, "Sales_token", PatternTiming.Default);

        Assert.Equal(((ResolvedConfigKey?)null, true), (unmeasured.Key, unmeasured.Unmeasured));
        Assert.Equal(("token", false), (own.Key!.Entry.Key, own.Unmeasured));
        Assert.Equal(((ResolvedConfigKey?)null, false), (refused.Key, refused.Unmeasured));
    }

    [Fact]
    public void A_destination_the_binding_would_refuse_for_its_length_resolves_to_nothing()
    {
        var manifest = Valid(Notifier(TwoTemplates));

        Assert.NotNull(ConfigKeys.Resolve(manifest, new string('a', 40) + "_token", PatternTiming.Default).Key);
        Assert.Null(ConfigKeys.Resolve(manifest, new string('a', 41) + "_token", PatternTiming.Default).Key);
    }

    /// <summary>Step one before step two: a destination named <c>url</c> reads the key <c>url</c>, which is the account's own.</summary>
    [Fact]
    public void A_setting_s_own_key_wins_over_a_bare_template()
    {
        var manifest = Valid(Notifier(BareTemplate));

        var own = ConfigKeys.Resolve(manifest, "url", PatternTiming.Default).Key;
        var named = ConfigKeys.Resolve(manifest, "sales", PatternTiming.Default).Key;

        Assert.Equal(("url", (string?)null), (own!.Entry.Key, own.Destination));
        Assert.Equal(("url", "sales"), (named!.Entry.Key, named.Destination));
        Assert.Null(ConfigKeys.Resolve(manifest, "Sales Team", PatternTiming.Default).Key);
    }

    [Fact]
    public void A_manifest_without_the_section_declares_no_key()
    {
        Assert.Null(ConfigKeys.Resolve(Valid(TestPlugins.Manifest("fake")), "token", PatternTiming.Default).Key);
        Assert.Null(ConfigKeys.Resolve(Valid(TestPlugins.Manifest("fake", extra: "config: []\n")), "token", PatternTiming.Default).Key);
    }

    /// <summary>A destination is held to the binding's own pattern, under the timing the caller gives, and no pattern is composed for a key.</summary>
    [Fact]
    public void A_destination_is_matched_under_the_timing_it_is_given()
    {
        var timing = new CountingTiming();

        Assert.NotNull(ConfigKeys.Resolve(Valid(Notifier(TwoTemplates)), "sales_token", timing).Key);
        Assert.True(timing.Matches > 0, "the destination was never matched under the timing given");
    }

    /// <summary>
    /// A required setting is missing by the key the plugin will read: its own, which its variable gives too where the channel
    /// names no destination, and its template with the destination in place where one is named, which nothing stands in for.
    /// A key is matched without regard to case, whatever the dictionary's own comparer.
    /// </summary>
    [Fact]
    public void A_required_setting_is_missing_by_the_key_the_plugin_will_read()
    {
        var declared = Valid(Notifier(TwoTemplates)).Config;
        var config = new Dictionary<string, string>(StringComparer.Ordinal) { ["WEBHOOK_ID"] = "123", ["sales_token"] = "t", ["token"] = string.Empty };

        Assert.Equal(["token"], ConfigKeys.Missing(declared, config, [], destination: null));
        Assert.Empty(ConfigKeys.Missing(declared, config, ["FAKE_WEBHOOK_TOKEN"], destination: null)!);
        Assert.Equal(["sales_webhook_id"], ConfigKeys.Missing(declared, config, ["FAKE_WEBHOOK_ID", "FAKE_WEBHOOK_TOKEN"], "sales"));
        Assert.Null(ConfigKeys.Missing(null, config, [], destination: null));
    }

    /// <summary>
    /// The destination a channel's binding names is read through the check a key is resolved by, so no key a person could
    /// not set is ever given as one to set: a destination the binding's own property refuses, one whose key would hold a
    /// separator, and a binding that names none read as no destination, and every setting is read by its own key.
    /// </summary>
    [Theory]
    [InlineData("sales", "sales")]
    [InlineData("eu-west_2", "eu-west_2")]
    [InlineData("Sales Team", null)]
    [InlineData("", null)]
    [InlineData("sales__eu", null)]
    [InlineData("sales_", null)]
    public void A_named_destination_is_read_through_the_check_a_key_is_resolved_by(string named, string? read)
    {
        var manifest = Valid(Notifier(TwoTemplates));

        Assert.Equal(read, ConfigKeys.NamedDestination(manifest, new JsonObject { ["destination"] = named }, PatternTiming.Default));
    }

    [Fact]
    public void A_binding_that_names_no_destination_as_text_reads_as_none()
    {
        var manifest = Valid(Notifier(TwoTemplates));

        Assert.Null(ConfigKeys.NamedDestination(manifest, binding: null, PatternTiming.Default));
        Assert.Null(ConfigKeys.NamedDestination(manifest, new JsonObject(), PatternTiming.Default));
        Assert.Null(ConfigKeys.NamedDestination(manifest, new JsonObject { ["destination"] = 5 }, PatternTiming.Default));
        Assert.Null(ConfigKeys.NamedDestination(manifest, new JsonObject { ["destination"] = "sales" }, TimingOut.Always()));
    }

    /// <summary>
    /// A destination named as text for which some setting's template makes a key that setting is not read by — one holding
    /// <c>__</c>, as <c>sales__eu</c> and <c>sales_</c> make of <c>{destination}_token</c> — is one no setting can be read
    /// for, and a channel named with it is never ready. Breaks if a destination the binding's pattern admits is taken on
    /// that alone, which names a channel whose every delivery fails and whose key no verb can set.
    /// </summary>
    [Theory]
    [InlineData("sales", false)]
    [InlineData("eu-west_2", false)]
    [InlineData("sales__eu", true)]
    [InlineData("sales_", true)]
    [InlineData("Sales Team", true)]
    public void A_destination_a_template_makes_an_unread_key_of_is_read_for_no_setting(string named, bool unread)
    {
        Assert.Equal(unread, ConfigKeys.ReadForNoSetting(Valid(Notifier(TwoTemplates)), new JsonObject { ["destination"] = named }, PatternTiming.Default));
    }

    /// <summary>
    /// Only a destination named as text, on a manifest with a template, whose match finished, is ever read for no setting: a
    /// binding that names none, a manifest that reads every setting by its own key, and a pattern that did not finish
    /// matching are not, since a match that never finished says nothing about the name.
    /// </summary>
    [Fact]
    public void A_binding_naming_no_destination_a_manifest_without_a_template_and_an_unmeasured_match_are_never_read_for_no_setting()
    {
        var manifest = Valid(Notifier(TwoTemplates));

        Assert.False(ConfigKeys.ReadForNoSetting(manifest, binding: null, PatternTiming.Default));
        Assert.False(ConfigKeys.ReadForNoSetting(manifest, new JsonObject(), PatternTiming.Default));
        Assert.False(ConfigKeys.ReadForNoSetting(manifest, new JsonObject { ["destination"] = 5 }, PatternTiming.Default));
        Assert.False(ConfigKeys.ReadForNoSetting(manifest, new JsonObject { ["destination"] = "sales" }, TimingOut.Always()));
        Assert.False(ConfigKeys.ReadForNoSetting(
            Valid(Notifier("config: [{key: token, label: Token, secret: true, required: true}]\n")),
            new JsonObject { ["destination"] = "sales__eu" },
            PatternTiming.Default));
    }

    /// <summary>A destination the check refuses gives no key shaped from it: what is missing is read by each setting's own key.</summary>
    [Fact]
    public void A_channel_named_with_a_destination_the_check_refuses_misses_its_settings_by_their_own_keys()
    {
        var manifest = Valid(Notifier(TwoTemplates));
        var destination = ConfigKeys.NamedDestination(manifest, new JsonObject { ["destination"] = "Sales Team" }, PatternTiming.Default);

        Assert.Equal(["webhook_id", "token"], ConfigKeys.Missing(manifest.Config, new Dictionary<string, string>(), [], destination));
    }

    [Fact]
    public void A_setting_that_is_not_required_is_never_missing()
    {
        var declared = Valid(Provider("config: [{key: region, label: Region}]\n")).Config;

        Assert.Empty(ConfigKeys.Missing(declared, new Dictionary<string, string>(), [], destination: null)!);
    }

    [Fact]
    public void The_keys_set_are_those_holding_text_sorted_without_regard_to_case()
    {
        var config = new Dictionary<string, string>(StringComparer.Ordinal) { ["gamma"] = "3", ["Beta"] = "2", ["alpha"] = "1", ["empty"] = string.Empty };

        Assert.Equal(["alpha", "Beta", "gamma"], ConfigKeys.Set(config));
    }

    [Fact]
    public void A_stand_in_variable_is_present_where_it_is_granted_and_holds_text()
    {
        var declared = Valid(Notifier(TwoTemplates)).Config;
        var environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["FAKE_WEBHOOK_ID"] = "123", ["FAKE_WEBHOOK_TOKEN"] = string.Empty };

        Assert.Equal(["FAKE_WEBHOOK_ID"], ConfigKeys.PresentVariables(declared, ["FAKE_WEBHOOK_ID", "FAKE_WEBHOOK_TOKEN"], environment));
        Assert.Empty(ConfigKeys.PresentVariables(declared, ["FAKE_WEBHOOK_TOKEN"], environment));
        Assert.Empty(ConfigKeys.PresentVariables(null, ["FAKE_WEBHOOK_ID"], environment));
    }

    /// <summary>
    /// A setting that lists the texts it accepts says which of them the key the plugin will read holds, in the manifest's
    /// own words: the text said is the manifest's string, never the settings' one, and a text that equals none of them
    /// exactly, whoever wrote it, is said as none.
    /// </summary>
    [Fact]
    public void A_setting_that_lists_its_texts_says_the_one_in_force_in_the_manifest_s_own_words()
    {
        var entry = Assert.Single(Valid(Provider("config: [{key: create_contacts, label: Create contacts, values: [\"true\", \"false\"]}]\n")).Config!);
        var stored = string.Concat("fal", "se");
        string? Said(string? text) => ConfigKeys.Chosen(entry, Settings(("Create_Contacts", text)), destination: null);

        Assert.NotSame(entry.Values![1], stored);
        Assert.Same(entry.Values[1], Said(stored));
        Assert.Same(entry.Values[0], Said("true"));
        Assert.Null(Said("FALSE"));
        Assert.Null(Said(" true"));
        Assert.Null(Said("sentinel-written-by-hand"));
        Assert.Null(Said(string.Empty));
        Assert.Null(Said(null));
    }

    [Fact]
    public void A_setting_that_lists_no_texts_says_no_value_whatever_its_key_holds()
    {
        var declared = Valid(Provider("config: [{key: token, label: Token, secret: true, variable: FAKE_TOKEN}, {key: region, label: Region}]\n")).Config!;
        var config = Settings(("token", "true"), ("region", "eu"));

        Assert.All(declared, entry => Assert.Null(ConfigKeys.Chosen(entry, config, destination: null)));
    }

    /// <summary>A channel named with a destination says the text of that destination's key, as its code reads it, and one named without says the account's.</summary>
    [Fact]
    public void A_setting_read_for_a_destination_says_the_text_of_the_destination_s_key()
    {
        var entry = Assert.Single(Valid(Notifier("""
            config:
              - key: mode
                label: Mode
                values: ["quiet", "loud"]
                destination_key: "{destination}_mode"

            """)).Config!);
        var config = Settings(("SALES_MODE", "loud"), ("mode", "quiet"), ("support_mode", "shouting"));

        Assert.Same(entry.Values![1], ConfigKeys.Chosen(entry, config, "sales"));
        Assert.Same(entry.Values[0], ConfigKeys.Chosen(entry, config, destination: null));
        Assert.Null(ConfigKeys.Chosen(entry, config, "support"));
        Assert.Null(ConfigKeys.Chosen(entry, config, "billing"));
    }

    /// <summary>Settings the way a load freezes them, keyed as a person wrote them; a null text leaves the key out.</summary>
    private static Dictionary<string, string> Settings(params (string Key, string? Text)[] pairs) =>
        pairs.Where(pair => pair.Text is not null).ToDictionary(pair => pair.Key, pair => pair.Text!, StringComparer.Ordinal);

    /// <summary>A provider that requests two variables, for a setting to name one of.</summary>
    private static string Provider(string config) =>
        TestPlugins.Manifest("fake", extra: "capabilities:\n  env:\n    variables: [FAKE_TOKEN, FAKE_OTHER]\n" + config);

    private static string Notifier(string config, string binding = DestinationBinding) => NotificationHead + binding + config;

    private PluginManifest Valid(string manifest)
    {
        var result = Read(manifest);
        Assert.True(result.IsValid, Problems(result));
        return result.Manifest!;
    }

    private ManifestReadResult Read(string manifest) =>
        ManifestReader.Read(manifest, "fake", NewPackage(manifest), Bounds, PatternTiming.Default);

    private static string Problems(ManifestReadResult result) =>
        string.Join("; ", result.Problems.Select(problem => $"{problem.Path}: {problem.Code}: {problem.Message}"));

    private string NewPackage(string manifest)
    {
        var root = _tree.NewDirectory("fake");
        File.WriteAllText(Path.Combine(root, "plugin.yaml"), manifest);
        File.WriteAllText(Path.Combine(root, "main.js"), "export function invoke() { return { result: {} }; }");
        return root;
    }

    public void Dispose() => _tree.Dispose();

    private sealed class CountingTiming : PatternTiming
    {
        public int Matches { get; private set; }

        public override bool IsMatch(Regex pattern, string value)
        {
            Matches++;
            return base.IsMatch(pattern, value);
        }
    }
}
