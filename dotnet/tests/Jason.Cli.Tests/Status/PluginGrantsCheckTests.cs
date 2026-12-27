using Jason.Cli.Status;
using Jason.Contracts.Plugins;

namespace Jason.Cli.Tests.Status;

/// <summary>
/// jason status names each plugin that asks for a capability and is granted nothing of it, by its id and the
/// capability's key under Plugins:Grants, from the same plugin.list answer the availability check reads. Optional, and
/// never deciding readiness: such a plugin runs without what it is not granted. Where it is granted a journal kind too, a
/// line it fails on is not handed to the subscribers after it, so the fact names them and how the lines come again.
/// </summary>
public class PluginGrantsCheckTests
{
    private const string Name = "plugin_grants";

    private const string Tail =
        " Such a plugin runs without what it is not granted, and nothing else stops, so this check never decides readiness."
        + " `jason plugin list --human` says what each asks for and the `jason plugin grant` command that grants it,"
        + " in force at once.";

    /// <summary>How a line that ended at such a plugin comes to the others, said after the plugins it is kept from.</summary>
    private const string Again =
        " Once it is granted, `jason subscription rewind --kind <kind> --since <moment> --actor human:<Name>` hands the kind's lines"
        + " from that moment on again, to every subscriber of the kind. This check never decides readiness."
        + " `jason plugin list --human` says what each asks for and the `jason plugin grant` command that grants it,"
        + " in force at once.";

    private const string Ends =
        " Such a plugin runs without what it is not granted. Where it fails on a line of a journal kind for want of a grant, the line"
        + " ends there, and the subscribers after it are not handed it";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_plugin_granted_nothing_of_what_it_asks_is_named_by_its_keys_and_the_installation_stays_ready()
    {
        using var dir = new TempPaths();
        StatusCommandTests.Running(dir, registry: Registry(Plugin("reply", exec: ["reply"], http: ["api.example.com"])));
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["status"], StatusCommandTests.Machine(dir, output), Ct);

