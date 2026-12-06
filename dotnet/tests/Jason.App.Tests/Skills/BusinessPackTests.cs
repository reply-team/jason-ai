using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

/// <summary>
/// The second pack, held by the guards that apply to it. It is not the runtime pack with a different path:
/// nothing here is launched, nothing here has a roster, and nothing here has been read by a host against this
/// runtime — so the launch contract, the roster guard and the body digest are absent by decision rather than
/// by oversight.
/// </summary>
/// <remarks>
/// The knowledge in this pack was written before this runtime existed, in a repository that shipped it beside
/// two other packs. What it teaches is the SDR profession, which does not change because the software under it
/// did; what it said about where work lives, and about which document decides what an operation is, does. The
/// guards here hold that boundary rather than the prose.
/// </remarks>
[Pages]
public class BusinessPackTests
{
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_business_pack_ships_nine_skills_and_a_catalog()
    {
        var skills = SkillPack.Business();

        var names = skills.Select(skill => skill.Name).Order().ToArray();
        Assert.True(
            names is
            [
                "approval-boundaries", "audience-building", "campaign-launch", "campaign-planning",
                "inbox-triage", "linkedin-guardrails", "performance-analysis", "sdr-operations",
                "sending-guardrails",
            ],
            $"skills/business holds [{string.Join(", ", names)}]. The pack is nine skills; a tenth that arrived "
            + "without a guard, or one that went missing in a move, is what this names.");

        // Every skill is a direct child of the pack root. This is not tidiness: a host looks for
        // <name>/SKILL.md one level below a declared path and does not recurse, so a skill that moved a
        // level deeper is still in the repository, still passes every other guard here, and is delivered
        // to nobody. Asserting IsRole here would prove nothing — the walk is told this pack has no roles,
        // so the flag reports what it was handed rather than what is on disk.
        foreach (var skill in skills)
        {
            var parent = Path.GetDirectoryName(skill.Directory);
            Assert.True(
                string.Equals(parent, SkillPack.BusinessRoot(), StringComparison.Ordinal),
                $"'{skill.Name}' sits at '{skill.Directory}', which is not directly under the pack root. A "
                + "host does not recurse, so this skill would be offered and never delivered.");
        }

        Assert.True(File.Exists(SkillPack.BusinessCatalog()), "The business pack has no catalog.");

        // sdr-operations is the contract the other eight argue from, and the only one that arrives as a
        // directory rather than a file. A move that silently dropped its references would leave eight skills
        // citing a document that is not here.
        var operations = Assert.Single(skills, skill => skill.Name == "sdr-operations");
        var carried = Directory.EnumerateFiles(operations.Directory, "*", SearchOption.AllDirectories).Count();
        Assert.True(carried == 50, $"sdr-operations arrived with {carried} files and it has fifty.");
    }

    /// <summary>
    /// One vocabulary for both packs. This pack arrived carrying <c>maturity: draft</c> beside
    /// <c>status: active</c> under the same <c>metadata</c> key this repository already defines as
    /// draft | verified — two words for one idea, and a third value for a key that has two.
    /// </summary>
    /// <remarks>
    /// Landing that unchanged does not merely fail a guard: it teaches the next reader the wrong word, in a
    /// tree where the right one is load-bearing. The front matter is normalised on import and the pack's
    /// catalog says so, because a later re-sync from upstream would otherwise restore four keys and fail here
    /// for reasons nobody could reconstruct.
    /// </remarks>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Every_business_skill_declares_itself_in_the_shape_the_pack_agreed()
    {
        var skills = SkillPack.Business();
        Assert.NotEmpty(skills);

        foreach (var skill in skills)
        {
            PackShape.ReadsAsTheSkillItIs(skill);
        }
    }

    /// <summary>
    /// Nothing in this pack has been read by a named host against this runtime, so nothing in it is verified
    /// and nothing carries a body digest. The day one is, it is promoted by the act the runtime pack uses:
    /// promote, reword, record the digest, then read.
    /// </summary>
    [Fact]
    [Critical(Family.D2, "no claimed reading")]
    public void No_business_skill_claims_a_host_has_read_it()
    {
        foreach (var skill in SkillPack.Business())
        {
            var status = SkillFrontMatter.Read(skill.File).Metadata.GetValueOrDefault("status");
            Assert.True(
                status == "draft",
                $"'{skill.Name}' says metadata.status is '{status}'. No host has read this pack against this "
                + "runtime, and 'verified' means a named host read this exact description and body and its digest is in the "
                + "catalog.");
        }
    }

