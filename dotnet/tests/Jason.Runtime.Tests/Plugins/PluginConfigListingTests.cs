using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// What <c>plugin.list</c> says of a plugin's settings: the ones its manifest declares, the keys that hold a value, the
/// variables that stand in, and the required keys it will read and nothing gives it, read against the binding a
/// notification channel is named with. Names only: a value given through the settings file or a variable of the
/// environment reaches no answer.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class PluginConfigListingTests
{
    private const string Id = "acme-settings";
    private const string TokenVariable = "ACME_SETTINGS_TOKEN";
    private const string ChannelId = "acme-channel";
    private const string NoCode = "export function invoke() { return { result: {} }; }";

    private static readonly string Provider = TestPlugins.Manifest(Id, extra: $$"""
        capabilities:
          env:
            variables: [{{TokenVariable}}]
        config:
          - key: token
            label: API token
            secret: true
            required: true
            variable: {{TokenVariable}}
            help: Settings, then API, then a new token.
          - key: region
            label: Region
            required: true
          - key: create_contacts
            label: Create missing contacts
            values: ["true", "false"]
        """);

    private static readonly string Channel = $$"""
        manifest_version: 1
        id: {{ChannelId}}
        version: 1.0.0
        kind: notification
        contracts:
          protocol: [1]
          operations: [1]
        capabilities:
          env:
            variables: [ACME_CHANNEL_ID, ACME_CHANNEL_TOKEN]
        binding:
          type: object
          properties:
            destination:
              type: string
              pattern: "^[a-z][a-z0-9_-]{0,39}$"
          additionalProperties: false
        config:
          - key: webhook_id
            label: Webhook id
            required: true
            variable: ACME_CHANNEL_ID
            destination_key: "{destination}_webhook_id"
          - key: token
            label: Webhook token
            secret: true
            required: true
            variable: ACME_CHANNEL_TOKEN
            destination_key: "{destination}_token"

        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_plugin_answers_the_settings_it_declares_the_keys_that_hold_a_value_and_the_ones_it_will_miss()
    {
        using var unset = new Variable(TokenVariable, null);
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, Id, Provider, NoCode);
            TestPlugins.Grant(paths, Id, env: [TokenVariable]);
            Configure(paths, Id, new JsonObject { ["region"] = "eu", ["Legacy"] = "kept", ["blank"] = string.Empty, ["create_contacts"] = "false" });
        });

        var plugin = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins);

        Assert.Equal(PluginStatus.Valid, plugin.Status);
        var declared = plugin.Config.Declared!;
        Assert.Equal(["token", "region", "create_contacts"], declared.Select(entry => entry.Key));
        Assert.Equal(new PluginConfigEntryDto("token", "API token", true, true, "Settings, then API, then a new token.", TokenVariable, null, null), declared[0]);
        Assert.Equal(new PluginConfigEntryDto("region", "Region", false, true, null, null, null, null), declared[1]);
        Assert.Equal(["true", "false"], declared[2].Values);

        // A setting that lists its texts says the one in force; one that lists none says no value, whatever it holds.
        Assert.Equal("false", declared[2].Value);
        Assert.Null(declared[1].Value);

        // Every key that holds text, declared or written by hand, as the settings spell it; a key written empty holds nothing.
        Assert.Equal(["create_contacts", "Legacy", "region"], plugin.Config.Set);
        Assert.Empty(plugin.Config.Variables);
        Assert.Equal(["token"], plugin.Config.Missing);
    }

    /// <summary>
    /// A text that is none of a setting's own words, written in the settings file or given by a variable of the runtime's
    /// environment, is said as no value: the key is set, and which text it holds is not said.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_text_that_is_none_of_a_setting_s_words_is_said_as_no_value(bool throughAVariable)
    {
        using var variable = new Variable($"JASON_Plugins__Config__{Id}__create_contacts", throughAVariable ? "yes" : null);
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, Id, Provider, NoCode);
            TestPlugins.Grant(paths, Id, env: [TokenVariable]);
            if (!throughAVariable)
            {
                Configure(paths, Id, new JsonObject { ["create_contacts"] = "TRUE" });
            }
        });

        var plugin = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins);

        Assert.Equal(["create_contacts"], plugin.Config.Set);
        Assert.Null(plugin.Config.Declared![2].Value);
    }

    [Fact]
    public async Task A_plugin_without_the_section_answers_the_keys_set_and_misses_nothing_it_could_name()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, Id, TestPlugins.Manifest(Id), NoCode);
            TestPlugins.Grant(paths, Id);
            Configure(paths, Id, new JsonObject { ["url"] = "https://receiver.example.test/in" });
        });

        var plugin = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins);

        Assert.Null(plugin.Config.Declared);
        Assert.Equal(["url"], plugin.Config.Set);
        Assert.Empty(plugin.Config.Variables);
        Assert.Null(plugin.Config.Missing);
    }

    /// <summary>
    /// A granted variable that holds text stands in for its setting, one taken back does not, and the verbs that change a
    /// grant answer the settings as the load they ran left them.
    /// </summary>
    [Fact]
    public async Task A_granted_variable_that_holds_text_stands_in_for_its_setting_and_an_ungranted_one_does_not()
    {
        using var present = new Variable(TokenVariable, "made-up-token-value");
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, Id, Provider, NoCode);
            TestPlugins.Grant(paths, Id, env: [TokenVariable]);
            Configure(paths, Id, new JsonObject { ["region"] = "eu" });
        });

        var granted = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins);
        Assert.Equal([TokenVariable], granted.Config.Variables);
        Assert.Empty(granted.Config.Missing!);

        var revoked = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginRevoke, Grant(TokenVariable), Ct)).Plugins);
        Assert.Empty(revoked.Config.Variables);
        Assert.Equal(["token"], revoked.Config.Missing);

        var regranted = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginGrant, Grant(TokenVariable), Ct)).Plugins);
        Assert.Equal([TokenVariable], regranted.Config.Variables);
        Assert.Empty(regranted.Config.Missing!);
    }

    private static object Grant(string variable) => new { plugin_id = Id, capability = "env", entry = variable, reason = "a stand-in for the test" };

    /// <summary>
    /// A channel named with a destination reads that destination's keys, as its code does, and nothing stands in for them:
    /// the variables stand in for the account's own keys, which a named channel does not read.
    /// </summary>
    [Fact]
    public async Task A_channel_named_with_a_destination_misses_that_destination_s_keys_whatever_stands_in_for_the_account_s()
    {
        using var id = new Variable("ACME_CHANNEL_ID", "123456");
        using var token = new Variable("ACME_CHANNEL_TOKEN", "made-up-account-token");
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, ChannelId, Channel, NoCode);
            TestPlugins.Grant(paths, ChannelId, env: ["*"]);
            Configure(paths, ChannelId, new JsonObject { ["sales_token"] = "made-up-sales-token" });
            Name(paths, ChannelId, new JsonObject { ["destination"] = "sales" });
        });

        var plugin = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins);

        Assert.Equal(["{destination}_webhook_id", "{destination}_token"], plugin.Config.Declared!.Select(entry => entry.DestinationKey));
        Assert.Equal(["ACME_CHANNEL_ID", "ACME_CHANNEL_TOKEN"], plugin.Config.Variables);
        Assert.Equal(["sales_token"], plugin.Config.Set);
        Assert.Equal(["sales_webhook_id"], plugin.Config.Missing);
    }

    /// <summary>
    /// A channel named with a destination the binding's own check refuses gives no key shaped from it, so nobody is sent to
    /// set a key no setting admits: what is missing is read by each setting's own key, and the name is in no answer.
    /// </summary>
    [Fact]
    public async Task A_channel_named_with_a_destination_its_binding_refuses_misses_its_settings_by_their_own_keys()
    {
        const string Refused = "Sales Team 4c1e";
        using var id = new Variable("ACME_CHANNEL_ID", null);
        using var token = new Variable("ACME_CHANNEL_TOKEN", null);
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, ChannelId, Channel, NoCode);
            TestPlugins.Grant(paths, ChannelId, env: ["*"]);
            Name(paths, ChannelId, new JsonObject { ["destination"] = Refused });
        });

        var (_, listed) = await api.PostAsync(Operations.PluginList, null, Ct);

        var plugin = Assert.Single(JsonSerializer.Deserialize<PluginRegistryDto>(listed, JasonJson.Options)!.Plugins);
        Assert.Equal(["webhook_id", "token"], plugin.Config.Missing);
        Assert.DoesNotContain(Refused, listed, StringComparison.Ordinal);
    }

    /// <summary>
    /// A malformed <c>config</c> section is a problem of the package: the reload that meets it is rejected whole, and the
    /// snapshot before it, with the settings its manifest declared, stays the one in force.
    /// </summary>
    [Fact]
    public async Task A_malformed_section_rejects_the_reload_and_keeps_the_previous_snapshot()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths => TestPlugins.Write(paths, Id, Provider, NoCode));
        var before = await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct);
        var manifest = Path.Combine(api.Paths.PluginPackageDirectory(Id), "plugin.yaml");
        await File.WriteAllTextAsync(manifest, Provider.Replace("label: Region", "label: \"\"", StringComparison.Ordinal), Ct);

        var error = await api.PostErrorAsync(Operations.PluginReload, null, HttpStatusCode.Conflict, Ct);

        Assert.Equal("plugin_reload_rejected", error.Code);
        var detail = Assert.Single(error.Details!);
        Assert.Equal(($"{Id}/plugin.yaml#config[1].label", "config_invalid"), (detail.Field, detail.Code));
        var after = await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct);
        Assert.Equal(before.Snapshot.Id, after.Snapshot.Id);
        Assert.False(after.LastReload!.Activated);
        Assert.Equal(["token", "region", "create_contacts"], Assert.Single(after.Plugins).Config.Declared!.Select(entry => entry.Key));
    }

    [Fact]
    public async Task A_channel_named_without_a_destination_reads_the_account_s_keys_and_their_variables()
    {
        using var id = new Variable("ACME_CHANNEL_ID", "123456");
        using var token = new Variable("ACME_CHANNEL_TOKEN", null);
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, ChannelId, Channel, NoCode);
            TestPlugins.Grant(paths, ChannelId, env: ["*"]);
            Name(paths, ChannelId, new JsonObject());
        });

        var plugin = Assert.Single((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct)).Plugins);

        Assert.Equal(["ACME_CHANNEL_ID"], plugin.Config.Variables);
        Assert.Equal(["token"], plugin.Config.Missing);
    }

    /// <summary>
    /// A value is a secret of the invocation: one written in the settings file, one given as a variable of the runtime's
    /// environment, one written by hand under a setting that lists its own texts, and the text of a stand-in variable reach
    /// no answer of the registry or of <c>system.info</c>, though the answer says each is there.
    /// </summary>
    [Fact]
    public async Task No_value_given_through_the_file_or_a_variable_reaches_an_answer()
    {
        const string FromFile = "sentinel-from-the-settings-file-7d41";
        const string FromSetting = "sentinel-from-a-setting-variable-92c8";
        const string FromStandIn = "sentinel-from-the-stand-in-variable-5ab0";
        const string UnderAChoice = "sentinel-under-a-setting-with-texts-3e19";
        using var setting = new Variable($"JASON_Plugins__Config__{Id}__region", FromSetting);
        using var standIn = new Variable(TokenVariable, FromStandIn);
        await using var api = await RuntimeApiFixture.StartAsync(Ct, prepare: paths =>
        {
            TestPlugins.Write(paths, Id, Provider, NoCode);
            TestPlugins.Grant(paths, Id, env: [TokenVariable]);
            Configure(paths, Id, new JsonObject { ["token"] = FromFile, ["create_contacts"] = UnderAChoice });
        });

        var (_, listed) = await api.PostAsync(Operations.PluginList, null, Ct);
        var (_, reloaded) = await api.PostAsync(Operations.PluginReload, new { Reason = "a sweep for values" }, Ct);
        var (_, validated) = await api.PostAsync(Operations.PluginValidate, new { Path = api.Paths.PluginPackageDirectory(Id) }, Ct);
        var (_, info) = await api.PostAsync(Operations.SystemInfo, null, Ct);

        // The sweep reads answers that do say each one is there.
        var plugin = Assert.Single(JsonSerializer.Deserialize<PluginRegistryDto>(listed, JasonJson.Options)!.Plugins);
        Assert.Equal(["create_contacts", "region", "token"], plugin.Config.Set);
        Assert.Equal([TokenVariable], plugin.Config.Variables);
        Assert.All(plugin.Config.Declared!, entry => Assert.Null(entry.Value));
        Assert.Equal(["create_contacts", "region", "token"], JsonSerializer.Deserialize<PluginDto>(validated, JasonJson.Options)!.Config.Set);
        foreach (var body in (string[])[listed, reloaded, validated, info])
        {
            Assert.DoesNotContain(FromFile, body, StringComparison.Ordinal);
            Assert.DoesNotContain(FromSetting, body, StringComparison.Ordinal);
            Assert.DoesNotContain(FromStandIn, body, StringComparison.Ordinal);
            Assert.DoesNotContain(UnderAChoice, body, StringComparison.Ordinal);
        }
    }

    /// <summary>Merges a plugin's configuration into the settings file a test already wrote.</summary>
    private static void Configure(JasonPaths paths, string id, JsonObject config) =>
        Merge(paths, settings =>
        {
            var section = Child(Child(Child(settings, "Plugins"), "Config"), id);
            foreach (var (key, value) in config)
            {
                section[key] = value?.DeepClone();
            }
        });

    /// <summary>Names a notification plugin as a channel, with its binding.</summary>
    private static void Name(JasonPaths paths, string id, JsonObject binding) =>
        Merge(paths, settings => Child(Child(Child(settings, "Notifications"), "Plugins"), id)["Binding"] = binding);

    private static void Merge(JasonPaths paths, Action<JsonObject> edit)
    {
        var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
        edit(settings);
        File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString());
    }

    private static JsonObject Child(JsonObject parent, string name)
    {
        if (parent[name] is not JsonObject child)
        {
            child = [];
            parent[name] = child;
        }

        return child;
    }

    /// <summary>A variable of the process's environment for the length of one test, put back as it was.</summary>
    private sealed class Variable : IDisposable
    {
        private readonly string _name;
        private readonly string? _original;

        public Variable(string name, string? value)
        {
            _name = name;
            _original = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(_name, _original);
    }
}