        var report = StatusCommandTests.Read(output);
        var check = Assert.Single(report.Checks, c => c.Name == Name);
        Assert.Equal(CheckState.Failed, check.State);
        Assert.False(check.Required);
        Assert.Equal("reply is granted nothing it asks for under Exec, Http." + Tail, check.Fact);
        Assert.Null(check.Fix);
        Assert.True(report.Ready);
        Assert.Equal(ExitCodes.Success, exit);
    }

    /// <summary>
    /// The fact carries ids and keys and nothing a manifest names: neither the program a plugin runs nor the host it
    /// reaches, which <c>jason plugin list --human</c> says beside the key.
    /// </summary>
    [Fact]
    public async Task The_fact_names_no_program_and_no_host_the_manifest_asks_for()
    {
        var check = await CheckAsync(Registry(Plugin("reply", exec: ["SENTINEL_PROGRAM"], http: ["sentinel.example.com"])));

        Assert.DoesNotContain("SENTINEL_PROGRAM", check.Fact, StringComparison.Ordinal);
        Assert.DoesNotContain("sentinel.example.com", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>A capability granted part of what it asks for is granted something, so the plugin is not named for it.</summary>
    [Fact]
    public async Task A_capability_granted_part_of_what_it_asks_is_not_named()
    {
        var check = await CheckAsync(Registry(
            Plugin("reply", exec: ["reply", "node"], execGranted: ["reply"], http: ["api.example.com"]),
            Plugin("relay", exec: ["relay"], execGranted: ["relay"])));

        Assert.Equal("reply is granted nothing it asks for under Http." + Tail, check.Fact);
    }

    /// <summary>
    /// A plugin the machine holds back is granted what the settings say all the same, since the grants are resolved before
    /// its status is decided: the fresh installation whose program is not found yet and that is granted nothing is named
    /// here too, beside the availability check that names its problems, so one report says both.
    /// </summary>
    [Fact]
    public async Task An_unavailable_plugin_granted_nothing_is_named_too()
    {
        var check = await CheckAsync(Registry(Plugin("reply", exec: ["reply"], status: PluginStatus.Unavailable)));

        Assert.Equal(CheckState.Failed, check.State);
        Assert.Equal("reply is granted nothing it asks for under Exec." + Tail, check.Fact);
    }

    /// <summary>
    /// A subscriber that lacks a grant keeps a line it fails on from the subscribers after it in the order of a kind they
    /// share: the fact names those alone, not one before it, says how the lines come again, and never says that nothing else stops.
    /// </summary>
    [Fact]
    public async Task A_subscriber_that_lacks_a_grant_names_the_subscribers_after_it_and_the_rewind()
    {
        var check = await CheckAsync(
            Registry(Subscriber("crm", lacks: true), Subscriber("auditor"), Subscriber("forwarder"), Subscriber("recorder")),
            ("suppression_added", ["auditor", "crm", "recorder", "forwarder"]),
            ("workitem_failed", ["crm", "forwarder"]),
            ("campaign_created", ["recorder"]));

        Assert.Equal(CheckState.Failed, check.State);
        Assert.Equal("crm is granted nothing it asks for under Http." + Ends + ": after crm, forwarder, recorder." + Again, check.Fact);
    }

    /// <summary>
    /// Nobody is kept from a line by a plugin that is last in every order, by one granted no kind, or by an unavailable one,
    /// whose kinds wait instead, as the availability check says: there the sentence that nothing else stops stays.
    /// </summary>
    [Theory]
    [InlineData("last in the order")]
    [InlineData("granted no kind")]
    [InlineData("unavailable")]
    public async Task A_plugin_no_subscriber_is_kept_from_a_line_by_keeps_the_present_sentence(string shape)
    {
        var crm = shape switch
        {
            "granted no kind" => Plugin("crm", http: ["api.example.com"]),
            "unavailable" => Subscriber("crm", lacks: true) with { Status = PluginStatus.Unavailable },
            _ => Subscriber("crm", lacks: true),
        };
        string[] order = shape == "last in the order" ? ["forwarder", "crm"] : ["crm", "forwarder"];

        var check = await CheckAsync(Registry(crm, Subscriber("forwarder")), ("suppression_added", order), ("workitem_failed", order));

        Assert.Equal("crm is granted nothing it asks for under Http." + Tail, check.Fact);
    }

    /// <summary>Where the runtime does not say its orders, nobody is named, and the fact says which command shows them.</summary>
    [Fact]
    public async Task Where_the_order_is_not_known_the_fact_names_the_command_that_shows_it()
    {
        var check = await CheckAsync(Registry(Subscriber("crm", lacks: true), Subscriber("forwarder")));

        Assert.Equal("crm is granted nothing it asks for under Http." + Ends + ": after crm, the ones `jason subscription list` shows after it." + Again, check.Fact);
    }

    /// <summary>Each such plugin is named with its own; past ten the subscribers are counted, and an id no package can have is counted, never quoted.</summary>
    [Fact]
    public async Task Each_such_plugin_is_named_with_the_subscribers_after_it_and_they_are_named_to_ten()
    {
        var many = Enumerable.Range(0, 11).Select(n => $"plugin-{n:D2}").ToArray();
        var check = await CheckAsync(
            Registry(Subscriber("crm", lacks: true), Subscriber("relay", lacks: true)),
            ("suppression_added", ["crm", .. many, "Not An Id"]),
            ("workitem_failed", ["relay", "forwarder"]));

        Assert.Contains(Ends + $": after crm, {string.Join(", ", many.Take(10))} and 2 more; after relay, forwarder." + Again, check.Fact, StringComparison.Ordinal);
        Assert.DoesNotContain("Not An Id", check.Fact, StringComparison.Ordinal);
    }

    /// <summary>
    /// A variable the manifest declares as the stand-in of a setting that holds a value is not asked for, the rule
    /// <c>plugin list --human</c> keeps: the token kept in the settings, or in a <c>JASON_</c> variable, needs no grant of
    /// the variable. A variable no set setting stands behind is still named under <c>Env</c>.
    /// </summary>
    [Fact]
    public async Task A_variable_whose_setting_holds_a_value_is_not_named()
    {
        var settled = Plugin("pipedrive") with
        {
            Capabilities = new PluginCapabilitiesDto(null, null, new ListCapabilityDto(["PIPEDRIVE_API_TOKEN"], [])),
            Config = Token(set: ["Token"]),
        };
        var unsettled = settled with { Id = "hubspot", Config = Token(set: []) };

        Assert.Equal(CheckState.Ok, (await CheckAsync(Registry(settled))).State);
        Assert.Equal("hubspot is granted nothing it asks for under Env." + Tail, (await CheckAsync(Registry(settled, unsettled))).Fact);
    }

    private static PluginConfigDto Token(string[] set) => new(
        [new PluginConfigEntryDto("token", "API token", Secret: true, Required: true, null, "PIPEDRIVE_API_TOKEN", null, null)],
        set,
        [],
        set.Length > 0 ? [] : ["token"]);

    [Fact]
    public async Task Plugins_granted_something_of_each_capability_are_ok()
    {
        var check = await CheckAsync(Registry(Plugin("reply", exec: ["reply"], execGranted: ["reply"]), Plugin("quiet")));

        Assert.Equal(CheckState.Ok, check.State);
        Assert.Equal("Every plugin is granted something of each capability it asks for.", check.Fact);
    }

    [Fact]
    public async Task No_plugin_at_all_is_absent()
    {
        var check = await CheckAsync(Registry());

        Assert.Equal(CheckState.Absent, check.State);
        Assert.Equal("No plugin is installed, so none waits for a grant.", check.Fact);
    }

    [Fact]
    public async Task More_plugins_than_ten_are_named_to_ten_and_the_rest_counted()
    {
        var check = await CheckAsync(Registry([.. Enumerable.Range(0, 12).Select(n => Plugin($"plugin-{n:D2}", exec: ["vendor"]))]));

        var named = string.Join(" ", Enumerable.Range(0, 10).Select(n => $"plugin-{n:D2} is granted nothing it asks for under Exec."));
        Assert.Equal(named + " 2 more plugins are granted nothing they ask for." + Tail, check.Fact);
    }

    [Fact]
    public async Task An_id_no_package_can_have_is_not_quoted()
    {
        var check = await CheckAsync(Registry(Plugin("Not An Id", exec: ["vendor"])));

        Assert.StartsWith("A plugin whose id no package can have is granted nothing it asks for under Exec.", check.Fact, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plugin_list_that_does_not_answer_is_unknown()
    {
        using var dir = new TempPaths();
        StatusCommandTests.Running(dir);
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["status"], StatusCommandTests.Machine(dir, output), Ct);

        var report = StatusCommandTests.Read(output);
        var check = Assert.Single(report.Checks, c => c.Name == Name);
        Assert.Equal(CheckState.Unknown, check.State);
        Assert.Equal("plugin.list did not answer, so what each plugin is granted is not known.", check.Fact);
        Assert.True(report.Ready);
        Assert.Equal(ExitCodes.Success, exit);
    }

    [Fact]
    public async Task A_runtime_that_did_not_answer_was_not_asked()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        await CliApp.RunAsync(["status"], StatusCommandTests.Machine(dir, output), Ct);

        var check = Assert.Single(StatusCommandTests.Read(output).Checks, c => c.Name == Name);
        Assert.Equal(CheckState.Unknown, check.State);
        Assert.Equal("The runtime did not answer, so what its plugins are granted was not asked.", check.Fact);
        Assert.False(check.Required);
    }

    [Fact]
    public async Task The_check_follows_the_subscriptions_check()
    {
        using var dir = new TempPaths();
        StatusCommandTests.Running(dir);
        var output = new StringWriter();
        await CliApp.RunAsync(["status"], StatusCommandTests.Machine(dir, output), Ct);

        var names = StatusCommandTests.Read(output).Checks.Select(c => c.Name).ToList();
        Assert.Equal(names.IndexOf("plugin_subscriptions") + 1, names.IndexOf(Name));
    }

    [Fact]
    public async Task Help_publishes_the_check_as_optional_and_what_it_names()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        await CliApp.RunAsync(["status", "--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), Ct);

        var text = string.Join(' ', output.ToString().Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        var optional = text.IndexOf("Optional — absent never fails:", StringComparison.Ordinal);
        Assert.True(optional >= 0, text);
        Assert.True(text.IndexOf("every plugin is granted something of each capability it asks for", StringComparison.Ordinal) > optional, text);
        Assert.Contains(
            "The grants check names each plugin that asks for a capability and is granted nothing of it, by its id and the capability's key under Plugins:Grants",
            text,
            StringComparison.Ordinal);
        Assert.Contains("the line ends there: the subscribers after it in the kind's order are not handed it, and the check names them", text, StringComparison.Ordinal);
        Assert.Contains("'jason subscription rewind' hands the kind's lines again, to every subscriber of the kind", text, StringComparison.Ordinal);
        Assert.Contains(
            "A variable the manifest declares as the stand-in of a setting that holds a value is not asked for: the plugin reads the setting first.",
            text,
            StringComparison.Ordinal);
    }

    /// <summary>A plugin granted two journal kinds, which asks for a host and is granted none where it <paramref name="lacks"/> one.</summary>
    private static PluginDto Subscriber(string id, bool lacks = false)
    {
        var plugin = Plugin(id, http: lacks ? ["api.example.com"] : null);
        string[] kinds = ["suppression_added", "workitem_failed"];
        return plugin with { Capabilities = plugin.Capabilities with { Subscriptions = new ListCapabilityDto(kinds, kinds) } };
    }

    private static async Task<StatusCheck> CheckAsync(PluginRegistryDto registry, params (string Kind, string[] Ids)[] chains)
    {
        using var dir = new TempPaths();
        StatusCommandTests.Running(dir, registry: registry);
        if (chains.Length > 0)
        {
            StatusCommandTests.Chains(dir, chains);
        }

        var output = new StringWriter();
        await CliApp.RunAsync(["status"], StatusCommandTests.Machine(dir, output), Ct);

        return Assert.Single(StatusCommandTests.Read(output).Checks, c => c.Name == Name);
    }

    private static PluginRegistryDto Registry(params PluginDto[] plugins) => new(
        new SnapshotDto("snp_01J4", DateTimeOffset.UnixEpoch, SnapshotSource.Startup, plugins.Length),
        "rts_01J4",
        plugins,
        null,
        Activated: true);

    private static PluginDto Plugin(
        string id,
        string[]? exec = null,
        string[]? execGranted = null,
        string[]? http = null,
        PluginStatus status = PluginStatus.Valid) => new(
        id,
        "1.0.0",
        PluginKind.Provider,
        null,
        null,
        null,
        $"/home/u/.jason/plugins/{id}",
        "sha256:" + new string('0', 64),
        new PluginContractsDto([1], [1], []),
        ["contact.get"],
        new PluginEntry("main.js", "invoke"),
        new PluginCapabilitiesDto(
            exec is null ? null : new ExecCapabilityDto([.. exec.Select(name => new ExecutableDto(name, null, null, null))], execGranted ?? []),
            http is null ? null : new ListCapabilityDto(http, []),
            null),
        new PluginLimitsDto(60000, 64),
        null,
        status,
        []);
}
