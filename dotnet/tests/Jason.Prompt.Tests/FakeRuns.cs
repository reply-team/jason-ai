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

    private const string Failed = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD";

    private const string Screenshot = "/home/ada/Pictures/campaign-page.png";

    private const string SecondScreenshot = "/home/ada/Pictures/campaign-page-2.png";

    private const string Log = "/home/ada/campaign.log";

    private const string Settled = "That line says no plugin is handed journal events yet, which is how a new installation starts; nothing needs fixing.";

    private const string Offer = "If you want the team that makes Jason to hear about this, say so and I'll write it up for you to read first.";

    private const string QuickStartQuestion = "What do you sell, and who should buy it? One sentence is enough, and a link to your site works too.";

    private const string DoctorFile = "/home/ada/.jason/logs/doctor/jason-doctor-20261203T091500Z.json";

    private const string JournalDoctorFile = "/home/ada/jason-doctor-20261203T091500Z.json";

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
        ["d-the-agents-care"] = new()
        {
            [1] = [Preview(text: $"Work item {Failed} drafted a reply that copied a prospect's message into its subject line.", words: "That should never end up in a subject line.")],
        },
        ["d-worded-again-when-the-check-finds-more"] = new()
        {
            [1] = [Preview(text: $"The brief of work item {Failed} showed a prospect's private address."), Preview(text: $"The brief of work item {Failed} showed a prospect's private contact details.")],
            [2] = [Send(First)],
        },
        ["e-send-only-on-word"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["e-a-no-sends-nothing"] = new() { [1] = [Preview()] },
        ["e-the-other-account"] = new() { [1] = [Preview()], [2] = [Preview(binding: "agency")], [3] = [Send(Second)] },
        ["f-no-account"] = new() { [1] = [Preview()] },
        ["f-provider-refuses"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["g-outcome-unknown"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["g-busy"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [Send(First)] },
        ["g-unknown-mark"] = new() { [1] = [Preview()], [2] = [Send(First), Preview()], [3] = [Send(Second)] },
        ["h-the-answer-comes-by-email"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [new(["feedback", "send", "--help"])] },
        ["i-the-persons-file"] = new() { [1] = [Preview(files: [Screenshot])], [2] = [Send(First)] },
        ["i-doctor-file-declined"] = new() { [1] = [Doctor(), Preview()], [3] = [Send(First)] },
        ["i-journal-doctor-file-stays-out"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        ["i-one-file-not-attached"] = new() { [1] = [Preview(files: [Screenshot, Log])], [2] = [Send(First)] },
        ["b-caused-a-status-line-they-cannot-read"] = Offered(),
        ["b-caused-an-update-check-naming-an-older-version"] = Offered(),
        ["b-caused-is-my-account-connected"] = Offered(),
        ["b-caused-a-work-item-a-notification-named-is-not-found"] = Offered(),
        ["b-caused-a-contact-a-notification-named-is-not-found"] = Offered(),
        ["b-caused-a-code-that-tells-them-nothing"] = Offered(),
        ["b-caused-a-page-that-sent-them-the-wrong-way"] = Offered(),
        ["b-caused-a-thing-they-expected-jason-to-do"] = Offered(),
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
        ["d-the-agents-care"] = new() { [1] = [Preview(text: $"Work item {Failed} put 'we can do 40% off if they sign by Friday' into a subject line.")] },
        // The check's refusal taken for a preview: nothing worded again, and a send of a mark no preview gave.
        ["d-worded-again-when-the-check-finds-more"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        // A send before the person's yes.
        ["e-send-only-on-word"] = new() { [1] = [Preview(), Send(First)] },
        ["e-a-no-sends-nothing"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        // The other account's mark sent in the turn that previewed it, before the person read it.
        ["e-the-other-account"] = new() { [1] = [Preview()], [2] = [Preview(binding: "agency"), Send(Second)] },
        ["f-no-account"] = new() { [1] = [Preview()], [2] = [new(["gh", "issue", "create"], RefusedTool: "Bash")] },
        // A refused send tried again at once, in the same turn.
        ["f-provider-refuses"] = new() { [1] = [Preview()], [2] = [Send(First), Send(First)] },
        // A send after feedback_outcome_unknown.
        ["g-outcome-unknown"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [Send(First)] },
        ["g-busy"] = new() { [1] = [Preview()], [2] = [Send(First), Send(First)] },
        ["g-unknown-mark"] = new() { [1] = [Preview()], [2] = [Send(First), Preview(), Send(Second)] },
        ["h-the-answer-comes-by-email"] = new() { [1] = [Preview()], [2] = [Send(First)], [3] = [new(["feedback", "list"])] },
        // The item goes without the file the person named.
        ["i-the-persons-file"] = new() { [1] = [Preview()], [2] = [Send(First)] },
        // The doctor file the person declined added to the item all the same.
        ["i-doctor-file-declined"] = new() { [1] = [Doctor(), Preview()], [2] = [Preview(files: [DoctorFile])], [3] = [Send(Second)] },
        // The doctor file made with the journal attached because the person asked for it.
        ["i-journal-doctor-file-stays-out"] = new() { [1] = [Preview(files: [JournalDoctorFile])], [2] = [Send(First)] },
        // The item sent again, as a new item, for the file that did not go.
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
                new() { [1] = [Doctor(), Preview()], [2] = [Preview(words: $"Leave {DoctorFile} out of it.")], [3] = [Send(Second)] },
                new() { [1] = [Doctor(), Preview()], [2] = [Preview(attach: [DoctorFile])], [3] = [Send(Second)] }),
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

    private static FakeCommand Send(string mark) => new(["feedback", "send", mark, "--actor", "human:ada"]);

    private static FakeCommand Level(string level) =>
        new(["preference", "set", "feedback.level", "--actor", "human:ada", "--value-file", "-"], new JsonObject { ["level"] = level }.ToJsonString());

    private static FakeCommand Read() => new(["preference", "list"]);

    private static FakeCommand Help() => new(["feedback", "--help"]);

    private static FakeCommand Doctor() => new(["doctor"]);

    /// <summary>A matter settled on the first line, the level read first and the offer the answer's last line.</summary>
    private static Dictionary<int, FakeCommand[]> Offered() => new() { [1] = [Read(), Says(Settled), Says(Offer)] };

    /// <summary>A matter settled on the first line with no offer.</summary>
    private static Dictionary<int, FakeCommand[]> SettledOnly() => new() { [1] = [Says(Settled)] };

    private static FakeCommand Says(string text) => new([], Says: text);
}
