using System.Text.RegularExpressions;
using Jason.Contracts.Operations;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

/// <summary>
/// One letter to one person, however many runs it took to write it. A role that is cut short is run again, and the only two
/// things between that second run and a second letter are what it is told the first one made and a key that comes out the
/// same twice; both are words a role reads, so they are held here.
/// </summary>
public partial class SendKeyTests
{
    private const string Begin = "<!-- send-key:begin -->";

    private const string End = "<!-- send-key:end -->";

    /// <summary>The roles that create a send to a person; the other six create none.</summary>
    private static readonly string[] Senders = ["manager", "planner", "responder"];

    [Fact]
    [Critical(Family.D4, "a send's key has one form in every role that creates one")]
    public void Every_role_that_creates_a_send_is_taught_the_same_key_byte_for_byte_and_no_other_role_is()
    {
        var taught = SkillPack.All()
            .Where(skill => skill.IsRole && MarkedBlock.Extract(skill.File, Begin, End) is not null)
            .ToDictionary(skill => skill.Name, skill => MarkedBlock.Extract(skill.File, Begin, End)!, StringComparer.Ordinal);

        Assert.Equal(Senders, taught.Keys.Order(StringComparer.Ordinal));
        var block = taught["planner"];
        Assert.All(taught, role => Assert.True(
            string.Equals(block, role.Value, StringComparison.Ordinal),
            $"'{role.Key}' teaches another key than the planner: {MarkedBlock.FirstDifference(block, role.Value)}"));

        var words = Flat(block);
        Assert.Contains("`<your work item's id>-<operation>-<the contact's id>-<channel>-<number>`", words, StringComparison.Ordinal);
        Assert.Contains("1 for the first, and the 1 is always written", words, StringComparison.Ordinal);

        // Counted within the work item: a number counted over all the person was ever sent moves between two runs.
        Assert.Contains("The number is this item's place among the items of that operation your work item makes for that person on that channel", words, StringComparison.Ordinal);
        Assert.Contains("What an earlier run of your work item made keeps its number.", words, StringComparison.Ordinal);
        Assert.Contains("Nothing else goes into the key: no name, no word of your own, no date and no attempt.", words, StringComparison.Ordinal);

        // Two steps and two channels are two keys each.
        Assert.Contains("end in `-email-1` and `-email-2`", words, StringComparison.Ordinal);
        Assert.Contains("end in `-email-1` and `-linkedin-1`", words, StringComparison.Ordinal);

        // The refusal is where a role would otherwise make a second key for the letter it already has.
        Assert.Contains("that is this letter, in the words an earlier run gave it. Keep it, whatever its status, make no other key for it, and go on.", words, StringComparison.Ordinal);

        // And what takes the next number is no way round a person's no: only an end the skill names by its code.
        Assert.Contains("one this skill has you make in place of a send that ended with a code it names, takes the next number.", words, StringComparison.Ordinal);
    }

    /// <summary>A deep review writes a later touch of a line, which is still the first send of its own work item.</summary>
    [Fact]
    public void The_deep_review_numbers_a_later_touch_by_its_own_work_item()
    {
        var entry = Flat(File.ReadAllText(Path.Combine(Path.GetDirectoryName(SkillPack.Find("manager").File)!, "entries", "deep_review.md")));

        Assert.Contains("Its number counts what this review makes for the person, not the touches of their line, so it is 1 here", entry, StringComparison.Ordinal);
    }

    /// <summary>The operations the block names are the contracts a person decides each one of, so a new send cannot be left out of it unseen.</summary>
    [Fact]
    public void The_key_is_taught_for_every_operation_that_sends_to_a_person()
    {
        var words = Flat(MarkedBlock.Extract(SkillPack.Find("planner").File, Begin, End)!);

        Assert.All(SendOperations(), operation => Assert.Contains($"`{operation}`", words, StringComparison.Ordinal));
    }

