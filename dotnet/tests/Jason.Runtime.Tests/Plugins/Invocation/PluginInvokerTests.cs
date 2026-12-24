using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Execution;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Dispatch;
using Jason.Runtime.Tests.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Tests.Plugins.Invocation;

/// <summary>
/// The invoker driving the shipped executable in plugin-host mode: a real child process, the real fixture
/// package, and the real protocol between them. What matters here is that the runtime never runs a line of the
/// plugin's code, that the child is told exactly what the user granted, and that every way an invocation can
/// end comes back named.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class PluginInvokerTests
{
    /// <summary>The variable the fixture package declares; its value is the test's own, and never a real secret.</summary>
    private const string TokenVariable = "FAKE_TOKEN";

    private const string UngrantedVariable = "FAKE_OTHER";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_invocation_runs_the_shipped_executable_and_brings_back_the_plugin_s_answer()
    {
        await using var api = await StartAsync();
        var listed = await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct);

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject { ["hello"] = "world" }), Ct);

        var succeeded = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome);
        Assert.Equal("world", succeeded.Result!["echo"]!["hello"]!.GetValue<string>());

        // The answer is evidence only if its origin can be named.
        Assert.Equal(TestPlugins.FakeProviderId, result.Provenance.PluginId);
        Assert.Equal("1.0.0", result.Provenance.Version);
        Assert.Equal(Assert.Single(listed.Plugins).Digest, result.Provenance.Digest);
        Assert.Equal(listed.Snapshot.Id, result.Provenance.SnapshotId);
        Assert.Equal(PluginProtocol.CurrentVersion, result.Provenance.ProtocolVersion);
        Assert.Equal(PluginProtocol.OperationContractVersion, result.Provenance.OperationContractVersion);
        Assert.StartsWith("pin_", result.Provenance.InvocationId, StringComparison.Ordinal);

        Assert.True(result.Launch!.Pid > 0);
        Assert.Equal(0, result.Launch.ExitCode);
        Assert.Equal(
            ["--protocol", "1", "--plugin", "fake-provider", "--operation", "echo.run", "--correlation", result.Provenance.CorrelationId],
            result.Launch.Command.TakeLast(8));
    }

    [Fact]
    public async Task The_plugin_is_told_who_is_asking_and_what_the_caller_bound_to_the_call()
    {
        await using var api = await StartAsync();

        var result = await InvokeAsync(api, new PluginInvocationRequest(
            TestPlugins.FakeProviderId,
            "context.echo",
            new JsonObject(),
            new JsonObject { ["profile"] = "default" },
            "att_01K0CONTEXT",
            AttemptId: "att_01K0CONTEXT",
            AttemptNumber: 2,
            WorkItemId: "wi_01K0",
            CampaignId: "cmp_01K0",
            UnsettledSince: new DateTimeOffset(2026, 9, 14, 7, 30, 0, TimeSpan.Zero),
            UnsettledReference: "email-1007"),
            Ct);

        var context = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome).Result!;
        Assert.Equal(2, context["attempt_number"]!.GetValue<int>());
        Assert.Equal("2026-09-14T07:30:00.000Z", context["unsettled_since"]!.GetValue<string>());
        Assert.Equal("email-1007", context["unsettled_reference"]!.GetValue<string>());
        Assert.Equal("att_01K0CONTEXT", context["correlation_id"]!.GetValue<string>());
        Assert.Equal("wi_01K0", context["work_item_id"]!.GetValue<string>());
        Assert.Equal("default", context["binding"]!["profile"]!.GetValue<string>());
        Assert.Equal(JasonVersion.Current, context["runtime_version"]!.GetValue<string>());
        Assert.Equal(result.Provenance.InvocationId, context["invocation_id"]!.GetValue<string>());
    }

    /// <summary>
    /// A route that binds no account reaches the plugin as a context whose binding is null, present as a key and
    /// not an empty object. A plugin tells "no account was bound" from "an account with nothing in it" by that
    /// difference, so the last step of the path must not turn the one into the other.
    /// </summary>
    [Fact]
    public async Task A_request_with_no_binding_reaches_the_plugin_as_a_null_binding_and_not_an_empty_one()
    {
        await using var api = await StartAsync();

        var result = await InvokeAsync(api, new PluginInvocationRequest(
            TestPlugins.FakeProviderId,
            "context.echo",
            new JsonObject(),
            null,
            "att_01K0NOBINDING"),
            Ct);

        var context = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome).Result!.AsObject();
        Assert.True(context.ContainsKey("binding"), $"The context has no 'binding' key: {context.ToJsonString()}");
        Assert.Null(context["binding"]);
    }

    [Fact]
    public async Task A_program_the_plugin_starts_sees_its_granted_variable_and_nothing_of_the_runtime()
    {
        var token = "token-" + Guid.NewGuid().ToString("N");
        var unlisted = "FAKE_UNLISTED_" + Guid.NewGuid().ToString("N").ToUpperInvariant();

        // Both are set in this process, which is what makes the child's answer mean something: the environment
        // it runs under was built from nothing, not inherited and filtered afterwards.
        Environment.SetEnvironmentVariable(TokenVariable, token);
        Environment.SetEnvironmentVariable(unlisted, "inherited-if-this-leaks");
        Environment.SetEnvironmentVariable(JasonPaths.DataDirectoryVariable, "inherited-if-this-leaks");
        try
        {
            await using var api = await StartAsync();

            var dataDirectory = await InvokeAsync(api, Request("exec.run", Exec(JasonPaths.DataDirectoryVariable)), Ct);
            var unrelated = await InvokeAsync(api, Request("exec.run", Exec(unlisted)), Ct);
            var granted = await InvokeAsync(api, Request("exec.run", Exec(TokenVariable)), Ct);

            Assert.Equal("<unset>", Stdout(dataDirectory));
            Assert.Equal("<unset>", Stdout(unrelated));
            Assert.Equal(token, Stdout(granted));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, null);
            Environment.SetEnvironmentVariable(unlisted, null);
            Environment.SetEnvironmentVariable(JasonPaths.DataDirectoryVariable, null);
        }
    }

    [Fact]
    public async Task A_variable_the_manifest_declares_but_nobody_granted_reads_as_nothing()
    {
        Environment.SetEnvironmentVariable(UngrantedVariable, "present-but-not-granted");
        try
        {
            await using var api = await StartAsync();

            var result = await InvokeAsync(api, Request("env.read", new JsonObject { ["name"] = UngrantedVariable }), Ct);

            var value = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome).Result!["value"];
            Assert.Null(value);
        }
        finally
        {
            Environment.SetEnvironmentVariable(UngrantedVariable, null);
        }
    }

    /// <summary>
    /// A value under <c>Plugins:Config</c>, from the settings file to the plugin's hand, through the real child. The envelope
    /// on stdin is how it gets there: the program the plugin starts does not see it, nor does the command line, nor a file
    /// of the working directory.
    /// </summary>
    [Fact]
    public async Task A_plugin_reads_its_configuration_through_stdin_and_by_no_other_road()
    {
        var value = "config-" + Guid.NewGuid().ToString("N");
        await using var api = await StartAsync(settings: Configured(new JsonObject { ["chatId"] = value, ["digits"] = "0012345" }));

        var read = await InvokeAsync(api, Request("config.read", new JsonObject { ["key"] = "chatId" }), Ct);
        var digits = await InvokeAsync(api, Request("config.read", new JsonObject { ["key"] = "digits" }), Ct);
        var unset = await InvokeAsync(api, Request("config.read", new JsonObject { ["key"] = "other" }), Ct);
        var program = await InvokeAsync(api, Request("exec.run", Exec("chatId")), Ct);

        Assert.Equal(value, Assert.IsType<InvocationOutcome.Succeeded>(read.Outcome).Result!["value"]!.GetValue<string>());
        Assert.Equal("0012345", Assert.IsType<InvocationOutcome.Succeeded>(digits.Outcome).Result!["value"]!.GetValue<string>());
        Assert.Null(Assert.IsType<InvocationOutcome.Succeeded>(unset.Outcome).Result!["value"]);
        Assert.Equal("object", Assert.IsType<InvocationOutcome.Succeeded>(unset.Outcome).Result!["type"]!.GetValue<string>());
        Assert.Equal("<unset>", Stdout(program));

        Assert.DoesNotContain(value, string.Join(' ', read.Launch!.Command), StringComparison.Ordinal);
        foreach (var file in Directory.GetFiles(read.Launch.WorkDir, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain(value, await File.ReadAllTextAsync(file, Ct), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Everything the runtime says of a configured plugin leaves the value out: what it lists, what it journals of the load
    /// and what it records of an invocation, whose result here is the plugin's own to carry.
    /// </summary>
    [Fact]
    [Critical(Family.S3, "a configuration value reaches no record")]
    public async Task A_configuration_value_reaches_no_listing_journal_line_or_provenance()
    {
        var value = "config-" + Guid.NewGuid().ToString("N");
        await using var api = await StartAsync(settings: Configured(new JsonObject { ["token"] = value }));

        var read = await InvokeAsync(api, Request("config.read", new JsonObject { ["key"] = "token" }), Ct);
        var (_, listed) = await api.PostAsync(Operations.PluginList, null, Ct);
        var (_, lines) = await api.PostAsync(Operations.JournalList, new { limit = 200 }, Ct);

        Assert.Equal(value, Assert.IsType<InvocationOutcome.Succeeded>(read.Outcome).Result!["value"]!.GetValue<string>());
        Assert.DoesNotContain(value, listed, StringComparison.Ordinal);
        Assert.Contains("plugins_reloaded", lines, StringComparison.Ordinal);
        Assert.DoesNotContain(value, lines, StringComparison.Ordinal);
        Assert.DoesNotContain(value, JsonSerializer.Serialize(read.Provenance, JasonJson.Options), StringComparison.Ordinal);
        Assert.DoesNotContain(value, read.Provenance.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(value, api.Resolve<PluginRegistry>().Snapshot.Plugins.Single().ToString(), StringComparison.Ordinal);
    }

    /// <summary>A reload is what hands a plugin an edited value, as it is for a grant; until then the snapshot keeps the one it froze.</summary>
    [Fact]
    public async Task An_edited_value_reaches_the_plugin_at_the_next_reload()
    {
        await using var api = await StartAsync(settings: Configured(new JsonObject { ["url"] = "https://first.example.test/in" }));

        var settings = JsonNode.Parse(await File.ReadAllTextAsync(api.Paths.UserSettingsFile, Ct))!;
        settings["Plugins"]!["Config"]![TestPlugins.FakeProviderId]!["url"] = "https://second.example.test/in";
        await File.WriteAllTextAsync(api.Paths.UserSettingsFile, settings.ToJsonString(), Ct);
        var monitor = api.Resolve<IOptionsMonitor<PluginsOptions>>();
        Assert.True(await DispatchHarness.EventuallyAsync(
            () => monitor.CurrentValue.Config[TestPlugins.FakeProviderId]["url"].Contains("second", StringComparison.Ordinal),
            Ct));

        var before = await InvokeAsync(api, Request("config.read", new JsonObject { ["key"] = "url" }), Ct);
        await api.PostOkAsync<PluginRegistryDto>(Operations.PluginReload, null, Ct);
        var after = await InvokeAsync(api, Request("config.read", new JsonObject { ["key"] = "url" }), Ct);

        Assert.Equal("https://first.example.test/in", Assert.IsType<InvocationOutcome.Succeeded>(before.Outcome).Result!["value"]!.GetValue<string>());
        Assert.Equal("https://second.example.test/in", Assert.IsType<InvocationOutcome.Succeeded>(after.Outcome).Result!["value"]!.GetValue<string>());
    }

    [Fact]
    [Critical(Family.S3, "stderr is redacted")]
    public async Task What_the_plugin_writes_to_stderr_is_kept_redacted_and_alone_in_the_working_directory()
    {
        var token = "token-" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(TokenVariable, token);
        try
        {
            await using var api = await StartAsync();

            var result = await InvokeAsync(api, Request("log.emit", new JsonObject { ["message"] = "the token is " + token }), Ct);

            Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome);
            var workDir = result.Launch!.WorkDir;
            Assert.Equal("stderr.log", Path.GetFileName(Assert.Single(Directory.GetFiles(workDir))));
            var stderr = await File.ReadAllTextAsync(Path.Combine(workDir, "stderr.log"), Ct);
            Assert.Contains(Redactor.Mask, stderr, StringComparison.Ordinal);
            Assert.DoesNotContain(token, stderr, StringComparison.Ordinal);

            // Never the invocation and never the outcome: the input may hold contact data and the binding.
            Assert.Empty(Directory.GetDirectories(workDir));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenVariable, null);
        }
    }

    [Fact]
    [Critical(Family.B2, "no plugin JavaScript in the runtime process")]
    public async Task The_runtime_process_never_loads_the_engine_that_runs_the_plugin()
    {
        await using var api = await StartAsync();

        Assert.IsType<InvocationOutcome.Succeeded>((await InvokeAsync(api, Request("echo.run", new JsonObject()), Ct)).Outcome);

        Assert.DoesNotContain(
            AppDomain.CurrentDomain.GetAssemblies(),
            assembly => string.Equals(assembly.GetName().Name, "Jint", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_declared_failure_comes_back_with_the_class_the_dispatcher_will_read()
    {
        await using var api = await StartAsync();

        var transient = await InvokeAsync(api, Request("fail.transient", new JsonObject { ["code"] = "rate_limited" }), Ct);
        var ambiguous = await InvokeAsync(api, Request("fail.ambiguous", new JsonObject { ["code"] = "maybe_sent" }), Ct);

        var failed = Assert.IsType<InvocationOutcome.Failed>(transient.Outcome);
        Assert.Equal(FailureClass.Transient, failed.Error.Class);
        Assert.Equal("rate_limited", failed.Error.Code);
        Assert.Equal(0, transient.Launch!.ExitCode);

        var unsure = Assert.IsType<InvocationOutcome.Failed>(ambiguous.Outcome);
        Assert.Equal(FailureClass.Ambiguous, unsure.Error.Class);
    }

    [Fact]
    public async Task A_plugin_the_caller_pinned_runs_even_after_the_registry_has_moved_on()
    {
        await using var api = await StartAsync();
        using var scope = api.Runtime.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<PluginRegistry>();
        var decided = registry.Snapshot;
        var pinned = new PinnedPlugin(decided.Find(TestPlugins.FakeProviderId)!, decided.Id);

        // A reload lands between the decision and the attempt, and this one leaves nothing installed at all.
        registry.Replace(
            PluginSnapshot.Empty(DateTime.UtcNow, SnapshotSource.Reload),
            new ReloadReport(DateTime.UtcNow, SnapshotSource.Reload, Activated: true, [], []));

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject { ["hello"] = "world" }) with { Pinned = pinned }, Ct);

        var succeeded = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome);
        Assert.Equal("world", succeeded.Result!["echo"]!["hello"]!.GetValue<string>());

        // The provenance names the decision that was acted on, not whatever the registry holds now.
        Assert.Equal(decided.Id, result.Provenance.SnapshotId);
        Assert.Equal(pinned.Plugin.Digest, result.Provenance.Digest);
        Assert.Equal(pinned.Plugin.Manifest.Version, result.Provenance.Version);

        // Without the pin the same call is refused, which is what makes the pin the thing under test.
        var unpinned = await InvokeAsync(api, Request("echo.run", new JsonObject()), Ct);
        Assert.Equal(ProtocolCodes.PluginNotLoaded, Assert.IsType<InvocationOutcome.ProtocolFailure>(unpinned.Outcome).Code);
    }

    [Fact]
    public async Task A_pinned_plugin_is_held_to_every_rule_an_unpinned_one_is()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "narrow",
            TestPlugins.Manifest("narrow", operations: "[other.thing]"),
            "export function invoke() { return { result: {} }; }"));
        using var scope = api.Runtime.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<PluginRegistry>();
        var snapshot = registry.Snapshot;
        var pinned = new PinnedPlugin(snapshot.Find("narrow")!, snapshot.Id);

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject(), plugin: "narrow") with { Pinned = pinned }, Ct);

        // Pinning says which package runs, never that it may do something its manifest does not offer.
        Assert.Equal(ProtocolCodes.PluginOperationUnsupported, Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome).Code);
        Assert.Null(result.Launch);
    }

    [Fact]
    public async Task A_plugin_that_is_not_in_the_snapshot_is_refused_before_anything_starts()
    {
        await using var api = await StartAsync();

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject(), plugin: "no-such-plugin"), Ct);

        var failure = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginNotLoaded, failure.Code);
        Assert.Null(result.Launch);
        Assert.Equal("no-such-plugin", result.Provenance.PluginId);
        Assert.Null(result.Provenance.Digest);
        Assert.Equal(FailureClass.Permanent, OutcomeClassification.ClassOf(failure.Code));
    }

    [Fact]
    public async Task A_plugin_whose_program_this_machine_does_not_have_is_refused_with_its_problem_named()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "needs-a-tool",
            TestPlugins.Manifest("needs-a-tool", extra: "capabilities:\n  exec:\n    executables:\n      - name: not-installed-anywhere\n"),
            "export function invoke() { return { result: {} }; }"));

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject(), plugin: "needs-a-tool"), Ct);

        var failure = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginUnavailable, failure.Code);
        Assert.Contains("executable_missing", failure.Message, StringComparison.Ordinal);
        Assert.Null(result.Launch);
    }

    [Fact]
    [Critical(Family.R5, "not granted")]
    public async Task A_capability_the_manifest_asks_for_but_nobody_granted_is_refused_as_not_granted()
    {
        // Declared, resolvable, and granted nothing: the plugin must hear "not granted", not "this program is
        // not on your list" — the list exists only once a grant does.
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "ungranted",
            TestPlugins.Manifest("ungranted", operations: "[exec.run]", extra: $"capabilities:\n  exec:\n    executables:\n      - name: {FakeProviderCli.ExecutableName}\n"),
            "export function invoke(operation, input) { return { result: host.exec({ executable: input.executable, args: input.args }) }; }"));

        var result = await InvokeAsync(api, Request("exec.run", Exec(TokenVariable), plugin: "ungranted"), Ct);

        var failed = Assert.IsType<InvocationOutcome.Failed>(result.Outcome);
        Assert.Equal("capability_not_granted", failed.Error.Code);
        Assert.Equal(FailureClass.Permanent, failed.Error.Class);
        Assert.Equal("exec", failed.Error.Details!["capability"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_notification_plugin_is_not_invoked_for_a_canonical_operation()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "notifier",
            """
            manifest_version: 1
            id: notifier
            version: 0.2.0
            kind: notification
            contracts:
              protocol: [1]
            """,
            "export function invoke() { return { result: {} }; }"));

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject(), plugin: "notifier"), Ct);

        var refused = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginKindNotInvocable, refused.Code);
        Assert.Equal("A plugin of kind 'notification' is not invoked for a canonical operation.", refused.Message);
        Assert.Null(result.Launch);
    }

    [Fact]
    public async Task A_provider_is_not_invoked_for_a_delivery()
    {
        await using var api = await StartAsync();

        var result = await InvokeAsync(api, Delivery(TestPlugins.FakeProviderId), Ct);

        var refused = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginKindNotInvocable, refused.Code);
        Assert.Equal("A plugin of kind 'provider' is not invoked for a delivery.", refused.Message);
        Assert.Null(result.Launch);
    }

    /// <summary>A notification plugin that declares no version of the delivery contract is not invoked for one.</summary>
    [Fact]
    public async Task A_notification_plugin_that_declares_no_delivery_contract_is_not_invoked_for_one()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "silent",
            """
            manifest_version: 1
            id: silent
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
            """,
            "export function invoke() { return { result: {} }; }"));

        var result = await InvokeAsync(api, Delivery("silent"), Ct);

        var refused = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginOperationUnsupported, refused.Code);
        Assert.Contains("declares no version of the delivery contract", refused.Message, StringComparison.Ordinal);
        Assert.Null(result.Launch);
    }

    [Fact]
    public async Task A_notification_plugin_is_invoked_for_notification_send()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "notifier",
            """
            manifest_version: 1
            id: notifier
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
              operations: [1]
            """,
            "export function invoke(operation, input, context) { return { result: { receipt: context.binding.topic + ':' + input.counts.approvals } }; }"));

        var result = await InvokeAsync(api, Delivery("notifier", new JsonObject { ["topic"] = "walk" }), Ct);

        var succeeded = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome);
        Assert.Equal("walk:3", succeeded.Result!["receipt"]!.GetValue<string>());
        Assert.Equal(Jason.Contracts.Notifications.DeliveryContract.CurrentVersion, result.Provenance.OperationContractVersion);

        // The delivery contract and the canonical operations are both at version 1 today, so the value alone cannot say
        // which the invoker read. The day either moves this fails, and the expectation above becomes the delivery's own.
        Assert.Equal(PluginProtocol.OperationContractVersion, Jason.Contracts.Notifications.DeliveryContract.CurrentVersion);
        Assert.NotNull(result.Launch);
    }

    /// <summary>What the runtime's notifier hands a notification plugin, for the delivery contract.</summary>
    private static PluginInvocationRequest Delivery(string plugin, JsonObject? binding = null) => new(
        plugin,
        "notification.send",
        new JsonObject
        {
            ["title"] = "Jason",
            ["message"] = "3 approvals are waiting in Jason.",
            ["counts"] = new JsonObject { ["approvals"] = 3, ["decisions"] = 0 },
        },
        binding,
        "ntf_01K0test",
        Purpose: InvocationPurpose.Delivery);

    /// <summary>
    /// A read of an account's events reaches a provider that declares the events contract, with the events contract's
    /// version in its envelope and nothing about a campaign: the binding says which account, and that is all the read is
    /// told.
    /// </summary>
    [Fact]
    public async Task An_events_read_reaches_a_provider_that_declares_the_events_contract()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "reader",
            TestPlugins.Manifest("reader", operations: "[campaign.get]").Replace("  operations: [1]\n", "  operations: [1]\n  events: [1]\n", StringComparison.Ordinal),
            "export function invoke(operation, input, context) { return { result: { events: [], cursor: operation + ':' + input.cursor + ':' + context.binding.workspace + ':' + (context.campaign_id == null), has_more: false } }; }"));

        var result = await InvokeAsync(api, EventsRead("reader", new JsonObject { ["workspace"] = "eu" }), Ct);

        var succeeded = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome);
        Assert.Equal("events.read:c-41:eu:true", succeeded.Result!["cursor"]!.GetValue<string>());
        Assert.Equal(Jason.Contracts.Events.EventsContract.CurrentVersion, result.Provenance.OperationContractVersion);
        Assert.NotNull(result.Launch);
    }

    [Fact]
    public async Task An_events_read_is_refused_for_a_provider_that_does_not_declare_the_events_contract()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "writer",
            TestPlugins.Manifest("writer", operations: "[campaign.get]"),
            "export function invoke() { return { result: {} }; }"));

        var result = await InvokeAsync(api, EventsRead("writer"), Ct);

        var refused = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginOperationUnsupported, refused.Code);
        Assert.Contains("declares no version of the events contract", refused.Message, StringComparison.Ordinal);
        Assert.Null(result.Launch);
    }

    [Fact]
    public async Task An_events_read_is_refused_for_a_notification_plugin()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "notifier",
            """
            manifest_version: 1
            id: notifier
            version: 1.0.0
            kind: notification
            contracts:
              protocol: [1]
              operations: [1]
            """,
            "export function invoke() { return { result: {} }; }"));

        var result = await InvokeAsync(api, EventsRead("notifier"), Ct);

        var refused = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginKindNotInvocable, refused.Code);
        Assert.Null(result.Launch);
    }

    /// <summary>A read is invoked only for a contract the events family publishes, whatever the plugin declares.</summary>
    [Fact]
    public async Task An_events_read_under_a_name_the_events_family_does_not_publish_is_refused()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "reader",
            TestPlugins.Manifest("reader", operations: "[campaign.get]").Replace("  operations: [1]\n", "  operations: [1]\n  events: [1]\n", StringComparison.Ordinal),
            "export function invoke() { return { result: {} }; }"));

        var result = await InvokeAsync(api, EventsRead("reader") with { Operation = "campaign.get" }, Ct);

        var refused = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginOperationUnsupported, refused.Code);
        Assert.Contains("is not an events contract this build publishes", refused.Message, StringComparison.Ordinal);
        Assert.Null(result.Launch);
    }

    /// <summary>What the runtime's reader hands a provider, for the events contract.</summary>
    private static PluginInvocationRequest EventsRead(string plugin, JsonObject? binding = null) => new(
        plugin,
        "events.read",
        new JsonObject { ["cursor"] = "c-41", ["since"] = null, ["until"] = null, ["limit"] = 100 },
        binding,
        "evr_01K0test",
        Purpose: InvocationPurpose.Events);

    /// <summary>
    /// A person's feedback reaches a provider that declares the feedback contract, with the binding of the account and
    /// no campaign, under the feedback contract's version; a provider that does not declare it is never started for it.
    /// Breaks if the purpose falls through to the canonical-operation check, which would refuse the first and could start
    /// the second.
    /// </summary>
    [Fact]
    public async Task A_feedback_send_reaches_only_a_provider_that_declares_the_feedback_contract()
    {
        await using var api = await StartAsync(paths =>
        {
            TestPlugins.Write(
                paths,
                "sender",
                TestPlugins.Manifest("sender", operations: "[campaign.get]").Replace("  operations: [1]\n", "  operations: [1]\n  feedback: [1]\n", StringComparison.Ordinal),
                "export function invoke(operation, input, context) { return { result: { id: operation + ':' + input.kind + ':' + context.binding.workspace + ':' + (context.campaign_id == null), status: 'new', created_at: '2026-12-02T10:15:00Z' } }; }");
            TestPlugins.Write(
                paths,
                "writer",
                TestPlugins.Manifest("writer", operations: "[campaign.get]"),
                "export function invoke() { return { result: {} }; }");
        });

        var sent = await InvokeAsync(api, FeedbackSend("sender", new JsonObject { ["workspace"] = "eu" }), Ct);
        var refused = await InvokeAsync(api, FeedbackSend("writer"), Ct);

        var succeeded = Assert.IsType<InvocationOutcome.Succeeded>(sent.Outcome);
        Assert.Equal("feedback.send:idea:eu:true", succeeded.Result!["id"]!.GetValue<string>());
        Assert.Equal(Jason.Contracts.Feedback.FeedbackContract.CurrentVersion, sent.Provenance.OperationContractVersion);
        var unsupported = Assert.IsType<InvocationOutcome.ProtocolFailure>(refused.Outcome);
        Assert.Equal(ProtocolCodes.PluginOperationUnsupported, unsupported.Code);
        Assert.Contains("declares no version of the feedback contract", unsupported.Message, StringComparison.Ordinal);
        Assert.Null(refused.Launch);
    }

    /// <summary>What the runtime hands a provider, for the feedback contract.</summary>
    private static PluginInvocationRequest FeedbackSend(string plugin, JsonObject? binding = null) => new(
        plugin,
        "feedback.send",
        new JsonObject { ["kind"] = "idea", ["title"] = "a title", ["description"] = "a description", ["idempotency_key"] = "fbk_01K0test" },
        binding,
        "fbk_01K0test",
        Purpose: InvocationPurpose.Feedback);

    [Fact]
    public async Task An_operation_the_plugin_does_not_implement_is_refused()
    {
        await using var api = await StartAsync(paths => TestPlugins.Write(
            paths,
            "narrow",
            TestPlugins.Manifest("narrow", operations: "[other.thing]"),
            "export function invoke() { return { result: {} }; }"));

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject(), plugin: "narrow"), Ct);

        var failure = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginOperationUnsupported, failure.Code);
        Assert.Contains("echo.run", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Critical(Family.R1, "the digest in the child")]
    public async Task A_package_changed_after_the_reload_is_refused_by_the_child_itself()
    {
        await using var api = await StartAsync();
        var main = Path.Combine(api.Paths.PluginPackageDirectory(TestPlugins.FakeProviderId), "main.js");
        await File.AppendAllTextAsync(main, "\n// edited after the runtime validated this package\n", Ct);

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject()), Ct);

        var failure = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginInvocationRejected, failure.Code);
        Assert.Contains("digest_mismatch", failure.StderrTail!, StringComparison.Ordinal);
        Assert.Equal(3, result.Launch!.ExitCode);
        Assert.Equal(FailureClass.Permanent, OutcomeClassification.ClassOf(failure.Code));
    }

    /// <summary>
    /// A pin says which package runs, and between the decision and the child there is a filesystem. The child
    /// recomputes what it was told to run before running any of it, so a package that has gone missing since is
    /// refused there rather than half-run — and the runtime reports it as a rejection, not as an answer.
    /// </summary>
    [Fact]
    public async Task A_pinned_package_that_is_gone_by_the_time_the_child_starts_is_refused_by_the_child()
    {
        await using var api = await StartAsync();
        PinnedPlugin pinned;
        using (var scope = api.Runtime.Services.CreateScope())
        {
            var snapshot = scope.ServiceProvider.GetRequiredService<PluginRegistry>().Snapshot;
            pinned = new PinnedPlugin(snapshot.Find(TestPlugins.FakeProviderId)!, snapshot.Id);
        }

        Directory.Delete(api.Paths.PluginPackageDirectory(TestPlugins.FakeProviderId), recursive: true);

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject()) with { Pinned = pinned }, Ct);

        var failure = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginInvocationRejected, failure.Code);
        Assert.Contains("package_root_missing", failure.StderrTail!, StringComparison.Ordinal);
        Assert.Equal(3, result.Launch!.ExitCode);
        Assert.Equal(FailureClass.Permanent, OutcomeClassification.ClassOf(failure.Code));
    }

    [Fact]
    public async Task An_input_larger_than_an_envelope_may_carry_starts_nothing()
    {
        await using var api = await StartAsync();

        var result = await InvokeAsync(api, Request("echo.run", new JsonObject { ["big"] = new string('x', PluginProtocol.MaxInputBytes) }), Ct);

        var failure = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginInputTooLarge, failure.Code);
        Assert.Null(result.Launch);
        Assert.Equal(FailureClass.Permanent, OutcomeClassification.ClassOf(failure.Code));
    }

    [Fact]
    public async Task A_binding_larger_than_an_envelope_may_carry_starts_nothing()
    {
        await using var api = await StartAsync();

        var result = await InvokeAsync(api, new PluginInvocationRequest(
            TestPlugins.FakeProviderId,
            "echo.run",
            new JsonObject(),
            new JsonObject { ["big"] = new string('b', PluginProtocol.MaxBindingBytes) },
            "att_01K0BINDING"),
            Ct);

        Assert.Equal(ProtocolCodes.PluginBindingTooLarge, Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome).Code);
        Assert.Null(result.Launch);
    }

    [Fact]
    [Critical(Family.W7, "nothing on argv")]
    public async Task A_correlation_id_that_would_travel_on_argv_is_the_caller_s_bug()
    {
        await using var api = await StartAsync();
        using var scope = api.Runtime.Services.CreateScope();
        var invoker = scope.ServiceProvider.GetRequiredService<PluginInvoker>();

        await Assert.ThrowsAsync<ArgumentException>(() => invoker.InvokeAsync(
            new PluginInvocationRequest(TestPlugins.FakeProviderId, "echo.run", new JsonObject(), null, "not a correlation id"),
            Ct));
    }

    /// <summary>
    /// The id is the caller's own string and is not trimmed on the way in, so one followed by a line break would
    /// reach argv and every log line about the invocation as two lines.
    /// </summary>
    [Fact]
    public async Task A_correlation_id_followed_by_a_line_break_is_refused_like_any_other_malformed_one()
    {
        await using var api = await StartAsync();
        using var scope = api.Runtime.Services.CreateScope();
        var invoker = scope.ServiceProvider.GetRequiredService<PluginInvoker>();

        await Assert.ThrowsAsync<ArgumentException>(() => invoker.InvokeAsync(
            new PluginInvocationRequest(TestPlugins.FakeProviderId, "echo.run", new JsonObject(), null, "att_01K0LINEBREAK\n"),
            Ct));
    }

    [Fact]
    public async Task A_plugin_that_never_ends_is_ended_by_its_own_budget()
    {
        await using var api = await StartAsync(settings: PatientEngine);

        var result = await InvokeAsync(api, Request("hang.forever", new JsonObject(), timeout: TimeSpan.FromSeconds(1)), Ct);

        // The child enforces the budget itself and reports it as a business answer: the protocol completed.
        var failed = Assert.IsType<InvocationOutcome.Failed>(result.Outcome);
        Assert.Equal("plugin_timeout", failed.Error.Code);
        Assert.Equal(0, result.Launch!.ExitCode);
    }

    [Fact]
    public async Task A_cancelled_invocation_ends_the_child_and_says_so()
    {
        await using var api = await StartAsync(settings: PatientEngine);
        using var kill = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        var result = await InvokeAsync(api, Request("hang.forever", new JsonObject(), timeout: TimeSpan.FromSeconds(30)), kill.Token);

        var failure = Assert.IsType<InvocationOutcome.ProtocolFailure>(result.Outcome);
        Assert.Equal(ProtocolCodes.PluginKilled, failure.Code);
        AssertGone(result.Launch!.Pid!.Value);
        Assert.Equal(FailureClass.Ambiguous, OutcomeClassification.ClassOf(failure.Code));
    }

    /// <summary>
    /// The runtime's own kill still stands behind a host that will not exit before its kill has ended. The host here is
    /// the real one with a kill that never comes back: the program it runs times out, the call and then the plugin
    /// answer, and the host waits for the kill, saying it unfinished at the invocation's deadline and waiting on. The
    /// runtime's lifetime kill then ends the host's whole tree, the program with it, and the invocation is a timeout
    /// rather than the answer the host wrote: nobody saw that program end, so it may still have acted.
    /// </summary>
    /// <remarks>
    /// Bounded twice. The runtime's own kill comes three seconds after a three-second invocation; three seconds is also
    /// the room the host's start has before its deadline falls behind that kill, and a loaded runner's start has taken
    /// seconds. And the test gives the invocation a minute of its own, after which whatever the host and the program
    /// wrote down about themselves is ended by number.
    /// </remarks>
    [Fact]
    public async Task A_host_waiting_on_a_kill_that_never_ends_is_ended_by_the_runtime_with_its_program()
    {
        const string ShortGrace = """{"Dispatcher":{"Enabled":false},"Plugins":{"Invoker":{"KillGraceMs":3000}}}""";
        await using var api = await StartAsync(settings: ShortGrace, host: new StuckKillHostLocator());
        var gone = new HashSet<int>();
        try
        {
            var input = new JsonObject
            {
                ["executable"] = FakeProviderCli.ExecutableName,
                ["args"] = new JsonArray("sleep", "120000"),
                ["timeout_ms"] = 300,
            };

            var result = await InvokeAsync(api, Request("exec.run", input, timeout: TimeSpan.FromSeconds(3)), Ct)
                .WaitAsync(TimeSpan.FromMinutes(1), Ct);

            Assert.True(
                result.Outcome is InvocationOutcome.ProtocolFailure { Code: ProtocolCodes.PluginTimeout },
                $"Expected plugin_timeout; the invocation ended {result.Outcome}");
            var said = HostLines(Path.Combine(result.Launch!.WorkDir, "stderr.log"));
            var unconfirmed = said.Where(line => line["message"]?.GetValue<string>() == "exec_kill_unconfirmed").ToList();
            Assert.True(unconfirmed.Count == 1, $"Expected the call to say its kill unconfirmed once; the host said: {string.Join('\n', said)}");
            var program = unconfirmed[0]["data"]!["pid"]!.GetValue<int>();

            // The host reached the invocation's deadline with the kill still running, and said so, and did not exit.
            var unfinished = said.Where(line => line["message"]?.GetValue<string>() == "exec_kill_unfinished").ToList();
            Assert.True(
                unfinished.Count == 1 && unfinished[0]["data"]!["pid"]!.GetValue<int>() == program,
                $"Expected the host to say the kill of {program} unfinished once; the host said: {string.Join('\n', said)}");

            Assert.True(Gone(result.Launch.Pid!.Value, TimeSpan.FromSeconds(10)), $"The host, {result.Launch.Pid}, still runs after the runtime's kill.");
            gone.Add(result.Launch.Pid.Value);
            Assert.True(Gone(program, TimeSpan.FromSeconds(10)), $"Process {program}, which the plugin started, still runs after the runtime ended its host.");
            gone.Add(program);
        }
        finally
        {
            // Whatever a failure left: the host and the program, by the numbers they wrote down, and only those not seen gone.
            foreach (var (pid, name, recorded) in LeftBehind(api.Paths).Where(each => !gone.Contains(each.Pid)))
            {
                OwnedChild.End(pid, recorded, name);
            }
        }
    }

    /// <summary>
    /// A busy loop spends statements, not time, so the engine's statement budget would end it long before its
    /// timeout. Raising that budget is what makes the timeout the thing under test.
    /// </summary>
    private const string PatientEngine = """{"Dispatcher":{"Enabled":false},"Plugins":{"Limits":{"MaxStatements":1000000000}}}""";

    internal static Task<RuntimeApiFixture> StartAsync(Action<JasonPaths>? extra = null, string? settings = null, IPluginHostLocator? host = null) =>
        RuntimeApiFixture.StartAsync(
            Ct,
            prepare: paths =>
            {
                File.WriteAllText(paths.UserSettingsFile, settings ?? RuntimeApiFixture.DispatcherOff);
                TestPlugins.InstallFakeProvider(paths);

                // The fixture declares the stand-in vendor CLI by its own name, and host.exec has to start a
                // real program, so the search path is the real one with that program's directory in front.
                TestPlugins.Grant(paths, TestPlugins.FakeProviderId, exec: ["*"], env: [TokenVariable]);
                extra?.Invoke(paths);
            },
            configureServices: services =>
            {
                services.AddSingleton<IPluginHostLocator>(host ?? new JasonDllLocator());
                services.AddSingleton(TestPlugins.SearchPath);
            });

    internal static async Task<PluginInvocationResult> InvokeAsync(
        RuntimeApiFixture api,
        PluginInvocationRequest request,
        CancellationToken kill)
    {
        using var scope = api.Runtime.Services.CreateScope();
        var invoker = scope.ServiceProvider.GetRequiredService<PluginInvoker>();
        return await invoker.InvokeAsync(request, kill);
    }

    /// <summary>A settings file holding this configuration for the fixture package.</summary>
    internal static string Configured(JsonObject config) => new JsonObject
    {
        ["Dispatcher"] = new JsonObject { ["Enabled"] = false },
        ["Plugins"] = new JsonObject { ["Config"] = new JsonObject { [TestPlugins.FakeProviderId] = config } },
    }.ToJsonString();

    internal static PluginInvocationRequest Request(
        string operation,
        JsonObject input,
        string? plugin = null,
        TimeSpan? timeout = null) =>
        new(plugin ?? TestPlugins.FakeProviderId, operation, input, null, "att_01K0" + operation.Replace('.', '_'), Timeout: timeout);

    internal static JsonObject Exec(string variable) => new()
    {
        ["executable"] = FakeProviderCli.ExecutableName,
        ["args"] = new JsonArray("print-env", variable),
    };

    internal static string Stdout(PluginInvocationResult result) =>
        Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome).Result!["stdout"]!.GetValue<string>().Trim();

    private static void AssertGone(int pid)
    {
        try
        {
            using var child = Process.GetProcessById(pid);
            Assert.True(child.HasExited, "the child outlived the kill");
        }
        catch (ArgumentException)
        {
            // Gone entirely, which is the same answer.
        }
    }

    /// <summary>Whether the process with this id has gone, or goes within the time given.</summary>
    private static bool Gone(int pid, TimeSpan within)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited)
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return true;
            }

            if (waited.Elapsed >= within)
            {
                return false;
            }

            Thread.Sleep(50);
        }
    }

    /// <summary>
    /// What the stand-in host and the program it ran wrote down about themselves in this runtime's invocation directories:
    /// the host its own number as it started, the call its program's as it timed out. Read whatever the invocation got to.
    /// </summary>
    private static List<(int Pid, string Name, DateTimeOffset Recorded)> LeftBehind(JasonPaths paths)
    {
        var left = new List<(int Pid, string Name, DateTimeOffset Recorded)>();
        if (!Directory.Exists(paths.PluginWorkDirectory))
        {
            return left;
        }

        foreach (var log in Directory.EnumerateFiles(paths.PluginWorkDirectory, "stderr.log", SearchOption.AllDirectories))
        {
            // The moment each number is recorded by is the time of the very line that wrote it, which is written after
            // its process began. A line without a time falls back to the file's: made after the host began, and last
            // written after the program it ran began.
            var hostFallback = new DateTimeOffset(File.GetCreationTimeUtc(log), TimeSpan.Zero);
            var programFallback = new DateTimeOffset(File.GetLastWriteTimeUtc(log), TimeSpan.Zero);
            foreach (var line in HostLines(log))
            {
                var at = line["ts"] is JsonValue stamp
                    && stamp.TryGetValue<string>(out var text)
                    && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed)
                    ? parsed
                    : (DateTimeOffset?)null;
                var pid = line["data"] is JsonObject data && data["pid"] is JsonValue number && number.TryGetValue<int>(out var read) ? read : 0;
                switch (line["message"]?.GetValue<string>())
                {
                    case StuckKillHostLocator.StartedMessage when pid > 0:
                        left.Add((pid, StuckKillHostLocator.ProcessName, at ?? hostFallback));
                        break;
                    case "exec_kill_unconfirmed" or "exec_kill_unfinished" when pid > 0:
                        left.Add((pid, FakeProviderCli.ExecutableName, at ?? programFallback));
                        break;
                }
            }
        }

        return [.. left.Distinct()];
    }

    /// <summary>
    /// The JSON Lines the host wrote, as the runtime kept them; anything else in the file is not a line of the host's. Read
    /// beside a writer that may still hold the file, as after a test that gave up on its invocation.
    /// </summary>
    private static List<JsonObject> HostLines(string stderrLog)
    {
        var lines = new List<JsonObject>();
        using var stream = new FileStream(stderrLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            try
            {
                if (JsonNode.Parse(line) is JsonObject record)
                {
                    lines.Add(record);
                }
            }
            catch (System.Text.Json.JsonException)
            {
            }
        }

        return lines;
    }
}
