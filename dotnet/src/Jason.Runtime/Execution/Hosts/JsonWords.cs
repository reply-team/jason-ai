using System.Text.Json;

namespace Jason.Runtime.Execution.Hosts;

/// <summary>
/// Words read out of one line of JSON a host printed. Anything that is not what was asked for is null: the line is
/// another program's, and reading it must never be what stops an attempt.
/// </summary>
internal static class JsonWords
{
    public static string? Read(string line, Func<JsonElement, string?> words)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.ValueKind == JsonValueKind.Object ? words(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            // A string that holds half of a character, which JSON may spell and no text can be.
            return null;
        }
        catch (ArgumentException)
        {
            // The line itself holds half of a surrogate pair, which the parser refuses to encode.
            return null;
        }
    }

    public static bool Is(JsonElement element, string property, string value) =>
        element.TryGetProperty(property, out var found) && found.ValueKind == JsonValueKind.String && found.ValueEquals(value);

    public static JsonElement? Object(JsonElement element, string property) =>
        element.TryGetProperty(property, out var found) && found.ValueKind == JsonValueKind.Object ? found : null;

    public static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var found) && found.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(found.GetString())
            ? found.GetString()
            : null;
}
