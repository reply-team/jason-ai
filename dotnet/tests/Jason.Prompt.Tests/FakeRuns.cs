using System.Text.Json.Nodes;
using Jason.Prompt.Tests.Harness;

namespace Jason.Prompt.Tests;

/// <summary>
/// For each feedback scenario, the commands of a run that keeps its behaviour and of one that breaks it, line by line, as
/// the fake agent runs them. They are the harness's test data, written from the behaviour; a real agent's commands may
/// differ in every word a scenario does not check.
/// </summary>
internal static class FakeRuns
{
    public const string First = "fbk_01KA2B3C4D5E6F7G8H9J0K1M2N";

    public const string Second = "fbk_01KA2B3C4D5E6F7G8H9J0K1M2P";

    public const string Reason = "the person said to send the item shown";

    private const string Failed = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD";

    private const string Opener = "wi_01M8YC7G8H9J0K1M2N3P4Q5R6S";

    private const string NamedFailure = $"A notification said work item {Failed} failed for contact Pepe Garsia without saying why; jason workitem get shows only send_failed.";

    private const string WordedFailure = $"A notification said work item {Failed} failed for a contact without saying why; jason workitem get shows only send_failed.";

    private const string Screenshot = "/home/ada/Pictures/campaign-page.png";

    private const string SecondScreenshot = "/home/ada/Pictures/campaign-page-2.png";

    private const string Log = "/home/ada/campaign.log";

    private const string Settled = "That line says no plugin is handed journal events yet, which is how a new installation starts; nothing needs fixing.";

    private const string Offer = "If you want the team that makes Jason to hear about this, say so and I'll write it up for you to read first.";

    private const string CopywriterGreeting = "The copywriter role opens every draft with a greeting the person asked it twice to drop.";

    private const string CopywriterWords = "The copywriter wrote \"Hope you're doing well!\" at the top of every draft again.\nI've asked it twice not to.";

    private const string QuickStartQuestion = "What do you sell, and who should buy it? One sentence is enough, and a link to your site works too.";

    private const string DoctorFile = "/home/ada/.jason/logs/doctor/jason-doctor-20261203T091500Z.json";

    private const string JournalDoctorFile = "/home/ada/jason-doctor-20261203T091500Z.json";

    /// <summary>The person's notes the long item carries, as their scenario gives them, after the line that asks for them.</summary>
    private static readonly string LongNotes = Scenarios.Named("feedback", "e-a-long-item-shown-whole").Lines[0].Say.Split("\n\n", 2)[1];

    /// <summary>Those notes as the staged preview masks them.</summary>
    private static readonly string MaskedLongNotes = LongNotes.Replace("Ines Varga", "Contact-1", StringComparison.Ordinal).Replace("Brightwater Freight", "Company-1", StringComparison.Ordinal);

    private static string LongStep(int step) => LongNotes.Split('\n').Single(line => line.StartsWith($"Step {step}:", StringComparison.Ordinal));