    /// <summary>
    /// Every file of the pack, not only the nine a host loads: the catalogue's references and YAML families are
    /// where a reader ends up, and a pointer is as broken there as it is in a skill's own text.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void No_business_file_points_at_a_pack_this_repository_does_not_ship()
    {
        foreach (var file in Files())
        {
            var found = AbsentPacks.Find(File.ReadAllText(file));
            Assert.True(
                found.Count == 0,
                $"'{file}' names [{string.Join(", ", found)}]. That pack is not in this repository, so the "
                + "sentence sends a reader — or an agent that cannot check — to a file that is not there.");
        }
    }

    /// <summary>
    /// The model this runtime replaced, refused in the second pack as it is in the first. The pack measured
    /// clean of all ten phrases on the day it moved, which is why it was worth moving; the guard is what keeps
    /// it clean afterwards.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void No_business_file_teaches_the_model_this_runtime_replaced()
    {
        foreach (var file in Files())
        {
            var found = SupersededVocabulary.Find(File.ReadAllText(file));
            Assert.True(
                found.Count == 0,
                $"'{file}' uses [{string.Join(", ", found)}]. Operational state lives in the runtime, and the "
                + "runtime is what decides when work runs.");
        }
    }

    /// <summary>
    /// Two documents in this repository name the same operations, and only one of them is enforced. The
    /// contract under <c>docs/contracts/operations</c> is data the runtime validates against; this pack is
    /// knowledge a person's agent reads. A skill that names an enforced operation without pointing at the
    /// enforced document is how a reader comes to believe the pack is the contract — and then writes a plan
    /// the runtime refuses.
    /// </summary>
    /// <remarks>
    /// Per skill, not per file. The skill is the unit a host loads and the door a reader comes in through; the
    /// YAML families and the reference documents are reached from it. Per file, the rule would fire on data
    /// that arrived byte-identical and the fix would be a pointer injected into a machine-readable catalogue,
    /// which is a worse outcome than the problem.
    /// </remarks>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void A_skill_that_names_an_enforced_operation_points_at_the_contract()
    {
        var enforced = Directory
            .EnumerateFiles(
                Path.Combine(SkillPack.RepositoryRoot(), "docs", "contracts", "operations"),
                "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToArray();
        Assert.NotEmpty(enforced);

        foreach (var skill in SkillPack.Business())
        {
            var named = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var file in Directory.EnumerateFiles(skill.Directory, "*", SearchOption.AllDirectories))
            {
                var text = File.ReadAllText(file);
                foreach (var operation in enforced.Where(one => text.Contains(one, StringComparison.Ordinal)))
                {
                    named.Add(operation);
                }
            }

            if (named.Count == 0)
            {
                continue;
            }

            Assert.True(
                File.ReadAllText(skill.File).Contains("docs/contracts", StringComparison.Ordinal),
                $"'{skill.Name}' names [{string.Join(", ", named)}], which this runtime enforces from "
                + "docs/contracts/operations, and its SKILL.md points at nothing. One of the two documents is "
                + "data the runtime validates against and the other is knowledge; a skill that names an "
                + "operation without saying which it is leaves the reader to guess.");
        }
    }

    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Every_business_skill_is_in_the_catalog_and_every_entry_is_a_skill()
    {
        var catalog = File.ReadAllText(SkillPack.BusinessCatalog());
        var linked = PackCatalog.Links(catalog).ToList();

        foreach (var skill in SkillPack.Business())
        {
            var link = Path.GetRelativePath(SkillPack.BusinessRoot(), skill.File).Replace('\\', '/');
            Assert.True(
                linked.Contains(link, StringComparer.Ordinal),
                $"'{skill.Name}' is a skill in this pack and the catalog does not link it as '{link}'. "
                + $"The catalog links: {string.Join(", ", linked)}");
        }

        foreach (var link in linked)
        {
            Assert.True(
                File.Exists(Path.Combine(SkillPack.BusinessRoot(), link)),
                $"The catalog links '{link}', and there is no skill there.");
        }
    }

