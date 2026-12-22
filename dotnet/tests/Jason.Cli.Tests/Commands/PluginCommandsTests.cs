using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.Commands;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;

namespace Jason.Cli.Tests.Commands;

public class PluginCommandsTests
{
    private static readonly DateTimeOffset Moment = new(2026, 9, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task List_sends_an_empty_body()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "list");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.PluginList, "{}");
    }

    [Fact]
    public async Task Reload_sends_the_reason_and_the_actor()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "reload", "--reason", "installed the fake provider", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.PluginReload, "{\"reason\":\"installed the fake provider\",\"actor\":{\"type\":\"human\",\"id\":\"ada\"}}");
    }

    [Fact]
    public async Task Reload_without_options_sends_an_empty_body()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "reload");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.PluginReload, "{}");
    }

    [Fact]
    public async Task A_reserved_actor_is_refused_on_the_read_only_verb()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "list", "--actor", "system");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("--actor", cli.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_renders_the_registry_as_a_table()
    {
        using var cli = new CliRun(JsonSerializer.Serialize(TwoPlugins(), JasonJson.Options));

        var exit = await cli.RunAsync("plugin", "list", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(
            $"""
            ID             VERSION  KIND          STATUS       OPERATIONS              GRANTS                                             DIGEST
            -------------  -------  ------------  -----------  ----------------------  -------------------------------------------------  ------------
            fake-provider  1.0.0    provider      valid        echo.run, exec.run ...  exec 1/1 | http 0/2 | env 1/2 | subscriptions 1/2  3f2a9c1b4d5e
            notifier       0.2.0    notification  unavailable  -                       exec 1/1 | http - | env - | subscriptions -        9a8b7c6d5e4f

            fake-provider is loaded and granted only part of what it asks for. It asks to reach: localhost:5555, api.example.com. Grant them with `jason plugin grant fake-provider --http <host> --actor human:<Name>`, in force at once.
            notifier unavailable: executable_missing — No 'notify' was found.
            """.ReplaceLineEndings() + Environment.NewLine,
            cli.Text);
    }

    /// <summary>
    /// Under the table, one line for each plugin that declares a setting or has one set: the keys set, the variables that
    /// stand in, and the keys missing, or that nothing is.
    /// </summary>
    [Fact]
    public async Task Human_mode_says_which_settings_are_set_and_which_are_missing()
    {
        var registry = TwoPlugins();
        var provider = registry.Plugins[0] with
        {
            Config = new PluginConfigDto(
                [
                    new PluginConfigEntryDto("token", "API token", true, true, null, "FAKE_TOKEN", null, null),
                    new PluginConfigEntryDto("region", "Region", false, true, null, null, null, null),
                ],
                ["Legacy", "region"],
                [],
                ["token"]),
        };
        var notifier = registry.Plugins[1] with
        {
            Config = new PluginConfigDto([new PluginConfigEntryDto("token", "Token", true, true, null, "NOTIFY_TOKEN", null, null)], [], ["NOTIFY_TOKEN"], []),
        };
        using var cli = new CliRun(Serialize(registry with { Plugins = [provider, notifier] }));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains("fake-provider settings: Legacy, region set; token missing." + Environment.NewLine, cli.Text, StringComparison.Ordinal);
        Assert.Contains("notifier settings: nothing set, NOTIFY_TOKEN in the environment; nothing missing." + Environment.NewLine, cli.Text, StringComparison.Ordinal);
    }

    /// <summary>A plugin whose manifest declares no setting misses nothing anybody can name: its line says the keys set and stops.</summary>
    [Fact]
    public async Task Human_mode_names_the_keys_set_of_a_plugin_that_declares_none()
    {
        var registry = TwoPlugins();
        var provider = registry.Plugins[0] with { Config = new PluginConfigDto(null, ["url"], [], null) };
        using var cli = new CliRun(Serialize(registry with { Plugins = [provider] }));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains("fake-provider settings: url set." + Environment.NewLine, cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_says_nothing_of_settings_for_a_plugin_that_reads_none_and_has_none_set()
    {
        var registry = TwoPlugins();
        var reader = registry.Plugins[0] with { Config = new PluginConfigDto([], [], [], []) };
        using var cli = new CliRun(Serialize(registry with { Plugins = [reader] }));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.DoesNotContain("settings:", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>A key is the settings' text, which anybody may have written: it is printed inert, as every person's text is.</summary>
    [Fact]
    public async Task Human_mode_prints_a_key_written_by_hand_inert()
    {
        var registry = TwoPlugins();
        var provider = registry.Plugins[0] with { Config = new PluginConfigDto(null, ["a\u001b[2Jkey"], [], null) };
        using var cli = new CliRun(Serialize(registry with { Plugins = [provider] }));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.DoesNotContain("\u001b", cli.Text, StringComparison.Ordinal);
        Assert.Contains("fake-provider settings: a�[2Jkey set.", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_says_which_plugins_read_their_accounts_events()
    {
        var registry = TwoPlugins();
        var reader = registry.Plugins[0] with { Contracts = new PluginContractsDto([1], [1], [1]), Operations = ["campaign.get"] };
        using var cli = new CliRun(JsonSerializer.Serialize(registry with { Plugins = [reader] }, JasonJson.Options));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains("campaign.get + events", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_counts_a_plugin_that_declares_only_subscriptions_among_the_granted()
    {
        var registry = TwoPlugins();
        var subscriber = registry.Plugins[1] with
        {
            Capabilities = new PluginCapabilitiesDto(null, null, null)
            {
                Subscriptions = new ListCapabilityDto(["workitem_failed"], ["workitem_failed"]),
            },
        };
        using var cli = new CliRun(JsonSerializer.Serialize(registry with { Plugins = [subscriber] }, JasonJson.Options));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains("exec - | http - | env - | subscriptions 1/1", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>A grant beyond the declared hosts counts as every grant does, and the word that allows it stands beside the counts.</summary>
    [Fact]
    public async Task Human_mode_says_the_word_beside_the_capabilities()
    {
        var registry = TwoPlugins();
        var forwarder = registry.Plugins[1] with
        {
            Capabilities = new PluginCapabilitiesDto(null, new ListCapabilityDto(["127.0.0.1:9123"], ["receiver.example.test", "127.0.0.1:9123"]), null)
            {
                AnyGrantedHost = true,
            },
        };
        using var cli = new CliRun(JsonSerializer.Serialize(registry with { Plugins = [forwarder] }, JasonJson.Options));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains("exec - | http 2/1 | env - | subscriptions - | any_granted_host", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_package_without_the_word_keeps_the_answer_it_always_had()
    {
        var answer = JsonSerializer.Serialize(new PluginCapabilitiesDto(null, null, null), JasonJson.Options);

        Assert.DoesNotContain("any_granted_host", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void A_package_that_asks_for_no_files_keeps_the_answer_it_always_had()
    {
        var answer = JsonSerializer.Serialize(new PluginCapabilitiesDto(null, null, null), JasonJson.Options);

        Assert.DoesNotContain("\"files\"", answer, StringComparison.Ordinal);
    }

    /// <summary>A manifest names no place, so there is nothing to count the directories against.</summary>
    [Fact]
    public async Task Human_mode_counts_the_directories_a_plugin_may_write_in()
    {
        var registry = TwoPlugins();
        var writer = registry.Plugins[1] with
        {
            Capabilities = new PluginCapabilitiesDto(null, null, null) { Files = new FilesCapabilityDto(true, ["/srv/lines", "/srv/other"]) },
        };
        using var cli = new CliRun(JsonSerializer.Serialize(registry with { Plugins = [writer] }, JasonJson.Options));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains("exec - | http - | env - | subscriptions - | files 2", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_says_nothing_of_files_for_a_plugin_that_asks_for_none()
    {
        using var cli = new CliRun(JsonSerializer.Serialize(TwoPlugins(), JasonJson.Options));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.DoesNotContain("files", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_counts_the_api_families_granted_against_those_requested()
    {
        var registry = TwoPlugins();
        var handler = registry.Plugins[1] with
        {
            Capabilities = new PluginCapabilitiesDto(null, null, null, new ListCapabilityDto(["read", "journal.append"], ["read"])),
        };
        using var cli = new CliRun(JsonSerializer.Serialize(registry with { Plugins = [handler] }, JasonJson.Options));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains("exec - | http - | env - | api 1/2", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_names_the_problems_of_a_rejected_reload()
    {
        using var cli = new CliRun(JsonSerializer.Serialize(KeptAfterARejectedReload(), JasonJson.Options));

        var exit = await cli.RunAsync("plugin", "list", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(
            """
            ID             VERSION  KIND      STATUS  OPERATIONS  GRANTS  DIGEST
            -------------  -------  --------  ------  ----------  ------  ------------
            fake-provider  1.0.0    provider  valid   echo.run    -       3f2a9c1b4d5e

            last reload rejected at 2026-09-14 12:00:00 UTC:
            broken/plugin.yaml#3:1: yaml_invalid — mapping values are not allowed here
            broken/plugin.yaml#id: id_mismatch — the manifest says 'other', the directory says 'broken'
            Routes:Default: route_plugin_unknown — no plugin 'gone' is in the candidate set
            Subscriptions:Order:workitem_failed[0]: subscription_order_ungranted — no plugin with id 'gone' is in the candidate set
            """.ReplaceLineEndings() + Environment.NewLine,
            cli.Text);
    }

    [Fact]
    public async Task Human_mode_falls_back_to_the_raw_body_when_the_shape_is_unknown()
    {
        using var cli = new CliRun("{\"unexpected\":true}");

        var exit = await cli.RunAsync("plugin", "list", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("{\"unexpected\":true}", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_reports_what_the_reload_activated()
    {
        using var cli = new CliRun(JsonSerializer.Serialize(TwoPlugins(), JasonJson.Options));

        var exit = await cli.RunAsync("plugin", "reload", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(
            $"""
            activated snapshot snp_01J4 with 2 plugins
            fake-provider is loaded and granted only part of what it asks for. It asks to reach: localhost:5555, api.example.com. Grant them with `jason plugin grant fake-provider --http <host> --actor human:<Name>`, in force at once.
            notifier unavailable: executable_missing — No 'notify' was found.
            """.ReplaceLineEndings() + Environment.NewLine,
            cli.Text);
    }

    [Fact]
    public async Task Human_mode_counts_one_plugin_as_one()
    {
        using var cli = new CliRun(JsonSerializer.Serialize(KeptAfterARejectedReload() with { LastReload = null, Activated = true }, JasonJson.Options));

        var exit = await cli.RunAsync("plugin", "reload", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal("activated snapshot snp_01J4 with 1 plugin" + Environment.NewLine, cli.Text);
    }

    [Fact]
    public async Task Human_mode_falls_back_to_the_raw_body_when_the_reload_was_not_activated()
    {
        using var cli = new CliRun(JsonSerializer.Serialize(KeptAfterARejectedReload(), JasonJson.Options));

        var exit = await cli.RunAsync("plugin", "reload", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("\"activated\":false", cli.Text, StringComparison.Ordinal);
    }

    private const string RejectedReload =
        "{\"error\":{\"code\":\"plugin_reload_rejected\",\"message\":\"2 problems in 1 package.\",\"retryable\":false,"
        + "\"details\":[{\"field\":\"broken/plugin.yaml#3:1\",\"code\":\"yaml_invalid\",\"message\":\"mapping values are not allowed here\"}]}}";

    [Fact]
    public async Task A_refused_reload_prints_the_error_body_and_exits_1()
    {
        using var cli = new CliRun(RejectedReload, status: HttpStatusCode.Conflict);

        var exit = await cli.RunAsync("plugin", "reload");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(RejectedReload + Environment.NewLine, cli.Text);
    }

    /// <summary>Under <c>--human</c> the same refusal is its sentence, each detail on a line of its own, and still exit 1.</summary>
    [Fact]
    public async Task A_refused_reload_under_human_is_its_sentence_and_exits_1()
    {
        using var cli = new CliRun(RejectedReload, status: HttpStatusCode.Conflict);

        var exit = await cli.RunAsync("plugin", "reload", "--human");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(
            "Refused (plugin_reload_rejected): 2 problems in 1 package." + Environment.NewLine
            + "  broken/plugin.yaml#3:1: yaml_invalid (mapping values are not allowed here)" + Environment.NewLine,
            cli.Text);
    }

    /// <summary>
    /// A plugin the runtime loaded that the settings grant nothing reads <c>valid</c>, and every call it makes would be
    /// refused: under the table one sentence names what it asks for, the key it is granted under, the settings file this CLI
    /// uses and the reload, in that order. The table keeps its counts.
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("reload")]
    public async Task Human_mode_says_how_to_grant_a_plugin_granted_nothing(string verb)
    {
        using var cli = new CliRun(Serialize(OnePlugin(PluginStatus.Valid, new PluginCapabilitiesDto(Exec("reply", granted: false), null, null))));

        var exit = await cli.RunAsync("plugin", verb, "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(
            "reply is loaded and granted nothing. It asks to run: reply. Grant it with `jason plugin grant reply --exec <program> --actor human:<Name>`, in force at once.",
            Lines(cli.Text)[^1]);
        if (verb == "list")
        {
            Assert.Contains("exec 0/1", cli.Text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Granted something is not granted everything: each capability granted nothing of what it asks has its own sentence and
    /// its own key, in the manifest's order, and one granted part of what it asks (env 1/2 here) has none. A directory is no
    /// name a manifest can ask for, so files has words of its own.
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("reload")]
    public async Task Human_mode_says_what_a_partly_granted_plugin_is_granted_nothing_of(string verb)
    {
        var capabilities = new PluginCapabilitiesDto(
            Exec("reply", granted: true),
            new ListCapabilityDto(["api.example.com"], []),
            new ListCapabilityDto(["FAKE_TOKEN", "OTHER_TOKEN"], ["FAKE_TOKEN"]),
            new ListCapabilityDto(["read", "journal.append"], []))
        {
            Subscriptions = new ListCapabilityDto(["workitem_failed"], []),
            Files = new FilesCapabilityDto(true, []),
        };
        using var cli = new CliRun(Serialize(OnePlugin(PluginStatus.Valid, capabilities)));

        await cli.RunAsync("plugin", verb, "--human");

        Assert.Equal(
            "reply is loaded and granted only part of what it asks for."
            + " It asks to reach: api.example.com. Grant it with `jason plugin grant reply --http <host> --actor human:<Name>`, in force at once."
            + " It asks to call: read, journal.append. Grant them with `jason plugin grant reply --api <family> --actor human:<Name>`, in force at once."
            + " It asks to be told of: workitem_failed. Grant it with `jason plugin grant reply --subscription <kind> --actor human:<Name>`, in force at once."
            + " It asks for directories to write to; grant one with `jason plugin grant reply --files <absolute path> --actor human:<Name>`.",
            Lines(cli.Text)[^1]);
    }

    /// <summary>An environment variable is asked for by name, and the last capability named carries the reload.</summary>
    [Fact]
    public async Task Human_mode_names_the_variables_a_plugin_asks_to_read()
    {
        var capabilities = new PluginCapabilitiesDto(null, null, new ListCapabilityDto(["FAKE_TOKEN"], []));
        using var cli = new CliRun(Serialize(OnePlugin(PluginStatus.Valid, capabilities)));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Equal(
            "reply is loaded and granted nothing. It asks to read: FAKE_TOKEN. Grant it with `jason plugin grant reply --env <name> --actor human:<Name>`, in force at once.",
            Lines(cli.Text)[^1]);
    }

    /// <summary>
    /// A variable the manifest declares as the stand-in of a setting is not asked for while that setting holds a value,
    /// whether the settings file or a <c>JASON_</c> variable gave it: the plugin reads the key first and the variable only
    /// where the key says nothing, so the grant would add nothing. The key is matched without regard to case, as the
    /// settings are. A variable that stands in for no setting that holds a value is still asked for, by name.
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("reload")]
    public async Task Human_mode_does_not_ask_for_a_variable_whose_setting_holds_a_value(string verb)
    {
        var standsIn = OnePlugin(PluginStatus.Valid, new PluginCapabilitiesDto(null, null, new ListCapabilityDto(["FAKE_TOKEN"], [])));
        standsIn = standsIn with { Plugins = [standsIn.Plugins[0] with { Config = StoodIn(set: ["Token"]) }] };
        using var cli = new CliRun(Serialize(standsIn));

        await cli.RunAsync("plugin", verb, "--human");

        Assert.DoesNotContain("FAKE_TOKEN", cli.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("granted nothing", cli.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("granted only part", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>Of two variables, the one whose setting holds a value is not asked for, and the other still is.</summary>
    [Fact]
    public async Task Human_mode_asks_only_for_the_variables_no_set_setting_stands_behind()
    {
        var registry = OnePlugin(PluginStatus.Valid, new PluginCapabilitiesDto(null, null, new ListCapabilityDto(["FAKE_TOKEN", "FAKE_FROM"], [])));
        registry = registry with { Plugins = [registry.Plugins[0] with { Config = StoodIn(set: ["token"]) }] };
        using var cli = new CliRun(Serialize(registry));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains(
            "reply is loaded and granted nothing. It asks to read: FAKE_FROM. Grant it with `jason plugin grant reply --env <name> --actor human:<Name>`, in force at once.",
            Lines(cli.Text));
    }

    /// <summary>A variable whose setting holds nothing is asked for as before: nothing else gives the plugin its value.</summary>
    [Fact]
    public async Task Human_mode_asks_for_a_variable_whose_setting_holds_nothing()
    {
        var registry = OnePlugin(PluginStatus.Valid, new PluginCapabilitiesDto(null, null, new ListCapabilityDto(["FAKE_TOKEN"], [])));
        registry = registry with { Plugins = [registry.Plugins[0] with { Config = StoodIn(set: ["region"]) }] };
        using var cli = new CliRun(Serialize(registry));

        await cli.RunAsync("plugin", "list", "--human");

        Assert.Contains(
            "reply is loaded and granted nothing. It asks to read: FAKE_TOKEN. Grant it with `jason plugin grant reply --env <name> --actor human:<Name>`, in force at once.",
            Lines(cli.Text));
    }

    /// <summary>
    /// Settings that declare <c>token</c> with <c>FAKE_TOKEN</c> as its stand-in and <c>from</c> with <c>FAKE_FROM</c>,
    /// with the keys <paramref name="set"/> holding a value.
    /// </summary>
    private static PluginConfigDto StoodIn(string[] set) => new(
        [
            new PluginConfigEntryDto("token", "Token", Secret: true, Required: true, null, "FAKE_TOKEN", null, null),
            new PluginConfigEntryDto("from", "From", Secret: false, Required: false, null, "FAKE_FROM", null, null),
        ],
        set,
        [],
        []);

    /// <summary>A plugin granted all it asks for has nothing said under the table.</summary>
    [Fact]
    public async Task Human_mode_says_nothing_more_of_a_plugin_granted_what_it_asks()
    {
        using var cli = new CliRun(Serialize(OnePlugin(PluginStatus.Valid, new PluginCapabilitiesDto(Exec("reply", granted: true), null, null))));

        await cli.RunAsync("plugin", "reload", "--human");

        Assert.Equal("activated snapshot snp_01J4 with 1 plugin" + Environment.NewLine, cli.Text);
    }

    /// <summary>
    /// A plugin the machine cannot run says why in the runtime's own words: each problem's code with its message, never the
    /// code alone, since the message is where the repair is.
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("reload")]
    public async Task Human_mode_names_each_problem_of_an_unavailable_plugin_with_its_message(string verb)
    {
        using var cli = new CliRun(Serialize(Unavailable(granted: true)));

        await cli.RunAsync("plugin", verb, "--human");

        Assert.Equal(
            "reply unavailable: executable_missing — 'reply' was not found. executable_incompatible — 'other' is 0.1.0, older than 0.4.0.",
            Lines(cli.Text)[^1]);
        Assert.DoesNotContain("granted nothing", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A plugin the machine cannot run is granted what the settings say all the same, so one granted nothing says both,
    /// its problems and then the grant, as <c>jason plugin install</c> does: the three verbs read one registry the same
    /// way, and the view install points to says the grant too.
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("reload")]
    public async Task Human_mode_says_an_unavailable_plugin_s_problems_and_then_how_to_grant_it(string verb)
    {
        using var cli = new CliRun(Serialize(Unavailable(granted: false)));

        await cli.RunAsync("plugin", verb, "--human");

        Assert.Equal(
            new[]
            {
                "reply unavailable: executable_missing — 'reply' was not found. executable_incompatible — 'other' is 0.1.0, older than 0.4.0.",
                "reply is loaded and granted nothing. It asks to run: reply. Grant it with `jason plugin grant reply --exec <program> --actor human:<Name>`, in force at once.",
            },
            Lines(cli.Text)[^2..]);
    }

    /// <summary>
    /// The sentence <c>jason plugin install</c> says of a plugin that may reach the host of the person's own address is the
    /// one <c>plugin list</c> and <c>plugin reload</c> say: it asks for the host of the address the plugin sends to, the
    /// person's own or, where the person set none, the plugin's default, names the manifest's host as its default or an
    /// example, never offers it as the host to grant, and asks for the port with the host where the address is not on its
    /// scheme's default port, since a grant is matched on both. The sentence is true of a declared host that is the
    /// plugin's default (ntfy's public server, used by a binding that names no server), of one that is only an example
    /// (teams'), and of one with a port (the journal forwarder's receiver).
    /// </summary>
    [Theory]
    [InlineData("list", "ntfy.sh")]
    [InlineData("reload", "ntfy.sh")]
    [InlineData("list", "default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com")]
    [InlineData("reload", "localhost:8787")]
    public async Task Human_mode_asks_for_the_host_of_the_person_s_own_address_where_the_manifest_says_any_granted_host(string verb, string declared)
    {
        var capabilities = new PluginCapabilitiesDto(null, new ListCapabilityDto([declared], []), null)
        {
            AnyGrantedHost = true,
        };
        using var cli = new CliRun(Serialize(OnePlugin(PluginStatus.Valid, capabilities)));

        var exit = await cli.RunAsync("plugin", verb, "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(
            "reply is loaded and granted nothing."
            + $" It asks to reach the host of the address it sends to: the one you set, or its default where it has one and you set none (its manifest names {declared}, its default or an example, which may not be that host)."
            + " Grant that host with `jason plugin grant reply --http <host[:port]> --actor human:<Name>`, the port only where it is not the scheme's default, in force at once.",
            Lines(cli.Text)[^1]);
        Assert.DoesNotContain($"--http {declared}", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>What a manifest asks for and what a runtime says of it are text nobody wrote here: shown inert.</summary>
    [Theory]
    [InlineData("list")]
    [InlineData("reload")]
    public async Task Human_mode_shows_what_a_manifest_asks_for_and_a_problem_s_message_inert(string verb)
    {
        const string Hostile = "x\u001b[2J‮y";
        var registry = OnePlugin(PluginStatus.Valid, new PluginCapabilitiesDto(null, new ListCapabilityDto([Hostile], []), null));
        var broken = registry.Plugins[0] with
        {
            Id = "other",
            Status = PluginStatus.Unavailable,
            Problems = [new PluginProblemDto("executable_missing", "capabilities.exec.executables[0].name", Hostile)],
        };
        using var cli = new CliRun(Serialize(registry with { Plugins = [registry.Plugins[0], broken] }));

        await cli.RunAsync("plugin", verb, "--human");

        Assert.DoesNotContain('\u001b', cli.Text);
        Assert.DoesNotContain('‮', cli.Text);
        Assert.Contains("It asks to reach: x�[2J�y.", cli.Text, StringComparison.Ordinal);
        Assert.Contains("executable_missing — x�[2J�y", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>The help is the verb's contract, and says what it now prints for people under the table.</summary>
    [Theory]
    [InlineData("list")]
    [InlineData("reload")]
    public async Task The_help_says_what_human_mode_says_of_each_plugin(string verb)
    {
        using var cli = new CliRun();

        await cli.RunAsync("plugin", verb, "--help");

        Assert.Contains(
            "With --human, each unavailable plugin's problems are named with the runtime's words, and each capability a plugin asks for and is granted nothing of is named with the jason plugin grant command that grants it, in force at once."
            + " A variable the manifest declares as the stand-in of a setting that holds a value is not asked for: the plugin reads the setting first.",
            System.Text.RegularExpressions.Regex.Replace(cli.Text, @"\s+", " "),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Both helps say the verb is refused from inside a run because nothing inside a run changes Jason itself, never that
    /// it is a person's word; the grant's help names what --api grants as a family, and the help of --files says every
    /// place the load refuses.
    /// </summary>
    [Theory]
    [InlineData("grant")]
    [InlineData("revoke")]
    public async Task The_grant_helps_say_they_are_refused_inside_a_run_and_where_a_directory_may_not_be(string verb)
    {
        using var cli = new CliRun();

        await cli.RunAsync("plugin", verb, "--help");

        var text = System.Text.RegularExpressions.Regex.Replace(cli.Text, @"\s+", " ");
        Assert.Contains(ActorOption.NoDefaultForAnAct + " " + ActorOption.ChangesJasonInsideARun, text, StringComparison.Ordinal);
        Assert.Equal("From inside a run (the environment names an attempt) this is refused: nothing inside a run changes Jason itself.", ActorOption.ChangesJasonInsideARun);
        Assert.DoesNotContain(ActorOption.RefusedInsideARun, text, StringComparison.Ordinal);
        if (verb == "grant")
        {
            Assert.Contains("Grant a plugin something its manifest asks for: a host, a program, a variable, an API family, a folder or a subscription.", text, StringComparison.Ordinal);
            Assert.Contains(
                "Never the home directory, the data directory or the harness root, a folder inside or holding one of them, or the top of a drive.",
                text,
                StringComparison.Ordinal);
        }
    }

    private static string Serialize(PluginRegistryDto registry) => JsonSerializer.Serialize(registry, JasonJson.Options);

    private static string[] Lines(string text) => text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private static ExecCapabilityDto Exec(string name, bool granted) =>
        new([new ExecutableDto(name, "/usr/local/bin/" + name, null, null)], granted ? [name] : []);

    /// <summary>A registry of one plugin, <c>reply</c>, as an activated reload answers it.</summary>
    /// <summary><c>reply</c> unavailable with two problems, its one program granted or not.</summary>
    private static PluginRegistryDto Unavailable(bool granted)
    {
        var registry = OnePlugin(PluginStatus.Unavailable, new PluginCapabilitiesDto(Exec("reply", granted), null, null));
        return registry with
        {
            Plugins =
            [
                registry.Plugins[0] with
                {
                    Problems =
                    [
                        new PluginProblemDto("executable_missing", "capabilities.exec.executables[0].name", "'reply' was not found."),
                        new PluginProblemDto("executable_incompatible", "capabilities.exec.executables[1].name", "'other' is 0.1.0, older than 0.4.0."),
                    ],
                },
            ],
        };
    }

    private static PluginRegistryDto OnePlugin(PluginStatus status, PluginCapabilitiesDto capabilities)
    {
        var registry = TwoPlugins();
        var reply = registry.Plugins[0] with
        {
            Id = "reply",
            Capabilities = capabilities,
            Status = status,
            Problems = [],
        };
        return registry with { Snapshot = registry.Snapshot with { PluginCount = 1 }, Plugins = [reply] };
    }

    [Theory]
    [InlineData("--http", "http", "api.example.com")]
    [InlineData("--exec", "exec", "dotnet")]
    [InlineData("--env", "env", "FAKE_TOKEN")]
    [InlineData("--api", "api", "journal.append")]
    [InlineData("--files", "files", "/home/u/Jason/exports")]
    [InlineData("--subscription", "subscriptions", "workitem_failed")]
    public async Task Grant_sends_the_capability_its_flag_names_and_the_entry(string flag, string capability, string entry)
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "grant", "fake-provider", flag, entry, "--reason", "it posts to the CRM", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.PluginGrant,
            $"{{\"plugin_id\":\"fake-provider\",\"capability\":\"{capability}\",\"entry\":\"{entry}\",\"reason\":\"it posts to the CRM\",\"actor\":{{\"type\":\"human\",\"id\":\"ada\"}}}}");
    }

    [Fact]
    public async Task Revoke_sends_the_same_body_to_its_own_operation()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "revoke", "fake-provider", "--http", "*", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.PluginRevoke, "{\"plugin_id\":\"fake-provider\",\"capability\":\"http\",\"entry\":\"*\",\"actor\":{\"type\":\"human\",\"id\":\"ada\"}}");
    }

    [Theory]
    [InlineData("grant")]
    [InlineData("revoke")]
    public async Task No_grant_named_two_named_or_one_named_twice_is_a_usage_error_and_nothing_is_sent(string verb)
    {
        foreach (var (flags, said) in new (string[], string)[]
        {
            ([], PluginCommands.OneGrant),
            (["--http", "api.example.com", "--env", "FAKE_TOKEN"], PluginCommands.OneGrant),
            (["--env", " "], PluginCommands.OneGrant),
            (["--http", "api.example.com", "--http", "localhost:5555"], "--http"),
        })
        {
            using var cli = new CliRun();

            var exit = await cli.RunAsync(["plugin", verb, "fake-provider", .. flags, "--actor", "human:ada"]);

            Assert.Equal(ExitCodes.Usage, exit);
            Assert.Null(cli.Url);
            Assert.Contains(said, cli.Error.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_id_that_is_no_plugin_s_is_a_usage_error_and_nothing_is_sent()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "grant", "Fake_Provider", "--http", "api.example.com", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Null(cli.Url);
    }

    /// <summary>
    /// The first line is said from the body the runtime answered, the plugin's granted list, and never from what was asked
    /// alone: where the two disagree it says so. Hosts compare without regard to case, directories after a separator at
    /// the end is trimmed; a revoke of <c>*</c> says what a star stands for.
    /// </summary>
    [Theory]
    [InlineData("grant", "--http", "api.example.com", "api.example.com", "fake-provider is granted the host api.example.com, in force now.")]
    [InlineData("grant", "--http", "API.example.com", "api.example.com", "fake-provider is granted the host API.example.com, in force now.")]
    [InlineData("grant", "--http", "api.example.com", null, "fake-provider is still not granted the host api.example.com: the grants in force do not hold it.")]
    [InlineData("revoke", "--http", "api.example.com", null, "fake-provider is not granted the host api.example.com now; work already running keeps what it was started with.")]
    [InlineData("revoke", "--http", "API.example.com", "api.example.com", "fake-provider is still granted the host API.example.com: nothing in the file matched it.")]
    [InlineData("revoke", "--files", "/srv/lines/", "/srv/lines", "fake-provider is still granted the directory /srv/lines/: nothing in the file matched it.")]
    [InlineData("revoke", "--http", "*", "localhost:5555", "fake-provider's grant of every host its manifest names is taken back; what is granted by name stays. Work already running keeps what it was started with.")]
    public async Task Human_mode_says_the_grant_from_the_body_the_runtime_answered(string verb, string flag, string entry, string? granted, string said)
    {
        using var cli = new CliRun(JsonSerializer.Serialize(Answering(flag, granted, activated: true), JasonJson.Options));

        var exit = await cli.RunAsync("plugin", verb, "fake-provider", flag, entry, "--actor", "human:ada", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.StartsWith(said + Environment.NewLine + "activated snapshot snp_01J4 with 2 plugins", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>A grant already held, and a revoke of what is not granted, activate nothing, so no snapshot line follows.</summary>
    [Theory]
    [InlineData("grant", "fake-provider is granted the host api.example.com, in force now.", "api.example.com")]
    [InlineData("revoke", "fake-provider is not granted the host api.example.com now; work already running keeps what it was started with.", null)]
    public async Task Human_mode_prints_no_activated_snapshot_for_a_request_that_activated_nothing(string verb, string said, string? granted)
    {
        using var cli = new CliRun(JsonSerializer.Serialize(Answering("--http", granted, activated: false), JasonJson.Options));

        var exit = await cli.RunAsync("plugin", verb, "fake-provider", "--http", "api.example.com", "--actor", "human:ada", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(said + Environment.NewLine, cli.Text);
    }

    /// <summary>
    /// <c>set-config</c> sends the value standard input holds, the whole of it less one final line break, which every shell's
    /// echo and here-document adds; anything else is the value as it came, a second line break or white space at an end
    /// included, for the runtime to refuse by the rule it breaks.
    /// </summary>
    [Theory]
    [InlineData("eu-west", "eu-west")]
    [InlineData("eu-west\n", "eu-west")]
    [InlineData("eu-west\r\n", "eu-west")]
    [InlineData("eu-west\n\n", "eu-west\n")]
    [InlineData(" eu-west ", " eu-west ")]
    [InlineData("", "")]
    public async Task Set_config_sends_the_value_standard_input_holds_less_one_final_line_break(string input, string value)
    {
        using var cli = new CliRun(standardInput: input);

        var exit = await cli.RunAsync("plugin", "set-config", "fake-provider", "region", "--reason", "the account moved", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.PluginSetConfig,
            new JsonObject
            {
                ["plugin_id"] = "fake-provider",
                ["key"] = "region",
                ["value"] = value,
                ["reason"] = "the account moved",
                ["actor"] = new JsonObject { ["type"] = "human", ["id"] = "ada" },
            }.ToJsonString());
    }

    /// <summary>
    /// At a terminal the value is asked for on standard error and read without echo, then the line break the hidden Enter
    /// did not print is printed: the value reaches the request and nothing the CLI prints.
    /// </summary>
    [Fact]
    public async Task Set_config_at_a_terminal_asks_for_the_value_and_reads_it_without_echo()
    {
        const string Typed = "typed-at-the-terminal-5d1e";
        var asked = 0;
        using var cli = new CliRun(hiddenLine: () =>
        {
            asked++;
            return Typed;
        });

        var exit = await cli.RunAsync("plugin", "set-config", "fake-provider", "token", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(1, asked);
        Assert.Equal("Value (not shown): " + Environment.NewLine, cli.Error.ToString());
        cli.AssertPosted(
            Operations.PluginSetConfig,
            $"{{\"plugin_id\":\"fake-provider\",\"key\":\"token\",\"value\":\"{Typed}\",\"actor\":{{\"type\":\"human\",\"id\":\"ada\"}}}}");
        Assert.DoesNotContain(Typed, cli.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The prompt repeats no word of the command line: a value given by habit where the key belongs would be printed back
    /// beside the prompt, where a terminal's scrollback or an agent's transcript keeps it. Breaks if the prompt names the key.
    /// </summary>
    [Fact]
    public async Task Set_config_s_prompt_does_not_repeat_the_word_given_as_the_key()
    {
        const string GivenAsTheKey = "xoxb-made-up-value-7c41";
        using var cli = new CliRun(hiddenLine: () => "typed");

        await cli.RunAsync("plugin", "set-config", "fake-provider", GivenAsTheKey, "--actor", "human:ada");

        Assert.StartsWith("Value (not shown): ", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(GivenAsTheKey, cli.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The value has no place in the command line, where a shell's history and the machine's list of processes would keep
    /// it: the verb takes the plugin and the key and nothing more, and a third word or a value option is a usage error before
    /// a value is asked for or anything is sent.
    /// </summary>
    [Fact]
    public async Task Set_config_takes_no_value_from_the_command_line()
    {
        using var paths = new TempPaths();
        var verb = PluginCommands.Build(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths), new System.CommandLine.Option<string?>("--actor"))
            .Subcommands.Single(command => command.Name == "set-config");

        Assert.Equal(["id", "key"], verb.Arguments.Select(argument => argument.Name));
        Assert.Equal(["--reason", "--human"], verb.Options.Select(option => option.Name).Where(name => name.StartsWith("--", StringComparison.Ordinal)));

        foreach (var words in new[] { new[] { "eu-west" }, ["--value", "eu-west"], ["--value=eu-west"] })
        {
            var asked = 0;
            using var cli = new CliRun(hiddenLine: () =>
            {
                asked++;
                return "eu-west";
            });

            var exit = await cli.RunAsync(["plugin", "set-config", "fake-provider", "region", .. words, "--actor", "human:ada"]);

            Assert.Equal(ExitCodes.Usage, exit);
            Assert.Equal(0, asked);
            Assert.Null(cli.Url);
            Assert.Contains(PluginCommands.ValueNeverOnTheCommandLine, cli.Error.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("eu-west", cli.Error.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A word given where none belongs is refused for either verb by the rule, never by the word: a habitual
    /// <c>set key value</c> would otherwise repeat the value on standard error, into an agent host's tool output or a job's
    /// log, beside the shell's history that already holds it.
    /// </summary>
    [Theory]
    [InlineData("set-config", "made-up-token-7")]
    [InlineData("set-config", "--value=made-up-token-7")]
    [InlineData("unset-config", "made-up-token-7")]
    [InlineData("unset-config", "--value=made-up-token-7")]
    public async Task A_word_where_none_belongs_is_refused_by_the_rule_and_never_repeated(string verb, string word)
    {
        using var cli = new CliRun(hiddenLine: () => "unused");

        var exit = await cli.RunAsync("plugin", verb, "fake-provider", "token", word, "--actor", "human:ada");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Null(cli.Url);
        Assert.Contains(PluginCommands.ValueNeverOnTheCommandLine, cli.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("made-up-token-7", cli.Error.ToString() + cli.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Nobody named, or an id that is no plugin's, is refused before a value is asked for, so nobody types a secret into a
    /// verb that was refused; and <c>unset-config</c> asks for none at all.
    /// </summary>
    [Theory]
    [InlineData("set-config", "fake-provider", false)]
    [InlineData("set-config", "Fake_Provider", true)]
    [InlineData("unset-config", "fake-provider", false)]
    [InlineData("unset-config", "Fake_Provider", true)]
    public async Task A_verb_refused_on_its_command_line_asks_for_no_value_and_sends_nothing(string verb, string id, bool named)
    {
        var asked = 0;
        using var cli = new CliRun(hiddenLine: () =>
        {
            asked++;
            return "eu-west";
        });

        var exit = await cli.RunAsync(["plugin", verb, id, "region", .. named ? new[] { "--actor", "human:ada" } : []]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal(0, asked);
        Assert.Null(cli.Url);
    }

    [Fact]
    public async Task Unset_config_sends_the_plugin_and_the_key_and_reads_no_value()
    {
        var asked = 0;
        using var cli = new CliRun(input: new UnreadInput(), hiddenLine: () =>
        {
            asked++;
            return "eu-west";
        });

        var exit = await cli.RunAsync("plugin", "unset-config", "fake-provider", "region", "--reason", "the default again", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(0, asked);
        cli.AssertPosted(
            Operations.PluginUnsetConfig,
            "{\"plugin_id\":\"fake-provider\",\"key\":\"region\",\"reason\":\"the default again\",\"actor\":{\"type\":\"human\",\"id\":\"ada\"}}");
    }

    /// <summary>
    /// <c>--human</c> says whether the plugin's settings hold the key now, from the body the runtime answered and never from
    /// what was asked alone, and never what the setting holds; keys compare without regard to case, as the runtime's do.
    /// Then the plugin's settings as <c>plugin list</c> says them, and the snapshot a reload activated.
    /// </summary>
    [Theory]
    [InlineData("set-config", "Region", true, "fake-provider's setting Region holds the value given, in force now.")]
    [InlineData("set-config", "region", false, "fake-provider's setting region still holds no value: the settings in force do not hold it.")]
    [InlineData("unset-config", "region", false, "fake-provider's setting region holds no value now; work already running keeps what it was started with.")]
    [InlineData("unset-config", "region", true, "fake-provider's setting region still holds a value: the settings in force hold it.")]
    public async Task Human_mode_says_whether_the_setting_holds_a_value_and_never_the_value(string verb, string key, bool held, string said)
    {
        const string Value = "eu-west-5d1e";
        using var cli = new CliRun(JsonSerializer.Serialize(Configured(held, activated: true), JasonJson.Options), standardInput: Value);

        var exit = await cli.RunAsync("plugin", verb, "fake-provider", key, "--actor", "human:ada", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(
            [said, held ? "fake-provider settings: region set." : "fake-provider settings: nothing set.", "activated snapshot snp_01J4 with 2 plugins"],
            Lines(cli.Text).Take(3));
        Assert.DoesNotContain(Value, cli.Text + cli.Error, StringComparison.Ordinal);
    }

    /// <summary>A setting the file already held as asked activates nothing, so no snapshot line follows.</summary>
    [Fact]
    public async Task Human_mode_prints_no_activated_snapshot_for_a_setting_that_activated_nothing()
    {
        using var cli = new CliRun(JsonSerializer.Serialize(Configured(held: true, activated: false), JasonJson.Options), standardInput: "eu-west");

        var exit = await cli.RunAsync("plugin", "set-config", "fake-provider", "region", "--actor", "human:ada", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(
            "fake-provider's setting region holds the value given, in force now." + Environment.NewLine + "fake-provider settings: region set." + Environment.NewLine,
            cli.Text);
    }

    /// <summary><see cref="TwoPlugins"/> with fake-provider declaring one setting, <c>region</c>, held or not.</summary>
    private static PluginRegistryDto Configured(bool held, bool activated)
    {
        var registry = TwoPlugins();
        var config = new PluginConfigDto([new PluginConfigEntryDto("region", "Region", false, false, null, null, null, null)], held ? ["region"] : [], [], null);
        return registry with { Plugins = [registry.Plugins[0] with { Config = config }, registry.Plugins[1]], Activated = activated };
    }

    /// <summary>A standard input that fails the test that reads it.</summary>
    private sealed class UnreadInput : TextReader
    {
        public override int Peek() => throw new InvalidOperationException("Standard input was read.");

        public override int Read() => throw new InvalidOperationException("Standard input was read.");

        public override Task<string> ReadToEndAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("Standard input was read.");
    }

    /// <summary><see cref="TwoPlugins"/> with fake-provider granted one entry, or nothing, of the flag's capability.</summary>
    private static PluginRegistryDto Answering(string flag, string? granted, bool activated)
    {
        var registry = TwoPlugins();
        var plugin = registry.Plugins[0];
        IReadOnlyList<string> list = granted is null ? [] : [granted];
        var capabilities = flag switch
        {
            "--http" => plugin.Capabilities with { Http = new ListCapabilityDto(["localhost:5555", "api.example.com"], list) },
            "--files" => plugin.Capabilities with { Files = new FilesCapabilityDto(true, list) },
            _ => throw new ArgumentOutOfRangeException(nameof(flag), flag, "a flag these rows do not use."),
        };
        return registry with { Plugins = [plugin with { Capabilities = capabilities }, registry.Plugins[1]], Activated = activated };
    }

    /// <summary>A registry the way a machine with one working plugin and one it cannot run answers.</summary>
    private static PluginRegistryDto TwoPlugins() => new(
        new SnapshotDto("snp_01J4", Moment, SnapshotSource.Reload, 2),
        "rts_01J4",
        [
            new PluginDto(
                "fake-provider",
                "1.0.0",
                PluginKind.Provider,
                "Fake provider",
                "A stand-in for a vendor CLI.",
                null,
                "/home/u/.jason/plugins/fake-provider",
                "sha256:3f2a9c1b4d5e6f708192a3b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6e7f8",
                new PluginContractsDto([1], [1], []),
                ["echo.run", "exec.run", "http.get"],
                new PluginEntry("main.js", "invoke"),
                new PluginCapabilitiesDto(
                    new ExecCapabilityDto([new ExecutableDto("dotnet", "/usr/bin/dotnet", "10.0.100", null)], ["dotnet"]),
                    new ListCapabilityDto(["localhost:5555", "api.example.com"], []),
                    new ListCapabilityDto(["FAKE_TOKEN", "OTHER_TOKEN"], ["FAKE_TOKEN"]))
                {
                    Subscriptions = new ListCapabilityDto(["workitem_failed", "campaign_paused"], ["workitem_failed"]),
                },
                new PluginLimitsDto(60000, 64),
                null,
                PluginStatus.Valid,
                []),
            new PluginDto(
                "notifier",
                "0.2.0",
                PluginKind.Notification,
                "Notifier",
                null,
                null,
                "/home/u/.jason/plugins/notifier",
                "sha256:9a8b7c6d5e4f3a2b1c0d9e8f7a6b5c4d3e2f1a0b9c8d7e6f5a4b3c2d1e0f9a8b",
                new PluginContractsDto([1], [], []),
                [],
                new PluginEntry("main.js", "invoke"),
                new PluginCapabilitiesDto(new ExecCapabilityDto([new ExecutableDto("notify", null, null, "0.4.0")], ["notify"]), null, null),
                new PluginLimitsDto(60000, 64),
                null,
                PluginStatus.Unavailable,
                [new PluginProblemDto("executable_missing", "capabilities.exec.executables[0]", "No 'notify' was found.")]),
        ],
        new ReloadReportDto(Moment, SnapshotSource.Reload, true, [], []),
        Activated: true);

    /// <summary>The snapshot that survived a refused reload, with the diagnostics that explain the refusal.</summary>
    private static PluginRegistryDto KeptAfterARejectedReload() => new(
        new SnapshotDto("snp_01J4", Moment, SnapshotSource.Startup, 1),
        "rts_01J4",
        [
            new PluginDto(
                "fake-provider",
                "1.0.0",
                PluginKind.Provider,
                "Fake provider",
                null,
                null,
                "/home/u/.jason/plugins/fake-provider",
                "sha256:3f2a9c1b4d5e6f708192a3b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6e7f8",
                new PluginContractsDto([1], [1], []),
                ["echo.run"],
                new PluginEntry("main.js", "invoke"),
                new PluginCapabilitiesDto(null, null, null),
                new PluginLimitsDto(60000, 64),
                null,
                PluginStatus.Valid,
                []),
        ],
        new ReloadReportDto(
            Moment,
            SnapshotSource.Reload,
            Activated: false,
            [
                new CandidateDto("fake-provider", "fake-provider", CandidateStatus.Valid, []),
                new CandidateDto(
                    "broken",
                    null,
                    CandidateStatus.Invalid,
                    [
                        // A syntax error names its position in the file; a field problem names the field. The
                        // renderer spells both as one location without doubling the file name.
                        new PluginProblemDto("yaml_invalid", "plugin.yaml#3:1", "mapping values are not allowed here"),
                        new PluginProblemDto("id_mismatch", "id", "the manifest says 'other', the directory says 'broken'"),
                    ]),
            ],

            // A route is not a package, so it is not one of the candidates above; it is still a reason the
            // reload changed nothing, and the person reading this is the person who wrote the route.
            [new RouteProblemDto("Routes:Default", "route_plugin_unknown", "no plugin 'gone' is in the candidate set")])
        {
            // Nor is the order of a kind's subscribers: the setting is where the person goes to repair it.
            Subscriptions =
            [
                new SubscriptionProblemDto(
                    "Subscriptions:Order:workitem_failed[0]",
                    "subscription_order_ungranted",
                    "no plugin with id 'gone' is in the candidate set"),
            ],
        },
        Activated: false);
}
