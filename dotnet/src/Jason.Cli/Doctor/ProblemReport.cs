using Jason.Contracts;

namespace Jason.Cli.Doctor;

/// <summary>
/// Where a problem goes once <c>jason doctor</c> has written its file: first to the team that makes Jason as feedback,
/// which the person's agent writes with them and sends on their word; else an issue in the public repository, through
/// its problem form, with the file attached — or, for a file made with the journal's entries, the support address and
/// never an issue. The command leads the person there and sends nothing: sending feedback and opening the issue are the
/// person's acts, and the command keeps its promise of reaching no network.
/// </summary>
public static class ProblemReport
{
    /// <summary>The form's address as the help states it, the two filled-in fields by name.</summary>
    public const string UrlShape =
        PublicRepository.Url + "/issues/new?template=" + PublicRepository.ProblemForm + "&" + PublicRepository.ProblemFormVersionField + "=<version>&"
        + PublicRepository.ProblemFormPlatformField + "=<platform>";

    /// <summary>
    /// Where a problem goes first: to the team that makes Jason, as feedback sent on the person's word, under their account
    /// where one here sends it; with none, the item is handed to them to post in public, which the next line names.
    /// </summary>
    public const string FeedbackFirst =
        "A problem goes first to the team that makes Jason, as feedback: your agent writes it with you and sends it on your word, "
        + "under your own account where one here sends feedback (jason feedback --help).";

    /// <summary>
    /// What a file made with the journal's entries says of feedback in the place of <see cref="FeedbackFirst"/>: an item goes
    /// without it, since that file goes to the support address only.
    /// </summary>
    public const string FeedbackWithoutThisFile =
        "An item of feedback to the team that makes Jason goes without this file: your agent writes it with you and sends it on your word, "
        + "under your own account where one here sends feedback (jason feedback --help).";

    /// <summary>What a default file is and where a file with the journal's entries goes instead, in one sentence each.</summary>
    public const string MadeToBeShared =
        "The file is made to be shared; read it first. A file made with --include-journal goes only to the support address under Getting help, "
        + PublicRepository.GettingHelp + ", never to an issue.";

    /// <summary>What a file made with the journal's entries says first.</summary>
    public const string JournalToSupport =
        "This file was made with --include-journal, so it goes only to the support address under Getting help, " + PublicRepository.GettingHelp + ", never to an issue.";

    /// <summary>The form's address with this build's version and this machine's platform filled in.</summary>
    public static string Url => PublicRepository.ProblemFormUrl(JasonVersion.Current, PublicRepository.Platform);

    /// <summary>
    /// What is printed after a file is written and its warnings: feedback, then the form, then what the file is for; with
    /// the journal's entries, whose warnings have just said that the file goes to the support address only
    /// (<see cref="JournalToSupport"/> among them), that an item of feedback goes without it, then the form for a file made
    /// without them.
    /// </summary>
    public static IReadOnlyList<string> Lines(bool includeJournal) =>
        includeJournal
            ? [FeedbackWithoutThisFile, "Or report it as an issue, in public, with a file made without --include-journal, which is made to be shared; read it first: " + Url]
            : [FeedbackFirst, "Or report it as an issue, in public, with this file attached: " + Url, MadeToBeShared];
}
