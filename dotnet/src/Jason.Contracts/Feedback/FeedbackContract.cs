using System.Text.Json.Nodes;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;

namespace Jason.Contracts.Feedback;

/// <summary>
/// What a provider plugin that declares the feedback contract is invoked for: one item a person agreed to send about
/// Jason, sent to the team that makes it as a request under the person's own account at the provider. A family of its own,
/// beside the canonical operations, the delivery, events and subscription contracts and never among them: it belongs to
/// no campaign, reaches no contact and reads no account.
/// </summary>
/// <remarks>
/// Parsed as strictly as an operation contract: every field is required, a field this build does not know is refused, and
/// both schemas are held to the dialect as the document loads, which compiles nothing, since they carry no pattern.
/// </remarks>
public sealed record FeedbackContract(
    string Id,
    int Version,
    string Intent,
    JsonObject InputSchema,
    JsonObject OutputSchema,
    IReadOnlyList<FailureCode> FailureCodes,
    int TimeoutMs,
    IReadOnlyList<string> Conformance)
{
    /// <summary>The version of the feedback contract this build invokes plugins for, and a send's envelope carries.</summary>
    public const int CurrentVersion = 1;

    public const string Problem = "problem";
    public const string Idea = "idea";
    public const string Question = "question";

    /// <summary>The kinds of item, as the input schema lists them.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [Problem, Idea, Question];

    /// <summary>The most characters a title may have, as the input schema says.</summary>
    public const int TitleMaxLength = 255;

    /// <summary>The most characters the description that goes may have, as the input schema says.</summary>
    public const int DescriptionMaxLength = 8000;

    /// <summary>The most files one item may carry, as the input schema says.</summary>
    public const int MaxFiles = 10;

    /// <summary>The largest file one item may carry, in bytes: 25 MB, as the input schema says.</summary>
    public const long MaxFileBytes = 25L * 1024 * 1024;

    /// <summary>The longest key, as the input schema says: a SHA-256 digest in hex fills it.</summary>
    public const int KeyMaxLength = 64;

    public const string Attached = "attached";
    public const string NotAttached = "not_attached";
    public const string FileOutcomeUnknown = "unknown";

    /// <summary>What may become of a file, as the output schema lists it.</summary>
    public static IReadOnlyList<string> FileOutcomes { get; } = [Attached, NotAttached, FileOutcomeUnknown];

    public const string Invalid = "feedback_invalid";
    public const string Refused = "feedback_refused";
    public const string RequesterUnresolved = "feedback_requester_unresolved";
    public const string LimitReached = "feedback_limit_reached";
    public const string Busy = "feedback_busy";
    public const string Failed = "feedback_failed";
    public const string Unauthorized = "feedback_unauthorized";
    public const string Unavailable = "feedback_unavailable";
    public const string OutcomeUnknown = "feedback_outcome_unknown";
    public const string FilesUnsupported = "feedback_files_unsupported";

    /// <summary>The member of a failure's details that says, in whole seconds, when the next item may go.</summary>
    public const string RetryAfterSeconds = "retry_after_seconds";

    /// <summary>
    /// The failures after which the item is handed to the person to post themselves: the provider refuses them, cannot take
    /// them as the one who asks, or could not make the request.
    /// </summary>
    public static IReadOnlyList<string> HandedOver { get; } = [Refused, RequesterUnresolved, Failed];

    public static FeedbackContract Parse(string source, JsonNode? document)
    {
        var fields = FamilyDocument.Parse(source, document, "a feedback contract", checkDialect: true);
        return new FeedbackContract(
            fields.Id,
            fields.Version,
            fields.Intent,
            fields.InputSchema,
            fields.OutputSchema,
            fields.FailureCodes,
            fields.TimeoutMs,
            fields.Conformance);
    }

    /// <summary>A send's answer against the output schema.</summary>
    public IReadOnlyList<SchemaProblem> CheckResult(JsonNode? result) => CheckResult(result, PatternTiming.Default);

    /// <summary>The same check, with the schema's patterns matched under <paramref name="timing"/>.</summary>
    public IReadOnlyList<SchemaProblem> CheckResult(JsonNode? result, PatternTiming timing) => SchemaValidator.Validate(result, OutputSchema, timing);

    /// <summary>What is wrong with an input the runtime is about to hand a plugin, against the published input schema.</summary>
    public IReadOnlyList<SchemaProblem> CheckInput(JsonNode? input) => CheckInput(input, PatternTiming.Default);

    /// <summary>The same check, with the schema's patterns matched under <paramref name="timing"/>.</summary>
    public IReadOnlyList<SchemaProblem> CheckInput(JsonNode? input, PatternTiming timing) => SchemaValidator.Validate(input, InputSchema, timing);

    /// <summary>A send pins nothing: a request to the team is no provider record of a campaign's.</summary>
    public static IReadOnlyList<SchemaProblem> CheckExternalIds(JsonObject? externalIds) =>
        FamilyDocument.Unpinned(externalIds, "A send of feedback declares no identifier: the request it made is its answer, and it pins nothing.");

    /// <summary>
    /// Whether the person may send the same item again after a send that failed. The runtime never sends one again by
    /// itself; a person may, unless the failure says a request may have been made, which a second send would repeat.
    /// </summary>
    public static bool MaySendAgain(FailureClass failureClass) => failureClass != FailureClass.Ambiguous;
}
