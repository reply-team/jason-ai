using System.Text.Json;
using System.Text.Json.Serialization;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Runtime.Domain;
using Microsoft.AspNetCore.Http;

namespace Jason.Runtime.Api;

/// <summary>
/// How an answer is written: in the API's one dialect, and to a request from inside a run in that dialect with the plain
/// form of a message, an address and a name (<see cref="PlainValues"/>). The form is given by the type of what is
/// answered, as it is written: a work item, an approval, a line of the journal and an entry of the register take it wherever they stand
/// in an answer — alone, in a page, beside a person's record — so an operation that answers one, a new one included, need
/// not know who asked, and no service does.
/// </summary>
public static class RunAnswers
{
    private static readonly JsonSerializerOptions Inside = new(JasonJson.Options)
    {
        Converters =
        {
            new Plainly<WorkItemDto>(PlainValues.Of),
            new Plainly<ApprovalDto>(PlainValues.Of),
            new Plainly<JournalEntryDto>(PlainValues.Of),
            new Plainly<SuppressionDto>(PlainValues.Of),
            new Plainly<SuppressionRemovedDto>(PlainValues.Of),
        },
    };

    /// <summary>The dialect <paramref name="request"/> is answered in: a request says it comes from inside a run by its header (<see cref="InsideARun.AttemptOf"/>).</summary>
    public static JsonSerializerOptions DialectOf(HttpRequest request) =>
        InsideARun.AttemptOf(request) is null ? JasonJson.Options : Inside;

    /// <summary>Writes a value of <typeparamref name="T"/> as what <paramref name="plain"/> makes of it, in the API's dialect.</summary>
    private sealed class Plainly<T>(Func<T, T> plain) : JsonConverter<T>
        where T : class
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("An answer is written in this dialect and never read in it.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, plain(value), JasonJson.Options);
    }
}
