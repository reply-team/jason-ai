using System.Text.Json.Nodes;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Manifest;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// Every rule a <c>plugin.yaml</c> is held to, and the code each broken rule answers with. The vocabulary is the
/// contract: it is what an author reads in <c>plugin.list</c> and what the documentation describes, so a rule
/// without its own code would be a rule nobody can act on.
/// </summary>
public class ManifestReaderTests : IDisposable
{
    /// <summary>One tree for this test, deleted with it: every package below is made inside it.</summary>
    private readonly TempTree _tree = new();

    private static readonly ManifestBounds Bounds = new(3_600_000, 512);

    [Fact]
    public void The_smallest_manifest_that_says_everything_required_is_valid()
    {
        var result = Read(TestPlugins.Manifest("fake"));

        Assert.True(result.IsValid);
        var manifest = result.Manifest!;
        Assert.Equal("fake", manifest.Id);
        Assert.Equal("1.0.0", manifest.Version);
        Assert.Equal(PluginKind.Provider, manifest.Kind);
        Assert.Equal([1], manifest.Contracts.Protocol);
        Assert.Equal([1], manifest.Contracts.Operations);
        Assert.Equal(["echo.run"], manifest.Operations);
        Assert.Equal(new PluginEntry("main.js", "invoke"), manifest.Entry);
        Assert.Null(manifest.Capabilities.Exec);
        Assert.Null(manifest.Capabilities.Http);
        Assert.Null(manifest.Capabilities.Env);
        Assert.Null(manifest.Limits.TimeoutMs);
        Assert.Null(manifest.Limits.MemoryMb);
    }

