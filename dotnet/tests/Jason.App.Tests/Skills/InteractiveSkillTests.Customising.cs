using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

public partial class InteractiveSkillTests
{
    /// <summary>
    /// The customising skill says which parts of a role keep it honest before an edit loosens one. Under an automatic send
    /// mode three of those parts are what a message stands on when nobody reads it: the critic's pass, the drafting role's
    /// doubts and the responder's judgement of a reply. Without naming them, an edit that makes the critic pass more would
    /// let more go out unread and the person would not hear it first.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill a person's session reads teaches what was not decided")]
    public void The_customising_skill_names_what_an_automatic_send_stands_on_beside_the_launch_contract()
    {
        var paragraph = Assert.Single(
            File.ReadAllText(SkillPack.Find("customising-jason").File).ReplaceLineEndings("\n").Split("\n\n"),
            text => Whitespace().Replace(text, " ").Contains("keep a role honest", StringComparison.Ordinal));
        var flattened = Whitespace().Replace(paragraph, " ");

        Assert.Contains("automatic send mode", flattened, StringComparison.Ordinal);
        Assert.Contains("the critic's pass", flattened, StringComparison.Ordinal);
        Assert.Contains("the doubts the role that drafted it raises", flattened, StringComparison.Ordinal);
        Assert.Contains("the responder's judgement of a reply", flattened, StringComparison.Ordinal);
    }

    /// <summary>
    /// Without it the customising skill treats Claude Code's plugin jason as a package of the person's to change, and the
    /// change is written over at the next deployment.
    /// </summary>
    [Fact]
    public void The_customising_skill_says_the_folder_of_Claude_Codes_plugin_jason_is_Jasons()
    {
        var skill = Flattened("customising-jason");
        Assert.Contains("Claude Code's plugin jason and its folder, `<data>/claude-code`, are Jason's:", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// Where the host draws Jason's cards the catalog is shown, the Plugins card and the card of the one entry offered, and
    /// neither card is the person's yes. Without it an agent reads the catalog out as text, or takes a card drawn for a yes.
    /// </summary>
    [Fact]
    public void The_customising_skill_shows_the_catalog_on_its_two_cards_and_still_asks_in_words()
    {
        var skill = Flattened("customising-jason");
        Assert.Contains("`show_plugins` (in Claude Code, `mcp__plugin_jason_jason__show_plugins`), which takes nothing, draws the Plugins card", skill, StringComparison.Ordinal);
        Assert.Contains("`show_plugin` (`mcp__plugin_jason_jason__show_plugin`) with `plugin_id`", skill, StringComparison.Ordinal);
        Assert.Contains("Neither installs anything, and neither is the person's yes: you still ask in words", skill, StringComparison.Ordinal);
    }
}
