using System.Text.RegularExpressions;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

/// <summary>
/// The pack as a whole, rather than three files somebody remembered to name. A skill added to
/// <c>skills/runtime/</c> is guarded on the day it is added, which is the only version of this that keeps
/// working after the person who wrote the guards has stopped thinking about them.
/// </summary>
[Pages]
public class SkillPackTests
{
    /// <summary>
    /// One front-matter shape, because three separate readers parse it: the launcher's, the role guard's and
    /// this one. A folded scalar or a key nobody expected is the construct that would make them disagree with
    /// each other while each looked correct.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Every_skill_declares_itself_in_the_shape_the_pack_agreed()
    {
        var skills = SkillPack.All();
        Assert.NotEmpty(skills);
        Assert.Contains(skills, skill => skill.IsRole);
        Assert.Contains(skills, skill => !skill.IsRole);

        // The rule itself lives in PackShape, because the business pack obeys the same one. Two copies of a
        // front-matter rule is how the readers that parse this front matter start to disagree while each of
        // them still looks correct.
        foreach (var skill in skills)
        {
            PackShape.ReadsAsTheSkillItIs(skill);
        }
    }

    /// <summary>
    /// The catalog is how a person finds a skill to install, so a skill it does not list is a skill nobody
    /// installs, and an entry with no directory behind it is a broken link in the first file anybody opens.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void Every_skill_is_in_the_catalog_and_every_catalog_entry_is_a_skill()
    {
        var catalog = File.ReadAllText(SkillPack.Catalog());
        var linked = PackCatalog.Links(catalog).ToList();

        // Both halves read markdown links, and neither reads prose. A forward half that searched the text for
        // the path would count a skill merely *named* in a sentence as catalogued — and this catalog does name
        // one in prose, where it explains that a role's skill ends up at .claude/skills/<role>/SKILL.md. What a
        // person needs from a catalog is something to click.
        foreach (var skill in SkillPack.All())
        {
            var link = Path.GetRelativePath(SkillPack.Root(), skill.File).Replace('\\', '/');
            Assert.True(
                linked.Contains(link, StringComparer.Ordinal),
                $"'{skill.Name}' is a skill in this pack and the catalog does not link it as '{link}'. "
                + $"The catalog links: {string.Join(", ", linked)}");
        }

        foreach (var link in linked)
        {
            Assert.True(
                File.Exists(Path.Combine(SkillPack.Root(), link)),
                $"The catalog links '{link}', and there is no skill there.");
        }
    }

    /// <summary>
    /// What a skill says about itself in its own body, held to what its front matter says. These are two
    /// claims about one thing, made in two places, and only one of them is machine-readable — so the other is
    /// the one that goes stale.
    /// </summary>
    /// <remarks>
    /// It went stale once already, and expensively: five skills were promoted to <c>verified</c> with a host
    /// reading and a digest, while every one of their bodies still opened with "Status: draft". The digest
    /// covers the body, so each recorded reading was a reading of a text calling itself a draft. Nothing caught
    /// it, because the one fact that used to hold the two together was deleted when the pack's guards were
    /// rewritten and was replaced with nothing.
    /// </remarks>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void What_a_skill_says_about_itself_agrees_with_its_front_matter()
    {
        const string Draft = "**Status: draft.**";

        foreach (var skill in SkillPack.All())
        {
            var status = SkillFrontMatter.Read(skill.File).Metadata.GetValueOrDefault("status");
            var body = SkillPack.Body(skill.File);
            var callsItselfADraft = body.Contains(Draft, StringComparison.Ordinal);

            if (status == "draft")
            {
                Assert.True(
                    callsItselfADraft,
                    $"'{skill.File}' is a draft and its body does not say so. A reader is told what this is by "
                    + $"the text, not by the front matter: it needs the line '{Draft}'.");
                continue;
            }

            Assert.False(
                callsItselfADraft,
                $"'{skill.File}' says it is '{status}' and its body still opens by calling itself a draft. The "
                + "reading recorded for it was therefore a reading of a text that says it is unfinished.");
        }
    }

