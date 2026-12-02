namespace Jason.Contracts.Feedback;

/// <summary>Where a person posts an item themselves, and what they are told about that place.</summary>
/// <param name="Place">Which place: <see cref="FeedbackHandOver.ProblemFormPlace"/> or <see cref="FeedbackHandOver.DiscussionsPlace"/>.</param>
/// <param name="Link">The address to open.</param>
/// <param name="AsksForDoctorFile">Whether the place asks for the file <c>jason doctor</c> writes, made without the journal's entries.</param>
/// <param name="Notes">What the person is told about the place, a sentence each.</param>
public sealed record FeedbackPlace(string Place, string Link, bool AsksForDoctorFile, IReadOnlyList<string> Notes);

/// <summary>
/// The hand-over: where an item goes when it cannot be sent for the person — no account to send it under, or a provider
/// that refuses them — so that they post it themselves, in public. The place is chosen by the item's kind alone, here and
/// nowhere else, and so are the words about it.
/// </summary>
public static class FeedbackHandOver
{
    public const string ProblemFormPlace = "problem_form";
    public const string DiscussionsPlace = "discussions";

    public const string PublicNote = "This place is public: anyone can read what is posted there.";

    public const string DoctorFileNote =
        "The form asks for the file jason doctor writes; make it without --include-journal, and read it before attaching it.";

    /// <summary>
    /// Where an item of <paramref name="kind"/> is posted: a problem through the problem form, with the version and the
    /// platform filled in, an idea or a question in the discussions.
    /// </summary>
    public static FeedbackPlace For(string kind, string version, string platform) =>
        kind == FeedbackContract.Problem
            ? new(ProblemFormPlace, PublicRepository.ProblemFormUrl(version, platform), AsksForDoctorFile: true, [PublicNote, DoctorFileNote])
            : new(DiscussionsPlace, PublicRepository.Discussions, AsksForDoctorFile: false, [PublicNote]);
}
