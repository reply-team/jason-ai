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

        // A long description, the person's own notes, was shown as one line that sums them up ("Steps 1 to 26, exactly as in
        // your file") with only the masked line written out, and the session vouched that the rest went word for word: the
        // person's yes then sends a text they never read. Real sessions gave the message's length as their reason and their
        // own comparison of the masked text with the notes as their warrant; the list's "whole" alone did not hold them.
        Assert.Contains(
            "**Show the description whole, however long it is.** The person's yes sends exactly that text, and only their own reading of it shows them what the masking changed in their words and what it left there; your own reading of the preview does not stand in for theirs. Write it out as the answer gives it, every line from the first to Jason's facts at the end, even the lines that repeat what they told you: a long item makes a long message.",
            skill,
            StringComparison.Ordinal);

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
        // What is new goes as an item of its own, never as the sent one again; so does a file the send answered not attached,
        // said once here and pointed to from the send's table. With the table saying only that the item is not sent again
        // for the file, real sessions offered a new item with it all the same and, asked to send it, previewed one: the
        // person's ask is served, and a new item is the only way the file reaches the team.
        Assert.Contains(
            "You may offer what is new, or a file that did not go with it, as an item of its own, in new words that name the earlier request's `id` where there is one, previewed and sent on their word like any item.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "| `outcome` `sent`, a file in `files` `not_attached` | The request was made without that file. Name the file, and say that the request stands without it and that the same item is not sent again; if they want the team to have the file, it goes as \"When they ask to change an item already sent, or to add to it\" says. |",
            skill,
            StringComparison.Ordinal);

        // The level and the send are recorded under the person of this login, the name Jason writes that person's other acts
        // under. A session that types an example's name, as one did in a real run, records them under somebody who never said
        // them; and one shown a place for a name and no way to read it asks the person, a question Jason has the answer to.
        // So the login's name is read by its own command, as the command line reads it for its default, and the send names
        // nobody: with no actor the command line writes this login's person. Told to use "the account's" name, real sessions
        // sent under the provider profile's name the preview had just shown. The read is a command of its own because, in
        // an interactive session's auto mode, Claude Code's classifier refused a command holding $(...) as undermining
        // oversight.
        Assert.Contains(
            "The level is the person's own word, set under the person of this login, the name Jason writes this person's other acts under. Read the login's name first, then set the level with the name it printed in place of `<login>`. On Linux and macOS, read it with `whoami`:",
            skill,
            StringComparison.Ordinal);
        // Run by `claude -p` with an allow rule for jason alone, every here-document that carried JSON was refused by Claude
        // Code's own check before it reached Jason ("Contains brace with quote character"), and in its manual mode one asks
        // every time; the value is piped in from printf.
        Assert.Contains("printf '%s\\n' '{\"level\":\"off\"}' | jason preference set feedback.level --actor human:<login> --value-file -", skill, StringComparison.Ordinal);
        // Windows' own whoami, the one cmd and PowerShell run, prints the machine's or the domain's name and a backslash
        // before the login's, and a level set under it is journaled under a second name. So on Windows the name is read as
        // the command line reads it for its default, Environment.UserName, which PowerShell answers from Git Bash too. The
        // skill has lines that set the level for sh and for PowerShell alone, so no other shell is named.
        Assert.Contains(
            "On Windows, read it as Jason does, with `[Environment]::UserName`, since `whoami` there prints the machine's or the domain's name too. From Git Bash that is `powershell -NoProfile -Command \"[Environment]::UserName\"`; in PowerShell:",
            skill,
            StringComparison.Ordinal);
        // A name with a space is split by the shell, and the level's command refuses the second word; Jason Desktop gives
        // such a name in single quotes. A read that prints nothing leaves no name to set the level under.
        Assert.Contains("A name with a space goes in single quotes on the line, as `--actor 'human:Ada Lovelace'`; where the read prints nothing, say in one sentence that the level was not set and why.", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("$(whoami)", skill, StringComparison.Ordinal);
        Assert.Contains(
            "by the `mark` of the preview they read; the command writes the person of this login as the one who sent it:",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("<their-name>", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("the name of the account you run under", skill, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"--actor human:[^<]", skill);

        // The quote is the one part of the item that is theirs. A session that tidies it, as it tidies its own text,
        // sends the team a sentence the person never said, under their name.
        Assert.Contains("Never reword `words`, not to fix spelling, grammar or tone", skill, StringComparison.Ordinal);

        // The masking finds a contact's name as the contact list spells it and without its accents, never by a nickname or a
        // misspelling, and no list of patterns finds every number, address or key. Told to write contacts as they are and
        // leave the rest to the masking, real sessions showed a contact's name the masking did not find whole and sent it.
        // The session knows what it wrote: it reads the masked text before it shows the item, and what is still there goes
        // in other words, before the person reads anything.
        Assert.Contains("A nickname or a misspelling of a contact's name is not recognised: you find it when you read the preview.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "The preview sends nothing and records nothing. **Read its masked `title` and `description` before you show them.** Where a person's name, a contact's company, a phone number, an address or a key you wrote is still there as you wrote it, the masking did not recognise it: word it otherwise in `title` and `text`, leave out of `words` the sentence that holds it, and preview again.",
            skill,
            StringComparison.Ordinal);

        // A refusal of the masking check names kinds and counts only, and at this build the check finds them beside a
        // contact's or a company's name: once the name is out, the words on either side read as another contact's name, or
        // as a key's name and its value. The names stay, as everywhere else the skill writes contacts as they are, and the
        // words beside them change; `words` loses a sentence rather than a word. A second refusal goes to the person: real
        // sessions refused twice previewed a third time on their own while that rule was a clause at the paragraph's end,
        // and asked the person once it stood as a paragraph of its own.
        Assert.Contains(
            "Keep the names, which masking replaces, and change the words beside them: in `title` and `text`, write each contact's and company's name between ordinary words, apart from other names and from the name of a key, a token or a password; leave out of `words` each sentence that holds such a name. Then preview again.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "**A second `feedback_unmasked` for the item is the person's to settle**: what is left out changes what the team reads, so the choice is theirs. Tell them in one sentence that Jason's masking could not clear the item, ask them what to leave out, and stop. Preview again with what they answer.",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("leaving out or generalising what the answer names", skill, StringComparison.Ordinal);

        // Where no account sends, the hand-over is what the person posts in public: handing over a preview the masking missed
        // a name in puts that name on a public page, so what is handed over, by a preview or by a send, is the text of the
        // preview where none is left.
        Assert.Contains(
            "give the person the masked `title` and `description` of the preview where none is left, read as \"Preview, then send\" says, whole, from `hand_over`, and its `link`;",
            skill,
            StringComparison.Ordinal);

        // What a person said stays out of jason's own arguments, as every page of the pack keeps prose out of them. Claude
        // Code refuses a here-document carrying JSON before it reaches Jason, and a single-quoted argument of printf piped
        // in runs; an apostrophe left bare in it would end the quote and break the command, or the words.
        Assert.Contains(
            "The item goes to the preview on standard input, so what the person wrote stays out of `jason`'s own arguments, which carry only identifiers and settings. Pipe it in from `printf`, the whole object as one single-quoted argument, an apostrophe in it written `'\\''`, so the person's words arrive as they said them:",
            skill,
            StringComparison.Ordinal);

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
        // request. A send the person stopped is theirs: told only to send the same mark again, real sessions sent it at the
        // person's first word about it, before asking.
        Assert.Contains("| `request_timed_out`, `runtime_unreachable` from a send, or the command was stopped |", skill, StringComparison.Ordinal);
        Assert.Contains("Send the same mark again to read what it made, on the person's word where they stopped it themselves; never preview this item again to send it.", skill, StringComparison.Ordinal);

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

        // Claude Code refuses a printf operand that holds a list's bracket and a backtick ("array subscript with
        // expansion"): an item with its files in the object and a command written in backticks never reached the preview.
        // Each file goes by --attach on the preview's line, a path, so the object holds no list.
        Assert.Contains("each by its absolute path in an `--attach` of its own on the preview's line, after `--file -`.", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("\"files\":[", skill, StringComparison.Ordinal);

        // A doctor file made with the journal carries what people typed into Jason, which goes only to the support address.
        // The runtime cannot tell the two files apart, since it never opens one, so this rule is the session's alone.
        Assert.Contains("**A doctor file made with `--include-journal` never goes with feedback.**", skill, StringComparison.Ordinal);
        Assert.Contains("a file where it is `true`, or one you cannot tell about, stays out", skill, StringComparison.Ordinal);

        // The file jason doctor writes is made one way by both skills that make it: its dry run shown, one question, and the
        // file written on the person's yes. Told they "may run plain jason doctor", real sessions wrote it before any
        // question, and none loaded the troubleshooting skill to read its way; so its two steps stand here in its own
        // words, read from both files.
        var troubleshooting = Flattened("troubleshooting-jason");
        foreach (var step in new[]
        {
            "**Run the dry run first and show the person what it lists**, because the file is theirs to share or not.",
            "**Then ask the person one question — may I write the file? — and stop.**",
        })
        {
            Assert.Contains(step, troubleshooting, StringComparison.Ordinal);
            Assert.Contains(step, skill, StringComparison.Ordinal);
        }

        Assert.Contains("On their yes, run plain `jason doctor`, read the file at the `path` it prints, and propose it when what it holds bears on the matter.", skill, StringComparison.Ordinal);

        // The feedback skill attaches the doctor's file to an item the person asked for: the troubleshooting skill's two
        // steps and its one question, and none of its readings, which diagnose. Told to read jason status first, sessions
        // asked only to send an item went on to start the runtime the person had reported.
        Assert.Contains(
            "**The file `jason doctor` writes** is made by `jason doctor`, never by feedback. For a problem with Jason itself (a runtime that does not start or answer, an install or an update that failed, work that keeps failing), it is made in two steps, `jason doctor --dry-run` and then `jason doctor`. **Run the dry run first",
            skill,
            StringComparison.Ordinal);

        // What was masked is counted by places: each mark written is one, and a contact's own address or number is the
        // contact's. An example that counted people, "two contacts and one email address were replaced", taught a session
        // to tell the person of two contacts where one contact was named twice.
        Assert.Contains(
            "2. what was masked, from `masked`, in words: each number counts places in the item, and a contact's own address, number or LinkedIn address counts as a contact (\"contacts were replaced in three places, and an email address in one\");",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("two contacts and one email address were replaced", skill, StringComparison.Ordinal);

        // Where no account here sends feedback, no answer comes by email: the item is handed to the person, masked, to post
        // in public. Pages that promised only an answer by email promised what that person never gets. The preview has
        // handed it over already, and a send of its mark only hands it over again, so the hand-over is the one thing done
        // with it: a skill that also listed where it goes among what is shown before the question to send left a session
        // two ways on, and the scenario took either.
        Assert.Contains(
            "Where the preview's `hand_over` is set, no account here sends feedback, and a send of its mark only hands it over again: give the item to the person at once, as \"When Jason cannot send it\" says; there is no send to ask about and none to run. Where it is null, show the person, from the preview where none is left:",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("4. where it goes: to the team that makes Jason, as a request the account's provider makes, answered by email;", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("to the person, masked, to post in public themselves", skill, StringComparison.Ordinal);
        var readme = Whitespace().Replace(File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "README.md")), " ");
        Assert.Contains("you read the item before it goes, and the answer comes by email; where no account here sends feedback, it gives you the masked item to post in public yourself.", readme, StringComparison.Ordinal);
        Assert.Contains("sends it on your word under your own account, and the answer comes by email; where no account here sends feedback, it gives you the masked item to post in public yourself.", readme, StringComparison.Ordinal);
        var handbook = Whitespace().Replace(File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "docs", "handbook.md")), " ");
        Assert.Contains("the answer comes by email. Where it cannot send it, it gives you the masked item to post in one of the public places below.", handbook, StringComparison.Ordinal);

        // A preview refused for one file gives no mark at all: a session that drops the file without a word, or reads the
        // refusal as the item's, sends the person's words without what they chose to add, or nothing.
        Assert.Contains("**A preview refused for a file**", skill, StringComparison.Ordinal);
        Assert.Contains("tell the person which file and why, and preview again without it, or with its right path", skill, StringComparison.Ordinal);

        // In the chat, the person's word is the send's condition there too, not the mode the chat happens to be in. Every
        // send carries one reason, the same words in the chat and outside it: asked for a reason in their own words in the
        // chat, real sessions wrote one of their own outside it too. The chat adds only the actor its instructions name.
        Assert.Contains(
            "run `jason feedback send` only when they tell you to send the item you showed, as the send below, adding `--actor human:<account>` as Jason's first paragraph names them at the end of the command.",
            skill,
            StringComparison.Ordinal);
        // In the chat the item reaches the preview as rule 8 of the chat's instructions hands a request's content, which the
        // chat runs with no question to the person and at any length; piped from printf, the form for everywhere else, it was
        // put to the person in the modes that ask, and refused past the length a question shows. The skill names none of
        // rule 8's forms: shown one, real sessions outside the chat ran it, and Claude Code refused it there.
        var chat = Whitespace().Replace(MarkedBlock.Extract(SkillPack.Find("feedback-on-jason").File, "<!-- desktop-chat:begin -->", "<!-- desktop-chat:end -->") ?? string.Empty, " ");
        Assert.Contains(
            "In any other mode the preview runs as it does anywhere, and the item reaches it as rule 8 of the chat's instructions hands a request's content, which the chat runs at any length, each `--attach` before the item's redirection.",
            chat,
            StringComparison.Ordinal);
        Assert.Contains(
            "The level is set on their word as below, its value handed by `--value-file -` as rule 8 hands content, with `--actor human:<account>` as Jason's first paragraph names them, before its redirection.",
            chat,
            StringComparison.Ordinal);
        // The chat reads nothing of the data directory outside its own folder, in every mode, and refuses a command that
        // names such a path; plain jason doctor writes its file under the logs directory there, so in the chat the file
        // the skill proposes could be neither read nor attached. It is written into the chat's own folder instead. A plain
        // dry run lists a file in the logs directory, so the person would approve one file and another be written, and
        // would meet a name already taken only after their yes: the dry run takes the same --output. The refusal of a
        // name taken offers leaving out --output, which in the chat leads back to the logs directory.
        Assert.Contains(
            "In those modes the file `jason doctor` writes goes into the chat's own folder, the one you work in: plain `jason doctor` writes it in Jason's data directory, and the chat reads nothing of that directory outside its own folder. So both steps \"Files\" gives take the same `--output`: run the dry run as `jason doctor --dry-run --output <the chat's folder>/jason-doctor.json`, with that folder's absolute path in place of `<the chat's folder>`, so that what it lists is the file to be written; where it says a file of that name is there already, use a name of its own, such as `jason-doctor-2.json`. On the person's yes, run the same line without `--dry-run`, then read the file and attach it from there.",
            chat,
            StringComparison.Ordinal);
        Assert.DoesNotContain("<<'EOF'", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("here-document", skill, StringComparison.Ordinal);
        var rules = Whitespace().Replace(File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "desktop", "chat-instructions.md")), " ");
        Assert.Contains("8. A jason command takes a request's content on standard input.", rules, StringComparison.Ordinal);
        Assert.Contains("jason feedback send fbk_01K9ZZZZZZZZZZZZZZZZZZZZZZ --reason 'the person said to send the item shown' ```", skill, StringComparison.Ordinal);
        Assert.Contains("The reason is these words on every send, as they stand. ", skill, StringComparison.Ordinal);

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
        // again on the next matter, after the person said stop. Jason Desktop's Settings holds the level's own switch,
        // so that is where the person is sent for it, by the names the page shows.
        Assert.Contains("When they tell you to stop offering, offer no more in this conversation, whatever the level says", skill, StringComparison.Ordinal);
        Assert.Contains("say that they set the level, which holds in every session, with the switch \"Suggest feedback\" in Settings, under \"Feedback\";", skill, StringComparison.Ordinal);

        // The skills that settle a confusion send a session to "The offer". With the level read in the section before it,
        // real sessions sent there at off offered all the same, with no read; read before the answer, far from the line it
        // decides, the level was told to the person as the answer's first line; and read as a step after the task was done,
        // it was skipped by sessions already writing the message it decides, which took "no value" for their own state. So
        // the read comes just before that message is written, and its rows are what the command answered. A read that
        // fails, as it may in Codex's read-only sandbox while the runtime runs, is not "no value": a session that offers on
        // it offers to a person who set off. Told that the answer decided the message's last line, sessions that read off
        // ended on the level, or said it as soon as they read it, "Level is off, so no feedback offer"; so the off row is
        // the answer's own last sentence, about what they asked. The list names every key, one never set with its value
        // null: a row for a level missing from the list matched no answer the command gives.
        Assert.Contains("2. **Before you write the message that settles it, read the level**; what the command answers decides how that message ends:", skill, StringComparison.Ordinal);
        Assert.Contains("| `feedback.level` at `suggest`, or its `value` null, never set | one closing line,", skill, StringComparison.Ordinal);
        Assert.Contains("| `feedback.level` at `off`, or an error | the last sentence of your answer to what they asked |", skill, StringComparison.Ordinal);

        // In the quick start, a session the installation's lead sent here over a confusing status line ended the quick
        // start's message with the offer in place of its next step. The row that gives the offer line says that, while
        // the quick start runs, its messages end with their next step instead.
        Assert.Contains("While the quick start runs, none: each of its messages ends with its next step. |", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// "Feedback" means something else in Jason too: what a person says about a draft. A change they want in a message is
    /// campaign work, and a description that does not set it apart loads this skill for "make it shorter", and the session
    /// offers to send the team a remark that was meant for the campaign. Work one of Jason's roles did badly is Jason's,
    /// though, and the team wants to hear it: a description or an offer that shuts a role's work out turns away what the
    /// person was let down by.
    /// </summary>
    [Fact]
    public void The_feedback_skill_takes_a_roles_work_and_not_a_change_asked_in_a_message()
    {
        var file = SkillPack.Find("feedback-on-jason").File;
        var description = SkillFrontMatter.Read(file).Top["description"];
        Assert.Contains("about Jason itself", description, StringComparison.Ordinal);
        Assert.Contains("work one of its roles did badly", description, StringComparison.Ordinal);
        Assert.Contains("Not for a change the person wants in a message or a draft: making it is campaign work.", description, StringComparison.Ordinal);

        var skill = Whitespace().Replace(File.ReadAllText(file), " ");
        Assert.Contains("Work one of Jason's roles did is Jason's too:", skill, StringComparison.Ordinal);
        Assert.Contains("is campaign work: making it is their task, and on its own it is no matter for an offer.", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// A host loads a skill when a request matches it, and the answer that settles a person's confusion about Jason is
    /// no request: in a real agent's walk, sessions that settled one from the installation's skill ended with no offer,
    /// every time. The skills a session is in at that moment lead it to the offer before their first section, where
    /// every reader of them has read, and not among what they do not cover: the installation's and the
    /// troubleshooting's. They copy none of it, since when to offer, the level read first and the line are this skill's
    /// alone, and a copy would drift from them. Asked for the load only as their answer ended, real sessions offered
    /// from the lead without making it, at a level they never read. Asked for it at the question, sessions that found
    /// the matter only by their own check, a research result they confirmed wrong, offered from the lead's own words
    /// past that moment, and sessions unsure the question was about Jason skipped it. Asked for it when their own check
    /// made the question one about Jason, sessions asked whether an account a status line named was connected checked
    /// it, found it connected, and loaded nothing. So the lead names the person's question first and the session's own
    /// check second, asks for the load at the point the matter is seen, and says why: how the answer ends turns on the
    /// person's own setting, which only that skill reads. The researcher's and the approvals' skills carry no such
    /// lead: built the same way, the researcher's brought offers at off on line 1, before any read, in its own
    /// example's words ("a research result that let you down when you checked it"), and the approvals' was loaded by no
    /// session about a role's work.
    /// </summary>
    [Theory]
    [InlineData("operating-the-installation", "When the person's question is about something of Jason's that confused them or let them down,", ", or your own check shows that it is, load")]
    [InlineData("troubleshooting-jason", "When the person's question is about something of Jason's that confused them or let them down,", ", or your own check shows that it is, load")]
    public void The_skills_that_settle_a_confusion_about_Jason_lead_to_the_offer_and_copy_none_of_it(string name, string opening, string check)
    {
        var text = File.ReadAllText(SkillPack.Find(name).File).Replace("\r\n", "\n", StringComparison.Ordinal);
        var passage = Assert.Single(
            text.Split("\n\n"),
            paragraph => Whitespace().Replace(paragraph, " ").Contains("load `feedback-on-jason` at that point, beside this skill, and end your answer as its \"The offer\" says: how it ends turns on the person's own setting, which only that skill reads.", StringComparison.Ordinal));
        var said = Whitespace().Replace(passage, " ").Trim();
        Assert.StartsWith(opening, said, StringComparison.Ordinal);
        Assert.Contains(check, said, StringComparison.Ordinal);
        Assert.EndsWith("load `feedback-on-jason` at that point, beside this skill, and end your answer as its \"The offer\" says: how it ends turns on the person's own setting, which only that skill reads.", said, StringComparison.Ordinal);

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
