using System.Text.RegularExpressions;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

public partial class InteractiveSkillTests
{
    private const string OfferingAPlugin = "offering-a-plugin";

    /// <summary>
    /// The description is the trigger every session carries, so it is held whole: the moment a person names a tool, channel
    /// or service Jason does not yet work with for them, or asks what Jason connects to, and not a tool named in passing in
    /// campaign work already under way. One that lost the last sentence would load at every CRM a person mentions while
    /// talking about a campaign and offer a plugin nobody asked for.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    public void Offering_a_plugin_is_described_by_the_moment_it_is_for_and_the_moment_it_is_not()
    {
        var description = SkillFrontMatter.Read(SkillPack.Find(OfferingAPlugin).File).Top.GetValueOrDefault("description") ?? string.Empty;
        Assert.Equal(
            "Use when a person names a tool, channel or service they want Jason to work with and no plugin here does it for them yet - can Jason send on WhatsApp, connect my HubSpot, does it work with Apollo - or asks what Jason connects to or which plugins there are - read the plugin catalog's brief index, judge whether an entry truly answers, and offer it in one sentence with its state, installed only on their yes. Not when a tool is only mentioned in passing in campaign work already under way.",
            description);
    }

    /// <summary>
    /// The two steps: the brief index of the whole catalog, read with no words, and one entry read whole only on a hint. A
    /// skill that searched with the person's words would miss an entry named for the product when they named the channel; one
    /// that read every entry whole would spend a long read on each; one that named another catalog would fetch from an
    /// address an agent chose. It prints nothing else but the install of the one entry, the list of what is placed and the
    /// check for a newer release.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    public void Offering_a_plugin_reads_the_brief_index_then_one_entry_and_prints_nothing_else()
    {
        var printed = SkillPack.PrintedCommands(SkillPack.Find(OfferingAPlugin).File);
        var inline = InlineCommand().Matches(Flattened(OfferingAPlugin)).Select(match => match.Groups[1].Value);
        var all = printed.Concat(inline).ToList();

        Assert.Contains("jason plugin search", printed);
        Assert.Single(printed, command => command.StartsWith("jason plugin info ", StringComparison.Ordinal));
        foreach (var command in all)
        {
            var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var verb = words.Length > 2 ? $"{words[1]} {words[2]}" : command;
            Assert.True(
                command == "jason plugin search"
                || (verb is "plugin info" or "plugin install" && words.Length == 4)
                || command is "jason plugin list" or "jason update check",
                $"offering-a-plugin prints '{command}'. It reads the brief index with no words, one entry whole, what is placed "
                + "here and whether a newer release is out, and installs the one entry the person said yes to; anything else is "
                + "customising-jason's or operating-the-installation's.");
            Assert.DoesNotContain("--catalog", command, StringComparison.Ordinal);
        }

        var skill = Flattened(OfferingAPlugin);
        Assert.Contains("With no words it lists every entry, brief: its `id`, `name`, `state` (`ready`, `coming_soon` or `not_installable`), `kind`", skill, StringComparison.Ordinal);
        Assert.Contains("nothing the person said is sent anywhere", skill, StringComparison.Ordinal);
        Assert.Contains("## 2. Only on a hint: the entry itself", skill, StringComparison.Ordinal);
        Assert.Contains("A plugin about something else is not offered, even under the name they used", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// Nothing is read before the moment, nothing is remembered after it, nothing is installed without the person's yes, and
    /// nothing is promised. Without the first, every session would fetch the catalog at its start; without the second, a
    /// memory file would collect what the person once asked about; without the third, a plugin would land on a mention.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    public void Offering_a_plugin_reads_nothing_at_a_sessions_start_writes_no_memory_and_installs_only_on_a_yes()
    {
        var skill = Flattened(OfferingAPlugin);
        Assert.Contains("Read the catalog when nobody asked: not at a session's start, not ahead of time", skill, StringComparison.Ordinal);
        Assert.Contains("Write a word of it, or of what the person asked for, into a memory file.", skill, StringComparison.Ordinal);
        Assert.Contains("Install anything without the person's yes to that one plugin.", skill, StringComparison.Ordinal);
        Assert.Contains("Promise what the catalog does not say: no date, no \"soon\", no list to be put on.", skill, StringComparison.Ordinal);
        Assert.Contains("A tool only named in passing, in campaign work already under way", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// The offer is one sentence with the entry's state, and each state is said for what it is: Jason's own ready plugin is
    /// installed on a yes and its grants, and a provider's route or a notification plugin's channel, follow by customising-jason; an outside author's is not installed by
    /// Jason in this release and its page is given; a Coming soon entry is planned and not installable, with no command, no
    /// date and no promise; one the catalog lists as not installable is never called ready. The card of one entry is shown where the host draws it, and it is not the person's yes.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    public void Offering_a_plugin_says_each_state_for_what_it_is_and_shows_the_card_without_taking_it_for_a_yes()
    {
        var skill = Flattened(OfferingAPlugin);
        Assert.Contains("## 3. The offer, in one sentence with its state", skill, StringComparison.Ordinal);
        Assert.Contains("**Ready, and Jason's own** (`install_command` is not null)", skill, StringComparison.Ordinal);
        Assert.Contains("On their yes, run its `install_command`", skill, StringComparison.Ordinal);
        Assert.Contains("its grants follow, and then, for a provider, its route, as `customising-jason` says, or, for a notification plugin such as Slack, never a route but its channel in the settings file, as `operating-the-installation` says; each on the person's word", skill, StringComparison.Ordinal);
        Assert.Contains("**Ready, and an outside author's** (`install_command` is null)", skill, StringComparison.Ordinal);
        Assert.Contains("Jason does not install an outside author's plugin in this release; give its page, the entry's `url`", skill, StringComparison.Ordinal);
        Assert.Contains("**Coming soon**: say the Reply team plans it and it cannot be installed. Nothing more: no command, no date, no promise.", skill, StringComparison.Ordinal);
        Assert.Contains("**Not installable** (`state` is `not_installable`, with no `install_command`): say the catalog lists it but no command here can install it. Never call it ready, and offer no command and no date for it.", skill, StringComparison.Ordinal);
        Assert.Contains("`show_plugin` (in Claude Code, `mcp__plugin_jason_jason__show_plugin`) with `plugin_id`", skill, StringComparison.Ordinal);
        Assert.Contains("The card is not the person's yes, and it installs nothing", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// Install is the plugin strip's, under the card: the skill has the agent call the strip right after a card that shows a
    /// ready plugin of Jason's own not placed here, and a press sends fixed words as the person's message, naming no plugin,
    /// so a press on an older strip reads as a press on the last card: the skill teaches that they are the person's yes only
    /// where the last Plugin card drawn showed Install and no other showed it for another plugin, and that otherwise, the
    /// last card without Install, two cards with it, or no card, the agent asks which plugin and installs nothing before
    /// the answer.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    public void Offering_a_plugin_reads_the_install_button_s_sentence_as_a_yes_to_the_card_drawn_last()
    {
        var skill = Flattened(OfferingAPlugin);
        Assert.Contains("\"Install the plugin this card shows.\"", skill, StringComparison.Ordinal);
        Assert.Contains(
            "right after the card, call the plugin strip, `mcp__jason__plugin`, which draws the person's own Install button under the card",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("into the message box", skill, StringComparison.Ordinal);
        Assert.Contains(
            "It is the person's yes only where the last Plugin card drawn in this conversation showed Install, and no other Plugin card drawn in it showed Install for another plugin: it is then the yes to that card's plugin",
            skill,
            StringComparison.Ordinal);
        Assert.Contains(
            "Where the last Plugin card drawn showed no Install (placed here, Coming soon, an outside author's, or drawn while what is placed was not read), where the Plugin cards drawn in it showed Install for more than one plugin, or where no Plugin card was drawn in this conversation, it names no plugin: ask which one, naming the plugins the cards showed, and install nothing before the answer.",
            skill,
            StringComparison.Ordinal);
        Assert.DoesNotContain("is the person's yes to the plugin of the last Plugin card drawn in this conversation", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// The skills that meet the same moment point to this one, each in one line where they meet it: a person who names a
    /// tool while customising Jason, during the quick start or before campaign work reaches a provider would otherwise be
    /// told only that nothing is connected, while the catalog may hold what they named.
    /// </summary>
    [Theory]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    [InlineData("customising-jason", "Where the person only asks whether Jason works with a service, or what it connects to, `offering-a-plugin` says what the catalog holds for it and offers it.")]
    [InlineData("quick-start", "`offering-a-plugin` says, in a reply of its own after the plan, whether the plugin catalog holds one.")]
    [InlineData("managed-campaign-work", "Where the person wants the work to go through a tool, channel or service no plugin here serves, `offering-a-plugin` says whether the plugin catalog holds one.")]
    public void The_skills_that_meet_the_moment_point_to_offering_a_plugin_in_one_line(string name, string sentence)
    {
        var skill = Flattened(name);
        Assert.Contains(sentence, skill, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(skill, "`offering-a-plugin`"));
    }
}
