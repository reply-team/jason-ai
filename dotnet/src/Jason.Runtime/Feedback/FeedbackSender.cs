using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Domain;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jason.Runtime.Feedback;

/// <summary>
/// The send of a previewed item: at most one running for a mark, on a clock of its own, so a caller that gives up — a CLI
/// past its budget, a closed connection — leaves it to run to its end; a later send of the mark waits for it, or is answered
/// from it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Once.</b> A send that made a request keeps its answer, and every later send of the mark is answered from it with no
/// second request. One that may have made a request — the provider answered that it could not confirm one, or did not
/// answer, or answered outside the contract — keeps the mark from being sent again. One that made none — the provider
/// refused, could not be reached, or the item was handed over — leaves the mark to be sent again.
/// </para>
/// <para>
/// <b>Checked again.</b> Before the plugin is invoked, the parts the masking read — the title, the text and the person's
/// words, masked — are read with the masking as it stands now, as the preview read them before it gave the mark: a contact
/// added since the preview, and named in it, keeps it from going. The facts the runtime added are not read: they are
/// Jason's own — its version, the system, the plugin and the host, one of the agent hosts' fixed words — so nothing of
/// that line is the agent's free text, and a contact or a machine may share a word of them. Each file is read again as the
/// file system describes it: one that is gone, is no longer a file or has another size keeps the item from going. What a
/// file holds is never compared: the runtime never opens one.
/// </para>
/// <para>
/// <b>Files.</b> The plugin makes the request, then adds each file to it, and answers one outcome a file. A request it made
/// is answered as sent whatever became of the files, so the mark is never sent again for a file that did not go.
/// </para>
/// </remarks>
public sealed class FeedbackSender(IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, TimeProvider clock, ILogger<FeedbackSender> logger)
{
    /// <summary>What a send waits beyond the contract's own timeout: the plugin host's start and the runtime's work around it.</summary>
    public static readonly TimeSpan Margin = TimeSpan.FromSeconds(30);

    private static readonly Action<ILogger, string, Exception?> LineNotWritten = LoggerMessage.Define<string>(
        LogLevel.Warning,
        new EventId(1, nameof(LineNotWritten)),
        "Feedback {CorrelationId} made its request, and its journal line could not be written");

    internal Task<FeedbackSendDto> SendAsync(FeedbackSlot slot, ActorRef actor, string? reason, CancellationToken cancellationToken)
    {
        Task<FeedbackSendDto> sending;
        lock (slot.Gate)
        {
            if (slot.Answer is { } answer)
            {
                return Task.FromResult(answer);
            }

            if (slot.Unsettled)
            {
                throw FeedbackErrors.SentBefore();
            }

            sending = slot.Sending ??= Task.Run(() => RunAsync(slot, actor, reason), CancellationToken.None);
        }

        return sending.WaitAsync(cancellationToken);
    }

    private async Task<FeedbackSendDto> RunAsync(FeedbackSlot slot, ActorRef actor, string? reason)
    {
        try
        {
            var answer = await SendOnceAsync(slot, actor, reason).ConfigureAwait(false);
            lock (slot.Gate)
            {
                slot.Sending = null;
            }

            return answer;
        }
        catch (DomainException refused) when (refused.Code == FeedbackContract.OutcomeUnknown)
        {
            lock (slot.Gate)
            {
                slot.Unsettled = true;
                slot.Sending = null;
            }

            throw;
        }
        catch
        {
            lock (slot.Gate)
            {
                slot.Sending = null;
            }

            throw;
        }
    }

