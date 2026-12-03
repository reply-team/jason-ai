using System.Globalization;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Runtime.Domain;
using Jason.Runtime.Feedback.Masking;
using Jason.Runtime.Persistence;
using Microsoft.AspNetCore.Http;

namespace Jason.Runtime.Feedback;

/// <summary>The refusals of the feedback operations. A message names rules, kinds and counts, never what a person typed.</summary>
internal static class FeedbackErrors
{
    public const string PreviewUnknownCode = "feedback_preview_unknown";
    public const string NotHumanCode = "feedback_not_human";
    public const string AccountUnknownCode = "feedback_account_unknown";
    public const string UnmaskedCode = "feedback_unmasked";
    public const string FileChangedCode = "feedback_file_changed";

    public static NotFoundException PreviewUnknown() =>
        new(PreviewUnknownCode, "No preview of this runtime has this mark, or its day is over: only a text feedback.preview showed is sent, so preview the item and send the mark it answers.");

    public static InvalidRequestException NotHuman(ActorType type) =>
        new(NotHumanCode, $"An actor of type '{SnakeCaseEnumConverter<ActorType>.Format(type)}' cannot send feedback; sending it is a person's word.");

    public static InvalidRequestException ActorRequired() =>
        new("actor_required", "actor.id is required on a send of feedback: what is recorded has to name the person whose word it is.");

    public static InvalidRequestException AccountUnknown() =>
        new(AccountUnknownCode, "No route binds this account at a plugin that sends feedback; name one of the accounts a preview lists, or none.");

    /// <summary>
    /// The check found what masking takes out: at a send, because the contacts or the machine changed since the preview; at
    /// the preview, in what masking itself could not write over, so the item is reworded rather than shown.
    /// </summary>
    public static ConflictException Unmasked(IReadOnlyDictionary<MaskKind, int> found, bool atPreview) =>
        new(
            UnmaskedCode,
            "The item still holds what masking takes out — "
            + string.Join(", ", found.OrderBy(entry => entry.Key).Select(entry => string.Create(CultureInfo.InvariantCulture, $"{SnakeCaseEnumConverter<MaskKind>.Format(entry.Key)}: {entry.Value}")))
            + (atPreview
                ? " — that masking could not write over, so no mark is given. Word the item otherwise and preview it again."
                : " — since the contact list or this machine changed after it was previewed. Preview it again and send the new mark."));

    /// <summary>A file of the item is gone, is no longer a file, or has another size than the preview read: nothing went.</summary>
    public static ConflictException FileChanged(string name) =>
        new(
            FileChangedCode,
            $"The file '{name}' is not what the preview showed: it is gone, it is no longer a file, or its size changed. Nothing was sent. Preview the item again and send the new mark.");

    public static ConflictException SentBefore() =>
        new(FeedbackContract.OutcomeUnknown, "An earlier send of this mark may have made a request, so the item is not sent again, under this mark or another: if the request was made, its answer comes by the provider's email.");

    /// <summary>What the provider said, as the API answers it: a code of the contract's, and whether trying later can change it.</summary>
    public static DomainException Provider(string code, string message, int? retryAfterSeconds)
    {
        var (status, retryable) = code switch
        {
            FeedbackContract.LimitReached or FeedbackContract.Busy => (StatusCodes.Status429TooManyRequests, true),
            FeedbackContract.Unavailable => (StatusCodes.Status502BadGateway, true),
            _ => (StatusCodes.Status502BadGateway, false),
        };
        var later = retryAfterSeconds is { } seconds
            ? string.Create(CultureInfo.InvariantCulture, $" The next may go in {seconds} seconds.")
            : string.Empty;
        return new DomainException(status, code, message + later, retryable);
    }
}