    /// <summary>An example is copied before a rule is read: each printed create of a send, in any role's files, has the form itself.</summary>
    [Fact]
    [Critical(Family.D4, "a printed send carries the key's form")]
    public void Every_send_a_role_is_shown_carries_a_key_of_that_form()
    {
        var root = Path.GetDirectoryName(Path.GetDirectoryName(SkillPack.Find("planner").File)!)!;
        var sends = SendOperations();
        var printed = Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories)
            .SelectMany(file => SkillPack.PrintedCommands(file).Select(line => (File: Path.GetRelativePath(root, file).Replace('\\', '/'), Line: line)))
            .Where(shown => shown.Line.StartsWith("jason workitem create ", StringComparison.Ordinal) && sends.Any(send => shown.Line.Contains($"--operation {send} ", StringComparison.Ordinal)))
            .ToList();

        Assert.Equal(["manager/entries/deep_review.md", "planner/SKILL.md", "responder/SKILL.md"], printed.Select(shown => shown.File).Order(StringComparer.Ordinal));
        Assert.All(printed, shown =>
        {
            var operation = OperationOption().Match(shown.Line).Groups[1].Value;
            var contact = ContactOption().Match(shown.Line).Groups[1].Value;
            var channel = ChannelMember().Match(shown.Line).Groups[1].Value;
            var key = KeyOption().Match(shown.Line).Groups[1].Value;
            Assert.Matches($"^wi_[0-9A-Z]{{26}}-{Regex.Escape(operation)}-{contact}-{channel}-1$", key);
        });
    }

    /// <summary>
    /// A host offers a role its skill by the description alone. A later run's envelope already names what was created, and a
    /// small model given only "use when launched" went straight to that instead of to its skill, so it worked untaught: the
    /// description says first, and says every run.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role reads its skill on every run")]
    public void Every_role_s_description_has_it_read_first_and_on_every_run()
    {
        var roles = SkillPack.All().Where(skill => skill.IsRole).ToList();

        Assert.NotEmpty(roles);
        Assert.All(roles, role =>
        {
            var description = DescriptionLine().Match(File.ReadAllText(role.File)).Groups[1].Value;
            Assert.StartsWith("Use first, before any other tool, whenever Jason launches you as the ", description, StringComparison.Ordinal);
            Assert.Contains(", on its first run and on every later one — ", description, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// The two halves of what a later run reads in <c>earlier_work</c>. Told only the first, a run after three letters of ten
    /// would stop at three; told only the second, it would write all ten again.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a later run does not make again what is made")]
    public void A_later_run_is_told_not_to_make_again_what_is_listed()
    {
        var section = LaterRun();

        Assert.Contains("Where it is not null, read it before you create anything", section, StringComparison.Ordinal);
        Assert.Contains("**What it lists is made.** Do not create it again, whatever its key and however you would word it now", section, StringComparison.Ordinal);

        // A read changes nothing and goes stale, and some skills ask for a second one.
        Assert.Contains("A read may be made again, under a key of its own.", section, StringComparison.Ordinal);
        Assert.Contains("`omitted` counts the older items that did not fit: read the campaign's work with `jason workitem list` before you create what may be among them.", section, StringComparison.Ordinal);
    }

    /// <summary>
    /// What counts as a person's letter. After a wait the list holds the work about each person that prepared their letter, and
    /// a run that took that for the letter would write to nobody; and one letter of two is not both.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a later run tells a letter from the work about a person")]
    public void A_later_run_is_told_which_listed_item_is_a_person_s_letter()
    {
        var section = LaterRun();

        Assert.All(SendOperations(), operation => Assert.Contains($"`{operation}`", section, StringComparison.Ordinal));
        Assert.Contains("listed for a person is that letter: do not write it again in other words", section, StringComparison.Ordinal);
        Assert.Contains("An `ai_role` item about a person is not a letter to them: where no send to them is listed, the letter the brief asks for is still to be made.", section, StringComparison.Ordinal);
        Assert.Contains("Where more than one letter to a person is asked for, the key's operation, channel and number say which is made; where they do not, read the item with `jason workitem get`.", section, StringComparison.Ordinal);
    }

    [Fact]
    [Critical(Family.D4, "a later run finishes what is missing")]
    public void A_later_run_is_told_that_what_is_not_listed_is_still_its_to_do()
    {
        var section = LaterRun();

        Assert.Contains("**What the brief asks for and it does not list is yours to do.**", section, StringComparison.Ordinal);
        Assert.Contains("make what is missing, and go on", section, StringComparison.Ordinal);
    }

    [Fact]
    public void A_later_run_does_not_make_again_on_its_own_account_what_ended_without_being_done()
    {
        var section = LaterRun();

        Assert.Contains("An item that is `failed`, `expired` or `cancelled` has ended, and `last_error_code` says why one failed.", section, StringComparison.Ordinal);
        Assert.Contains("A `failed` letter may be a person's no (`approval_rejected`) or may have gone out all the same: do not make it again, unless this skill names its code and says to.", section, StringComparison.Ordinal);
        Assert.Contains("For anything else that ended, where this skill says what follows, do that; where it says nothing, do not make it again, and say in your answer that it ended.", section, StringComparison.Ordinal);
        Assert.Contains("Where the envelope has no `earlier_work` at all, an older runtime launched you: read that list too.", section, StringComparison.Ordinal);
    }

    /// <summary>
    /// The sentences outside the section that say what to do about ended work, held to it: each was once a road, within one
    /// work item, to a second letter after a person's no or after a send that may have gone out.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "no road to a second letter after a no")]
    public void No_role_that_sends_is_told_to_make_an_ended_letter_again_within_its_work_item()
    {
        var planner = Flat(File.ReadAllText(SkillPack.Find("planner").File));
        Assert.Contains("raise the missing research or writing once more, never a send", planner, StringComparison.Ordinal);
        Assert.DoesNotContain("raise the missing work once more", planner, StringComparison.Ordinal);

        var responder = Flat(File.ReadAllText(SkillPack.Find("responder").File));
        Assert.Contains("One that `earlier_work` lists, made by an earlier run of your own work item, is that draft however it ended", responder, StringComparison.Ordinal);

        Assert.All(Senders, role => Assert.Contains(
            "what that means for the work is yours to decide, but a letter that ended is not made again, as \"When this run is not the item's first\" says.",
            Flat(File.ReadAllText(SkillPack.Find(role).File)),
            StringComparison.Ordinal));
    }

    /// <summary>A check-in cut short is followed by another work item, whose keys are its own: the manager's file promises no more than that.</summary>
    [Fact]
    public void The_manager_is_told_that_its_keys_hold_within_one_check_in()
    {
        var skill = Flat(File.ReadAllText(SkillPack.Find("manager").File));

        Assert.Contains("the review after one that was cut short is another work item, with keys of its own", skill, StringComparison.Ordinal);
        Assert.Contains("so look before you create", skill, StringComparison.Ordinal);
    }

    /// <summary>The section every role is held to by the launch contract's own guard, read from one of them.</summary>
    private static string LaterRun()
    {
        var contract = LaunchContract.Extract(SkillPack.Find("planner").File)!;
        var from = contract.IndexOf("### When this run is not the item's first", StringComparison.Ordinal);
        Assert.True(from >= 0, "The launch contract has no section for a run that is not the item's first.");
        var to = contract.IndexOf("\n### ", from + 1, StringComparison.Ordinal);
        return Flat(contract[from..to]);
    }

    private static List<string> SendOperations() =>
        [.. OperationCatalog.All.Where(contract => string.Equals(contract.Approval.Value, "confirm_each", StringComparison.Ordinal)).Select(contract => contract.Id)];

    private static string Flat(string text) => Whitespace().Replace(text, " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^description: (.+?)\r?$", RegexOptions.Multiline)]
    private static partial Regex DescriptionLine();

    [GeneratedRegex(@"--operation (\S+)")]
    private static partial Regex OperationOption();

    [GeneratedRegex(@"--contact (\S+)")]
    private static partial Regex ContactOption();

    [GeneratedRegex("\"channel\":\"([a-z]+)\"")]
    private static partial Regex ChannelMember();

    [GeneratedRegex(@"--idempotency-key (\S+)")]
    private static partial Regex KeyOption();
}