    [Fact]
    [Critical(Family.R1, "the shipped package validates")]
    public void The_checked_in_package_is_valid_as_it_is_shipped()
    {
        using var dir = new TempDataDir();
        var root = TestPlugins.InstallFakeProvider(dir.Paths);

        var result = ManifestReader.Read(File.ReadAllText(Path.Combine(root, "plugin.yaml")), TestPlugins.FakeProviderId, root, Bounds);

        Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}")));
        Assert.Equal("Fake provider", result.Manifest!.Name);
        Assert.Equal([FakeProviderCli.ExecutableName], result.Manifest.Capabilities.Exec!.Executables.Select(e => e.Name));
        Assert.Equal(["localhost:5555", "127.0.0.1:5555"], result.Manifest.Capabilities.Http!.Hosts);
        Assert.Equal(["FAKE_TOKEN", "FAKE_OTHER"], result.Manifest.Capabilities.Env!.Variables);
        Assert.Equal(20_000, result.Manifest.Limits.TimeoutMs);
        Assert.Equal(64, result.Manifest.Limits.MemoryMb);
    }

    [Theory]

    // The document itself.
    [InlineData("manifest_version: 1\nid: fake\n", "field_required", "version")]
    [InlineData("id: fake\nversion: 1.0.0\nkind: provider\n", "field_required", "manifest_version")]
    [InlineData("manifest_version: 2\nid: fake\nversion: 1.0.0\nkind: provider\n", "manifest_version_unsupported", "manifest_version")]
    [InlineData("manifest_version: one\nid: fake\nversion: 1.0.0\nkind: provider\n", "manifest_version_unsupported", "manifest_version")]

    // Identity.
    [InlineData("id: Fake\n", "field_invalid", "id")]
    [InlineData("id: a\n", "field_invalid", "id")]
    [InlineData("version: 1.0\n", "version_invalid", "version")]
    [InlineData("version: 1.0.0+build\n", "version_invalid", "version")]
    [InlineData("version: 1.0.0-rc.1\n", null, null)]
    [InlineData("kind: bogus\n", "kind_invalid", "kind")]
    [InlineData("kind:\n", "field_required", "kind")]

    // Free text and links.
    [InlineData("homepage: http://example.test\n", "field_invalid", "homepage")]
    [InlineData("homepage: not-a-url\n", "field_invalid", "homepage")]
    [InlineData("homepage: https://example.test/plugin\n", null, null)]

    // Contracts.
    [InlineData("contracts:\n  protocol: [2]\n  operations: [1]\n", "contract_unsupported", "contracts.protocol")]
    [InlineData("contracts:\n  protocol: [1]\n  operations: [2]\n", "contract_unsupported", "contracts.operations")]
    [InlineData("contracts:\n  protocol: []\n  operations: [1]\n", "field_invalid", "contracts.protocol")]
    [InlineData("contracts:\n  protocol: [one]\n  operations: [1]\n", "field_invalid", "contracts.protocol[0]")]
    [InlineData("contracts:\n  protocol: [1]\n", "field_required", "contracts.operations")]

    // Operations.
    [InlineData("operations: [Echo.Run]\n", "operation_invalid", "operations[0]")]
    [InlineData("operations: [echo]\n", "operation_invalid", "operations[0]")]
    [InlineData("operations: [echo.run, echo.run]\n", "operation_duplicate", "operations[1]")]
    [InlineData("operations: []\n", "field_invalid", "operations")]

    // Entry.
    [InlineData("entry:\n  module: ../main.js\n", "field_invalid", "entry.module")]
    [InlineData("entry:\n  module: main.txt\n", "field_invalid", "entry.module")]
    [InlineData("entry:\n  module: /main.js\n", "entry_module_outside_package", "entry.module")]
    [InlineData("entry:\n  module: missing.js\n", "entry_module_missing", "entry.module")]
    [InlineData("entry:\n  function: 1bad\n", "entry_function_invalid", "entry.function")]
    [InlineData("entry:\n  module: main.js\n  function: run\n", null, null)]

    // Executables (amendment 2 lives here).
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: bad/name\n", "field_invalid", "capabilities.exec.executables[0].name")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n      - name: provider-cli\n", "field_invalid", "capabilities.exec.executables[1].name")]
    [InlineData("capabilities:\n  exec:\n    executables: []\n", "field_invalid", "capabilities.exec.executables")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        min_version: 0.4.0\n", "field_invalid", "capabilities.exec.executables[0].min_version")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        min_version: 0.4\n        version_command: [\"--version\"]\n", "field_invalid", "capabilities.exec.executables[0].min_version")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        version_command: [\"--version\", \"--force\"]\n", "field_invalid", "capabilities.exec.executables[0].version_command")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        version_command: [\"rm\", \"-rf\"]\n", "field_invalid", "capabilities.exec.executables[0].version_command")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        version_command: [\"--help\"]\n", "field_invalid", "capabilities.exec.executables[0].version_command")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        min_version: 0.4.0\n        version_command: [\"--version\"]\n", null, null)]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        version_command: [\"-v\"]\n", null, null)]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        version_command: [\"-V\"]\n", null, null)]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        version_command: [\"version\"]\n", null, null)]

    // Hosts.
    [InlineData("capabilities:\n  http:\n    hosts: [\"*.example.test\"]\n", "host_invalid", "capabilities.http.hosts[0]")]
    [InlineData("capabilities:\n  http:\n    hosts: [\"API.example.test\"]\n", "host_invalid", "capabilities.http.hosts[0]")]
    [InlineData("capabilities:\n  http:\n    hosts: [\"localhost:99999\"]\n", "host_invalid", "capabilities.http.hosts[0]")]
    [InlineData("capabilities:\n  http:\n    hosts: [\"https://api.example.test\"]\n", "host_invalid", "capabilities.http.hosts[0]")]
    [InlineData("capabilities:\n  http:\n    hosts: [\"api.example.test\", \"api.example.test\"]\n", "host_invalid", "capabilities.http.hosts[1]")]
    [InlineData("capabilities:\n  http:\n    hosts: [\"api.example.test\", \"localhost:8080\"]\n", null, null)]

    // A host beyond the declared ones, which only a person's grant names.
    [InlineData("capabilities:\n  http:\n    hosts: [api.example.test]\n    any_granted_host: true\n", null, null)]
    [InlineData("capabilities:\n  http:\n    hosts: [api.example.test]\n    any_granted_host: false\n", null, null)]
    [InlineData("capabilities:\n  http:\n    hosts: [api.example.test]\n    any_granted_host: \"true\"\n", "field_invalid", "capabilities.http.any_granted_host")]
    [InlineData("capabilities:\n  http:\n    hosts: [api.example.test]\n    any_granted_host: 1\n", "field_invalid", "capabilities.http.any_granted_host")]
    [InlineData("capabilities:\n  http:\n    any_granted_host: true\n", "field_required", "capabilities.http.hosts")]
    [InlineData("capabilities:\n  http:\n    hosts: [api.example.test]\n    any_host: true\n", "unknown_field", "capabilities.http.any_host")]

    // Files: one word, which names no path.
    [InlineData("capabilities:\n  files:\n    append: false\n", "field_invalid", "capabilities.files.append")]
    [InlineData("capabilities:\n  files:\n    append: \"true\"\n", "field_invalid", "capabilities.files.append")]
    [InlineData("capabilities:\n  files: {}\n", "field_invalid", "capabilities.files.append")]
    [InlineData("capabilities:\n  files: [append]\n", "field_invalid", "capabilities.files")]
    [InlineData("capabilities:\n  files:\n    append: true\n    directories: [logs]\n", "unknown_field", "capabilities.files.directories")]

    // Variables.
    [InlineData("capabilities:\n  env:\n    variables: [lower]\n", "variable_name_invalid", "capabilities.env.variables[0]")]
    // Critical: a reserved variable; a credential in a binding.
    [InlineData("capabilities:\n  env:\n    variables: [JASON_DATA_DIR]\n", "variable_reserved", "capabilities.env.variables[0]", Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.R1)])]
    [InlineData("capabilities:\n  env:\n    variables: [TOKEN, TOKEN]\n", "variable_name_invalid", "capabilities.env.variables[1]")]
    [InlineData("capabilities:\n  env:\n    variables: [TOKEN]\n", null, null)]

    // The Runtime API a handler may reach through its door, by family.
    [InlineData("capabilities:\n  api: [read, journal.append]\n", null, null)]
    [InlineData("capabilities:\n  api: [read, workitem, campaign, contact, suppression, report, journal.append]\n", null, null)]
    [InlineData("capabilities:\n  api: [read, everything]\n", "api_family_unknown", "capabilities.api[1]")]
    [InlineData("capabilities:\n  api: [Read]\n", "api_family_unknown", "capabilities.api[0]")]
    [InlineData("capabilities:\n  api: [system]\n", "api_family_unknown", "capabilities.api[0]")]
    [InlineData("capabilities:\n  api: [read, read]\n", "field_invalid", "capabilities.api[1]")]
    [InlineData("capabilities:\n  api: []\n", "field_invalid", "capabilities.api")]
    [InlineData("capabilities:\n  api: read\n", "field_invalid", "capabilities.api")]

    // Limits.
    [InlineData("limits:\n  timeout_ms: 100\n", "field_invalid", "limits.timeout_ms")]
    [InlineData("limits:\n  timeout_ms: 99999999\n", "field_invalid", "limits.timeout_ms")]
    [InlineData("limits:\n  memory_mb: 2\n", "field_invalid", "limits.memory_mb")]
    [InlineData("limits:\n  memory_mb: 2048\n", "field_invalid", "limits.memory_mb")]
    [InlineData("limits:\n  timeout_ms: 5000\n  memory_mb: 128\n", null, null)]

    // The binding schema: optional, additive, and held to the published dialect.
    [InlineData("binding: workspace\n", "field_invalid", "binding")]
    [InlineData("binding:\n  type: string\n", "field_invalid", "binding")]
    [InlineData("binding:\n  type: object\n  unevaluatedProperties: false\n", "field_invalid", "binding#/unevaluatedProperties")]
    [InlineData("binding:\n  type: object\n  properties:\n    workspace:\n      type: string\n      pattern: \"(?<=a)b\"\n", "field_invalid", "binding#/properties/workspace/pattern")]
    // Critical: a reserved variable; a credential in a binding.
    [InlineData("binding:\n  type: object\n  properties:\n    api_token:\n      type: string\n", "binding_secret_like", "binding#/properties/api_token", Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.R1)])]
    // A binding is a schema of `type: object` exactly. The list form is good JSON Schema and good dialect, so the
    // dialect check passes it through to this rule — which read the name with an accessor that throws on a list.
    [InlineData("binding:\n  type: [object, \"null\"]\n  properties:\n    workspace:\n      type: string\n", "field_invalid", "binding")]
    [InlineData("binding:\n  type: [object]\n", "field_invalid", "binding")]
    [InlineData("binding:\n  properties:\n    workspace:\n      type: string\n", "field_invalid", "binding")]
    [InlineData("binding:\n  type: object\n  properties:\n    workspace:\n      type: string\n", null, null)]

    // Typos are the common failure, so an unknown key is an error wherever it sits.
    [InlineData("capabilites:\n  env:\n    variables: [TOKEN]\n", "unknown_field", "capabilites")]
    [InlineData("entry:\n  modules: main.js\n", "unknown_field", "entry.modules")]
    [InlineData("capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        minversion: 1.0.0\n", "unknown_field", "capabilities.exec.executables[0].minversion")]
    [InlineData("capabilities:\n  net:\n    hosts: [a.test]\n", "unknown_field", "capabilities.net")]
    public void A_rule_answers_with_its_own_code_at_its_own_path(string manifest, string? code, string? path)
    {
        // A fragment that redefines a required field replaces it; anything else is appended to the base manifest.
        var result = Read(Merge(manifest));

        if (code is null)
        {
            Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}")));
            return;
        }

        Assert.Null(result.Manifest);
        var problem = Assert.Single(result.Problems, p => p.Code == code && p.Path == path);
        Assert.NotEmpty(problem.Message);
    }

    /// <summary>The two sends, which name an argument a plugin may take per channel, and what follows in each row.</summary>
    private const string Sends = "operations: [message.send, social_invitation.send]\narguments:\n";

    /// <summary>
    /// What a provider takes on some of an operation's channels and not on others is listed per operation, argument and
    /// channel, and each name is read against the operation's own document: an operation the plugin does not implement,
    /// one this build publishes no document for, an argument its document does not name per channel, or a channel its
    /// arguments do not take, is a package problem, because the claim would read the list against nothing.
    /// </summary>
    [Theory]
    [InlineData(Sends + "  message.send:\n    send_after: [email, linkedin]\n  social_invitation.send:\n    send_after: [linkedin]\n", null, null)]
    [InlineData(Sends + "  message.send:\n    send_after: [linkedin]\n", null, null)]
    [InlineData("operations: [message.send]\narguments: send_after\n", "field_invalid", "arguments")]
    [InlineData(Sends + "  message.send: [send_after]\n", "field_invalid", "arguments.message.send")]
    [InlineData(Sends + "  message.send:\n    send_after: []\n", "field_invalid", "arguments.message.send.send_after")]
    [InlineData(Sends + "  message.send:\n    send_after: email\n", "field_invalid", "arguments.message.send.send_after")]
    [InlineData(Sends + "  message.send:\n    send_after: [email, email]\n", "field_invalid", "arguments.message.send.send_after[1]")]
    [InlineData(Sends + "  message.send:\n    send_after: [fax]\n", "argument_invalid", "arguments.message.send.send_after[0]")]
    [InlineData(Sends + "  social_invitation.send:\n    send_after: [email]\n", "argument_invalid", "arguments.social_invitation.send.send_after[0]")]
    [InlineData(Sends + "  message.send:\n    sender: [email]\n", "argument_invalid", "arguments.message.send.sender")]
    [InlineData(Sends + "  conversation.reply:\n    send_after: [email]\n", "argument_invalid", "arguments.conversation.reply")]
    [InlineData("operations: [echo.run]\narguments:\n  echo.run:\n    send_after: [email]\n", "argument_invalid", "arguments.echo.run")]
    public void An_argument_taken_per_channel_answers_with_its_own_code_at_its_own_path(string manifest, string? code, string? path)
    {
        var result = Read(Merge(manifest));

        if (code is null)
        {
            Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
            return;
        }

        Assert.Null(result.Manifest);
        var problem = Assert.Single(result.Problems, p => p.Code == code && p.Path == path);
        Assert.NotEmpty(problem.Message);
    }

    /// <summary>
    /// The list is what the claim reads: an argument is taken on exactly the channels listed for it, and a manifest that
    /// lists nothing takes no such argument anywhere.
    /// </summary>
    [Fact]
    public void A_manifest_takes_an_argument_on_exactly_the_channels_it_lists_it_for()
    {
        var listed = Read(Merge(Sends + "  message.send:\n    send_after: [linkedin]\n")).Manifest!;
        var silent = Read(Merge("operations: [message.send]\n")).Manifest!;

        Assert.True(listed.Arguments.Takes("message.send", "send_after", "linkedin"));
        Assert.False(listed.Arguments.Takes("message.send", "send_after", "email"));
        Assert.False(listed.Arguments.Takes("social_invitation.send", "send_after", "linkedin"));
        Assert.False(silent.Arguments.Takes("message.send", "send_after", "linkedin"));
    }

    /// <summary>A notification plugin implements no canonical operation, so it takes no argument of one.</summary>
    [Fact]
    public void A_notification_plugin_lists_no_argument_per_channel()
    {
        var refused = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
            arguments:
              message.send:
                send_after: [email]
            """);

        var problem = Assert.Single(refused.Problems);
        Assert.Equal(("argument_invalid", "arguments"), (problem.Code, problem.Path));
    }

    /// <summary>
    /// The channels a plugin writes an operation's message as a template on are listed per operation, and each name is
    /// read against the operation's own document: an operation the plugin does not implement, one this build publishes no
    /// document for, one whose document names no channel its message may be a template on, or a channel the document
    /// does not name there, is a package problem, because the claim would read the list against nothing.
    /// </summary>
    [Theory]
    [InlineData("operations: [message.send]\ntemplates:\n  message.send: [email, linkedin]\n", null, null)]
    [InlineData("operations: [message.send]\ntemplates:\n  message.send: [email]\n", null, null)]
    [InlineData("operations: [message.send]\ntemplates: [message.send]\n", "field_invalid", "templates")]
    [InlineData("operations: [message.send]\ntemplates:\n  message.send: email\n", "field_invalid", "templates.message.send")]
    [InlineData("operations: [message.send]\ntemplates:\n  message.send: []\n", "field_invalid", "templates.message.send")]
    [InlineData("operations: [message.send]\ntemplates:\n  message.send: [[email]]\n", "field_invalid", "templates.message.send[0]")]
    [InlineData("operations: [message.send]\ntemplates:\n  message.send: [email, email]\n", "field_invalid", "templates.message.send[1]")]
    [InlineData("operations: [message.send]\ntemplates:\n  message.send: [phone]\n", "template_invalid", "templates.message.send[0]")]
    [InlineData("operations: [message.send]\ntemplates:\n  social_invitation.send: [linkedin]\n", "template_invalid", "templates.social_invitation.send")]
    [InlineData("operations: [message.send, social_invitation.send]\ntemplates:\n  social_invitation.send: [linkedin]\n", "template_invalid", "templates.social_invitation.send")]
    [InlineData("operations: [echo.run]\ntemplates:\n  echo.run: [email]\n", "template_invalid", "templates.echo.run")]
    public void A_template_written_per_channel_answers_with_its_own_code_at_its_own_path(string manifest, string? code, string? path)
    {
        var result = Read(Merge(manifest));

        if (code is null)
        {
            Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
            return;
        }

        Assert.Null(result.Manifest);
        var problem = Assert.Single(result.Problems, p => p.Code == code && p.Path == path);
        Assert.NotEmpty(problem.Message);
    }

    /// <summary>
    /// The list is what the claim reads: a plugin writes a template on exactly the channels it lists for the operation,
    /// and a manifest that lists nothing writes a template nowhere — an absent key means none.
    /// </summary>
    [Fact]
    public void A_manifest_writes_a_template_on_exactly_the_channels_it_lists()
    {
        var listed = Read(Merge("operations: [message.send]\ntemplates:\n  message.send: [email]\n")).Manifest!;
        var silent = Read(Merge("operations: [message.send]\n")).Manifest!;

        Assert.True(listed.Templates.Writes("message.send", "email"));
        Assert.False(listed.Templates.Writes("message.send", "linkedin"));
        Assert.False(listed.Templates.Writes("social_invitation.send", "linkedin"));
        Assert.False(silent.Templates.Writes("message.send", "email"));
    }

    /// <summary>A notification plugin implements no canonical operation, so it writes no template of one.</summary>
    [Fact]
    public void A_notification_plugin_writes_no_template()
    {
        var refused = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
            templates:
              message.send: [email]
            """);

        var problem = Assert.Single(refused.Problems);
        Assert.Equal(("template_invalid", "templates"), (problem.Code, problem.Path));
    }

    /// <summary>
    /// A plugin lists the operations whose lost answer it settles by the work item's key, and each name is read against
    /// the operation's own document: one the plugin does not implement, one this build publishes no document for, or one
    /// whose recovery read does not rest on the key, is a package problem, because no repeat would ever read it there.
    /// </summary>
    [Theory]
    [InlineData("operations: [message.send, social_invitation.send]\nsettles_by_key: [message.send, social_invitation.send]\n", null, null)]
    [InlineData("operations: [message.send, contact.update]\nsettles_by_key: [message.send]\n", null, null)]
    [InlineData("operations: [message.send]\nsettles_by_key: message.send\n", "field_invalid", "settles_by_key")]
    [InlineData("operations: [message.send]\nsettles_by_key: []\n", "field_invalid", "settles_by_key")]
    [InlineData("operations: [message.send]\nsettles_by_key: [[message.send]]\n", "field_invalid", "settles_by_key[0]")]
    [InlineData("operations: [message.send]\nsettles_by_key: [message.send, message.send]\n", "field_invalid", "settles_by_key[1]")]
    [InlineData("operations: [message.send, contact.update]\nsettles_by_key: [contact.update]\n", "settles_by_key_invalid", "settles_by_key[0]")]
    [InlineData("operations: [message.send]\nsettles_by_key: [social_invitation.send]\n", "settles_by_key_invalid", "settles_by_key[0]")]
    [InlineData("operations: [echo.run]\nsettles_by_key: [echo.run]\n", "settles_by_key_invalid", "settles_by_key[0]")]
    public void An_operation_settled_by_the_key_answers_with_its_own_code_at_its_own_path(string manifest, string? code, string? path)
    {
        var result = Read(Merge(manifest));

        if (code is null)
        {
            Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
            return;
        }

        Assert.Null(result.Manifest);
        var problem = Assert.Single(result.Problems, p => p.Code == code && p.Path == path);
        Assert.NotEmpty(problem.Message);
    }

    /// <summary>
    /// The list is what a repeat reads: a plugin settles a lost answer by the key for exactly the operations it lists,
    /// and a manifest that lists nothing settles none, whatever it implements.
    /// </summary>
    [Fact]
    public void A_manifest_settles_by_the_key_exactly_the_operations_it_lists()
    {
        var listed = Read(Merge("operations: [message.send, social_invitation.send]\nsettles_by_key: [message.send]\n")).Manifest!;
        var silent = Read(Merge("operations: [message.send, social_invitation.send]\n")).Manifest!;

        Assert.True(listed.SettlesByKey("message.send"));
        Assert.False(listed.SettlesByKey("social_invitation.send"));
        Assert.False(silent.SettlesByKey("message.send"));
        Assert.Empty(silent.KeyedOperations);
    }

    /// <summary>A notification plugin implements no canonical operation, so it settles none by a key.</summary>
    [Fact]
    public void A_notification_plugin_settles_nothing_by_a_key()
    {
        var refused = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
            settles_by_key: [message.send]
            """);

        var problem = Assert.Single(refused.Problems);
        Assert.Equal(("settles_by_key_invalid", "settles_by_key"), (problem.Code, problem.Path));
    }

    /// <summary>The search and its status read, which a provider that searches performs together.</summary>
    private const string Searches = "operations: [audience.search, audience.search_status, audience.search_cancel]\n";

    /// <summary>A definition schema of one filter, enough for a rule that is not about the schema's own shape.</summary>
    private const string Definition =
        "audience_definition:\n  schema:\n    type: object\n    additionalProperties: false\n    properties:\n      industries:\n"
        + "        description: Industries the company is in, as the provider names them.\n        type: array\n        maxItems: 25\n"
        + "        items:\n          type: string\n          maxLength: 200\n";

    /// <summary>
    /// An audience's definition is the provider's own shape, so a provider that performs an operation carrying one
    /// declares its schema, and the loader holds that declaration where its author can fix it: no schema, no search; a
    /// schema nothing reads is misplaced; a search is read by its status and stopped by its stop, so a plugin that searches
    /// performs both;
    /// the schema is in the published dialect and of a mapping, every filter in it says what it is in plain text, which a
    /// terminal shows as written and so holds no control character, and an annotation names a filter the schema declares
    /// and nothing but its side and its typeahead.
    /// </summary>
    [Theory]
    [InlineData(Searches + Definition, null, null)]
    [InlineData("operations: [audience.preview]\n" + Definition, null, null)]
    [InlineData("operations: [audience.search_status]\n", null, null)]
    [InlineData(Searches, "field_required", "audience_definition")]
    [InlineData("operations: [audience.preview]\n", "field_required", "audience_definition")]
    [InlineData("operations: [audience.search_status]\n" + Definition, "field_invalid", "audience_definition")]
    [InlineData("operations: [audience.search, audience.preview]\n" + Definition, "audience_family_incomplete", "operations")]
    [InlineData("operations: [audience.search, audience.search_status]\n" + Definition, "audience_family_incomplete", "operations")]
    [InlineData(Searches + "audience_definition: industries\n", "field_invalid", "audience_definition")]
    [InlineData(Searches + "audience_definition:\n  keys: {}\n", "field_required", "audience_definition.schema")]
    [InlineData(Searches + Definition + "  examples: []\n", "unknown_field", "audience_definition.examples")]
    [InlineData(Searches + "audience_definition:\n  schema:\n    type: array\n    items:\n      type: string\n      maxLength: 200\n    maxItems: 5\n", "field_invalid", "audience_definition.schema")]
    [InlineData(Searches + Definition + "    unevaluatedProperties: false\n", "field_invalid", "audience_definition#/schema/unevaluatedProperties")]
    [InlineData(Searches + "audience_definition:\n  schema:\n    type: object\n    properties:\n      industries:\n        type: string\n        maxLength: 200\n", "field_invalid", "audience_definition#/schema/properties/industries")]
    [InlineData(Searches + "audience_definition:\n  schema:\n    type: object\n    properties:\n      industries:\n        description: \"Industries\\e[2J\"\n        type: string\n        maxLength: 200\n", "field_invalid", "audience_definition#/schema/properties/industries")]
    [InlineData(Searches + Definition + "  keys:\n    headcount:\n      side: company\n", "field_invalid", "audience_definition.keys.headcount")]
    [InlineData(Searches + Definition + "  keys:\n    industries:\n      label: Industry\n", "unknown_field", "audience_definition.keys.industries.label")]
    [InlineData(Searches + Definition + "  keys:\n    industries:\n      side: account\n", "field_invalid", "audience_definition.keys.industries.side")]
    [InlineData(Searches + Definition + "  keys:\n    industries:\n      typeahead: Industries\n", "field_invalid", "audience_definition.keys.industries.typeahead")]
    public void An_audience_definition_answers_with_its_own_code_at_its_own_path(string manifest, string? code, string? path)
    {
        var result = Read(Merge(manifest));

        if (code is null)
        {
            Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
            return;
        }

        Assert.Null(result.Manifest);
        var problem = Assert.Single(result.Problems, p => p.Code == code && p.Path == path);
        Assert.NotEmpty(problem.Message);
    }

    /// <summary>
    /// The dialect expresses a provider's audience as such providers shape one: lists of values each included or
    /// excluded, a closed set of words, a range with both ends, a switch between every filter and any one, and at least
    /// one filter given. The declaration is kept as written, with its annotations beside it, because the claim checks
    /// a definition against the schema and a renderer reads the annotations.
    /// </summary>
    [Fact]
    public void A_provider_s_audience_definition_is_kept_as_declared_with_its_annotations()
    {
        var result = Read(Merge(Searches + """
            audience_definition:
              schema:
                type: object
                additionalProperties: false
                anyOf:
                  - required: [industries]
                  - required: [headcount]
                properties:
                  industries:
                    description: Industries the company is in, as the provider names them.
                    type: array
                    maxItems: 25
                    items:
                      $ref: "#/$defs/term"
                  seniority:
                    description: How senior the person is.
                    type: array
                    maxItems: 6
                    items:
                      enum: [entry, senior, manager, director, vp, owner]
                  headcount:
                    description: How many people the company employs, from the first number to the second.
                    type: object
                    additionalProperties: false
                    properties:
                      min:
                        type: integer
                        minimum: 1
                      max:
                        type: integer
                        minimum: 1
                  match:
                    description: Whether a person matches every filter given or any one of them.
                    enum: [and, or]
                $defs:
                  term:
                    type: object
                    additionalProperties: false
                    required: [value, type]
                    properties:
                      value:
                        type: string
                        minLength: 1
                        maxLength: 200
                      type:
                        enum: [include, exclude]
              keys:
                industries:
                  side: company
                  typeahead: industries
                seniority:
                  side: person

            """));

        Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
        var declared = result.Manifest!.AudienceDefinition!;
        Assert.Equal(
            ["industries", "seniority", "headcount", "match"],
            declared.Schema["properties"]!.AsObject().Select(property => property.Key));
        Assert.Equal(
            """{"industries":{"side":"company","typeahead":"industries"},"seniority":{"side":"person"}}""",
            declared.ToJson()["keys"]!.ToJsonString());

        // A definition of that shape is held to it: a term with a word outside the pair, or no filter at all, is not one.
        var schema = declared.Schema;
        var valid = JsonNode.Parse("""{"industries":[{"value":"Software","type":"include"}],"headcount":{"min":11,"max":50},"match":"and"}""");
        Assert.Empty(SchemaValidator.Validate(valid, schema));
        Assert.Equal(
            "/industries/0/type",
            Assert.Single(SchemaValidator.Validate(JsonNode.Parse("""{"industries":[{"value":"Software","type":"maybe"}]}"""), schema)).Pointer);
        Assert.NotEmpty(SchemaValidator.Validate(JsonNode.Parse("""{"seniority":["senior"]}"""), schema));
        Assert.Null(Read(Merge("operations: [audience.search_status]\n")).Manifest!.AudienceDefinition);
    }

    /// <summary>
    /// A binding schema is a stranger's, so the dialect's time is a property of its patterns, decided where its author
    /// can fix it: each is probed on a warm engine, and one that cannot finish within the timeout, twice, refuses the
    /// package at the pattern — the same place a pattern that does not compile is refused.
    /// </summary>
    [Fact]
    public void A_binding_pattern_that_cannot_finish_on_a_warm_engine_refuses_the_package()
    {
        var manifest = Merge(PatternedBinding);

        var result = ManifestReader.Read(manifest, "fake", NewPackage(manifest, "fake"), Bounds, TimingOut.Always());

        Assert.Null(result.Manifest);
        var problem = Assert.Single(result.Problems);
        Assert.Equal(("field_invalid", "binding#/properties/workspace/pattern"), (problem.Code, problem.Path));
        Assert.Contains("did not finish matching", problem.Message, StringComparison.Ordinal);

        // The code is the manifest's; the sentence names the dialect's cause.
        Assert.Contains("`pattern_timed_out`", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_binding_pattern_that_times_out_once_is_probed_again_warm_and_accepted()
    {
        var manifest = Merge(PatternedBinding);
        var timing = new TimingOut(1);

        var result = ManifestReader.Read(manifest, "fake", NewPackage(manifest, "fake"), Bounds, timing);

        Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}")));

        // The short probe, timed out and tried once more warm; then the long probe.
        Assert.Equal(3, timing.Calls);
    }

    /// <summary>
    /// `\Z` is the end of the value to the engine and the letter Z to ECMA-262, so a binding that writes it has no one
    /// meaning. The package is refused at the pattern, as any pattern the dialect cannot run is, and the sentence names
    /// the escape.
    /// </summary>
    [Fact]
    public void A_binding_pattern_with_an_escape_that_means_two_things_refuses_the_package_at_the_pattern()
    {
        var result = Read(Merge("binding:\n  type: object\n  properties:\n    workspace:\n      type: string\n      pattern: '^[a-z]+\\Z'\n"));

        Assert.Null(result.Manifest);
        var problem = Assert.Single(result.Problems);
        Assert.Equal(("field_invalid", "binding#/properties/workspace/pattern"), (problem.Code, problem.Path));
        Assert.Contains(@"`\Z`", problem.Message, StringComparison.Ordinal);
        Assert.Contains("ECMA-262", problem.Message, StringComparison.Ordinal);
    }

    private const string PatternedBinding = "binding:\n  type: object\n  properties:\n    workspace:\n      type: string\n      pattern: \"^[a-z]+$\"\n";

    [Fact]
    public void A_binding_schema_says_what_a_route_to_this_plugin_must_carry()
    {
        var result = Read(Merge("""
            binding:
              type: object
              additionalProperties: false
              required: [workspace]
              properties:
                workspace:
                  type: string
                  minLength: 1

            """));

        Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}")));
        var binding = result.Manifest!.Binding;
        Assert.NotNull(binding);
        Assert.Equal("object", binding["type"]!.GetValue<string>());
        Assert.Equal("string", binding["properties"]!["workspace"]!["type"]!.GetValue<string>());

        // The key is optional and adds nothing an older runtime has to understand, so the version does not move.
        Assert.Equal(1, PluginProtocol.ManifestVersion);
    }

    /// <summary>
    /// A binding's patterns are the plugin author's, read through the same validator as the operation documents, so
    /// the end of a value means the same thing in both: a workspace name with a newline after it is not a name.
    /// </summary>
    [Fact]
    public void A_binding_pattern_that_ends_the_value_refuses_a_trailing_newline_when_a_route_is_measured_against_it()
    {
        var result = Read(Merge("""
            binding:
              type: object
              required: [workspace]
              properties:
                workspace:
                  type: string
                  pattern: "^[a-z0-9-]+$"

            """));

        Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}")));
        var binding = result.Manifest!.Binding!;

        Assert.Empty(SchemaValidator.Validate(new JsonObject { ["workspace"] = "acme-sales" }, binding));
        var problem = Assert.Single(SchemaValidator.Validate(new JsonObject { ["workspace"] = "acme-sales\n" }, binding));
        Assert.Equal("/workspace", problem.Pointer);
        Assert.Equal("pattern", problem.Reason);
    }

    [Fact]
    public void A_manifest_without_a_binding_asks_a_route_for_nothing()
    {
        var result = Read(TestPlugins.Manifest("fake"));

        Assert.True(result.IsValid);
        Assert.Null(result.Manifest!.Binding);
    }

    [Theory]
    [InlineData("access_token")]
    [InlineData("client_secret")]
    [InlineData("Password")]
    [InlineData("passwd")]
    [InlineData("api_key")]
    [InlineData("apikey")]
    [InlineData("credentials")]
    [InlineData("private_key")]
    [InlineData("authorization")]
    [InlineData("bearer_jwt")]
    [InlineData("cookie")]
    public void A_binding_may_not_declare_a_property_whose_name_reads_like_a_credential(string property)
    {
        var result = Read(Merge($"binding:\n  type: object\n  properties:\n    {property}:\n      type: string\n"));

        var problem = Assert.Single(result.Problems);
        Assert.Equal("binding_secret_like", problem.Code);
        Assert.Equal($"binding#/properties/{property}", problem.Path);
        Assert.Contains(property, problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_credential_rule_reaches_every_depth_and_a_name_that_is_only_required()
    {
        // A nested definition and a bare `required` entry are both ways of saying a route must carry a field,
        // so neither is a place the rule can be walked around.
        var result = Read(Merge("""
            binding:
              type: object
              properties:
                account:
                  $ref: "#/$defs/account"
              required: [api_key]
              $defs:
                account:
                  type: object
                  properties:
                    secret_name:
                      type: string

            """));

        Assert.Equal(
            ["binding#/$defs/account/properties/secret_name", "binding#/required/0"],
            result.Problems.Where(p => p.Code == "binding_secret_like").Select(p => p.Path).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The grant and the denylist are one rule. A plugin may not <c>set</c> a loader or interpreter hook for a
    /// program it starts; being <c>handed</c> one reaches the same child through a different door, because a
    /// granted name is copied out of the runtime's own environment into every child that plugin starts.
    /// </summary>
    [Theory]
    [InlineData("LD_PRELOAD")]
    [InlineData("LD_LIBRARY_PATH")]
    [InlineData("DYLD_INSERT_LIBRARIES")]
    [InlineData("NODE_OPTIONS")]
    [InlineData("DOTNET_STARTUP_HOOKS")]
    [InlineData("PYTHONPATH")]
    [InlineData("JAVA_TOOL_OPTIONS")]
    [InlineData("PATH")]
    public void A_plugin_may_not_be_granted_a_variable_it_may_not_set(string name)
    {
        var result = Read(Merge($"capabilities:\n  env:\n    variables: [{name}]\n"));

        var problem = Assert.Single(result.Problems);
        Assert.Equal("field_invalid", problem.Code);
        Assert.Equal("capabilities.env.variables[0]", problem.Path);
        Assert.Contains(name, problem.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A name ending in a line break. `$` matches before a trailing one, so the name rule accepted it and the
    /// denylist — which compares whole names — did not recognise it: the anchor is `\z`. The escape is written
    /// out so that the string the rule is handed really ends in a line break.
    /// </summary>
    [Theory]
    [InlineData("TOKEN")]
    [InlineData("NODE_OPTIONS")]
    public void A_variable_name_with_a_line_break_after_it_is_not_a_name(string stem)
    {
        var result = Read(Merge($"capabilities:\n  env:\n    variables: [\"{stem}\\n\"]\n"));

        var problem = Assert.Single(result.Problems);
        Assert.Equal("variable_name_invalid", problem.Code);
        Assert.Equal("capabilities.env.variables[0]", problem.Path);
    }

    [Fact]
    public void A_variable_of_a_runtime_that_has_hooks_is_still_a_plugin_s_to_be_granted()
    {
        var result = Read(Merge("capabilities:\n  env:\n    variables: [NODE_ENV, DOTNET_NOLOGO]\n"));

        Assert.True(result.IsValid, string.Join("; ", result.Problems.Select(p => $"{p.Path}: {p.Code}")));
        Assert.Equal(["NODE_ENV", "DOTNET_NOLOGO"], result.Manifest!.Capabilities.Env!.Variables);
    }

    /// <summary>
    /// The credential rule walks the schema's own nodes, so its budget has to be the budget of the document it
    /// walks. It was measured against the dialect's nesting limit instead, which counts schema levels — about
    /// two nodes each — so the scan would have stopped around halfway down a schema the dialect accepts. Nothing
    /// could reach that today only because the manifest reader stops a deeper document first: one cap covering a
    /// different cap's mistake. The schema is built here rather than written out, and it is as deep as a manifest
    /// can carry, so a later change to the nesting limit widens the scan with it rather than opening a gap.
    /// </summary>
    [Fact]
    public void The_credential_rule_reaches_the_bottom_of_the_deepest_binding_a_manifest_can_carry()
    {
        var (fragment, pointer) = DeepBinding("client_secret");

        var result = Read(Merge(fragment));

        var problem = Assert.Single(result.Problems);
        Assert.Equal("binding_secret_like", problem.Code);
        Assert.Equal(pointer, problem.Path);
    }

    /// <summary>
    /// A binding nested as deep as the reader will take it, with a credential-shaped property at the bottom. The
    /// document node is level 1, `binding` is 2 and its `properties` is 3; every schema level after that costs
    /// two nodes — `properties`, then the name under it — and the `type` scalar at the bottom costs one more. So
    /// the levels are counted from the reader's own limit rather than guessed at.
    /// </summary>
    private static (string Fragment, string Pointer) DeepBinding(string leaf)
    {
        var levels = (YamlToJson.MaxDepth - 3) / 2;
        var yaml = new System.Text.StringBuilder("binding:\n  type: object\n");
        var pointer = new System.Text.StringBuilder("binding#");
        var indent = 2;

        for (var level = 0; level < levels; level++)
        {
            var name = level == levels - 1 ? leaf : "step" + level.ToString(System.Globalization.CultureInfo.InvariantCulture);
            yaml.Append(' ', indent).Append("properties:\n");
            yaml.Append(' ', indent + 2).Append(name).Append(":\n");
            yaml.Append(' ', indent + 4).Append("type: object\n");
            pointer.Append("/properties/").Append(name);
            indent += 4;
        }

        return (yaml.ToString(), pointer.ToString());
    }

    /// <summary>
    /// A binding schema past the size the dialect reads at all. The document is built here rather than written
    /// out, because what is being proved is that the reader weighs a stranger's schema before applying it — and a
    /// schema that size is not something anyone writes by hand.
    /// </summary>
    [Fact]
    public void A_binding_schema_larger_than_the_dialect_reads_is_refused()
    {
        // The cap is on the schema the reader hands the dialect check, not on the YAML that expressed it, and the
        // two are within a few per cent of each other — so the document is grown to twice the cap rather than
        // counted to the byte, which would only be arithmetic about a spelling.
        var yaml = new System.Text.StringBuilder("binding:\n  type: object\n  properties:\n");
        for (var index = 0; yaml.Length <= 2 * SchemaValidator.MaxSchemaBytes; index++)
        {
            yaml.Append("    a_property_named_at_length_so_the_document_grows_")
                .Append(index.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(":\n      type: string\n");
        }

        var result = Read(Merge(yaml.ToString()));

        var problem = Assert.Single(result.Problems);
        Assert.Equal("field_invalid", problem.Code);
        Assert.Equal("binding", problem.Path);
        Assert.Contains(SchemaValidator.MaxSchemaBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_manifest_in_the_wrong_directory_is_not_that_plugin()
    {
        var result = Read(TestPlugins.Manifest("other"), directoryName: "other");
        Assert.True(result.IsValid);

        var mismatch = ManifestReader.Read(TestPlugins.Manifest("other"), "fake", NewPackage(TestPlugins.Manifest("other"), "fake"), Bounds);

        Assert.Equal("id_mismatch", Assert.Single(mismatch.Problems).Code);
        Assert.Equal("id", Assert.Single(mismatch.Problems).Path);
    }

    [Fact]
    public void Every_problem_is_reported_at_once_rather_than_the_first()
    {
        var result = Read("""
            manifest_version: 1
            id: Bad
            version: 1.0
            kind: bogus
            contracts:
              protocol: [1]
              operations: [1]
            operations: [echo.run]
            """);

        Assert.Null(result.Manifest);
        Assert.Equal(
            ["field_invalid", "kind_invalid", "version_invalid"],
            result.Problems.Select(p => p.Code).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_notification_plugin_declares_no_operations()
    {
        var valid = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
            """);

        Assert.True(valid.IsValid, string.Join("; ", valid.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
        Assert.Equal(PluginKind.Notification, valid.Manifest!.Kind);
        Assert.Empty(valid.Manifest.Operations);
        Assert.Empty(valid.Manifest.Contracts.Operations);

        var refused = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
            operations: [notify.send]
            """);

        Assert.Equal("operations_not_allowed", Assert.Single(refused.Problems).Code);
        Assert.Equal("operations", Assert.Single(refused.Problems).Path);
    }

    /// <summary>
    /// A notification plugin says which version of the delivery contract it speaks where a provider says which
    /// operation contract it speaks: version 1 loads, and a version this runtime does not speak is refused as before.
    /// </summary>
    [Fact]
    public void A_notification_plugin_declares_the_delivery_contract_it_speaks()
    {
        var speaks = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
              operations: [1]
            """);

        Assert.True(speaks.IsValid, string.Join("; ", speaks.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
        Assert.Equal([1], speaks.Manifest!.Contracts.Operations);

        var unknown = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
              operations: [2]
            """);

        Assert.Equal("contract_unsupported", Assert.Single(unknown.Problems).Code);
    }

    /// <summary>
    /// A provider says it reads its accounts' events by declaring the events contract it speaks, beside the operation
    /// contract; one that declares nothing reads none. Saying nothing is the default every manifest written before the
    /// key existed keeps.
    /// </summary>
    [Fact]
    public void A_provider_may_declare_the_events_contract_it_speaks()
    {
        var reads = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: provider
            contracts:
              protocol: [1]
              operations: [1]
              events: [1]
            operations: [campaign.get]
            """);

        Assert.True(reads.IsValid, string.Join("; ", reads.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
        Assert.Equal([1], reads.Manifest!.Contracts.Events);
        Assert.True(reads.Manifest.ReadsEvents);

        var silent = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: provider
            contracts:
              protocol: [1]
              operations: [1]
            operations: [campaign.get]
            """);

        Assert.True(silent.IsValid, string.Join("; ", silent.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
        Assert.Empty(silent.Manifest!.Contracts.Events);
        Assert.False(silent.Manifest.ReadsEvents);
    }

    [Fact]
    public void An_events_list_without_a_version_this_runtime_speaks_is_contract_unsupported()
    {
        var unknown = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: provider
            contracts:
              protocol: [1]
              operations: [1]
              events: [2]
            operations: [campaign.get]
            """);

        var problem = Assert.Single(unknown.Problems);
        Assert.Equal("contract_unsupported", problem.Code);
        Assert.Equal("contracts.events", problem.Path);
    }

    /// <summary>
    /// A notification plugin delivers pointers and reads no account, so a declaration of the events contract on one is a
    /// mistake in the package, said by a code of its own rather than taken as a reader nobody would ever invoke.
    /// </summary>
    [Fact]
    public void A_notification_plugin_declaring_the_events_contract_is_refused_as_events_not_allowed()
    {
        var refused = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
              operations: [1]
              events: [1]
            """);

        var problem = Assert.Single(refused.Problems);
        Assert.Equal("events_not_allowed", problem.Code);
        Assert.Equal("contracts.events", problem.Path);
    }

    /// <summary>
    /// A provider says it sends a person's feedback by the feedback contract's version, and one that says nothing sends
    /// none. Breaks if the key is refused as unknown, read from the wrong place, or taken as said where it is absent.
    /// </summary>
    [Fact]
    public void A_provider_declares_the_feedback_contract_it_speaks_and_one_that_does_not_sends_no_feedback()
    {
        var sends = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: provider
            contracts:
              protocol: [1]
              operations: [1]
              feedback: [1]
            operations: [campaign.get]
            """);

        Assert.True(sends.IsValid, string.Join("; ", sends.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
        Assert.Equal([1], sends.Manifest!.Contracts.Feedback);
        Assert.True(sends.Manifest.SendsFeedback);

        var silent = Read("""
            manifest_version: 1
            id: fake
            version: 1.0.0
            kind: provider
            contracts:
              protocol: [1]
              operations: [1]
            operations: [campaign.get]
            """);

        Assert.True(silent.IsValid, string.Join("; ", silent.Problems.Select(p => $"{p.Path}: {p.Code}: {p.Message}")));
        Assert.Empty(silent.Manifest!.Contracts.Feedback);
        Assert.False(silent.Manifest.SendsFeedback);
    }

    /// <summary>
    /// Feedback goes under a person's account at a provider, so only a provider sends it: a notification plugin or a
    /// subscriber declaring the contract is a mistake in the package. Breaks if either is loaded as a sender nobody
    /// would invoke, or if a version this build does not speak passes.
    /// </summary>
    [Theory]
    [InlineData("kind: notification\ncontracts:\n  protocol: [1]\n  operations: [1]\n  feedback: [1]\n", "field_invalid")]
    [InlineData("kind: subscriber\ncontracts:\n  protocol: [1]\n  feedback: [1]\nsubscriptions: [workitem_failed]\n", "field_invalid")]
    [InlineData("kind: provider\ncontracts:\n  protocol: [1]\n  operations: [1]\n  feedback: [2]\noperations: [campaign.get]\n", "contract_unsupported")]
    public void The_feedback_contract_is_a_provider_s_in_a_version_this_build_speaks(string rest, string code)
    {
        var refused = Read("manifest_version: 1\nid: fake\nversion: 1.0.0\n" + rest);

        var problem = Assert.Single(refused.Problems);
        Assert.Equal(code, problem.Code);
        Assert.Equal("contracts.feedback", problem.Path);
    }

    [Fact]
    public void A_document_that_is_not_a_mapping_of_fields_is_not_a_manifest()
    {
        var result = Read("- one\n- two\n");

        Assert.Equal("yaml_invalid", Assert.Single(result.Problems).Code);
    }

    [Fact]
    public void Broken_yaml_is_reported_where_it_broke()
    {
        var result = Read("manifest_version: 1\nid: [x\n");

        var problem = Assert.Single(result.Problems);
        Assert.Equal("yaml_invalid", problem.Code);
        Assert.Matches(@"^plugin\.yaml#\d+:\d+$", problem.Path);
    }

    [Fact]
    public void A_free_text_field_is_capped_rather_than_carried()
    {
        var tooLong = Read(Merge("name: " + new string('a', 101) + "\n"));
        Assert.Equal("field_invalid", Assert.Single(tooLong.Problems).Code);
        Assert.Equal("name", Assert.Single(tooLong.Problems).Path);

        var described = Read(Merge("name: Fake provider\ndescription: What it does.\n"));
        Assert.True(described.IsValid);
        Assert.Equal("Fake provider", described.Manifest!.Name);
        Assert.Equal("What it does.", described.Manifest.Description);
    }

    [Fact]
    public void The_bounds_of_the_installation_cap_what_a_manifest_may_ask_for()
    {
        var narrow = new ManifestBounds(10_000, 64);
        var manifest = Merge("limits:\n  timeout_ms: 30000\n");

        var result = ManifestReader.Read(manifest, "fake", NewPackage(manifest, "fake"), narrow);

        Assert.Equal("field_invalid", Assert.Single(result.Problems).Code);
        Assert.Equal("limits.timeout_ms", Assert.Single(result.Problems).Path);
    }

    /// <summary>Every place a rule reads a value, including the ones only reachable inside a list item.</summary>
    private static readonly string[] ReadableFields =
    [
        "manifest_version", "id", "version", "kind", "name", "description", "homepage",
        "contracts", "contracts.protocol", "contracts.operations", "operations",
        "entry", "entry.module", "entry.function",
        "capabilities", "capabilities.exec", "capabilities.exec.executables",
        "capabilities.http", "capabilities.http.hosts", "capabilities.http.any_granted_host",
        "capabilities.env", "capabilities.env.variables",
        "capabilities.files", "capabilities.files.append",
        "capabilities.api",
        "limits", "limits.timeout_ms", "limits.memory_mb",
        "binding", "binding.type", "binding.properties", "binding.required",
        "subscriptions",
    ];

    /// <summary>
    /// Shapes a rule might be handed instead of what it expects. Each one is written to look plausible rather than
    /// obviously wrong, because an implausible value is stopped by an earlier rule and never reaches the read that
    /// matters: `type: [object, "null"]` is good JSON Schema and good dialect, which is exactly why it got past
    /// everything and reached a typed read that could not take a list.
    /// </summary>
    private static readonly string[] WrongShapes = ["[object, \"null\"]", "{ type: object }", "7", "\"object\"", "true", "~"];

    /// <summary>The same question for the places a generated fragment cannot reach: inside a list.</summary>
    private static readonly string[] WrongShapesInLists =
    [
        "operations: [[a, b]]\n",
        "contracts:\n  protocol: [[1]]\n  operations: [1]\n",
        "capabilities:\n  exec:\n    executables:\n      - name: [provider-cli, other]\n",
        "capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        min_version: [1, 2]\n",
        "capabilities:\n  exec:\n    executables:\n      - name: provider-cli\n        version_command: { a: 1 }\n",
        "capabilities:\n  http:\n    hosts: [[api.example.test]]\n",
        "capabilities:\n  env:\n    variables: [{ a: 1 }]\n",
        "capabilities:\n  api: [[read]]\n",
        "binding:\n  type: object\n  required: [[workspace]]\n",
        "binding:\n  type: object\n  properties:\n    workspace: [a, b]\n",
        "subscriptions: [[workitem_failed], { a: 1 }]\n",
    ];

    /// <summary>
    /// The rule the whole reader is held to: no manifest, however malformed, makes it throw. Every bad value comes
    /// back as a code at a path. A reader that throws takes the whole load with it — the reload answers 500 and a
    /// package present when the runtime starts empties the registry with nothing naming the package at fault — so
    /// this holds every place a rule reads a value, not only the ones a case above happens to name.
    /// </summary>
    [Fact]
    [Critical(Family.R1, "the reader never throws")]
    public void No_manifest_however_malformed_makes_the_reader_throw()
    {
        var root = NewPackage(TestPlugins.Manifest("fake"), "fake");

        foreach (var (field, shape, manifest) in Malformed())
        {
            ManifestReadResult? result = null;
            var thrown = Record.Exception(() => result = ManifestReader.Read(manifest, "fake", root, Bounds));

            Assert.True(thrown is null, $"this manifest made the reader throw {thrown?.GetType().Name}: {thrown?.Message}\n\n{manifest}");

            // Not throwing is half the claim. A case that stopped reaching the read it was written for would go
            // on passing silently, so each one has to be refused as well — except where the shape it was handed
            // happens to be a legitimate value for that field, which is a fact about the field and not a gap.
            Assert.True(
                result!.Problems.Count > 0 || Acceptable.Contains((field, shape)),
                $"`{field}: {shape}` was accepted, so that case no longer reaches the rule it was written for:\n\n{manifest}");
        }
    }

    /// <summary>
    /// The generated pairs that are, for their field, perfectly good values rather than malformed ones: three
    /// free-text fields may be the word "object", a list of two hosts named `object` and `null` is a list of two
    /// perfectly ordinary host names, and an empty YAML value means the optional field is absent. Spelled out
    /// pair by pair so that a case which starts passing for any other reason is still caught.
    /// </summary>
    private static readonly HashSet<(string Field, string Shape)> Acceptable =
    [
        .. new[] { "name", "description", "entry.function" }.Select(field => (field, "\"object\"")),
        .. ReadableFields.Select(field => (field, "~")),
        ("capabilities.http.hosts", "[object, \"null\"]"),
        ("capabilities.files.append", "true"),

        // A binding of `type: object` — written either way round — is exactly what a binding is.
        ("binding", "{ type: object }"),
        ("binding.type", "\"object\""),
    ];

    private static IEnumerable<(string Field, string Shape, string Manifest)> Malformed()
    {
        foreach (var field in ReadableFields)
        {
            foreach (var shape in WrongShapes)
            {
                yield return (field, shape, Merge(Nested(field, shape)));
            }
        }

        foreach (var fragment in WrongShapesInLists)
        {
            yield return (fragment, "as written", Merge(fragment));
        }
    }

    /// <summary>A dotted field path and a value, written back out as the nested YAML mapping it stands for.</summary>
    private static string Nested(string field, string shape)
    {
        var segments = field.Split('.');
        var fragment = new System.Text.StringBuilder();
        for (var level = 0; level < segments.Length - 1; level++)
        {
            fragment.Append(' ', level * 2).Append(segments[level]).Append(":\n");
        }

        return fragment.Append(' ', (segments.Length - 1) * 2).Append(segments[^1]).Append(": ").Append(shape).Append('\n').ToString();
    }

    /// <summary>Replaces the base manifest's lines that the fragment redefines, then appends the rest.</summary>
    private static string Merge(string fragment)
    {
        var baseText = TestPlugins.Manifest("fake");
        if (fragment.StartsWith("manifest_version:", StringComparison.Ordinal) || fragment.StartsWith("id: fake\nversion", StringComparison.Ordinal))
        {
            return fragment;
        }

        var key = fragment.Split(':')[0];
        var lines = baseText.ReplaceLineEndings("\n").Split('\n').ToList();
        var index = lines.FindIndex(line => line.StartsWith(key + ":", StringComparison.Ordinal));
        if (index >= 0)
        {
            var end = index + 1;
            while (end < lines.Count && lines[end].StartsWith(' '))
            {
                end++;
            }

            lines.RemoveRange(index, end - index);
        }

        return string.Join('\n', lines).TrimEnd('\n') + "\n" + fragment;
    }

    private ManifestReadResult Read(string manifest, string directoryName = "fake") =>
        ManifestReader.Read(manifest, directoryName, NewPackage(manifest, directoryName), Bounds);

    private string NewPackage(string manifest, string directoryName)
    {
        // The package outlives the read only as long as the test needs it; the reader touches the entry module
        // and nothing else, so a directory in this test's own tree is enough — and the tree is deleted when the
        // test ends, which is why this is an instance and not a static.
        var root = _tree.NewDirectory(directoryName);
        File.WriteAllText(Path.Combine(root, "plugin.yaml"), manifest);
        File.WriteAllText(Path.Combine(root, "main.js"), "export function invoke() { return { result: {} }; }");
        return root;
    }

    public void Dispose()
    {
        _tree.Dispose();
        GC.SuppressFinalize(this);
    }
}