    /// <summary>
    /// A digest in a catalog records that a named host read an exact description and body. Nothing here has been read, so a
    /// row carrying one would be a claim about a reading that never happened.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void No_catalog_row_records_a_reading_that_never_happened()
    {
        Assert.DoesNotContain("sha256:", File.ReadAllText(SkillPack.BusinessCatalog()), StringComparison.Ordinal);
    }

    /// <summary>
    /// This pack teaches provider-neutral operations, and prints only the reads of this runtime that a job step
    /// needs, in a block opened as the runtime's own. If a text prints a command, the command has to be real: the
    /// guard types every printed line through the runtime pack's own path.
    /// </summary>
    /// <remarks>
    /// The line is typed through the runtime pack's own path, which holds four seams: its own data directory,
    /// a process table that launches nothing, a release feed that throws, and no autostart registrar, which
    /// production answers with a refusal. The business pack inherits all four by using that method rather than
    /// a second copy of it.
    /// </remarks>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public async Task Any_jason_command_this_pack_prints_is_a_real_one()
    {
        foreach (var skill in SkillPack.Business())
        {
            foreach (var command in SkillPack.PrintedCommands(skill.File))
            {
                await DocumentedSkillCommandsTests.AssertUnderstoodAsync(command, skill.File);
            }
        }
    }

