using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Cli.Tests.Documentation;
using Jason.Contracts.Operations;
using Jason.Contracts.Skills;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

public partial class RoleSkillTests
{
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_is_told_that_a_reply_is_read_only_through_the_provider()
    {
        var skill = Flattened("responder");

        // The roster calls this role "handles replies", and the one way this build reads a reply is a provider
        // operation's result. A responder that assumed a verb of Jason's read a mailbox would hunt for it and then
        // invent it, which is the failure this whole section of the pack exists to prevent.
        Assert.Contains("This build reads a reply only through the provider.", skill, StringComparison.Ordinal);
        Assert.Contains("no verb of Jason's reads a mailbox", skill, StringComparison.Ordinal);
        Assert.Contains("is in such an item's result, or nowhere, and you never imagine one", skill, StringComparison.Ordinal);

        CarriesTheLaunchContract("responder");
    }

    /// <summary>
    /// The skills decide whether a campaign is linked to a provider's sequence by the pin `jason campaign get` answers,
    /// so the field names they use are held to the DTOs as they serialize: a skill cannot name a field that is not there.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_pin_fields_the_skills_name_are_the_ones_the_dto_serializes()
    {
        var naming = Jason.Contracts.Json.JasonJson.Options.PropertyNamingPolicy!;
        var list = naming.ConvertName(nameof(Jason.Contracts.Api.CampaignDto.ExternalIds));
        var kind = naming.ConvertName(nameof(Jason.Contracts.Api.ExternalIdDto.Kind));
        Assert.Equal("external_ids", list);
        Assert.Equal("kind", kind);
        Assert.NotNull(typeof(Jason.Contracts.Api.CampaignDto).GetProperty(nameof(Jason.Contracts.Api.CampaignDto.ExternalIds)));
        Assert.NotNull(typeof(Jason.Contracts.Api.ExternalIdDto).GetProperty(nameof(Jason.Contracts.Api.ExternalIdDto.Kind)));

        var sentences = new[]
        {
            Flattened("responder"),
            Flattened("manager"),
            FlattenedEntry("manager", "start"),
            FlattenedEntry("manager", "resume"),
        };
        foreach (var text in sentences)
        {
            Assert.Contains($"`{list}`", text, StringComparison.Ordinal);
            Assert.Contains($"whose `{kind}` is `campaign`", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_records_a_stop_in_order_and_proposes_taking_the_person_out()
    {
        var skill = Flattened("responder");

        // Somebody who said stop is the one case where waiting is the harm. Jason's own register first, because it
        // stops Jason's reach at once; then the provider's half, which runs without anybody approving it; and taking
        // them out of the campaign proposed for a person, never done on the responder's own say.
        var register = skill.IndexOf("--nature opt_out --reason", StringComparison.Ordinal);
        var optout = skill.IndexOf("--operation optout.record", StringComparison.Ordinal);
        var stop = skill.IndexOf("--operation enrollment.stop", StringComparison.Ordinal);
        Assert.True(register >= 0 && optout > register && stop > optout, "the register, then the opt-out, then the proposed stop");
        Assert.Contains("runs even while the campaign is paused", skill, StringComparison.Ordinal);
        Assert.Contains("waits for a person", skill, StringComparison.Ordinal);

        // A stop takes a person out of a provider's campaign, and a campaign of Jason's own direct letters has none: there
        // the proposal fails at its claim and costs a person a review at every opt-out, while `optout.record` already
        // completed it.
        Assert.Contains("Read `jason campaign get` first, and propose it only where its `external_ids` holds an item whose `kind` is `campaign`", skill, StringComparison.Ordinal);
        Assert.Contains("which the contract calls `campaign.external_ids.campaign`, and the operation cannot run without it, whatever the context says.", skill, StringComparison.Ordinal);
        Assert.Contains("your summary says in one clause that the campaign holds no provider's campaign, so nothing was stopped there.", skill, StringComparison.Ordinal);
        Assert.Contains("jason campaign get cmp_", skill, StringComparison.Ordinal);
        Assert.Contains("`optout.record` completes the opt-out, you propose no `enrollment.stop`", skill, StringComparison.Ordinal);

        // A campaign that is archived takes no new work, and the provider's opt-out is account-wide.
        Assert.Contains("record the opt-out through any active or paused campaign they are a member of that is routed to the same provider account", skill, StringComparison.Ordinal);
        Assert.Contains("Do not remove them, or archive them or the campaign, until the opt-out has succeeded", skill, StringComparison.Ordinal);
        Assert.Contains("the provider's half waits, and say so", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("rather than acting on it yourself", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// A brief that names a read is a reply in that read's result, and what the responder does is decided by the read's
    /// state when it wakes: one read of its own where the first ended without a result, a question at once where the
    /// first has not ended, since whatever holds it holds a second, and a question where there is no read. It never waits
    /// on the read it was created waiting on.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_reads_the_reply_from_the_read_its_brief_names()
    {
        var skill = Flattened("responder");

        Assert.Contains("When the brief names a `read`", skill, StringComparison.Ordinal);
        Assert.Contains("check its `status` before you trust its result", skill, StringComparison.Ordinal);
        Assert.Contains("you never wait on it again", skill, StringComparison.Ordinal);
        Assert.Contains("- `succeeded`, and your brief's `move_count` is 1 or absent: the reply is that item's result.", skill, StringComparison.Ordinal);

        // Said where the role chooses, and where it first meets the count: a role that has its reply does not look further down.
        Assert.Contains("- `succeeded`, and `move_count` is more than 1: a letter came after this read. Judge nothing yet: make one more read, as below, wait for it, and go on from that one.", skill, StringComparison.Ordinal);
        Assert.Contains("1. Read the reply: the read your brief names, and one more read before you judge where its `move_count` is more than 1.", skill, StringComparison.Ordinal);
        Assert.Contains("`move_count` more than 1 says the thread moved after the read was made.", skill, StringComparison.Ordinal);
        Assert.Contains("- `failed`, `cancelled` or `expired`, so it ended without a result: create one read of your own", skill, StringComparison.Ordinal);
        Assert.Contains("Still no thread after that: ask the person.", skill, StringComparison.Ordinal);
        Assert.Contains("it has not ended: read nothing again, since whatever holds the first read holds a second, and ask the person at once.", skill, StringComparison.Ordinal);
        Assert.Contains("- `read` is null: no route reads the thread for you, so ask the person.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "It names the campaign and the person in words, says the read's status and how long ago the thread moved, and quotes nothing; your own item and the read, where there is one, go in `--reference`, never in the text.",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("fail with a code rather than answer a reply you have not seen", skill, StringComparison.Ordinal);
        Assert.Contains(
            "A run whose `resumption` names your own read reads that read's result there, and never applies these branches to the brief's read again.",
            skill,
            StringComparison.Ordinal);

        // The read of its own is the runtime's read, the same thread at the same page, under a key; the wait on it names it.
        var printed = SkillPack.PrintedCommands(SkillPack.Find("responder").File);
        var reads = printed.Where(line => line.Contains("--operation conversation.get", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, reads.Count);
        var read = reads[0];
        Assert.Contains("--input '{\"thread\":{\"external_id\":\"501\"},\"limit\":20,\"offset\":0}'", read, StringComparison.Ordinal);
        Assert.Contains("--idempotency-key wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD-read-again", read, StringComparison.Ordinal);
        Assert.Equal(20, Jason.Runtime.Dispatch.Responder.ReadLimit);
        Assert.Single(printed, line => line.StartsWith("jason workitem wait ", StringComparison.Ordinal) && line.Contains("a read of my own", StringComparison.Ordinal));

        // The second is made where the thread moved after its read, which the brief counts, under a key that holds the count.
        Assert.Contains("\"limit\":20,\"offset\":0}'", reads[1], StringComparison.Ordinal);
        Assert.Contains("--idempotency-key wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD-read-move-2", reads[1], StringComparison.Ordinal);

        // The last is the next page of a thread longer than the read, under a key of its own.
        Assert.Contains("\"limit\":20,\"offset\":20}'", reads[2], StringComparison.Ordinal);
        Assert.Contains("--idempotency-key wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD-read-next", reads[2], StringComparison.Ordinal);
    }

    /// <summary>
    /// Below the confidence the data file names, the best guess is recorded and the person is asked which category it is:
    /// no draft and no act, and at most as many options as a question holds.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_asks_rather_than_drafts_below_the_confidence_the_data_file_names()
    {
        var skill = Flattened("responder");

        Assert.Equal(0.7, (double)Categories()["question_below"]!);
        Assert.Contains("Where your confidence is below the file's `question_below`", skill, StringComparison.Ordinal);
        Assert.Contains("record your best guess with its confidence first, with `--reaction escalate`, since asking is what is done about it, then ask the person which category it is", skill, StringComparison.Ordinal);

        // The answer backs a verdict only through a question the run that recorded a verdict on the reply raised.
        Assert.Contains("The order is load-bearing: a question raised before the guess is recorded cannot back the person's answer", skill, StringComparison.Ordinal);
        Assert.Contains("The guess is recorded from your own attempt, with no actor typed, never as `role:responder`: a line recorded by the role names no attempt, and then no answer to your question can back a verdict.", skill, StringComparison.Ordinal);
        Assert.Contains("write no draft and act on nothing, with one exception", skill, StringComparison.Ordinal);

        // A probable stop is the one act that does not wait: the register entry is Jason's own and a person lifts it.
        Assert.Contains(
            "where your best guess is `opt_out`, record that guess with `--nature opt_out --contact <their id>`, which puts them on the register at once, and leave the provider's `optout.record` and the proposed stop for the answer",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "the question says that the register was written and the contact locked, and that an answer naming another category has the register's entries taken off but leaves the lock, which only a verdict the person records themselves lifts. Your summary says the register was written.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("Where nobody is named, the stop's steps, below, put the address on the register, and the question says that no contact is locked.", skill, StringComparison.Ordinal);
        Assert.Contains("below `question_below` it is `escalate`", skill, StringComparison.Ordinal);
        Assert.Contains("at most ten, as many as a question holds, the most likely first, and `other` always among them", skill, StringComparison.Ordinal);
        Assert.Contains("A guess is never mirrored: the mirror follows a verdict that stands.", skill, StringComparison.Ordinal);
        Assert.Equal(10, Jason.Runtime.Decisions.DecisionLimits.MaxOptions);
    }

    /// <summary>
    /// An absence, a later moment and a bounce are acted on by a note in the campaign's own role note: nothing is sent,
    /// nothing is created, and a bounce never reaches the register of people who refused.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_notes_a_return_a_later_moment_or_a_bounce_and_sends_nothing()
    {
        var skill = Flattened("responder");

        Assert.Contains("**Note what is due later, and send nothing.**", skill, StringComparison.Ordinal);
        Assert.Contains("the contact's id, the channel's kind and the moment, never the bounce's text", skill, StringComparison.Ordinal);
        Assert.Contains("A bounce never goes on the do-not-contact register", skill, StringComparison.Ordinal);
        Assert.Contains("no draft, no question and no new item", skill, StringComparison.Ordinal);
        Assert.Contains("A reply that fits two ids takes the one whose reaction is due now, and the other fact goes into the note.", skill, StringComparison.Ordinal);

        var note = Assert.Single(
            SkillPack.PrintedCommands(SkillPack.Find("responder").File),
            line => line.StartsWith("jason rolenote set --role responder --campaign ", StringComparison.Ordinal) && line.Contains("\"bounces\"", StringComparison.Ordinal));
        Assert.Contains("under `returns`, each with `contact`, `category` and `back_at`", skill, StringComparison.Ordinal);
        Assert.Contains("under `bounces`, each with `contact`, `channel` and `at`", skill, StringComparison.Ordinal);

        // One shape, the one the manager reads: exactly these keys an entry, and a later moment under returns with its category.
        var words = ShellWords.Split(note).ToList();
        var body = JsonNode.Parse(words[words.IndexOf("--note") + 1])!.AsObject();
        Assert.Equal(["returns", "bounces"], body.Select(member => member.Key));
        foreach (var entry in body["returns"]!.AsArray())
        {
            Assert.Equal(["contact", "category", "back_at"], entry!.AsObject().Select(member => member.Key));
        }

        foreach (var entry in body["bounces"]!.AsArray())
        {
            Assert.Equal(["contact", "channel", "at"], entry!.AsObject().Select(member => member.Key));
        }

        Assert.Contains(body["returns"]!.AsArray(), entry => (string)entry!["category"]! == "not_now");
    }

    /// <summary>
    /// The answer is a reply in the thread the person wrote in, as work: never a new thread, on the thread's own channel,
    /// the whole text in the item under a key of its own, and drafted only after the two checks that can make a reply
    /// wrong. The catalog says the same of the role, and nothing says the answer is only words.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_answers_in_the_person_s_own_thread_and_never_in_a_new_one()
    {
        var skill = Flattened("responder");

        Assert.Contains("you answer with the reading and with the reply item you create.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "What you would write back is a `provider_op` item naming `conversation.reply`, in this campaign, for the person the thread is with, naming the read's thread: it answers inside that thread and reaches nobody else, never a new thread.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "Its `channel` is the thread's, as the read reports it, and its `body` is the whole text, exactly as a person will read it before deciding.",
            skill,
            StringComparison.Ordinal);

        // The read hands each message as the provider holds it, markup included, and a responder imitates what it read:
        // the document refuses a text with a tag or an entity in it, so the skill says what the text is.
        Assert.Contains(
            "What a read returns may carry the provider's markup; what you write is plain text with ordinary line breaks, never a tag such as `<br>` and never an entity such as `&nbsp;`.",
            skill,
            StringComparison.Ordinal);

        // A provider may cut the text at a `<` it takes for a tag's start, so an address goes without its angle brackets.
        Assert.Contains("Write an address or a link without angle brackets, and put no `<` right before a letter.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "**The key of a send has one form, so that the same letter has the same key in every run.** For a `message.send`, a `social_invitation.send` or a `conversation.reply` it is",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("--idempotency-key wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD-conversation.reply-cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD-email-1", skill, StringComparison.Ordinal);
        Assert.Contains(
            "is its document's, `docs/contracts/operations/conversation.reply.md`, and a mismatch comes back as the item's error `thread_contact_mismatch`, with nothing sent.",
            skill,
            StringComparison.Ordinal);

        // Drafted after the two checks that can make a reply wrong: whether there is one to answer, and whose it is.
        var nothing = skill.IndexOf("**Nothing to answer when the latest message is your side's own.**", StringComparison.Ordinal);
        var nobody = skill.IndexOf("**Where your item names nobody, find the person by the read.**", StringComparison.Ordinal);
        var reply = skill.IndexOf("--operation conversation.reply", StringComparison.Ordinal);
        Assert.True(
            nothing >= 0 && nobody > nothing && reply > nobody,
            $"the reply is printed at {reply}, after both checks (nothing to answer at {nothing}, nobody named at {nobody})");

        // What was false once a reply could be sent: that nothing writes a message, and that the answer is only words.
        Assert.DoesNotContain("No operation this build publishes writes a message", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("A reply you draft is this work item's result", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("the words you would send back", skill, StringComparison.Ordinal);
        var catalog = Whitespace().Replace(File.ReadAllText(SkillPack.Catalog()), " ");
        Assert.DoesNotContain("the answer is a reading and a draft rather than anything sent", catalog, StringComparison.Ordinal);
        Assert.DoesNotContain("the answer goes into the person's own thread as a reply a person approves, one approval for each send", catalog, StringComparison.Ordinal);
        Assert.Contains("an answer in the person's own thread as a draft, which a person approves or a standing approval they set for its category releases", catalog, StringComparison.Ordinal);
        Assert.Contains("classified by the categories in the data file beside the skill and by the person's own", catalog, StringComparison.Ordinal);
    }

    /// <summary>
    /// A reply reaches a person, so without a standing approval it parks, and one item is one send: the responder neither
    /// approves nor bundles.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_asks_one_approval_for_each_send()
    {
        var skill = Flattened("responder");

        Assert.Contains("without either, it parks for a person's approval, and you do not approve it.", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("It reaches a person, so it parks for a person's approval", skill, StringComparison.Ordinal);
        Assert.Contains("One work item is one reply to one person and one approval: two replies are two work items, never one item for both.", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// A thread whose latest message is outbound moved for something sent from this side: there is nothing to answer. A
    /// read that stops short of the end is read on once, and where that does not show the latest message either, or nobody
    /// can place the last one, the person is asked.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_has_nothing_to_answer_when_the_latest_message_is_Jason_s_own()
    {
        var skill = Flattened("responder");

        Assert.Contains(
            "**Nothing to answer when the latest message is your side's own.** The read's messages come oldest first; when the last one is `outbound`,",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("there is no reply to answer: say so in your answer and create nothing.", skill, StringComparison.Ordinal);
        Assert.Contains("One case is left: where an `inbound` message no verdict has judged, as below, asks to stop, where an `opt_out` verdict stands on the last one without its `nature`, or where your item's context names that verdict's line as its `verdict`, go through the stop's steps, from the one the `act` line below names.", skill, StringComparison.Ordinal);
        Assert.Contains("**When the read's `has_more` is true, read on.** It does not show you the latest message. Make one more read, of the next page,", skill, StringComparison.Ordinal);
        Assert.Contains(
            "Where that one has more too, or the last message's `direction` is `unknown`, you cannot tell the latest message: create no reply, and ask the person at once.",
            skill,
            StringComparison.Ordinal);
    }

    /// <summary>How far one entry of the do-not-contact register reaches, in the words both skills that teach the verb use.</summary>
    internal const string RegisterReach =
        "Jason's register takes one address or profile at a time; a whole company is kept out by leaving it out of the audience, or its people one by one.";

    /// <summary>
    /// Somebody who asked to stop gets no answer: the stop is recorded and nothing is drafted, so the opt-out section
    /// comes before the reply and says so. A stop from somebody Jason cannot name still reaches the register, by address.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_sends_no_answer_to_a_person_who_asked_to_stop()
    {
        var skill = Flattened("responder");

        Assert.Contains("Somebody who asked to stop is sent no answer: recording the stop is the whole of what you do about that reply.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "4. Put the address on the do-not-contact list in two cases: where no contact took the verdict, whatever step 2 answered, a refusal included; and where step 2 answered with nobody, since the stop then came from an address nobody here holds. This command's own answer decides, never the list's. Name the verdict of step 1 in the reason; where it was refused, leave that part out.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "5. Where that is refused and no contact took the verdict, ask the person: somebody asked to stop, Jason could not take their address from the reply, and the person has to add it to the do-not-contact list.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "jason suppression add --read wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRE --reason \"asked in a reply to be taken off the list, verdict jrn_01JB6K8TQ2W9V4MZ0C3Y7H5NRG\"",
            SkillPack.PrintedCommands(SkillPack.Find("responder").File));
        Assert.Contains(RegisterReach, skill, StringComparison.Ordinal);
        Assert.Contains(
            "Where no contact took the verdict, no `optout.record` item is created, because it needs the person, and your answer says that the provider's half waits for a person.",
            skill,
            StringComparison.Ordinal);
        Assert.True(
            skill.IndexOf("--operation optout.record", StringComparison.Ordinal) < skill.IndexOf("--operation conversation.reply", StringComparison.Ordinal),
            "the stop is taught before the answer");
    }

    /// <summary>
    /// One person may be two contacts here, and the brief names one of them: the stop is recorded for every contact that
    /// holds the address, as the same verdict of the same message, so none is written to on any channel and the reply still
    /// counts once.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_records_a_stop_for_every_contact_of_the_address()
    {
        var skill = Flattened("responder");

        Assert.Contains("2. Ask who holds the address the reply came from. One person may be here as more than one contact.", skill, StringComparison.Ordinal);
        Assert.Contains("3. Record the same verdict once more for each contact it answers that no line of this reply names yet, with the same `--read`, that contact's id and `--nature opt_out`: one whole line for each contact.", skill, StringComparison.Ordinal);
        // A contact stopped and an add refused is told, never asked.
        Assert.Contains("Where it is refused and a contact took the verdict, ask nothing: say in your answer that the address the stop came from is not on the list. Where step 4 did not apply, there is nothing to say.", skill, StringComparison.Ordinal);
        Assert.Contains("A stop may so have a line for more than one person; the reply still counts once, and your result's `verdict` is the first line that names a contact, or your only one.", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// A stop is not lost to a refused command. A host grants a command that begins with `jason` and nothing else, and a
    /// role that set a variable on a line above it was refused, stopped there, and left the stop unrecorded. So the steps
    /// have one order: the verdict and the check of its moment, who holds the address, a verdict for each, the register
    /// where no contact took one, and the person where that is refused too. The shape is said where the commands are typed.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_never_loses_a_stop_to_a_refused_command()
    {
        var skill = Flattened("responder");

        Assert.Contains(
            "1. Record the verdict, with `--nature opt_out` and the person's `--contact`: your item's contact, or the brief's `contact_id` where the item carries none. With neither, leave out `--contact` and `--nature`. Compare `message_at`, as above.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "**A run that has read a stop in the reply it judges never ends with nothing recorded and nobody asked.** Type each of these commands whole, one command in one call, on one line that begins with `jason`. Nothing goes before it: no variable, no `C=cmp_…` line above it. Every id is written out.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "**A command your host refused is typed again, once more, plainly:** the refusal is about its shape, not the work. An error `code` is Jason's own answer: read it.",
            skill,
            StringComparison.Ordinal);

        // A run that finds a stop's verdict standing takes the steps up where that line leaves them.
        Assert.Contains("Where the line's category is `opt_out`, go through the stop's steps, below: from step 2 where its `nature` is `opt_out`, since other contacts may hold the address, and from step 1 where it is not.", skill, StringComparison.Ordinal);

        // The printed commands stand in the order of the steps.
        var at = new[]
        {
            "--contact cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --category opt_out",
            "2. Ask who holds the address the reply came from.",
            "--contact cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRG --category opt_out",
            "jason suppression add --read wi_",
            "5. Where that is refused and no contact took the verdict, ask the person",
        }.Select(step => skill.IndexOf(step, StringComparison.Ordinal)).ToList();
        Assert.True(at.All(index => index >= 0) && at.SequenceEqual(at.Order()), $"The stop's steps stand at [{string.Join(", ", at)}].");

        // The provider's half says what was asked in the role's words, and the read says who.
        Assert.Contains("Say in it, in your own words, what they asked for, and name the read for who wrote.", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// A person may write twice before a role judges. Where the brief counts a move after the read was made, the thread is
    /// read once more before anything is judged, once and no more; and the reply is judged by every message since the last
    /// verdict, so a stop in any of them is the reply's.
    /// </summary>
    [Fact]
    public void The_responder_reads_again_where_the_thread_moved_and_judges_by_every_message_since_the_last_verdict()
    {
        var skill = Flattened("responder");

        Assert.Contains("**Where the thread moved after its read was made, read it once more, before you judge.** The brief's `move_count` is then more than 1, and the read's `has_more` is false. Make one more read, its key ending in that count,", skill, StringComparison.Ordinal);
        Assert.Contains("Do this once: where `earlier_work` lists a read of your own, make no other for it, and go on from that one.", skill, StringComparison.Ordinal);
        Assert.Contains("Where `move_count` is by then higher than the count in its key, or than 1 where its key ends in none, and `last_activity_at` later than the `sent_at` of its last message, a further letter came that you have not read: record your verdict with `--reaction escalate`, draft nothing, and ask the person to look at the thread. A stop takes its own steps first. Where that read gave no result, ended or not, do the same by the brief's read.", skill, StringComparison.Ordinal);
        Assert.Contains("and you judge it by every `inbound` message sent after the latest `message_at` among the thread's verdicts; where you read on, the page before counts too. Where the thread has no verdict, judge it by all of them.", skill, StringComparison.Ordinal);

        // A list answers a page of one campaign, so the person's own list counts too, and a page is turned before a thread is said to have no verdict.
        Assert.Contains("A message at or before the latest verdict's moment is never judged again. The list by the contact shows this person's verdicts in every campaign, and counts for this too. Where your item names nobody, and the campaign's list shows no line of this thread and a `next_cursor`, type it again with `--cursor` before you say the thread has none. The last `inbound` message is judged all the same where no verdict of this campaign stands on it.", skill, StringComparison.Ordinal);
        Assert.Contains("jason journal list --contact cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind reply_classified", SkillPack.PrintedCommands(SkillPack.Find("responder").File));

        // A hand-made item says by a key of its own that a stop is to be carried out, so no other such item starts one again.
        Assert.Contains("Its context has up to three keys: `thread`; `read`, to which the same branches apply; and `verdict`, the `jrn_` id of a line that says they asked to stop, which is there only where that stop is yours to carry out.", skill, StringComparison.Ordinal);

        // A stop in any of them is the reply's; the read names the last sender, so another sender's stop is the person's to place.
        Assert.Contains("**Where any of these messages asks to stop, the reply asks to stop, whatever a later one says.** Go through the stop's steps, below, by the same read. The line then stands on the last `inbound` message and covers every letter before it: that is right, and no reason to ask. Where a later one takes it back or asks something, say so to the person in a question; an absence notice needs none.", skill, StringComparison.Ordinal);
        Assert.Contains("One exception, where the one that asks is not the last `inbound` message and the last does not ask too: in a thread whose `channel` is `email`, where the two `from` are not the same address, null included, do the first of the steps alone, with `--reaction escalate`, and ask the person who is to be stopped. Where the last one asks, all the steps are yours, whatever its `from` shows.", skill, StringComparison.Ordinal);

        // The order: the thread is read whole, its next page included, before it is said to hold nothing to answer, and
        // before it is judged.
        var again = skill.IndexOf("**Where the thread moved after its read was made", StringComparison.Ordinal);
        var further = skill.IndexOf("**When the read's `has_more` is true, read on.**", StringComparison.Ordinal);
        var nothing = skill.IndexOf("**Nothing to answer when", StringComparison.Ordinal);
        var judged = skill.IndexOf("and you judge it by every `inbound` message", StringComparison.Ordinal);
        Assert.True(again >= 0 && further > again && nothing > further && judged > nothing, $"the further read ({again}), the next page ({further}), nothing to answer ({nothing}), then the judgement ({judged})");
    }

    /// <summary>
    /// The read's id names the reply, so every run that reads it records the same one, and the role checks that the line is
    /// about the message it judged. What the read does not show is no reason to stop, and each refusal the runtime or the
    /// command line gives such a command has its step.
    /// </summary>
    [Fact]
    public void The_responder_names_a_reply_by_its_read_and_knows_what_to_do_at_each_refusal()
    {
        var skill = Flattened("responder");

        Assert.Contains("**The read's id is the reply's name.** Where a command below takes `--read`, give the `wi_` id of the read you read the reply in: the brief's `read`, or the one of your own you waited for.", skill, StringComparison.Ordinal);
        Assert.Contains("`null`, or an entry that is missing, says none was given, or not shown here, never that there is none. Go by `--read` all the same,", skill, StringComparison.Ordinal);
        Assert.Contains("**Then compare the answer's `message_at` with the `sent_at` of the read's last `inbound` message alone,** whichever message asked to stop.", skill, StringComparison.Ordinal);
        Assert.Contains("Where they differ, the line is about another message: record nothing more by this read, draft nothing, and ask the person, giving both moments.", skill, StringComparison.Ordinal);

        foreach (var refusal in new[]
        {
            Jason.Runtime.Domain.DomainErrors.ReadNotAConversation().Code,
            Jason.Runtime.Domain.DomainErrors.ReadNotSucceeded("wi_1", Jason.Contracts.Api.WorkItemStatus.Failed).Code,
            Jason.Runtime.Domain.DomainErrors.ReadNotWhole("wi_1").Code,
            Jason.Runtime.Domain.DomainErrors.ReadNamesNoReply("wi_1").Code,
            Jason.Runtime.Domain.DomainErrors.ReadNamesNoAddress("wi_1").Code,
            "runtime_too_old",
        })
        {
            Assert.Contains($"- `{refusal}`: ", skill, StringComparison.Ordinal);
            if (refusal is not ("read_not_a_conversation" or "read_names_no_address"))
            {
                Assert.Contains($"`{refusal}`", FlattenedEntry("manager", "inbound_reply"), StringComparison.Ordinal);
            }
        }

        Assert.Contains("- `runtime_too_old`: Jason was updated and not restarted. Type nothing by hand in its place. Ask the person, on your own item, to restart Jason,", skill, StringComparison.Ordinal);
        Assert.Contains("- Any other code: ask the person.", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// The provider is told of the stop at every record the person has there, or it goes on writing to them from the other:
    /// once for each contact linked to a record of its own. Where the first of them was put away meanwhile, the verdict
    /// holds, and another contact of the address who is still a member carries it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_tells_the_provider_of_a_stop_at_every_record_the_person_has_there()
    {
        var skill = Flattened("responder");

        Assert.Contains(
            "Then the provider's half, for the first of them, and once more, under a key of its own, for each other contact whose `external_ids` in `jason contact get` hold another identifier at that provider, in a campaign they are a member of:",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "the create is refused, `contact_archived` or `contact_not_member`: the verdict you recorded holds. Create it for another contact of that address who is a member of this campaign, by its id; where there is none, create nothing more about them, and say in your summary that the provider was not told.",
            skill,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A line that named no person brings an item that names nobody. The responder records the verdict, then asks by the read
    /// who holds the address the reply came from; exactly one is an answer, and of several the one who
    /// is a member of the campaign, since a reply about anybody else is refused. None, or no one of several, is a question
    /// for a person, never a guess, and the reply's own check is what stands behind a wrong one.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_finds_the_person_through_the_thread_when_its_item_names_nobody()
    {
        var skill = Flattened("responder");

        Assert.Contains("**Where your item names nobody, find the person by the read.** Record the verdict first: against the brief's `contact_id` where it names somebody, a member of this campaign or not, and without `--contact` where it names nobody.", skill, StringComparison.Ordinal);
        Assert.Contains("The answer is everybody here who holds that address, and nobody else. Exactly one such person: the reply names them with `--contact`.", skill, StringComparison.Ordinal);
        Assert.Contains("Of several, answer the one who is a member of this campaign, where exactly one is.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "jason contact list --read wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRE --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
            SkillPack.PrintedCommands(SkillPack.Find("responder").File));

        // A draft is refused under a verdict that names somebody else, so the verdict is said again with the person found.
        Assert.Contains("Where your line does not name that person, record the verdict once more with their `--contact` and the rest as it was: that line is your result's `verdict`, and the one your draft names.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "Otherwise create no reply, and say in your answer that no one person here holds the address, naming the read, which holds who wrote, so that a person can be asked.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("A reply that names the wrong person anyway is refused by the reply's own check, below, with nothing sent.", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// Filing a thread can carry the provider's own meaning, so the responder files only under a category the campaign
    /// lists as its own under one key, written as the provider names it, and only where that name is the recorded
    /// category's own, ignoring case and reading an underscore as a space; anything else is said in the summary and not
    /// filed. A read of one thread reports only the category it sits in now, so nothing is checked against it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_files_the_thread_only_under_a_category_the_campaign_names()
    {
        var skill = Flattened("responder");

        Assert.Contains("**Mirror the verdict only where the campaign names a provider category the same way.**", skill, StringComparison.Ordinal);
        Assert.Contains("under `filing_categories`, a list of category names written as the provider names them.", skill, StringComparison.Ordinal);
        Assert.Contains("equal to the category you recorded, ignoring case and reading `_` as a space", skill, StringComparison.Ordinal);
        Assert.Contains("file it under that name, with a `provider_op` item naming `conversation.classify`, and under nothing else", skill, StringComparison.Ordinal);
        Assert.Contains("The mirror is never a second verdict", skill, StringComparison.Ordinal);
        Assert.Contains("--operation conversation.classify", skill, StringComparison.Ordinal);
        Assert.Contains("`docs/contracts/operations/conversation.classify.md`", skill, StringComparison.Ordinal);
        Assert.Contains("A name the provider does not hold fails `category_not_found`, with nothing filed.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "Where no name meets, or the key is absent or empty, file nothing, and say so in your summary.",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Where the reply calls for filing", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("and the read reports", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("as a read of a thread reports them", skill, StringComparison.Ordinal);

        // The key is said in one more place, written the same way: where a session is told how a thread is filed.
        var session = Flattened("managed-campaign-work");
        Assert.Contains("lists them in the campaign's context under `filing_categories`, written as the provider names them,", session, StringComparison.Ordinal);
        Assert.Contains("files it under one of the provider's own categories, as the provider names them,", session, StringComparison.Ordinal);
        Assert.DoesNotContain("the ones a read of the thread reports", session, StringComparison.Ordinal);
        Assert.DoesNotContain("as a read of a thread reports them", session, StringComparison.Ordinal);
    }

    /// <summary>
    /// A launched responder copies these lines, and a line refused at the create is an answer that never parks: each
    /// <c>--input</c> it prints is judged against the operation's own document, and an operation that needs the person
    /// names one.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void Every_provider_operation_the_responder_prints_carries_arguments_its_document_accepts()
    {
        var operations = new List<string>();
        foreach (var line in SkillPack.PrintedCommands(SkillPack.Find("responder").File).Where(line => line.Contains(" --kind provider_op ", StringComparison.Ordinal)))
        {
            var words = ShellWords.Split(line).ToList();
            string? Value(string option) => words.IndexOf(option) is var at and >= 0 && at < words.Count - 1 ? words[at + 1] : null;

            var operation = Value("--operation") ?? string.Empty;
            var contract = OperationCatalog.Find(operation);
            Assert.True(contract is not null, $"The responder prints a work item for '{operation}', which is no published operation: {line}");
            var input = Value("--input");
            Assert.True(input is not null, $"The responder prints a work item for {operation} with no --input: {line}");
            var problems = SchemaValidator.Verdicts(SchemaValidator.Validate(JsonNode.Parse(input), contract.ArgumentSchema));
            Assert.True(
                problems.Count == 0,
                $"The --input the responder prints for {operation} is refused by its document: "
                + $"{string.Join("; ", problems.Select(problem => $"{problem.Pointer} {problem.Message}"))}. The line: {line}");
            Assert.True(
                contract.Preflight.Contact != ContactRequirement.Required || Value("--contact") is not null,
                $"{operation} needs the person a work item is about, and the line the responder prints for it names none: {line}");
            operations.Add(operation);
        }

        foreach (var operation in new[] { "conversation.get", "optout.record", "enrollment.stop", "conversation.reply", "conversation.classify" })
        {
            Assert.True(
                operations.Contains(operation, StringComparer.Ordinal),
                $"The responder prints work items for [{string.Join(", ", operations)}], and none for {operation}.");
        }
    }

    /// <summary>The base categories, in the order the data file lists them.</summary>
    internal static readonly string[] BaseCategories =
    [
        "interested", "meeting_requested", "meeting_booked", "question", "objection", "not_now", "wrong_person",
        "referral", "out_of_office", "auto_reply", "bounce", "opt_out", "other",
    ];

    /// <summary>The responder's category data, read from the file a person edits.</summary>
    internal static JsonObject Categories() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(SkillPack.Find("responder").Directory, "categories.json")))!.AsObject();

    /// <summary>
    /// The categories are data beside the skill, not prose inside it: a person edits a list, and a launch carries the file
    /// because a role's whole folder travels. The principle opens the file, since it decides every later addition: a
    /// category is what a standing approval is set on, so two replies whose safe reaction differs never share one.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_s_categories_are_a_data_file_beside_its_skill()
    {
        var skill = SkillPack.Find("responder");
        var file = Path.Combine(skill.Directory, "categories.json");
        Assert.True(File.Exists(file), $"No categories.json beside '{skill.File}'.");

        var data = Categories();
        Assert.Equal(["principle", "question_below", "categories"], data.Select(member => member.Key));
        var below = (double)data["question_below"]!;
        Assert.True(below is > 0 and < 1, $"question_below is {below}, where it is a confidence between 0 and 1.");
        Assert.StartsWith(
            "A category is the unit a standing approval is set on, so two replies whose safe reaction differs in what it reaches or in its approval class never share an id, and two replies with the same reaction share one.",
            (string)data["principle"]!,
            StringComparison.Ordinal);

        var entries = data["categories"]!.AsArray().Select(entry => entry!.AsObject()).ToList();
        Assert.Equal(BaseCategories, entries.Select(entry => (string)entry["id"]!));

        // Three members an entry, each one line: the id, what such a reply says, and the default reaction, which opens
        // with the word the verdict records (the four reply.record takes) and a colon.
        foreach (var entry in entries)
        {
            var id = (string)entry["id"]!;
            Assert.True(
                entry.Select(member => member.Key).SequenceEqual(["id", "says", "reaction"]),
                $"'{id}' carries [{string.Join(", ", entry.Select(member => member.Key))}], where an entry is id, says and reaction.");
            Assert.Matches("^[a-z][a-z0-9_]*$", id);
            foreach (var member in new[] { "says", "reaction" })
            {
                var text = (string)entry[member]!;
                Assert.False(string.IsNullOrWhiteSpace(text), $"'{id}' says nothing under {member}.");
                Assert.DoesNotContain('\n', text);
            }

            Assert.Matches("^(act|draft|escalate|none): ", (string)entry["reaction"]!);
        }

        // Where the reaction reaches someone new, protects a person or repairs the channel, it is never a draft: a
        // standing approval on a draft would release what only a person may decide.
        string Word(string id) => ((string)entries.Single(entry => (string)entry["id"]! == id)["reaction"]!).Split(':')[0];
        Assert.Equal("escalate", Word("referral"));
        Assert.Equal("act", Word("opt_out"));
        Assert.Equal("act", Word("bounce"));
        Assert.Equal("act", Word("out_of_office"));
        Assert.Equal("act", Word("not_now"));
        Assert.Equal("none", Word("auto_reply"));
        Assert.Equal("draft", Word("interested"));

        // A reaction is what the role does, and a question it raises quotes nothing: no reaction asks for what the reply
        // said, and the one that always asks names the nearest category instead.
        foreach (var entry in entries)
        {
            var reaction = (string)entry["reaction"]!;
            foreach (var phrase in new[] { "what you read", "what they wrote", "what they said", "the reply's text", "quote the" })
            {
                Assert.False(
                    reaction.Contains(phrase, StringComparison.OrdinalIgnoreCase),
                    $"'{(string)entry["id"]!}' reacts with \"{reaction}\", which asks for the reply's text ('{phrase}').");
            }
        }

        var other = (string)entries.Single(entry => (string)entry["id"]! == "other")["reaction"]!;
        Assert.Contains("the nearest category, why it does not fit, and what you would do", other, StringComparison.Ordinal);
        Assert.Contains("quotes nothing", other, StringComparison.Ordinal);

        // A launch copies what the role's folder holds; the data file is among it.
        var reading = RoleSkillRules.Read(skill.Directory, "responder", int.MaxValue);
        Assert.Null(reading.Problem);
        Assert.Contains(reading.Files, path => Path.GetFileName(path) == "categories.json");
    }

    /// <summary>
    /// One run, one pass through the loop, in the order that keeps a reply to one verdict and one draft: the read, the
    /// thread's open work, the classification, the verdict recorded before anything is done about it, the reaction, the
    /// mirror, and the answer in the item's shape.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_goes_through_the_loop_in_order()
    {
        var skill = Flattened("responder");

        string[] steps =
        [
            "**The loop, in order.**",
            "**What your brief gives you.**",
            "**One verdict per reply, one draft per verdict.**",
            "**Classify by the categories, then by the person's own rules.**",
            "**Record the verdict first, from your own attempt.**",
            "**React as the category says.**",
            "**Answer in the shape your item asks for.**",
        ];
        var at = steps.Select(step => skill.IndexOf(step, StringComparison.Ordinal)).ToArray();
        for (var index = 0; index < steps.Length; index++)
        {
            Assert.True(at[index] >= 0, $"The responder's skill has no '{steps[index]}'.");
            if (index > 0)
            {
                Assert.True(at[index] > at[index - 1], $"'{steps[index]}' comes before '{steps[index - 1]}'.");
            }
        }

        Assert.True(
            skill.IndexOf("--operation conversation.reply", StringComparison.Ordinal) > at[5],
            "The reply is drafted as a reaction, after the verdict is recorded.");
    }

    /// <summary>
    /// On email, a second reply that arrives before the first answer can be lost at the provider, so a classified thread
    /// never waits on the responder: it answers or parks the draft in the same run. Said without the provider's name.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_answers_or_parks_at_once_because_a_follow_up_can_be_lost()
    {
        var skill = Flattened("responder");

        // The principle only: how a given provider holds a follow-up is that provider's to document, not this skill's.
        Assert.Contains(
            "**Act or park at once.** A provider may not detect a contact's later reply unless it answers a message this side sent, so you either answer or park the draft at once, never leave a classified thread without an action, and the person's approval lag is the window in which a follow-up can be lost.",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("ingest", skill, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("On email", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// The brief is the runtime's <c>inbound_reply</c>, identifiers and moments only, and the reply is the result of the
    /// read it names, which the responder was created waiting on and never waits on again.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_reads_its_brief_as_the_inbound_reply_the_runtime_wrote()
    {
        var skill = Flattened("responder");

        Assert.Contains("Your brief's `inbound_reply` is what the runtime wrote when the thread moved", skill, StringComparison.Ordinal);
        foreach (var member in new[] { "plugin", "thread", "channel", "contact_id", "read", "moves" })
        {
            Assert.Contains($"`{member}`", skill, StringComparison.Ordinal);
        }

        Assert.Contains("you were created already waiting on it, and you never wait on it again", skill, StringComparison.Ordinal);
        Assert.Contains("check its `status` before you trust its result", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("`inbound_reply.moves` say", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// A reply gets one verdict and one draft: the thread's open work and the campaign's verdicts are read before
    /// classifying, and an open draft that already answers a verdict on this message ends the run with nothing done.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_records_one_verdict_per_reply_and_drafts_once_per_verdict()
    {
        var skill = Flattened("responder");

        // A listing carries no context, so the verdict a draft cites is read item by item.
        Assert.Contains(
            "A listing carries no context, so read each `conversation.reply` it shows with `jason workitem get` for its `context.reply_verdict`, and match that `jrn_` id to a `reply_classified` line by the line's `plugin`, `thread` and `message_at`.",
            skill,
            StringComparison.Ordinal);

        // A verdict already standing is the verdict, whoever recorded it, and the run reacts by its word.
        Assert.Contains(
            "A verdict already standing on this message — the latest `reply_classified` line for the same `plugin`, `thread` and `message_at` — is the verdict, whoever recorded it and whatever stands on a later message: record nothing, and react as that line's reaction word says.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "- `draft`: where a `conversation.reply` citing a verdict on this message is open or has succeeded, the reply has its draft: draft nothing, and say so in your summary, with the outcome `nothing`. One that `earlier_work` lists, made by an earlier run of your own work item, is that draft however it ended, a person's no and a send that may have gone out included: draft no other. Where there is none, write the draft under that line, naming it in `reply_verdict`.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("- `act`: do the act.", skill, StringComparison.Ordinal);
        // A question the runtime's own responder raised names its thread on the row; one raised otherwise only in its words.
        Assert.Contains(
            "- `escalate`: ask, unless a question about this thread is still open — its row's `thread` names it, or its words do — and where one is, the outcome is `nothing`.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("- `none`: nothing.", skill, StringComparison.Ordinal);
        Assert.Contains(
            "A draft under a line that is neither your own attempt's nor a named person's waits for a person whatever standing approval exists, unless the line carries a person's answer through a decision (its `answered_by` is not null), and your summary says so.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("`Responder:MaxAttempts` is 1 by default, and the rule holds anyway", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("Where a `conversation.reply` is open whose `reply_verdict` names", skill, StringComparison.Ordinal);

        var printed = SkillPack.PrintedCommands(SkillPack.Find("responder").File);
        Assert.Contains(printed, line => line.StartsWith("jason journal list --campaign ", StringComparison.Ordinal) && line.Contains("--kind reply_classified", StringComparison.Ordinal));
        Assert.Contains(printed, line => line.StartsWith("jason decision list --campaign cmp_", StringComparison.Ordinal));
        var work = Assert.Single(printed, line => line.StartsWith("jason workitem list --campaign ", StringComparison.Ordinal));
        foreach (var status in new[] { "created", "awaiting_approval", "scheduled", "processing", "waiting", "succeeded" })
        {
            Assert.Contains($"--status {status}", work, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The base set is the data file; the person's refinements come from the memory files the launch names, client, then
    /// project, then campaign, the nearest winning. Ten made-up extensions show the shape, each refining one base category
    /// under an id of its own, and one of them is a refinement that always escalates.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_classifies_by_the_data_file_and_the_person_s_reply_categories()
    {
        var skill = Flattened("responder");

        Assert.Contains("`categories.json`, beside this file", skill, StringComparison.Ordinal);
        Assert.Contains("a section headed \"Reply categories\" in the `AGENTS.md` at `memory_files.client`, then `memory_files.project`, then `memory_files.campaign`", skill, StringComparison.Ordinal);
        Assert.Contains("the nearer one wins: the campaign's over the project's, the project's over the client's", skill, StringComparison.Ordinal);

        var examples = Regex.Matches(File.ReadAllText(SkillPack.Find("responder").File), @"^- `([a-z][a-z0-9_]*)` refines `([a-z][a-z0-9_]*)`: ", RegexOptions.Multiline);
        Assert.Equal(10, examples.Count);
        Assert.Equal(10, examples.Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal).Count());
        foreach (Match example in examples)
        {
            Assert.DoesNotContain(example.Groups[1].Value, BaseCategories);
            Assert.Contains(example.Groups[2].Value, BaseCategories);
        }

        Assert.Contains("- `very_interested` refines `interested`: ", skill, StringComparison.Ordinal);
        Assert.Contains("Always escalate", skill, StringComparison.Ordinal);
        Assert.Contains(
            "- `assistant_forward` refines `referral`: an assistant says to write to their manager. Escalate; the question names the thread so I can read who they named.",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("as they wrote it", skill, StringComparison.Ordinal);
    }

    /// <summary>A campaign's goals are what a draft steers to; with none, the default goal is a demo and the verdict names none.</summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_drafts_toward_the_campaign_s_goals()
    {
        var skill = Flattened("responder");

        Assert.Contains("Read the campaign's `goals` with `jason campaign get`", skill, StringComparison.Ordinal);
        Assert.Contains("A campaign with no goals — the key absent, null or an empty list — steers to the default goal, a demo, and your verdict names no `--goal`", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("objective", skill, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The verdict is recorded inside the responder's own attempt, before any reaction, with a reason that names the rule
    /// and never the reply; a reply is always a draft, released by the runtime and never by the role.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_records_the_verdict_before_it_reacts_and_never_releases_its_own_draft()
    {
        var skill = Flattened("responder");
        var printed = SkillPack.PrintedCommands(SkillPack.Find("responder").File);

        var record = Assert.Single(printed, line => line.StartsWith("jason reply record ", StringComparison.Ordinal) && line.Contains("--category interested", StringComparison.Ordinal));
        Assert.DoesNotContain("--actor", record, StringComparison.Ordinal);
        Assert.Contains("The reason names the rule you applied and never quotes or paraphrases the reply.", skill, StringComparison.Ordinal);
        Assert.Contains("is `draft` whenever you write a reply, whether or not a standing approval exists", skill, StringComparison.Ordinal);
        Assert.Contains("Whether it goes out now or waits for a person is the runtime's to decide, never yours.", skill, StringComparison.Ordinal);
        Assert.Contains("You never set a standing approval or a send mode.", skill, StringComparison.Ordinal);
        Assert.Contains("say in your summary whether the reply goes out or waits", skill, StringComparison.Ordinal);
        Assert.Contains("find the one for the category you recorded, and whether it is `in_force`", skill, StringComparison.Ordinal);
        Assert.NotNull(typeof(Jason.Contracts.Api.StandingApprovalDto).GetProperty("InForce"));
        Assert.Single(
            SkillPack.PrintedCommands(SkillPack.Find("responder").File),
            line => line.StartsWith("jason approval list-standing cmp_", StringComparison.Ordinal));

        var draft = Assert.Single(printed, line => line.Contains("--operation conversation.reply", StringComparison.Ordinal));
        Assert.Contains("--context '{\"reply_verdict\":\"jrn_", draft, StringComparison.Ordinal);
        Assert.True(
            skill.IndexOf("jason reply record ", StringComparison.Ordinal) < skill.IndexOf("--operation conversation.reply", StringComparison.Ordinal),
            "The verdict is recorded before the draft that names it.");
    }

    /// <summary>
    /// A question the responder raises says the category in the category's own words and names the person and the
    /// campaign by name, with the thread reached by the reference to its own item, and neither quotes nor retells the
    /// reply: the person reads the reply in the thread, never in the question, and no identifier in its text.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_asks_in_the_category_s_words_and_points_at_the_thread_by_reference()
    {
        var skill = Flattened("responder");

        Assert.Contains(
            "The question names the category, in the category's own words, and the person and the campaign by name; the thread is reached by the `--reference` to your own item, whose brief names it; a second `--reference` names the read you judged the reply by.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("It quotes nothing, and it retells nothing of the reply beyond what the category says.", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("Say what you read in your own words", skill, StringComparison.Ordinal);

        var raise = Assert.Single(
            SkillPack.PrintedCommands(SkillPack.Find("responder").File),
            line => line.StartsWith("jason decision raise ", StringComparison.Ordinal));
        var words = ShellWords.Split(raise).ToList();
        var question = words[words.IndexOf("--question") + 1];
        Assert.DoesNotContain("thread 501", question, StringComparison.Ordinal);
        Assert.Contains("Marta Alvarez", question, StringComparison.Ordinal);
        Assert.Equal("work_item:wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", words[words.IndexOf("--reference") + 1]);
        Assert.Equal("work_item:wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRE", words[words.LastIndexOf("--reference") + 1]);
        Assert.DoesNotContain("and why it fits", skill, StringComparison.Ordinal);

        // The printed question is a referral, in referral's own words and nothing of the reply beyond them.
        var says = (string)Categories()["categories"]!.AsArray().Single(entry => (string)entry!["id"]! == "referral")!["says"]!;
        var own = says.TrimEnd('.').Replace(",", string.Empty, StringComparison.Ordinal);
        Assert.Contains(char.ToLowerInvariant(own[0]) + own[1..], question, StringComparison.Ordinal);
        Assert.DoesNotContain("colleague", question, StringComparison.Ordinal);
    }

    /// <summary>
    /// The result the skill prints is the shape the runtime holds a responder to, read from the runtime's own format, so
    /// the skill and the code cannot name different outcomes.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a role's skill teaches the role what was not decided")]
    public void The_responder_answers_in_the_result_format_the_runtime_holds_it_to()
    {
        var skill = Flattened("responder");
        var format = Jason.Runtime.Dispatch.Responder.ResultFormat.AsObject();

        foreach (var outcome in format["properties"]!["outcome"]!["enum"]!.AsArray())
        {
            Assert.Contains($"`{(string)outcome!}`", skill, StringComparison.Ordinal);
        }

        foreach (var property in format["properties"]!.AsObject())
        {
            Assert.Contains($"`{property.Key}`", skill, StringComparison.Ordinal);
        }

        var complete = Assert.Single(
            SkillPack.PrintedCommands(SkillPack.Find("responder").File),
            line => line.StartsWith("jason workitem complete ", StringComparison.Ordinal) && line.Contains("\"outcome\"", StringComparison.Ordinal));
        var words = ShellWords.Split(complete).ToList();
        var result = JsonNode.Parse(words[words.IndexOf("--result") + 1]);
        var problems = SchemaValidator.Verdicts(SchemaValidator.Validate(result, format));
        Assert.True(problems.Count == 0, $"The result the responder prints is refused by its format: {string.Join("; ", problems.Select(problem => $"{problem.Pointer} {problem.Message}"))}");
    }

    /// <summary>
    /// A reply pauses the person's line and an ended line is finished, and neither stops an answer in their thread: the
    /// line's state holds back touches alone. A responder that read paused as "say nothing" would leave the person who
    /// wrote unanswered, which is the one thing the hold must never do.
    /// </summary>
    [Fact]
    public void The_responder_answers_a_person_whose_line_is_paused_or_finished()
    {
        var skill = Flattened("responder");

        Assert.Contains("**A person whose line is paused or finished is still answered.**", skill, StringComparison.Ordinal);
        Assert.Contains("The line's state holds back new touches — a letter, an invitation, an enrolment — and never an answer in the thread the person wrote in", skill, StringComparison.Ordinal);
        Assert.Contains("a `conversation.reply` reaches them whatever their line's state, and it is no touch", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("conversation.reply", OperationCatalog.Touches);
        Assert.Equal(["campaign.enroll", "message.send", "social_invitation.send"], OperationCatalog.Touches.Order(StringComparer.Ordinal));
    }
}
