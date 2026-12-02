using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Jason.Contracts.Plugins;
using Jason.Runtime.Feedback;
using Jason.Runtime.Plugins.Invocation;

namespace Jason.Runtime.Tests.Feedback;

/// <summary>
/// A provider that sends feedback without a child: each send is answered by the next answer the test queued, else by a
/// request made with the next number, and every request is kept, so a test reads what the provider was handed and how
/// many requests it was asked to make.
/// </summary>
internal sealed class FakeFeedbackInvoker : IFeedbackInvoker
{
    private static readonly OutcomeDiagnostics Diagnostics = new(220, 1, 0, 0);

    private readonly ConcurrentQueue<Func<PluginInvocationRequest, CancellationToken, Task<InvocationOutcome>>> _answers = new();
    private readonly ConcurrentQueue<PluginInvocationRequest> _requests = new();

    public IReadOnlyList<PluginInvocationRequest> Requests => [.. _requests];

    /// <summary>The next sends are answered with these, in order.</summary>
    public void Answer(params InvocationOutcome[] outcomes)
    {
        foreach (var outcome in outcomes)
        {
            _answers.Enqueue((_, _) => Task.FromResult(outcome));
        }
    }

    /// <summary>The next send is answered when <paramref name="answer"/> is, whatever becomes of the request that started it.</summary>
    public void Answer(Func<PluginInvocationRequest, CancellationToken, Task<InvocationOutcome>> answer) => _answers.Enqueue(answer);

    public async Task<PluginInvocationResult> InvokeAsync(PluginInvocationRequest request, CancellationToken cancellationToken)
    {
        _requests.Enqueue(request);
        var outcome = _answers.TryDequeue(out var answer)
            ? await answer(request, cancellationToken).ConfigureAwait(false)
            : Made("FB-" + _requests.Count);
        var provenance = new InvocationProvenance(request.PluginId, "1.4.0", "sha256:0", 1, 1, "pin_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", request.CorrelationId, "snp_1");
        return new PluginInvocationResult(outcome, provenance, null);
    }

    public static InvocationOutcome Made(string id, string status = "new") =>
        new InvocationOutcome.Succeeded(new JsonObject { ["id"] = id, ["status"] = status, ["created_at"] = "2026-12-02T10:15:00Z" }, null, Diagnostics);

    public static InvocationOutcome Failure(string code, FailureClass failureClass, JsonObject? details = null) =>
        new InvocationOutcome.Failed(new OutcomeError(failureClass, code, "the provider said no", details, null), Diagnostics);
}
