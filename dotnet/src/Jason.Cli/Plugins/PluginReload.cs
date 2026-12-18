using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;

namespace Jason.Cli.Plugins;

/// <summary>
/// What the runtime answered the reload a verb that changes the plugins directory asks: it loaded the plugins on disk
/// (<see cref="Registry"/>, its answer), it refused and kept the ones it had (<see cref="Refusal"/>, its envelope, and
/// <see cref="RefusalText"/>, as the CLI prints it), or none answered, one refused the descriptor's token, or one took the
/// reload and did not answer it in time (<see cref="Unreached"/>, the envelope the CLI would have printed).
/// </summary>
internal sealed record PluginReloadAnswer(PluginLoad Load, ErrorBody? Refusal, string? RefusalText, string? Registry, ErrorBody? Unreached)
{
    /// <summary>A runtime answered at the descriptor's address and refused the descriptor's capability token.</summary>
    public bool TokenRefused => Unreached?.Code == CliErrors.Unauthorized;

    /// <summary>
    /// A runtime took the reload and did not answer it within its budget and a margin: reachable, and it may have reloaded,
    /// so this is no runtime that could not be asked (<c>request_timed_out</c>, exit 1).
    /// </summary>
    public bool TimedOut => Unreached?.Code == CliErrors.RequestTimedOut;
}

/// <summary>
/// The reload <c>plugin reload</c> asks, asked by <c>plugin install</c>, <c>plugin update</c> and <c>plugin remove</c> after
/// they change the plugins directory: one request, never a runtime started, and the envelope of a runtime that could not be
/// asked read here rather than printed, since it is an answer to the verb that asked.
/// </summary>
internal static class PluginReload
{
    public static async Task<PluginReloadAnswer> AskAsync(CliEnvironment env, string? reason, JsonObject? actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        var body = RequestBody.Empty()
            .Set("reason", reason)
            .SetActor(actor);

        using var unasked = new StringWriter();
        var (_, response) = await OperationRunner.SendAsync(env with { Out = unasked }, Operations.PluginReload, body, cancellationToken).ConfigureAwait(false);
        if (response is null)
        {
            return new PluginReloadAnswer(PluginLoad.AtNextStart, null, null, null, Envelope(unasked.ToString()));
        }

        if (!response.IsSuccess)
        {
            var refusal = OperationRunner.ErrorText(response);
            return new PluginReloadAnswer(PluginLoad.Rejected, Envelope(refusal), refusal, null, null);
        }

        // The runtime answers a reload it performs with 200 and a reload it refuses with an error envelope; there is no
        // third answer to read.
        return new PluginReloadAnswer(PluginLoad.Activated, null, null, response.Body, null);
    }

    /// <summary>The error of an envelope, or null for text that is not one.</summary>
    public static ErrorBody? Envelope(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
