using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Discovery;
using Jason.Cli.Http;

namespace Jason.Cli.Cards;

/// <summary>The runtime could not be asked: there is no runtime to show anything from.</summary>
internal sealed class RuntimeGoneException : Exception
{
}

/// <summary>The runtime answered and refused the descriptor's token: there is a runtime, and this installation may not ask it.</summary>
internal sealed class TokenRefusedException : Exception
{
}

/// <summary>What one read gave: the body of a success, or the code of a refusal, or neither for a read that failed otherwise.</summary>
internal sealed record CardRead(JsonNode? Body, string? Code)
{
    public static CardRead Failed { get; } = new(null, null);

    /// <summary>The runtime's refusal as it gave it, <c>{"code","message","retryable"}</c>; null for a success or a read that failed otherwise.</summary>
    public JsonObject? Error { get; init; }

    /// <summary>The runtime took the request and did not answer within the operation's own time: the CLI's code for that, which is not retryable.</summary>
    public static CardRead TimedOut(string operation, TimeSpan budget) => new(null, CliErrors.RequestTimedOut)
    {
        Error = new JsonObject
        {
            ["code"] = CliErrors.RequestTimedOut,
            ["message"] = string.Create(CultureInfo.InvariantCulture, $"The runtime took '{operation}' and did not answer within {budget.TotalSeconds:0} seconds, its budget and a margin; it may still be working."),
            ["retryable"] = false,
        },
    };
}

/// <summary>
/// The cards' reads of the Runtime API, made as a verb makes them — the descriptor, its token, the attempt and confinement
/// the environment names — but never printed: what a verb would print on stdout is protocol's ground here. A read the
/// runtime refuses gives its code and leaves its number unknown; a runtime that does not answer ends the whole card.
/// </summary>
internal sealed class CardReads : IDisposable
{
    private readonly RuntimeClient _client;

    private CardReads(RuntimeClient client) => _client = client;

    /// <summary>
    /// The reads of the runtime the data directory's descriptor names, or null where there is no descriptor to read, with
    /// whether one is there that this account may not read. A descriptor with no usable address throws as the client does.
    /// </summary>
    public static CardReads? Open(CliEnvironment env, out bool denied)
    {
        ArgumentNullException.ThrowIfNull(env);
        var look = new DescriptorReader(env.Paths).Look();
        denied = look.Denied;
        if (look.Descriptor is not { } descriptor)
        {
            return null;
        }

        return new CardReads(new RuntimeClient(descriptor, env.AttemptFromEnvironment(), env.Error, env.HttpHandler, env.Clock, confined: env.Confined()));
    }

    public async Task<CardRead> ReadAsync(string operation, JsonObject body, CancellationToken cancellationToken)
    {
        RuntimeResponse response;
        try
        {
            response = await _client.PostAsync(operation, RequestBody.Serialize(body), cancellationToken).ConfigureAwait(false);
        }
        catch (RuntimeTimeoutException timedOut)
        {
            // The runtime took it and is working: this one number is unknown, the card still stands.
            return CardRead.TimedOut(timedOut.Operation, timedOut.Budget);
        }
        catch (HttpRequestException)
        {
            throw new RuntimeGoneException();
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RuntimeGoneException();
        }

        if (response.StatusCode == 401)
        {
            throw new TokenRefusedException();
        }

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(response.Body);
        }
        catch (JsonException)
        {
            return CardRead.Failed;
        }

        return response.IsSuccess
            ? new CardRead(parsed, null)
            : new CardRead(null, McpServer.Text(parsed?["error"]?["code"])) { Error = parsed?["error"]?.DeepClone() as JsonObject };
    }

    public void Dispose() => _client.Dispose();

    /// <summary>A moment as the API writes one: ISO-8601 UTC to the millisecond.</summary>
    public static string Moment(DateTimeOffset moment) =>
        moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>The IANA name of a zone, as <c>campaign activity-by-period</c> names this machine's; UTC where it has none.</summary>
    public static string ZoneName(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (zone.Equals(TimeZoneInfo.Utc))
        {
            return "UTC";
        }

        if (zone.HasIanaId)
        {
            return zone.Id;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : "UTC";
    }

    /// <summary>The midnight, in <paramref name="zone"/>, that begins the day <paramref name="daysBack"/> days before the day of <paramref name="now"/>.</summary>
    public static DateTimeOffset MidnightBefore(DateTimeOffset now, TimeZoneInfo zone, int daysBack)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var day = TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(-daysBack);
        return new DateTimeOffset(day, zone.GetUtcOffset(day));
    }
}
