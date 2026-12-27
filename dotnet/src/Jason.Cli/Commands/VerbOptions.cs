using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Json;

namespace Jason.Cli.Commands;

/// <summary>
/// The options every business verb shares and the parsing they all repeat. The CLI composes a JSON body and
/// nothing more: what a field means is the API's business, so nothing here inspects a value beyond the shape
/// the body itself needs.
/// </summary>
internal static class VerbOptions
{
    public static Option<bool> Human() => new("--human")
    {
        Description = "Render for people instead of printing the JSON response.",
    };

    public static Option<bool> Prompt() => new("--prompt")
    {
        Description = "Print the text that briefs an agent session on this item, instead of the JSON response: what waits, where to stand, the skill to use and what to bring back. It holds nothing of the item itself. Not with --human.",
    };

    /// <summary>The two renderings are two answers to one question; asking for both says nothing.</summary>
    public static void OneRendering(bool human, bool prompt)
    {
        if (human && prompt)
        {
            throw new UsageException("--human and --prompt are two renderings of the answer; give one.");
        }
    }

    /// <summary><paramref name="shape"/> names the fields the object may hold, so the help page is the reference for the body.</summary>
    public static RequestFileOption File(string shape) => new("--file")
    {
        Description = $"Request body as JSON — a path, or - for standard input. {shape} Options given on the command line win.",
    };

    public static Option<string?> Reason() => new("--reason")
    {
        Description = "Why this is done; recorded in the journal.",
    };

    /// <summary>
    /// The key a creating verb sends when, and only when, the caller gives one. Nothing here makes one up: a key the
    /// caller did not choose is one its own retry could not repeat.
    /// </summary>
    public static Option<string?> IdempotencyKey() => new("--idempotency-key")
    {
        Description = "A key you choose for this create. Sending the same command again with the same key creates nothing new and answers with what the first one made; a different request under a key already used is refused.",
    };

    public static Option<int?> Limit() => new("--limit")
    {
        Description = "How many items to return (the runtime defaults to 100, at most 1000).",
    };

    public static Option<string?> Cursor() => new("--cursor")
    {
        Description = "Continue a listing: the next_cursor of the previous page, verbatim.",
    };

    /// <summary>
    /// How a moment is written, and what one with no offset means: said once, for the help of every option that takes one.
    /// </summary>
    public const string MomentForm = "ISO-8601, such as " + IsoMoment.Example + "; with no offset it is read as UTC.";

    /// <summary>The same for the options that refuse a moment with no offset rather than read it as UTC.</summary>
    public const string MomentWithOffsetForm = "ISO-8601 with Z or an offset, such as " + IsoMoment.Example + "; with no offset it is refused.";

    /// <summary>A moment on the command line, sent as typed: the runtime is the one that reads it.</summary>
    public static Option<string?> Moment(string name, string description) => new(name)
    {
        Description = description + " " + MomentForm,
    };

    /// <summary>A moment, or the word <c>now</c>, which <see cref="ResolveMoment"/> works out before the request is sent.</summary>
    public static Option<string?> MomentOrNow(string name, string description) => new(name)
    {
        Description = description + " The word now, or " + MomentForm,
    };

    /// <summary>A moment that has to say its own offset.</summary>
    public static Option<string?> MomentWithOffset(string name, string description) => new(name)
    {
        Description = description + " " + MomentWithOffsetForm,
    };

    /// <summary>
    /// <c>now</c> is this program's clock, sent as the moment it is: the runtime takes moments and never the word, so a
    /// filter means the same thing whoever reads the request afterwards. Anything else goes as typed.
    /// </summary>
    public static string? ResolveMoment(string? value, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return string.Equals(value?.Trim(), "now", StringComparison.OrdinalIgnoreCase)
            ? clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture)
            : value;
    }

    /// <summary>
    /// An option that names alone what others name together: given beside any of <paramref name="inPlaceOf"/>, the command
    /// line is refused with <paramref name="twice"/>. The <paramref name="otherwise"/> options are required where it is left
    /// out, and only there.
    /// </summary>
    /// <remarks>
    /// A command's validators run before the parser asks what is required, so a missing option is refused by the parser's own
    /// rule, in its words and beside whatever else is missing. The help marks what every call needs, so it marks none of
    /// these, and their own words say when each is.
    /// </remarks>
    public static void NamesAlone(Command command, Option alone, string twice, Option[] inPlaceOf, params Option[] otherwise)
    {
        ArgumentNullException.ThrowIfNull(command);

        command.Validators.Add(result =>
        {
            var given = result.GetResult(alone) is not null;
            var help = result.GetResult("--help") is not null;
            foreach (var option in otherwise)
            {
                option.Required = !given && !help;
            }

            if (given && inPlaceOf.Any(option => result.GetResult(option) is not null))
            {
                result.AddError(twice);
            }
        });
    }

    /// <summary>A repeatable option: users write it once per value.</summary>
    public static Option<string[]> Repeatable(string name, string description) => new(name)
    {
        Description = description,
        AllowMultipleArgumentsPerToken = false,
    };

    /// <summary>The body a verb starts from: the file or standard input when <c>--file</c> was given, an empty object otherwise.</summary>
    public static Task<JsonObject> BodyAsync(CliEnvironment env, string? file, string? arrayProperty, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);

        return file is null
            ? Task.FromResult(RequestBody.Empty())
            : RequestBody.FromFileAsync(env, "--file", file, arrayProperty, cancellationToken);
    }

    /// <summary>Any JSON value given on the command line; an absent option stays absent from the body.</summary>
    public static JsonNode? Json(string? text, string option)
    {
        if (text is null)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            throw new UsageException($"{option} must be a JSON value.");
        }
    }

    /// <summary>A JSON object given on the command line, for the options that carry structured values.</summary>
    public static JsonObject? Object(string? text, string option)
    {
        if (text is null)
        {
            return null;
        }

        return Json(text, option) as JsonObject ?? throw new UsageException($"{option} must be a JSON object.");
    }

    /// <summary>The values of a repeatable option as a JSON array, or nothing when it was never given.</summary>
    public static JsonArray? Strings(string[]? values) =>
        values is { Length: > 0 } ? new JsonArray([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]) : null;
}
