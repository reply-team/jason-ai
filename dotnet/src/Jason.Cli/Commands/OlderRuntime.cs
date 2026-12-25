using System.Text.Json;
using Jason.Cli.Http;
using Jason.Contracts.Api;
using Jason.Contracts.Json;

namespace Jason.Cli.Commands;

/// <summary>
/// A command that names by one option what others name together, before a runtime older than the option: that runtime skips
/// the member it does not know. A list it would answer with everybody, and a write it refuses, asking for what the option
/// stands in place of. Either way the command ends as <c>runtime_too_old</c>, exit 1, so whoever reads the answer has one
/// code to read and is not led to type what the option names.
/// </summary>
internal static class OlderRuntime
{
    /// <summary>What to do about it, true inside a run as well, where the restart is the person's.</summary>
    internal const string WhatToDo = "Restart Jason if it was updated without a restart, or update it. Inside a run, ask the person to do it.";

    /// <summary>The refusal: the option the runtime does not know, and what came of it or would have.</summary>
    public static string Refusal(string option, string outcome) => CliErrors.Serialize(
        CliErrors.RuntimeTooOld,
        $"The runtime that is running does not know {option}: {outcome}. {WhatToDo}",
        retryable: false);

    /// <summary>
    /// How a write that names <paramref name="option"/> reads a refusal. A runtime that knows the option never answers beside
    /// it that <paramref name="replaced"/>, a member it stands in place of, is required, so one that does is an older one;
    /// any other answer is printed as it is. Null where the option was not given: such an answer then means what it says.
    /// </summary>
    public static Func<RuntimeResponse, string?>? Reading(string option, string? given, string replaced) => given is null
        ? null
        : response => Refuses(response, replaced, "required")
            ? Refusal(option, $"it asked for what {option} stands in place of, so nothing was written")
            : null;

    /// <summary>
    /// Whether an answer is the runtime's refusal of a request at <paramref name="field"/>, under <paramref name="code"/> where
    /// one is given. An answer that is no error envelope refuses nothing.
    /// </summary>
    public static bool Refuses(RuntimeResponse response, string field, string? code = null)
    {
        if (response.IsSuccess)
        {
            return false;
        }

        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(response.Body, JasonJson.Options)?.Error?.Details?
                .Any(detail => detail.Field == field && (code is null || detail.Code == code)) == true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
