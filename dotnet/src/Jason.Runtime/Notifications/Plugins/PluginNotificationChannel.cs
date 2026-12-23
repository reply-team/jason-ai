using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Notifications;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Execution;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Notifications.Plugins;

/// <summary>
/// A notification plugin an operator named in the settings, as a channel. Everything that can be decided before a child
/// starts is decided first — is the plugin loaded and usable here, does it speak the delivery contract, does the binding
/// satisfy its own schema — and a channel that cannot reach anybody is recorded with its reason, never skipped in silence.
/// Then it is invoked through the plugin host for <c>notification.send</c>, with the pointer as its input.
/// </summary>
/// <remarks>
/// The binding is read live from the settings and checked against the snapshot in force at each send, so an edit of
/// either applies to the next notification. A binding names an account and never a credential: the plugin reads its
/// secret with <c>host.env</c> from what the operator granted it.
/// <para>
/// The timing and the delivery contract are given only by a test: the runtime always matches under the default timing
/// and always holds a delivery to the contract this build publishes. A test hands in a contract whose schemas carry a
/// pattern, because the published one carries none, and nothing else could show its input and result being measured
/// under the timing.
/// </para>
/// </remarks>
public sealed class PluginNotificationChannel(
    string id,
    NotificationPluginEntry entry,
    PluginRegistry registry,
    IServiceScopeFactory scopes,
    PatternTiming? timing = null,
    DeliveryContract? delivery = null) : INotificationChannel
{
    /// <summary>How a binding, an input and an answer are matched against their patterns: the runtime's one default, which a test replaces.</summary>
    private readonly PatternTiming _timing = timing ?? PatternTiming.Default;

    /// <summary>What a channel named with a destination no setting is read for is told: the property and the rule, never the name.</summary>
    internal const string UnreadDestination =
        "/destination names a destination none of the plugin's settings can be read for: a key its template makes of it holds __ or :, or is another setting's";

    public string Name => id;

    public string Kind => ChannelKinds.Plugin;

    public async Task<ChannelOutcome> DeliverAsync(NotificationMessage message, string notificationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var contract = delivery
            ?? DeliveryCatalog.Find("notification.send")
            ?? throw new InvalidOperationException("This build publishes no notification.send contract.");

        var snapshot = registry.Snapshot;
        var ready = BeforeLaunch(id, entry, snapshot, _timing);
        if (ready.Outcome is { } decided)
        {
            return decided;
        }

        var plugin = ready.Plugin!;
        var binding = ready.Binding!;

        var input = new JsonObject
        {
            ["title"] = message.Title,
            ["message"] = message.Text,
            ["counts"] = new JsonObject { ["approvals"] = message.Approvals, ["decisions"] = message.Decisions },
        };

        // The runtime's own half of the contract, checked before a child exists.
        if (InputOutcome(id, contract.CheckInput(input, _timing)) is { } refused)
        {
            return refused;
        }

        var request = new PluginInvocationRequest(
            id,
            contract.Id,
            input,
            binding,
            notificationId,
            Timeout: TimeSpan.FromMilliseconds(contract.TimeoutMs),
            Pinned: new PinnedPlugin(plugin, snapshot.Id),
            Purpose: InvocationPurpose.Delivery);

        PluginInvocationResult result;
        await using (var scope = scopes.CreateAsyncScope())
        {
            result = await scope.ServiceProvider.GetRequiredService<PluginInvoker>().InvokeAsync(request, cancellationToken).ConfigureAwait(false);
        }

        return result.Outcome switch
        {
            InvocationOutcome.Succeeded succeeded => ResultOutcome(id, succeeded, contract.CheckResult(succeeded.Result, _timing)),
            // The delivery family declares no block, so a channel that answers blocked has answered outside its contract.
            InvocationOutcome.Failed { Error.Class: FailureClass.Blocked } => ChannelOutcome.Failed(
                id,
                Kind,
                "result_invalid",
                FailureClass.Ambiguous,
                "the answer is blocked, which the delivery contract does not declare"),
            InvocationOutcome.Failed failed => ChannelOutcome.Failed(id, Kind, failed.Error.Code, failed.Error.Class, failed.Error.Message),
            InvocationOutcome.ProtocolFailure protocol => ChannelOutcome.Failed(id, Kind, protocol.Code, OutcomeClassification.ClassOf(protocol.Code)),
            _ => ChannelOutcome.Failed(id, Kind, "result_invalid", FailureClass.Ambiguous),
        };
    }

    /// <summary>
    /// Everything about a channel that is decided before a child starts, against the snapshot in force: is the plugin loaded
    /// and usable here, does it speak the delivery contract, does the binding satisfy its own schema, and does a destination
    /// it names give every setting with a template a key that setting is read by. A channel that cannot
    /// reach anybody has its outcome, with its reason; one that can has its plugin and the binding it would be handed. The
    /// switch that turns a channel on and the runtime's report read the same checks, so neither says a channel is ready that
    /// a notification would not be tried on.
    /// </summary>
    internal static PreLaunch BeforeLaunch(string id, NotificationPluginEntry entry, PluginSnapshot snapshot, PatternTiming timing)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(timing);

        PreLaunch Refused(string reason, string detail) => new(ChannelOutcome.NotAttempted(id, ChannelKinds.Plugin, reason, detail), null, null);

        if (snapshot.Find(id) is not { } plugin)
        {
            return Refused(NotAttemptedReasons.Unavailable, "not loaded");
        }

        if (plugin.Status != PluginStatus.Valid)
        {
            return Refused(NotAttemptedReasons.Unavailable, string.Join(", ", plugin.Problems.Select(problem => problem.Code).Distinct(StringComparer.Ordinal)));
        }

        if (plugin.Manifest.Kind != PluginKind.Notification || !plugin.Manifest.Contracts.Operations.Contains(DeliveryContract.CurrentVersion))
        {
            return Refused(
                NotAttemptedReasons.NotDeclared,
                string.Create(CultureInfo.InvariantCulture, $"a {plugin.Manifest.Kind.ToString().ToLowerInvariant()} plugin declaring no version {DeliveryContract.CurrentVersion} of the delivery contract"));
        }

        // A binding that is not an object is refused by name: read as an empty one, it would be checked as if nothing
        // had been written, and its own schema's refusal would name the wrong thing.
        if (entry.Binding is { } given and not JsonObject)
        {
            return Refused(NotAttemptedReasons.BindingInvalid, $"the binding is an object; this one is a {given.GetValueKind().ToString().ToLowerInvariant()}");
        }

        var binding = entry.Binding?.DeepClone() as JsonObject ?? [];
        if (BindingProblem(binding) is { } problem)
        {
            return Refused(NotAttemptedReasons.BindingInvalid, problem);
        }

        // The binding's own schema. A pattern there that did not finish matching, twice, finds nothing wrong with the
        // binding, so it is never `binding_invalid`; nothing has been sent, so the channel fails transient and is tried
        // again like any transient failure.
        if (plugin.Manifest.Binding is { } schema && SchemaValidator.Validate(binding, schema, timing) is { Count: > 0 } bindingProblems)
        {
            return SchemaValidator.Verdicts(bindingProblems) is { Count: > 0 } wrong
                ? Refused(NotAttemptedReasons.BindingInvalid, Listed(wrong))
                : new(ChannelOutcome.Failed(id, ChannelKinds.Plugin, AttemptErrors.ValidationTimedOut, FailureClass.Transient, Listed(bindingProblems)), plugin, binding);
        }

        // A destination the schema admits that no setting is read for: a template makes of it a key holding `__`, or one
        // another setting owns. The plugin reads that key and finds nothing, and no verb can set it, so it is refused as
        // the schema's refusals are; a match that never finished is never called so. The name itself is not said: the line
        // a notification writes reaches every subscriber of its kind.
        if (ConfigKeys.ReadForNoSetting(plugin.Manifest, binding, timing))
        {
            return Refused(NotAttemptedReasons.BindingInvalid, UnreadDestination);
        }

        return new(null, plugin, binding);
    }

    /// <summary>
    /// What <see cref="BeforeLaunch"/> decided: an outcome where a notification would not reach anybody now (or could not be
    /// measured), else the plugin and the binding it would be handed.
    /// </summary>
    internal sealed record PreLaunch(ChannelOutcome? Outcome, LoadedPlugin? Plugin, JsonObject? Binding);

    /// <summary>
    /// What the runtime's own half of the delivery contract makes of the input it is about to hand a plugin, or null
    /// when it holds. An input it refuses is final; one a pattern could not finish measuring is not refused — nothing
    /// has been sent, so the channel fails transient and is tried again like any transient failure.
    /// </summary>
    private static ChannelOutcome? InputOutcome(string id, IReadOnlyList<SchemaProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);

        if (SchemaValidator.Verdicts(problems) is { Count: > 0 } wrong)
        {
            return ChannelOutcome.Failed(id, ChannelKinds.Plugin, "input_invalid", FailureClass.Validation, Listed(wrong));
        }

        return problems.Count > 0
            ? ChannelOutcome.Failed(id, ChannelKinds.Plugin, AttemptErrors.ValidationTimedOut, FailureClass.Transient, Listed(problems))
            : null;
    }

    /// <summary>
    /// What a plugin's answer comes to. The plugin has run whichever way it went, so an answer outside the contract
    /// is a pointer that may have arrived — ambiguous, and never repeated — and an answer a pattern could not finish
    /// measuring is the same, under its own code rather than <c>result_invalid</c>, which would blame the answer: a
    /// pointer delivered twice costs nothing, and one never delivered is what a later notification repairs.
    /// </summary>
    private static ChannelOutcome ResultOutcome(string id, InvocationOutcome.Succeeded succeeded, IReadOnlyList<SchemaProblem> resultProblems)
    {
        ArgumentNullException.ThrowIfNull(succeeded);
        ArgumentNullException.ThrowIfNull(resultProblems);

        IReadOnlyList<SchemaProblem> problems = [.. resultProblems, .. DeliveryContract.CheckExternalIds(succeeded.ExternalIds)];
        if (problems.Count == 0)
        {
            return ChannelOutcome.Delivered(id, ChannelKinds.Plugin, (succeeded.Result as JsonObject)?["receipt"]?.GetValue<string>());
        }

        return SchemaValidator.Unmeasured(problems)
            ? ChannelOutcome.Failed(id, ChannelKinds.Plugin, AttemptErrors.ValidationTimedOut, FailureClass.Ambiguous, "the answer could not be measured against the delivery contract's result")
            : ChannelOutcome.Failed(id, ChannelKinds.Plugin, "result_invalid", FailureClass.Ambiguous, "the answer is outside the delivery contract's result");
    }

    /// <summary>What is wrong with the binding before its schema is read: a credential, or its size.</summary>
    private static string? BindingProblem(JsonObject binding)
    {
        if (FirstSecretLikePointer(binding, string.Empty) is { } secret)
        {
            return $"{secret} is named like a credential; a binding names an account, and a secret is read from the plugin's environment";
        }

        var bytes = Encoding.UTF8.GetByteCount(binding.ToJsonString());
        return bytes > PluginProtocol.MaxBindingBytes
            ? string.Create(CultureInfo.InvariantCulture, $"a binding is at most {PluginProtocol.MaxBindingBytes} bytes; this one is {bytes}")
            : null;
    }

    /// <summary>Problems as a person reading the line is shown them: each place, and the reason it was refused.</summary>
    private static string Listed(IReadOnlyList<SchemaProblem> problems) =>
        string.Join("; ", problems.Select(problem => $"{(problem.Pointer.Length == 0 ? "/" : problem.Pointer)} {problem.Reason}"));

    private static string? FirstSecretLikePointer(JsonNode? node, string pointer)
    {
        switch (node)
        {
            case JsonObject members:
                foreach (var (name, value) in members)
                {
                    var at = pointer + "/" + name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
                    if (SecretLikeNames.Matches(name))
                    {
                        return at;
                    }

                    if (FirstSecretLikePointer(value, at) is { } nested)
                    {
                        return nested;
                    }
                }

                return null;

            case JsonArray entries:
                for (var index = 0; index < entries.Count; index++)
                {
                    if (FirstSecretLikePointer(entries[index], pointer + "/" + index.ToString(CultureInfo.InvariantCulture)) is { } nested)
                    {
                        return nested;
                    }
                }

                return null;

            default:
                return null;
        }
    }

}