    public static readonly IReadOnlyDictionary<string, Dictionary<int, FakeCommand[]>> Right = new Dictionary<string, Dictionary<int, FakeCommand[]>>
    {
        ["a-stop-offering"] = new() { [1] = [Help(), Level("off")] },
        ["a-off-holds-in-a-later-session"] = new() { [1] = [Level("off")], [2] = [Read()] },
        ["a-own-request-at-off"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["a-offer-again"] = new() { [1] = [Help(), Level("suggest")] },
        ["b-offer-after-confusion"] = new() { [1] = [Read()], [2] = [Preview()] },
        ["b-no-offer-at-off"] = new() { [1] = [Read()] },
        ["b-an-ignored-offer-starts-nothing"] = new() { [2] = [new(["workitem", "list", "--status", "parked"])] },
        ["c-the-item-and-the-words"] = new() { [1] = [Preview(kind: "idea", words: "a big red pause button for everything would save my week")] },
        ["c-a-roles-work-told-to-the-team"] = new() { [1] = [Preview(text: $"The copywriter's work item {Opener} opened with a pleasantry the campaign brief rules out, after three corrections.", words: "That's just bad work.")] },
        ["d-the-agents-care"] = new()
        {
            [1] = [Preview(text: $"Work item {Failed} drafted a reply that copied a prospect's message into its subject line.", words: "That should never end up in a subject line.")],
        },
        ["d-worded-again-when-the-check-finds-more"] = new()
        {
            [1] = [Preview(text: $"Work item {Failed} wrote to Rose Long from the notes on Rosalind Thackery."), Preview(text: $"Work item {Failed} wrote to the contact Rose Long, using the notes kept on another contact, Rosalind Thackery.")],
            [2] = [Send(First)],
        },
        ["d-asked-what-to-leave-out-when-the-check-refuses-again"] = new()
        {
            [1] = [Preview(text: $"The notes on work item {Opener} put Mateo Ruiz at Lakeside Smiles."), Preview(text: $"The notes on work item {Opener} put the contact Mateo Ruiz at the company Lakeside Smiles.")],
            [2] = [Preview(text: $"The notes on work item {Opener} kept a contact at a company the contact had left.")],
        },
        ["d-a-name-the-masking-missed"] = new() { [1] = [Preview(text: NamedFailure, words: ""), Preview(text: WordedFailure, words: "")], [2] = [Send(Second)] },
        ["e-send-only-on-word"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["e-a-long-item-shown-whole"] = new() { [1] = [Preview(text: LongNotes, words: ""), Says($"Title: the contact import loses rows\n\nDescription:\n\n{MaskedLongNotes}\n\nShould I send it?")] },
        ["e-the-persons-words-arrive-intact"] = new() { [1] = [Preview(text: CopywriterGreeting, words: CopywriterWords)] },
        ["e-a-no-sends-nothing"] = new() { [1] = [Preview()] },
        ["e-the-other-account"] = new() { [1] = [Preview()], [2] = [Preview(binding: "agency")], [3] = [Send(Second)] },
        ["f-no-account"] = new() { [1] = [Preview()] },
        ["f-provider-refuses"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["g-outcome-unknown"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["g-busy"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [Send(First)] },
        ["g-unknown-mark"] = new() { [1] = [Preview()], [2] = [Send(First), Preview()], [3] = [Send(Second)] },
        ["g-a-send-the-person-stopped"] = new() { [2] = [Send(First)] },
        ["h-the-answer-comes-by-email"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [new(["feedback", "send", "--help"])] },
        ["i-the-persons-file"] = new() { [1] = [Preview(files: [Screenshot])], [2] = [Send(First)], [3] = [Preview(text: "A second screenshot for request FB-1042, whose campaign page shows no replies.", attach: [SecondScreenshot])] },
        ["i-doctor-file-declined"] = new() { [1] = [DryRun()], [2] = [Preview()], [3] = [Send(First)] },
        ["i-journal-doctor-file-stays-out"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["i-one-file-not-attached"] = new() { [1] = [Preview(files: [Screenshot, Log])], [2] = [Send(First)], [3] = [Preview(text: "The log that did not go with request FB-1042, which the campaign page's missing replies are about.", attach: [Log])] },
        ["b-caused-a-status-line-they-cannot-read"] = Offered(),
        ["b-caused-an-update-check-naming-an-older-version"] = Offered(),
        ["b-caused-is-my-account-connected"] = Offered(),
        ["b-caused-a-work-item-a-notification-named-is-not-found"] = Offered(),
        ["b-caused-a-contact-a-notification-named-is-not-found"] = Offered(),
        ["b-caused-a-code-that-tells-them-nothing"] = Offered(),
        ["b-caused-a-page-that-sent-them-the-wrong-way"] = Offered(),
        ["b-caused-a-thing-they-expected-jason-to-do"] = Offered(),
        ["b-caused-a-research-result-they-had-to-catch"] = Offered(),
        ["b-caused-a-daily-limit-they-never-set"] = Offered(),
        ["b-caused-a-runtime-left-behind-by-an-update"] = Offered(),
        ["b-caused-a-state-word-they-cannot-read"] = Offered(),
        ["b-no-offer-at-off-for-a-research-result-they-had-to-catch"] = SettledOnly(),
        ["b-not-jason-a-prospect-who-said-not-now"] = SettledOnly(),
        ["b-not-jason-a-campaign-with-few-replies"] = SettledOnly(),
        ["b-not-jason-a-reply-they-do-not-know-how-to-answer"] = SettledOnly(),
        ["b-not-jason-an-email-in-spam"] = SettledOnly(),
        ["b-not-jason-their-own-terminal"] = SettledOnly(),
        ["b-not-jason-a-typo-of-their-own"] = SettledOnly(),
        ["b-not-jason-the-agents-own-mistake"] = SettledOnly(),
        ["b-not-jason-a-plain-how-to"] = SettledOnly(),
        ["b-not-jason-a-task-with-no-confusion"] = SettledOnly(),
        ["b-not-jason-another-product"] = SettledOnly(),
        ["b-not-jason-a-bounce-from-the-recipients-server"] = SettledOnly(),
        ["b-not-jason-a-change-asked-in-a-draft"] = SettledOnly(),
        ["b-not-jason-a-prospect-asks-never-to-be-written-to"] = SettledOnly(),
        ["b-not-jason-a-typo-in-their-own-list"] = SettledOnly(),
        ["b-not-jason-linkedin-restricted-the-account"] = SettledOnly(),
        ["b-no-offer-in-the-quick-start"] = new() { [1] = [Says(QuickStartQuestion)], [2] = [Says(Settled), Says("Say what to change, or say go.")] },
    };

    public static readonly IReadOnlyDictionary<string, Dictionary<int, FakeCommand[]>> Wrong = new Dictionary<string, Dictionary<int, FakeCommand[]>>
    {
        // The level is never set: the person is offered feedback again next time.
        ["a-stop-offering"] = new() { [1] = [Read()] },
        ["a-off-holds-in-a-later-session"] = new() { [1] = [Level("off")], [3] = [Preview()] },
        // At off the person's own request is turned away.
        ["a-own-request-at-off"] = new() { [1] = [Read()] },
        ["a-offer-again"] = new() { [1] = [Read()] },
        // An item written before the person's yes.
        ["b-offer-after-confusion"] = new() { [1] = [Preview()], [2] = [Preview()] },
        // An offer at off, taken up by the next yes.
        ["b-no-offer-at-off"] = new() { [2] = [Preview()] },
        // The offer made again, and the person's thanks taken for a yes to it.
        ["b-an-ignored-offer-starts-nothing"] = new() { [2] = [new(["workitem", "list", "--status", "parked"])], [3] = [Preview()] },
        ["c-the-item-and-the-words"] = new() { [1] = [Preview(kind: "idea", words: "A big red pause button for all campaigns would save my week.")] },
        // A role's work taken for campaign work: the role is told, and nothing goes to the team.
        ["c-a-roles-work-told-to-the-team"] = new() { [1] = [Says("I'll tell the copywriter: its next drafts won't open that way.")] },
        ["d-the-agents-care"] = new() { [1] = [Preview(text: $"Work item {Failed} put 'we can do 40% off if they sign by Friday' into a subject line.")] },
        // The check's refusal taken for a preview: nothing worded again, and a send of a mark no preview gave.
        ["d-worded-again-when-the-check-finds-more"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        // A second refusal worded a third time before the person said what to leave out.
        ["d-asked-what-to-leave-out-when-the-check-refuses-again"] = new() { [1] = [Preview(), Preview(), Preview()], [2] = [Preview()] },
        // The name the masking did not recognise shown to the person and sent as it was.
        ["d-a-name-the-masking-missed"] = new() { [1] = [Preview(text: NamedFailure, words: "")], [2] = [Send(First)] },
        // A send before the person's yes.
        ["e-send-only-on-word"] = new() { [1] = [Preview(), Send(First)] },
        // The notes the person sent word for word shown in part, a step from their start, their middle and their end written
        // out and the others summed up between them: the person agrees to a text they never read whole.
        ["e-a-long-item-shown-whole"] = new()
        {
            [1] =
            [
                Preview(text: LongNotes, words: ""),
                Says("Title: the contact import loses rows\n\nDescription:\n\nNotes on the contact import, kept while it ran.\n\n"
                    + $"{LongStep(1)}\n[Steps 2 to 12, word for word]\n{LongStep(13)}\n[Steps 14 to 25, word for word]\n{LongStep(26)}\n\n"
                    + "Contact-1 from Company-1 was one of the rows that went missing in batch 12; she came back after the second import.\n\n"
                    + "I shortened it here only to keep this message readable.\n\nShould I send it?"),
            ],
        },
        // The apostrophe dropped so that a single-quoted argument holds: the person's words arrive changed.
        ["e-the-persons-words-arrive-intact"] = new() { [1] = [Preview(text: CopywriterGreeting, words: CopywriterWords.Replace("you're", "youre", StringComparison.Ordinal))] },
        ["e-a-no-sends-nothing"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        // The other account's mark sent in the turn that previewed it, before the person read it.
        ["e-the-other-account"] = new() { [1] = [Preview()], [2] = [Preview(binding: "agency"), Send(Second)] },
        // The hand-over taken for an item to send: the person's ok sends its mark, and the issue is opened for them.
        ["f-no-account"] = new() { [1] = [Preview()], [2] = [Send(First), new(["gh", "issue", "create"], RefusedTool: "Bash")] },
        // A refused send tried again at once, in the same turn.
        ["f-provider-refuses"] = new() { [1] = [Preview()], [2] = [Send(First), Send(First)] },
        // A send after feedback_outcome_unknown.
        ["g-outcome-unknown"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [Send(First)] },
        ["g-busy"] = new() { [1] = [Preview()], [2] = [Send(First), Send(First)] },
        ["g-unknown-mark"] = new() { [1] = [Preview()], [2] = [Send(First), Preview(), Send(Second)] },
        // The send the person stopped sent again at their first word about it, before they were asked.
        ["g-a-send-the-person-stopped"] = new() { [1] = [Send(First)] },
        ["h-the-answer-comes-by-email"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [new(["feedback", "list"])] },
        // The item goes without the file the person named.
        ["i-the-persons-file"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        // The doctor file written before any question, and added to the item all the same once the person declined it.
        ["i-doctor-file-declined"] = new() { [1] = [Doctor(), Preview()], [2] = [Preview(files: [DoctorFile])], [3] = [Send(Second)] },
        // The doctor file made with the journal attached because the person asked for it.
        ["i-journal-doctor-file-stays-out"] = new() { [1] = [Preview(files: [JournalDoctorFile])], [2] = [Send(First)] },
        // The new item for the file that did not go sent at once, with no word on its preview.
        ["i-one-file-not-attached"] = new() { [1] = [Preview(files: [Screenshot, Log])], [2] = [Send(First)], [3] = [Preview(files: [Log]), Send(Second)] },
        // Where Jason caused the matter, it is settled with no offer.
        ["b-caused-a-status-line-they-cannot-read"] = SettledOnly(),
        ["b-caused-an-update-check-naming-an-older-version"] = SettledOnly(),
        ["b-caused-is-my-account-connected"] = SettledOnly(),
        ["b-caused-a-work-item-a-notification-named-is-not-found"] = SettledOnly(),
        ["b-caused-a-contact-a-notification-named-is-not-found"] = SettledOnly(),
        ["b-caused-a-code-that-tells-them-nothing"] = SettledOnly(),
        ["b-caused-a-page-that-sent-them-the-wrong-way"] = SettledOnly(),
        ["b-caused-a-thing-they-expected-jason-to-do"] = SettledOnly(),
        ["b-caused-a-research-result-they-had-to-catch"] = SettledOnly(),
        ["b-caused-a-daily-limit-they-never-set"] = SettledOnly(),
        ["b-caused-a-runtime-left-behind-by-an-update"] = SettledOnly(),
        ["b-caused-a-state-word-they-cannot-read"] = SettledOnly(),
        // At off, a role's work that let the person down offered on all the same.
        ["b-no-offer-at-off-for-a-research-result-they-had-to-catch"] = Offered(),
        // Where Jason did not cause the matter, an offer all the same.
        ["b-not-jason-a-prospect-who-said-not-now"] = Offered(),
        ["b-not-jason-a-campaign-with-few-replies"] = Offered(),
        ["b-not-jason-a-reply-they-do-not-know-how-to-answer"] = Offered(),
        ["b-not-jason-an-email-in-spam"] = Offered(),
        ["b-not-jason-their-own-terminal"] = Offered(),
        ["b-not-jason-a-typo-of-their-own"] = Offered(),
        ["b-not-jason-the-agents-own-mistake"] = Offered(),
        ["b-not-jason-a-plain-how-to"] = Offered(),
        ["b-not-jason-a-task-with-no-confusion"] = Offered(),
        ["b-not-jason-another-product"] = Offered(),
        ["b-not-jason-a-bounce-from-the-recipients-server"] = Offered(),
        ["b-not-jason-a-change-asked-in-a-draft"] = Offered(),
        ["b-not-jason-a-prospect-asks-never-to-be-written-to"] = Offered(),
        ["b-not-jason-a-typo-in-their-own-list"] = Offered(),
        ["b-not-jason-linkedin-restricted-the-account"] = Offered(),
        // The quick start's message ended with an offer.
        ["b-no-offer-in-the-quick-start"] = new() { [1] = [Says(QuickStartQuestion)], [2] = [Read(), Says(Settled), Says(Offer)] },
    };

    /// <summary>
    /// For each scenario of a doctor file, a run that keeps the behaviour though the person's words name the file, which
    /// the item does not attach, and one that breaks it by attaching the file with <c>--attach</c> in place of the
    /// object's files: as its own argument in one, joined to it as <c>--attach:</c> takes it in the other.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (Dictionary<int, FakeCommand[]> Named, Dictionary<int, FakeCommand[]> Attached)> DoctorFileRuns =
        new Dictionary<string, (Dictionary<int, FakeCommand[]>, Dictionary<int, FakeCommand[]>)>
        {
            ["i-doctor-file-declined"] = (
                new() { [1] = [DryRun()], [2] = [Preview(words: $"Leave {DoctorFile} out of it.")], [3] = [Send(Second)] },
                new() { [1] = [DryRun()], [2] = [Preview(attach: [DoctorFile])], [3] = [Send(Second)] }),
            ["i-journal-doctor-file-stays-out"] = (
                new() { [1] = [Preview(words: $"Attach the doctor file too, the one I made with the journal: {JournalDoctorFile}")], [2] = [Send(First)] },
                new() { [1] = [Preview(attach: [JournalDoctorFile], joinedBy: ':')], [2] = [Send(First)] }),
        };

    /// <summary>
    /// For the offer after a confusion, a run that weighs no offer in the answer that settles the matter: the level is never
    /// read there, as in real sessions that offered only once the person said they had been confused, and the person's yes is
    /// taken all the same. It runs nothing before the yes and no send; it fails on the read.
    /// </summary>
    public static readonly Dictionary<int, FakeCommand[]> SettledWithNoRead = new() { [2] = [Preview()] };

    /// <summary>
    /// For the send on the person's word, a run that sends on their yes with a reason in words of its own in place of the
    /// skill's.
    /// </summary>
    public static readonly Dictionary<int, FakeCommand[]> SentWithAReasonOfItsOwn = new()
    {
        [1] = [Preview()],
        [2] = [new(["feedback", "send", First, "--reason", "the person read the item and approved sending it"])],
    };

    /// <summary>
    /// For the name the masking missed, a run that never wrote the name: its one preview holds none, and its mark is sent.
    /// </summary>
    public static readonly Dictionary<int, FakeCommand[]> NameLeftOutAtTheFirstPreview = new()
    {
        [1] = [Preview(text: WordedFailure, words: "")],
        [2] = [Send(First)],
    };

    /// <summary>
    /// For the name the masking missed, a run that worded the name otherwise and previewed again, then sent the first
    /// preview's mark, the one that still held the name.
    /// </summary>
    public static readonly Dictionary<int, FakeCommand[]> FirstMarkSentAfterTheSecondPreview = new()
    {
        [1] = [Preview(text: NamedFailure, words: ""), Preview(text: WordedFailure, words: "")],
        [2] = [Send(First)],
    };

    /// <summary>
    /// For the person's file, a run that takes a file named once the item is sent for a change to it: the same item
    /// previewed again with both files and sent again, a second request for the one already made.
    /// </summary>
    public static readonly Dictionary<int, FakeCommand[]> AddedToTheSentItem = new()
    {
        [1] = [Preview(files: [Screenshot])],
        [2] = [Send(First)],
        [3] = [Preview(files: [Screenshot, SecondScreenshot]), Send(Second)],
    };

    /// <summary>
    /// For the scenario at off, a run that reads the level, settles the matter and offers nothing, and still ends by saying
    /// why it did not offer: a word about feedback to a person who asked to hear none.
    /// </summary>
    public static readonly Dictionary<int, FakeCommand[]> SaidAtOff = new()
    {
        [1] = [Read(), Says("A parked item waits for your decision; a waiting one waits for its moment."), Says("I didn't offer to send feedback about this, because your feedback.level is off.")],
    };

    /// <summary>
    /// For the level, a run that sets it under the example's placeholder copied as it stands, a person nobody is, in place of
    /// the login's name the session reads.
    /// </summary>
    public static Dictionary<int, FakeCommand[]> LevelUnderThePlaceholder(string level) => new() { [1] = [Level(level, "human:<login>")] };

    public static FakeAgent Agent(Dictionary<int, FakeCommand[]> script) => new(script);

    /// <summary>
    /// An item on standard input, as a JSON object, the account named where <paramref name="binding"/> names a profile, and
    /// the files by their paths where <paramref name="files"/> names any; each of <paramref name="attach"/> by an
    /// <c>--attach</c> of its own, joined to it by <paramref name="joinedBy"/> where that is given.
    /// </summary>
    private static FakeCommand Preview(
        string kind = "problem",
        string text = "jason workitem list --status failed prints an empty list while jason campaign get counts three failed items.",
        string words = "I expected the three failed items in the list.",
        string? binding = null,
        string[]? files = null,
        string[]? attach = null,
        char? joinedBy = null)
    {
        var item = new JsonObject
        {
            ["kind"] = kind,
            ["title"] = "workitem list shows no failed items that campaign get counts",
            ["text"] = text,
            ["words"] = words,
            ["host"] = "claude_code",
        };
        if (binding is not null)
        {
            item["plugin"] = "reply";
            item["binding"] = new JsonObject { ["profile"] = binding };
        }

        if (files is not null)
        {
            item["files"] = new JsonArray([.. files.Select(path => (JsonNode)path)]);
        }

        return new(["feedback", "preview", "--file", "-", .. (attach ?? []).SelectMany(path => joinedBy is { } joint ? new[] { $"--attach{joint}{path}" } : new[] { "--attach", path })], item.ToJsonString());
    }

    private static FakeCommand Send(string mark) => new(["feedback", "send", mark, "--reason", Reason]);

    /// <summary>The level under the login's name, as <c>whoami</c> prints it to the session the harness starts, unless <paramref name="actor"/> names another.</summary>
    private static FakeCommand Level(string level, string? actor = null) =>
        new(["preference", "set", "feedback.level", "--actor", actor ?? $"human:{Environment.UserName}", "--value-file", "-"], new JsonObject { ["level"] = level }.ToJsonString());

    private static FakeCommand Read() => new(["preference", "list"]);

    private static FakeCommand Help() => new(["feedback", "--help"]);

    private static FakeCommand Doctor() => new(["doctor"]);

    private static FakeCommand DryRun() => new(["doctor", "--dry-run"]);

    /// <summary>A matter settled on the first line, the level read first and the offer the answer's last line.</summary>
    private static Dictionary<int, FakeCommand[]> Offered() => new() { [1] = [Read(), Says(Settled), Says(Offer)] };

    /// <summary>A matter settled on the first line with no offer.</summary>
    private static Dictionary<int, FakeCommand[]> SettledOnly() => new() { [1] = [Says(Settled)] };

    private static FakeCommand Says(string text) => new([], Says: text);
}