    private async Task<FeedbackSendDto> SendOnceAsync(FeedbackSlot slot, ActorRef actor, string? reason)
    {
        var item = slot.Item;
        if (item.Account is null)
        {
            return HandedOver(item, FeedbackHandOverReason.NoAccount);
        }

        var contract = FeedbackCatalog.Find(Contracts.Api.Operations.FeedbackSend)!;
        using var clockOut = new CancellationTokenSource(TimeSpan.FromMilliseconds(contract.TimeoutMs) + Margin, clock);
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(clockOut.Token, lifetime.ApplicationStopping);
        var ct = ending.Token;

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var masking = await services.GetRequiredService<FeedbackMaskingSource>().CreateAsync(ct).ConfigureAwait(false);
        if (masking.StillFound(item.Masked, item.Written) is { Count: > 0 } found)
        {
            throw FeedbackErrors.Unmasked(found, atPreview: false);
        }

        if (FeedbackFiles.Changed(item.Files) is { } changed)
        {
            throw FeedbackErrors.FileChanged(changed.Name);
        }

        var snapshot = services.GetRequiredService<PluginRegistry>().Snapshot;
        if (snapshot.Find(item.Account.Plugin) is not { Status: PluginStatus.Valid } plugin || !plugin.Manifest.SendsFeedback)
        {
            return HandedOver(item, FeedbackHandOverReason.NoAccount);
        }

        var input = new JsonObject
        {
            ["kind"] = item.Kind,
            ["title"] = item.Title,
            ["description"] = item.Description,
            ["idempotency_key"] = item.Key,
        };
        if (item.Files.Count > 0)
        {
            input["files"] = new JsonArray([.. item.Files.Select(file => (JsonNode)new JsonObject { ["path"] = file.Path, ["name"] = file.Name, ["size"] = file.Size })]);
        }

        if (contract.CheckInput(input) is { Count: > 0 } problems)
        {
            throw new InvalidOperationException($"The item composed for '{contract.Id}' does not satisfy its schema: {problems.Count} problem(s).");
        }

        var request = new PluginInvocationRequest(
            plugin.Manifest.Id,
            contract.Id,
            input,
            item.Binding?.DeepClone().AsObject(),
            item.Mark,
            Timeout: TimeSpan.FromMilliseconds(contract.TimeoutMs),
            Pinned: new PinnedPlugin(plugin, snapshot.Id),
            Purpose: InvocationPurpose.Feedback);

        PluginInvocationResult invoked;
        try
        {
            invoked = await services.GetRequiredService<IFeedbackInvoker>().InvokeAsync(request, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw Unknown("The send ran out of time before the provider answered, so a request may have been made.");
        }

        switch (invoked.Outcome)
        {
            case InvocationOutcome.Succeeded { Result: JsonObject result } when contract.CheckResult(result).Count == 0
                && FeedbackContract.CheckExternalIds(((InvocationOutcome.Succeeded)invoked.Outcome).ExternalIds).Count == 0
                && FilesOf(item, result) is { } files:
                return await SentAsync(services, slot, actor, reason, plugin, result, files).ConfigureAwait(false);
            case InvocationOutcome.Succeeded:
                throw Unknown("The provider answered outside what the feedback contract publishes, so a request may have been made.");
            case InvocationOutcome.Failed { Error: var error }:
                return Failed(item, contract, error.Code, error.Class, error.Message, error.Details);
            case InvocationOutcome.ProtocolFailure protocol:
                return Failed(item, contract, protocol.Code, OutcomeClassification.ClassOf(protocol.Code), protocol.Message, null);
            default:
                throw new InvalidOperationException($"A send of '{contract.Id}' ended in an outcome nothing reads.");
        }
    }

    /// <summary>
    /// A failure, read by its code where the contract declares it under that class, and otherwise by its class alone: a
    /// refusal of the person hands the item over, and only an ambiguous end keeps the mark from going again.
    /// </summary>
    private static FeedbackSendDto Failed(FeedbackItem item, FeedbackContract contract, string code, FailureClass failureClass, string message, JsonNode? details)
    {
        var declared = contract.FailureCodes.Any(failure => failure.Code == code && failure.Class == failureClass);
        var read = declared
            ? code
            : failureClass switch
            {
                FailureClass.Ambiguous => FeedbackContract.OutcomeUnknown,
                FailureClass.Transient => FeedbackContract.Unavailable,
                _ => FeedbackContract.Failed,
            };

        return read switch
        {
            FeedbackContract.Refused => HandedOver(item, FeedbackHandOverReason.Refused),
            FeedbackContract.RequesterUnresolved => HandedOver(item, FeedbackHandOverReason.RequesterUnresolved),
            FeedbackContract.Failed => HandedOver(item, FeedbackHandOverReason.SendFailed),
            FeedbackContract.OutcomeUnknown => throw Unknown(message),
            _ => throw FeedbackErrors.Provider(read, message, RetryAfter(details)),
        };
    }

    /// <summary>
    /// What became of each file, read off a result: one entry for each file of the item, by the path it was given, in its
    /// order, and none where it has no file; any other answer is outside the contract, so null.
    /// </summary>
    private static IReadOnlyList<FeedbackFileSentDto>? FilesOf(FeedbackItem item, JsonObject result)
    {
        if (result["files"] is not JsonArray answered)
        {
            return item.Files.Count == 0 ? [] : null;
        }

        if (answered.Count != item.Files.Count)
        {
            return null;
        }

        var files = new List<FeedbackFileSentDto>(item.Files.Count);
        for (var index = 0; index < item.Files.Count; index++)
        {
            var file = item.Files[index];
            if ((string?)answered[index]!["path"] != file.Path)
            {
                return null;
            }

            var outcome = (string)answered[index]!["outcome"]! switch
            {
                FeedbackContract.Attached => FeedbackFileOutcome.Attached,
                FeedbackContract.NotAttached => FeedbackFileOutcome.NotAttached,
                _ => FeedbackFileOutcome.Unknown,
            };
            files.Add(new FeedbackFileSentDto(file.Name, file.Size, outcome));
        }

        return files;
    }

    private async Task<FeedbackSendDto> SentAsync(IServiceProvider services, FeedbackSlot slot, ActorRef actor, string? reason, LoadedPlugin plugin, JsonObject result, IReadOnlyList<FeedbackFileSentDto> files)
    {
        var item = slot.Item;
        if (!DateTimeOffset.TryParse((string)result["created_at"]!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var createdAt))
        {
            // The contract's date-time admits a moment .NET cannot hold, a leap second say; the request is made, and its
            // answer cannot be kept, so the mark is held as one that may have made it.
            throw Unknown("The provider answered that it made the request at a moment this runtime cannot read.");
        }

        var made = new FeedbackRequestDto((string)result["id"]!, (string)result["status"]!, createdAt);
        var answer = new FeedbackSendDto(item.Mark, FeedbackOutcome.Sent, made, item.Account, null, files);
        try
        {
            var db = services.GetRequiredService<JasonDbContext>();
            services.GetRequiredService<JournalWriter>().Append(
                db,
                actor,
                JournalKinds.FeedbackSent,
                campaign: null,
                key: item.Mark,
                old: null,
                updated: new JsonObject
                {
                    ["kind"] = item.Kind,
                    ["request"] = made.Id,
                    ["status"] = made.Status,
                    ["plugin"] = plugin.Manifest.Id,
                    ["plugin_version"] = plugin.Manifest.Version,
                    ["binding_identity"] = item.Account!.BindingIdentity,
                    ["title"] = Measure(item.Title),
                    ["description"] = Measure(item.Description),
                    ["files"] = files.Count,
                    ["files_attached"] = files.Count(file => file.Outcome == FeedbackFileOutcome.Attached),
                },
                reason: reason);
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The request is made and its answer kept: a line the runtime could not write must not turn the person's
            // send into an error they would answer by sending again.
            LineNotWritten(logger, item.Mark, exception);
        }
        finally
        {
            // Kept only once the line is written or given up: a later send of the mark waits for this one until then, so
            // it is never answered as sent before the line exists.
            lock (slot.Gate)
            {
                slot.Answer = answer;
            }
        }

        return answer;
    }

    private static FeedbackSendDto HandedOver(FeedbackItem item, FeedbackHandOverReason reason) =>
        new(
            item.Mark,
            FeedbackOutcome.HandedOver,
            null,
            null,
            item.HandOver is { } handOver && handOver.Reason == reason
                ? handOver
                : FeedbackService.HandOver(reason, item.Kind, item.Title, item.Description),
            [.. item.Files.Select(file => new FeedbackFileSentDto(file.Name, file.Size, FeedbackFileOutcome.NotAttached))]);

    private static DomainException Unknown(string message) =>
        new(Microsoft.AspNetCore.Http.StatusCodes.Status502BadGateway, FeedbackContract.OutcomeUnknown, message + " " + FeedbackErrors.NotAgain);

    private static int? RetryAfter(JsonNode? details) =>
        details is JsonObject members && members[FeedbackContract.RetryAfterSeconds] is JsonValue value && value.TryGetValue<int>(out var seconds) && seconds >= 0
            ? seconds
            : null;

    private static JsonObject Measure(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new JsonObject { ["bytes"] = bytes.Length, ["hash"] = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes)) };
    }
}