    /// <summary>
    /// A rendered message is what a review of a message binds to, but a message composed as a template has none before the
    /// provider fills it in. The approval boundaries say what is approved and reviewed then, at its own approval, and where
    /// what went out is read afterwards, in vendor-neutral words.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_approval_boundaries_say_what_is_approved_of_a_message_composed_as_a_template()
    {
        var skill = string.Join(' ', File.ReadAllText(Path.Combine(SkillPack.BusinessRoot(), "approval-boundaries", "SKILL.md"))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Contains(
            "A message composed as a template (`compose: template`) has no rendered message to show before the provider fills it in: what is approved is the template and the example the preview renders over the composed input, and the review binds to those. What went out is read afterwards: `message.status` carries the sent text where the provider gives it, and the thread, `conversation.get`, carries it where the provider does not, once the thread holds the message.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "`template.publish` does not produce one. A message composed as a template is reviewed at its own approval, as the template and its example. - ",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("`editorial_review.record` is written at that approval", skill, StringComparison.Ordinal);
    }

    private static string Flat(string skill) =>
        string.Join(' ', File.ReadAllText(Path.Combine(SkillPack.BusinessRoot(), skill, "SKILL.md")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IReadOnlyList<string> PrintedBy(string skill) =>
        SkillPack.PrintedCommands(Path.Combine(SkillPack.BusinessRoot(), skill, "SKILL.md"));

    /// <summary>
    /// With Jason a reply has usually been worked before the inbox is opened: a responder records a verdict and acts, drafts
    /// or asks. Triage starts from what it left and never writes a second draft beside one, for a person as for a role, and
    /// reads the verdict by the kind the runtime writes. A skill that kept sending a person to draft from a raw queue would
    /// put two answers in front of one prospect.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Inbox_triage_starts_from_what_the_responder_left_and_never_drafts_a_second_answer()
    {
        var skill = Flat("inbox-triage");

        Assert.Contains("## With Jason, the replies have usually been worked before you open the inbox", skill, StringComparison.Ordinal);
        Assert.Contains("records one verdict on the reply — a category, how sure it is, and what it decided to do — and then acts, drafts an answer or asks a person", skill, StringComparison.Ordinal);
        Assert.Contains("**Never write a second draft beside it**: one reply has one verdict and one draft, for a person as for a role", skill, StringComparison.Ordinal);
        Assert.Contains("**A verdict is a role's reading**, not the person's decision.", skill, StringComparison.Ordinal);
        Assert.Contains("**Drafting again for a reply that already has a draft.**", skill, StringComparison.Ordinal);
        Assert.Contains("it is never one you set", skill, StringComparison.Ordinal);

        var printed = PrintedBy("inbox-triage");
        Assert.Contains("jason journal list --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind reply_classified", printed);
        Assert.Contains("jason approval list-standing cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", printed);
        Assert.Equal("reply_classified", Jason.Runtime.Journal.JournalKinds.ReplyClassified);
    }

    /// <summary>
    /// A reply to a real prospect stays <c>confirm_each</c>, and "all of these", said about replies whose rendered text
    /// was shown, is the person's word for each one: a word for each item, never a lowered class. Where the text was not
    /// shown, the agent says how many would go unread and asks once. The old "no exceptions, no batching" said the
    /// opposite of what the session skills say, so an agent in the inbox refused what one at the approvals list did.
    /// </summary>
    [Fact]
    public void Inbox_triage_takes_all_of_these_about_shown_replies_as_a_word_for_each_and_keeps_the_class()
    {
        var skill = Flat("inbox-triage");

        Assert.Contains("Sending a reply to a real prospect is `confirm_each`: the user confirms the exact rendered text, for this person, on this channel, every time.", skill, StringComparison.Ordinal);
        Assert.Contains("All of these, said about replies whose rendered text you showed them, is their word for each one: a word for each item, not a lowered class. Where a text was not shown, say once how many would go out unread and ask whether to show them first or approve them as they are; their answer is their word.", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("no exceptions, no batching", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// The agent that drafts a campaign's copy with the user keeps a first message short and builds it on what is known
    /// about the person, the user's word included; a search's criteria are never such a fact, and what the user states of
    /// everyone on a list they brought is; a template is judged as it renders for one person and for one whose fields
    /// fall back; the user's own word on length and content holds once the agent has said what nothing known supports.
    /// Length and depth are answered; the openers to avoid, subject lines and the ask stay open for an expert.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Campaign_launch_keeps_a_first_message_short_and_built_on_what_is_known_about_the_person()
    {
        var skill = Flat("campaign-launch");

        Assert.Contains("**A first message is short, and built on what is known about the person**", skill, StringComparison.Ordinal);
        Assert.Contains("held in their record or stated by the user", skill, StringComparison.Ordinal);
        Assert.Contains("never the criteria a search drew the list by: they say how people were chosen, not what is true of any one of them.", skill, StringComparison.Ordinal);
        Assert.Contains("What the user states as true of everyone on a list they brought is a fact about each.", skill, StringComparison.Ordinal);
        Assert.Contains("With such a fact, build the message on it, and say who writes and ask one thing.", skill, StringComparison.Ordinal);
        Assert.Contains("With little known, keep it very short: who writes, why this person, one ask,", skill, StringComparison.Ordinal);
        Assert.Contains("What is known decides what the message is built on, never its length.", skill, StringComparison.Ordinal);
        Assert.Contains("A template is held to this as `message.draft` renders it for one person, and for one whose fields fall back: a fallback is no fact.", skill, StringComparison.Ordinal);
        Assert.Contains("Where the user says how long it is or what it must hold, theirs holds; where that claims what nothing known supports, say so first.", skill, StringComparison.Ordinal);
        Assert.Contains("TODO(expert): which openers to avoid beyond one that claims to know the person; subject lines; what the one ask should be.", skill, StringComparison.Ordinal);
        Assert.Contains("cadence, channel mix, what makes an opener fail, subject lines and the ask — is", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("never the campaign's targeting", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("structure, length, personalisation depth", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// The skill's definition of a standing approval is mapped onto Jason's: per campaign and category, its operations, its
    /// expiry and ceiling, how it is read, what each act it authorised leaves, and that only a person sets one. The sentence
    /// on which categories to set it on is the decided one, and the principle it follows from is stated with it. The
    /// campaign's allowance for searches is the other kind, capped in people.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_approval_boundaries_map_a_standing_approval_onto_a_campaign_and_a_category_of_reply()
    {
        var skill = Flat("approval-boundaries");

        Assert.Contains(
            "**In Jason, a standing approval is set per campaign, for one category of reply or for the searches under one audience.**",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("**For searches, it is the campaign's allowance, and it is capped in people.**", skill, StringComparison.Ordinal);
        Assert.Contains("carries an `expires_at` where the person set one and a `max_releases` ceiling where they set one", skill, StringComparison.Ordinal);
        Assert.Contains("It is read with `jason approval list-standing`", skill, StringComparison.Ordinal);
        Assert.Contains(
            "Each act it authorised is an approved row whose reason is `standing_approval`, decided under the name of the person who set it, with an `approval_standing_applied` line in the campaign's chronicle",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("**Only a person sets one.** A role never does: the runtime refuses a role, and an attempt, with `approval_not_human`.", skill, StringComparison.Ordinal);
        Assert.Contains("An agent sets one only on a person's explicit word, naming them", skill, StringComparison.Ordinal);
        Assert.Contains("A category is the unit a standing approval is set on", skill, StringComparison.Ordinal);
        Assert.Contains(
            "A standing approval is advisable where the reaction is a reply to the same person; never for `referral`, `opt_out` or `bounce`.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains("The categories are the responder's `categories.json`, not copied here.", skill, StringComparison.Ordinal);

        // What was there before still stands: a standing approval is not a lowered class, and it is a human decision with a
        // ceiling and an expiry.
        Assert.Contains("**It is not a lowered approval class.**", skill, StringComparison.Ordinal);
        Assert.Contains("- **A standing approval nobody gave, or one on the wrong category**", skill, StringComparison.Ordinal);

        Assert.Contains("jason approval list-standing cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", PrintedBy("approval-boundaries"));
        Assert.Equal("approval_standing_applied", Jason.Runtime.Journal.JournalKinds.ApprovalStandingApplied);
        Assert.Equal("standing_approval", Jason.Runtime.Approvals.ApprovalGate.StandingApproval);
    }

    /// <summary>
    /// The launch skill is the method of Jason's set-up, and a host that matched "start a campaign" on it has to be sent
    /// to the set-up first: the skill that leads the person through it and records it in Jason. Its broad trigger stays,
    /// a sequence, a cadence and a drip among the words it is recognised by, and its last sentence sends the host on. A
    /// description that lost the last sentence would have a host conduct a launch from the method alone, with nothing
    /// recorded.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Campaign_launch_defers_to_the_set_up()
    {
        Assert.Equal(
            "Prepare and launch an outreach campaign with every precondition checked and the user's explicit approval of what will actually be sent. Covers sending capability, the content the user reads, timing, the checks before the first message and the go-live gate. Use when the user wants to create or start a campaign, add contacts to one, or begin sending — including when they call it a sequence, a cadence or a drip. `managed-campaign-work` leads the set-up and the start, and uses this skill as its method, so load that one first.",
            Description("campaign-launch"));
    }

    /// <summary>
    /// The same door for the people: the audience skill is the method by which the set-up brings a campaign's people in,
    /// and its description ends by sending the host to the set-up.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Audience_building_defers_to_the_set_up()
    {
        Assert.Equal(
            "Turn raw prospect data into a clean, deliberately-shaped audience: decide who belongs, source or import the people, state how two records become one person, check what is actually reachable, and hold the result as a frozen list or a campaign's own members. Use when the user wants to import contacts, find or build an audience, extend a list, define a segment, or asks what to do about duplicates and messy data. `managed-campaign-work` leads the set-up and the start, and uses this skill as its method, so load that one first.",
            Description("audience-building"));
    }

    /// <summary>
    /// The launch skill names some fifty operations of the catalogue, and this build performs a few of them. Its section on
    /// Jason says which, and that is a fact about what <c>docs/contracts/operations</c> publishes: the names the skill
    /// prints that are published there must be exactly the names the sentence lists, so the day another one is published
    /// this turns red rather than leaving the sentence wrong.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Campaign_launch_says_which_of_its_operations_this_build_performs()
    {
        SaysWhichOfItsOperationsThisBuildPerforms("campaign-launch");
    }

    /// <summary>The same fact for the audience skill, whose names include the runtime's own <c>audience</c> family.</summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Audience_building_says_which_of_its_operations_this_build_performs()
    {
        SaysWhichOfItsOperationsThisBuildPerforms("audience-building");
    }

    /// <summary>
    /// A launch is not a provider's programme of steps. The skill used to have its reader prepare and enrol, author the
    /// cadence as steps and follow the catalogue's launch chain step by step; with Jason the roles send one message at a
    /// time, so a text that kept those sentences would have a session build at the provider what Jason's roles then send
    /// beside. The go-live gate says whose it is, and what holds where messages go one at a time.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Campaign_launch_assumes_no_shape_of_campaign()
    {
        var skill = Flat("campaign-launch");

        Assert.DoesNotContain("Use to prepare or start a campaign, and to enrol contacts into one.", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("and follow it there", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("are inputs to `step.add`", skill, StringComparison.Ordinal);
        Assert.Contains(
            "This gate is a provider's programme's: one decision over a population. Where messages go one at a time, as Jason's do, each is its own decision, approved as it goes or released by a standing choice the user made, and no single act releases the population; E2 still holds: no route may cost fewer approvals than the people it reaches.",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "how many touches one person gets, and how far apart, is the roles' under a ceiling the settings hold",
            skill,
            StringComparison.Ordinal);
    }

    private static string Description(string name) =>
        SkillFrontMatter.Read(Assert.Single(SkillPack.Business(), skill => skill.Name == name).File).Top.GetValueOrDefault("description") ?? string.Empty;

    private static void SaysWhichOfItsOperationsThisBuildPerforms(string name)
    {
        const string Opening = "Which of this skill's operations this build performs is for the operations it publishes under `docs/contracts/operations/` to say: today ";
        const string Close = ", and no other";
        var skill = Flat(name);

        var start = skill.IndexOf(Opening, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{name}' does not say \"{Opening}…\".");
        var end = skill.IndexOf(Close, start, StringComparison.Ordinal);
        Assert.True(end > start, $"'{name}' says \"{Opening}…\" and never closes it with \"{Close}\".");
        var listed = OperationNames(skill[start..end]).ToHashSet(StringComparer.Ordinal);

        var contracts = Path.Combine(SkillPack.RepositoryRoot(), "docs", "contracts", "operations");
        var published = OperationNames(skill).Where(one => File.Exists(Path.Combine(contracts, one + ".json"))).ToHashSet(StringComparer.Ordinal);
        Assert.True(published.Count > 0, $"'{name}' names no operation docs/contracts/operations publishes, so this guard holds nothing.");

        Assert.True(
            listed.SetEquals(published),
            $"'{name}' names [{string.Join(", ", published.Order(StringComparer.Ordinal))}] that docs/contracts/operations publishes, "
            + $"and its sentence on what this build performs lists [{string.Join(", ", listed.Order(StringComparer.Ordinal))}]. "
            + "Rewrite the sentence to list what is published.");
    }

    private static IEnumerable<string> OperationNames(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, @"`([a-z_]+\.[a-z_]+)`").Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal);

    private static IEnumerable<string> Files() =>
        Directory.EnumerateFiles(SkillPack.BusinessRoot(), "*", SearchOption.AllDirectories);

    /// <summary>
    /// The two skills that map the runtime's audience family onto the catalogue teach it as any provider runs it: they name
    /// no provider this repository ships a plugin for, and no provider's unit of price, because what a search costs is the
    /// provider's own, and a skill that quoted it would teach one provider's tariff as the operation's.
    /// </summary>
    [Theory]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    [InlineData("audience-building")]
    [InlineData("sdr-operations")]
    public void The_skills_that_map_the_audience_family_name_no_provider(string name)
    {
        var skill = File.ReadAllText(Assert.Single(SkillPack.Business(), skill => skill.Name == name).File);
        var providers = ShippedProviders();

        Assert.NotEmpty(providers);
        foreach (var provider in providers)
        {
            Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex($@"\b{System.Text.RegularExpressions.Regex.Escape(provider)}\b"), skill);
        }

        Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex(@"\bcredits?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), skill);
    }

    /// <summary>The display names of the provider plugins this repository ships, as their manifests give them.</summary>
    private static IReadOnlyList<string> ShippedProviders() =>
    [
        .. Directory.EnumerateFiles(Path.Combine(SkillPack.RepositoryRoot(), "plugins"), "plugin.yaml", SearchOption.AllDirectories)
            .Select(File.ReadAllLines)
            .Where(lines => lines.Contains("kind: provider"))
            .Select(lines => lines.Single(line => line.StartsWith("name: ", StringComparison.Ordinal))["name: ".Length..].Trim()),
    ];
}