    /// <summary>
    /// The sentences elsewhere that this pack makes true or false. Each was written while the runtime guidance
    /// still lived somewhere else, and a page that says the revision is coming, after it has arrived, is the
    /// kind of wrong nobody notices because nobody re-reads it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_pages_that_pointed_at_a_revision_that_was_coming_point_at_it_now()
    {
        // 6.4 and 7.2 both said published runtime guidance "is being revised". It has been: this pack is it.
        var architecture = File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "docs", "architecture.md"));
        Assert.DoesNotContain("is being revised", architecture, StringComparison.Ordinal);
        Assert.DoesNotContain("are being revised", architecture, StringComparison.Ordinal);
        Assert.Contains("skills/runtime", architecture, StringComparison.Ordinal);

        // The walkthrough hands a reader on to the skills, and there are five of them now. A person who
        // finished the golden path and was pointed at one of five would never learn the other four existed.
        var golden = File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "docs", "golden-path.md"));
        foreach (var skill in SkillPack.All().Where(one => !one.IsRole))
        {
            Assert.Contains(skill.Name, golden, StringComparison.Ordinal);
        }

        // And the page that says what arrives in a work directory says who contributes what to it — written
        // down before the second pack exists, because that is the only time the rule can still be set.
        var profiles = File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "docs", "execution-profiles.md"));
        Assert.Contains("METHOD.md", profiles, StringComparison.Ordinal);
    }

    /// <summary>
    /// The build the pack ships with, named in the catalog. What is compared is the release prefix and not the
    /// stamp: the stamp ends <c>-dev+&lt;sha&gt;</c> on every commit, so a catalog quoting it verbatim would
    /// be red at every push or would have to carry a commit sha.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_catalog_names_the_version_this_tree_carries()
    {
        var version = Jason.Contracts.Update.SemanticVersion.Current;
        var prefix = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{version.Major}.{version.Minor}.{version.Patch}");

        Assert.Contains(
            $"ships with Jason **{prefix}**",
            File.ReadAllText(SkillPack.Catalog()),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// And what "verified" is worth. It is a claim that a real host read this text, which the next edit would
    /// quietly falsify — so the catalog records the digest of the text that was read, and this recomputes it.
    /// The text is the description as well as the body, because the description decides whether a host loads
    /// the skill at all. An edit to either without a new reading is red, and the way out is <c>draft</c> again
    /// or a new digest after a new reading, which a reviewer sees in the diff.
    /// </summary>
    [Fact]
    [Critical(Family.D2, "a verified row is earned")]
    public void Every_verified_skill_is_the_text_a_host_actually_read()
    {
        var catalog = File.ReadAllText(SkillPack.Catalog());

        foreach (var skill in SkillPack.All())
        {
            var status = SkillFrontMatter.Read(skill.File).Metadata.GetValueOrDefault("status");
            var rows = Rows(catalog, skill.Name);

            if (status != "verified")
            {
                // A draft may be listed — the catalog lists every role, with its status, so that a reader can
                // see at a glance which of them a host has read. What it may not have is a reading recorded
                // for it: a digest in a row is the claim that a host read this text, and none has.
                foreach (var row in rows)
                {
                    Assert.False(
                        row.Contains("sha256:", StringComparison.Ordinal),
                        $"'{skill.Name}' is '{status}' and the catalog records a reading of it anyway: {row}");
                }

                continue;
            }

            var reading = rows.Where(row => row.Contains("sha256:", StringComparison.Ordinal)).ToList();
            Assert.True(
                reading.Count > 0,
                $"'{skill.Name}' says it is verified and the catalog records no reading of it.");

            var digest = SkillPack.ReadingDigest(skill.File);
            foreach (var row in reading)
            {
                Assert.True(
                    row.Contains(digest, StringComparison.Ordinal),
                    $"'{skill.Name}' says it is verified, and the text that is here now, its description and its body, digests to {digest}, "
                    + $"which is not what the catalog records: {row}. Either it was edited after the reading, "
                    + "in which case it is a draft again until a host has read it, or the row is wrong.");
                Assert.Contains("Claude Code 2.1.", row, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// Every table row whose first cell names this skill. More than one table lists a skill now — the
    /// interactive readings and the roles — so this reads them all rather than the first it meets.
    /// </summary>
    /// <remarks>
    /// The cell is matched whole, closing backtick included: a role's entry rows begin with the role's name too,
    /// <c>`manager/start`</c>, and are the entry's rows, never the head's.
    /// </remarks>
    private static IReadOnlyList<string> Rows(string catalog, string name) =>
    [
        .. catalog.Split('\n').Where(line => line.StartsWith($"| `{name}` |", StringComparison.Ordinal)),
    ];

    /// <summary>
    /// A role's entry is read by a host beside its head, so what a verified entry claims is that a host read both: the
    /// head's description and body and the entry's body. Every entry has exactly one row, keyed <c>`role/entry`</c>, so a
    /// reader sees at a glance which entries a host has read; a draft's row records no reading, and a verified one records
    /// the digest of what is here now, which an edit to the head or to the entry turns stale.
    /// </summary>
    [Fact]
    public void Every_verified_entry_is_the_text_a_host_actually_read()
    {
        var catalog = File.ReadAllText(SkillPack.Catalog());
        var entries = SkillPack.AllEntries();
        Assert.NotEmpty(entries);

        foreach (var entry in entries)
        {
            var status = SkillFrontMatter.Read(entry.File).Metadata.GetValueOrDefault("status");
            var rows = Rows(catalog, entry.Row);
            Assert.True(rows.Count == 1, $"The entry '{entry.Row}' has {rows.Count} row(s) in the catalog's readings, and it has one.");
            var row = rows[0];

            if (status != "verified")
            {
                Assert.Equal("draft", status);
                Assert.False(
                    row.Contains("sha256:", StringComparison.Ordinal),
                    $"The entry '{entry.Row}' is '{status}' and the catalog records a reading of it anyway: {row}");
                continue;
            }

            var digest = SkillPack.EntryReadingDigest(entry);
            Assert.True(
                row.Contains(digest, StringComparison.Ordinal),
                $"The entry '{entry.Row}' says it is verified, and its head and its body as they are now digest to {digest}, "
                + $"which is not what the catalog records: {row}. Either one of them was edited after the reading, in which "
                + "case it is a draft again until a host has read it, or the row is wrong.");
            Assert.Contains("Claude Code 2.1.", row, StringComparison.Ordinal);
        }

        // And no row for an entry that is not there: a row is a claim about a file.
        foreach (var line in catalog.Split('\n').Where(line => line.StartsWith("| `", StringComparison.Ordinal)))
        {
            var cell = line.Split('|', StringSplitOptions.TrimEntries)[1].Trim('`');
            if (cell.Split('/') is [var role, var name])
            {
                Assert.True(
                    entries.Any(entry => entry.Role == role && entry.Name == name),
                    $"The catalog has a row for '{cell}', and there is no such entry: {line}");
            }
        }
    }

    /// <summary>What an entry's row digests: the head's reading and the entry's own body, never its front matter.</summary>
    [Fact]
    public void An_entry_s_reading_is_its_head_s_reading_and_its_own_body()
    {
        var entry = Assert.Single(SkillPack.Entries("manager"), one => one.Name == "deep_review");
        var reading = SkillPack.EntryReading(entry);

        Assert.StartsWith(SkillPack.Reading(SkillPack.Find("manager").File) + "\n", reading, StringComparison.Ordinal);
        Assert.EndsWith(SkillPack.Body(entry.File), reading, StringComparison.Ordinal);
        Assert.DoesNotContain("entry: deep_review", reading, StringComparison.Ordinal);
    }

    /// <summary>
    /// The detector, before the pack. Every phrase on the list is absent from the pack today, so a guard with
    /// only the scan below would be green on the day it was written and would have shown nothing about
    /// itself. Each phrase is given to it here on its own, in a sentence of the kind that would really have
    /// been written.
    /// </summary>
    [Theory]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    [InlineData("The orchestrator decides when the work runs.")]
    [InlineData("Keep a markdown workspace beside the campaign.")]
    [InlineData("Each task gets a work item file under the plan.")]
    [InlineData("Each task gets a work-item file under the plan.")]
    [InlineData("Write the plan file first and update it as you go.")]
    [InlineData("The state file is the source of truth between sessions.")]
    [InlineData("Standing preferences go in your user memory.")]
    [InlineData("Standing preferences go in user-memory.")]
    [InlineData("Keep TODO.md up to date.")]
    [InlineData("Move the item to backlog.md when it is done.")]
    public void The_detector_finds_the_model_this_pack_replaces(string sentence) =>
        Assert.NotEmpty(SupersededVocabulary.Find(sentence));

    /// <summary>
    /// And leaves alone the words this pack really uses. The list is of phrases and not of words for exactly
    /// this reason: an account may be a workspace, and a role's note is its own memory.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_detector_leaves_the_words_this_pack_really_uses_alone()
    {
        Assert.Empty(SupersededVocabulary.Find("--account names an identity - a mailbox, a workspace, a login."));
        Assert.Empty(SupersededVocabulary.Find("Your note is your own working memory, and it is not authoritative."));
        Assert.Empty(SupersededVocabulary.Find("Nothing else wakes the work - the runtime does."));
    }

    /// <summary>
    /// And then the pack. The model this pack replaces kept operational state in files and had something
    /// other than the runtime decide when work ran; a skill that reintroduced any of it would be teaching the
    /// thing the architecture explicitly superseded.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void No_skill_teaches_the_model_this_pack_replaces()
    {
        foreach (var skill in SkillPack.All())
        {
            var found = SupersededVocabulary.Find(File.ReadAllText(skill.File));

            Assert.True(
                found.Count == 0,
                $"'{skill.File}' uses the vocabulary of the superseded model: {string.Join(", ", found)}. Say "
                + "what is true here instead - the runtime owns scheduling and resumption, and nothing else "
                + "wakes the work.");
        }
    }
}
