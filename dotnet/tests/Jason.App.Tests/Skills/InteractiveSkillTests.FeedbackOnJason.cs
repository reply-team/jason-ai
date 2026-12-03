using System.Text.RegularExpressions;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

public partial class InteractiveSkillTests
{
    [Fact]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    public void The_feedback_skill_sends_nothing_without_the_persons_word_and_never_rewords_them()
    {
        var skill = Flattened("feedback-on-jason");

        // An offer the session follows with a composed item, or a preview it runs "to save time", has already written
        // down what the person said about Jason before they agreed that anything should be written at all.
        Assert.Contains("Until they say yes, write no item and run no `jason feedback` command.", skill, StringComparison.Ordinal);

        // The installation's skill sends a session here when it settles a confusion, and the same session goes on into the
        // quick start the moment an install is ready, its first confusion often a line of `jason status`. Said only in the
        // quick start's own skill, the rule loses to the one this skill's leads point to, and the person's first campaign
        // ends a message with an offer instead of its next step.
        Assert.Contains("While the quick start runs, make no offer: its messages end as its steps say.", skill, StringComparison.Ordinal);

        // The send is the step that reaches the provider under the person's own account. Without this sentence a
        // session that showed the preview reads the person's silence, or their "looks fine", as the word to send.
        Assert.Contains("Then ask whether to send it, and stop. **Send only on their word**", skill, StringComparison.Ordinal);
        Assert.Contains("**A no** sends nothing", skill, StringComparison.Ordinal);

        // An item once sent is a request on the team's side, and nothing here changes it. A session told only that "a
        // change is a new preview" takes the person's "add this screenshot too" after the send for one, sends the same item
        // again with more files, and the team gets the request twice. Said without its condition first, real sessions said it
        // after every send, unasked.
        Assert.Contains("**A change** to an item not yet sent", skill, StringComparison.Ordinal);
        Assert.Contains(
            "**When they ask to change an item already sent, or to add to it**, one whose send answered `sent` or ended where it may have gone (the table below): it is closed, and nothing can be changed in it or added to it from here; say so in one sentence.",
            skill,
            StringComparison.Ordinal);
        // Told that what is new is "previewed and sent on their word", a real session took "add this too" for the word to
        // write it, and previewed a new item before any offer of one.
        Assert.Contains(
            "You may offer what is new as an item of its own, in one sentence; write it and preview it only on their yes, in new words that name the earlier request's `id` where there is one, and send it on their word like any item.",
            skill,
            StringComparison.Ordinal);

        // The level and the send are recorded under the actor the command names. A session that types an example's name, as
        // one did in a real run, records them under somebody who never said them; so no example offers one to copy. The
        // level is a preference, the person's own word, which the command line takes under no name but one given: a session
        // told it may use the account's sets it under a name nobody gave, where the other skills ask. The send takes no name
        // of its own: told to use "the account's" name, real sessions asked for a name at every preview and sent under the
        // provider profile's name the preview had just shown; with no actor the command line writes this login's person.
        Assert.Contains(
            "The level is the person's own word, so name them as its actor by the name they gave you, `human:` and that name; where you do not know it, ask it, the one question here, and then set the level:",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "Ask no name for it: where the person gave you their name in this session, name them as its actor, `human:` and that name; where they did not, leave `--actor` out, and the command names the person of this login itself:",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("the name of the account you run under", skill, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"--actor human:[^<]", skill);

        // The quote is the one part of the item that is theirs. A session that tidies it, as it tidies its own text,
        // sends the team a sentence the person never said, under their name.
        Assert.Contains("Never reword `words`, not to fix spelling, grammar or tone", skill, StringComparison.Ordinal);

        // What a person typed, on the command line, is readable by every other program on the machine for as long as
        // the command runs.
        Assert.Contains("goes to the preview on standard input, never on the command line", skill, StringComparison.Ordinal);

        // Where Jason cannot send, the text goes to a page anyone can read. A person told only "post it there" takes it
        // for a private channel to the team and posts what they would never have published.
        Assert.Contains("**say that the place is public**", skill, StringComparison.Ordinal);
        Assert.Contains("You post nothing yourself", skill, StringComparison.Ordinal);

        // The problem form asks for what was run "exactly as typed" and what it answered "exactly as printed", and has no
        // field for a description. A person handed one block cuts it by hand, and fills the fields from what they typed,
        // the addresses the masking replaced among it; a session that lays the text out from the conversation does the
        // same for them. The labels are read from the form, so a field renamed there leaves no layout naming a field the
        // form no longer has.
        foreach (var label in ProblemFormLabels("ran", "answered", "expected", "version", "platform"))
        {
            Assert.Contains($"**{label}**", skill, StringComparison.Ordinal);
        }

        Assert.Contains("Take every word from the masked title and description: nothing from the conversation, which the masking never read.", skill, StringComparison.Ordinal);

        // An outcome nobody knows may already be a request on the team's side; a second send makes two.
        Assert.Contains("**Never send it again**, not by this mark and not by a new preview of the same item.", skill, StringComparison.Ordinal);

        // A send the command stopped waiting for still runs, and may make the request, and so may one whose runtime the
        // command lost after taking it, or one the agent's host stopped, as it stops a command that runs past its limit:
        // told "nothing was made", a session previews the item again at the person's next change, and its send is a second
        // request.
        Assert.Contains("| `request_timed_out`, `runtime_unreachable` from a send, or the command was stopped |", skill, StringComparison.Ordinal);
        Assert.Contains("Send the same mark again to read what it made, and never preview this item again to send it.", skill, StringComparison.Ordinal);

        // A send with files runs for minutes, past the limit an agent's host puts on a command it does not give more.
        Assert.Contains("give the send six minutes", skill, StringComparison.Ordinal);

        // A restart forgets every mark, the unsettled ones too: previewing again is right for an item that never went, and a
        // second request for one that may have.
        Assert.Contains(
            "but never an item whose send may have gone, one that ended in `feedback_outcome_unknown`, `request_timed_out` or `runtime_unreachable`, or whose command was stopped",
            skill,
            StringComparison.Ordinal);

        // The masking reads the item's words alone. A session that says nothing of the files lets the person take the
        // preview's "masked" for the screenshot and the log too, and send a customer's name they would never have sent.
        Assert.Contains("**nothing in a file is masked**", skill, StringComparison.Ordinal);
        Assert.Contains("**the files go as they are: nothing in them is masked**", skill, StringComparison.Ordinal);

        // A doctor file made with the journal carries what people typed into Jason, which goes only to the support address.
        // The runtime cannot tell the two files apart, since it never opens one, so this rule is the session's alone.
        Assert.Contains("**A doctor file made with `--include-journal` never goes with feedback.**", skill, StringComparison.Ordinal);
        Assert.Contains("a file where it is `true`, or one you cannot tell about, stays out", skill, StringComparison.Ordinal);

        // A preview refused for one file gives no mark at all: a session that drops the file without a word, or reads the
        // refusal as the item's, sends the person's words without what they chose to add, or nothing.
        Assert.Contains("**A preview refused for a file**", skill, StringComparison.Ordinal);
        Assert.Contains("tell the person which file and why, and preview again without it, or with its right path", skill, StringComparison.Ordinal);

        // In the chat, the person's word is the send's condition there too, not the mode the chat happens to be in.
        Assert.Contains("run `jason feedback send` only when they tell you to send the item you showed", skill, StringComparison.Ordinal);

        // A chat turn that only reads and proposes is Plan only, where Claude Code refuses the preview as well, or a Codex
        // turn outside Full access, which refuses the send and the level and whose read-only sandbox may keep the preview
        // from the runtime. A session told to preview there "all the same" meets a refusal or reports Jason unreachable,
        // and one that sends the person to "a mode that asks first" sends a Codex user to a mode that still does not send.
        Assert.Contains(
            "Where the chat's mode only reads and proposes, as Jason's first paragraph says of this turn, you run no `jason feedback` command",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("on Claude Code Ask first, Auto-edit or Full access, and on Codex Full access.", skill, StringComparison.Ordinal);

        // Such a turn cannot write the level, which still says suggest: a session that only names another mode offers
        // again on the next matter, after the person said stop.
        Assert.Contains("When they tell you to stop offering, offer no more in this conversation, whatever the level says", skill, StringComparison.Ordinal);

        // A read that fails, as it may in Codex's read-only sandbox while the runtime runs, is not "no value": a session
        // that offers on it offers to a person who set off.
        Assert.Contains("where the read fails, do not offer", skill, StringComparison.Ordinal);

        // The skills that settle a confusion send a session straight to "The offer", past the section that reads the level.
        // Real sessions sent there at off offered all the same, with no read; so the offer itself starts with the read. And
        // one that kept from offering at off said so in its last line, which names feedback to a person who asked to hear
        // no more of it.
        Assert.Contains("**Before any offer, read the level** as \"Two ways in, and the level\" says: at `off`, or where the read fails, there is no offer and no word about one.", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// "Feedback" means two other things in Jason already: what a person says about a draft, and the coaching a role
    /// records. A description that does not set them apart loads this skill for a remark on a message, and the session
    /// offers to send the team a comment that was meant for the campaign. And a host matches a description against what
    /// is happening: one that waits for a matter that "has been settled" is matched only once the person says so
    /// themselves, which is how real sessions met it, never while the session is settling it.
    /// </summary>
    [Fact]
    public void The_feedback_skill_is_loaded_while_a_confusion_about_Jason_is_settled_and_not_for_feedback_on_a_message()
    {
        var description = SkillFrontMatter.Read(SkillPack.Find("feedback-on-jason").File).Top["description"];
        Assert.Contains("about Jason itself", description, StringComparison.Ordinal);
        Assert.Contains("Not for feedback on a message, a draft or a role's work", description, StringComparison.Ordinal);
        Assert.Contains("when you are settling a matter in which Jason confused the person or let them down;", description, StringComparison.Ordinal);
    }

    /// <summary>
    /// A host loads a skill when a request matches it, and the answer that settles a person's confusion about Jason is no
    /// request: in a real agent's walk, sessions that settled one from the installation's skill ended with no offer, every
    /// time. The skills a session is in at that moment lead it to the offer before their first section, where every reader
    /// of them has read, and not among what they do not cover; and they copy none of it, since when to offer, the level
    /// read first and the line are this skill's alone, and a copy would drift from them.
    /// </summary>
    [Theory]
    [InlineData("operating-the-installation")]
    [InlineData("troubleshooting-jason")]
    public void The_skills_that_settle_a_confusion_about_Jason_lead_to_the_offer_and_copy_none_of_it(string name)
    {
        var text = File.ReadAllText(SkillPack.Find(name).File).Replace("\r\n", "\n", StringComparison.Ordinal);
        var passage = Assert.Single(
            text.Split("\n\n"),
            paragraph => Whitespace().Replace(paragraph, " ").Contains("load `feedback-on-jason` before you end it and do as its \"The offer\" says.", StringComparison.Ordinal));
        Assert.StartsWith(
            "When the answer you are about to end settles the person's confusion about Jason,",
            Whitespace().Replace(passage, " ").TrimStart(),
            StringComparison.Ordinal);

        var at = text.IndexOf(passage, StringComparison.Ordinal);
        var first = text.IndexOf("\n## ", StringComparison.Ordinal);
        Assert.True(at < first, $"'{name}' leads to the offer at offset {at}, after its first section at {first}; it belongs before.");

        var own = Runs(ProseOf(passage.Split('\n')));
        Assert.NotEmpty(own);
        var shared = own.Intersect(Runs(Prose(SkillPack.Find("feedback-on-jason").File)), StringComparer.Ordinal).ToList();
        Assert.True(shared.Count == 0, $"'{name}' copies '{shared.FirstOrDefault()}' from feedback-on-jason; point to it instead.");
    }

    /// <summary>The labels of the problem form's fields, by their ids, as the form words them.</summary>
    private static IEnumerable<string> ProblemFormLabels(params string[] ids)
    {
        var form = File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), ".github", "ISSUE_TEMPLATE", "problem.yml"));
        foreach (var id in ids)
        {
            var label = Regex.Match(form, $@"\bid: {id}\s+attributes:\s+label: (?<label>[^\r\n]+)");
            Assert.True(label.Success, $"The problem form has no field '{id}' with a label.");
            yield return label.Groups["label"].Value.Trim();
        }
    }
}
