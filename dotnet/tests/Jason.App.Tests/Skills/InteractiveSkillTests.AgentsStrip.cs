using System.Text.RegularExpressions;

namespace Jason.App.Tests.Skills;

public partial class InteractiveSkillTests
{
    /// <summary>
    /// New agent, under the Agents card in Claude Code's desktop app, sends one fixed sentence as the person's own message,
    /// and a host loads a skill by its description. The sentence is held here to the words each description names, so the
    /// press lands on the set-up that ends at the Start card: <c>quick-start</c> where there is no campaign yet ("asks where
    /// to begin"), <c>managed-campaign-work</c> otherwise ("wants a campaign set up"). Without it, either text could be
    /// reworded and the button would start a turn that loads no skill of Jason's, answered from whatever the session had.
    /// </summary>
    [Fact]
    public void The_new_agent_press_says_the_words_the_set_up_skills_are_chosen_by()
    {
        var sentence = PluginSentence("NEW_AGENT_SENTENCE");
        var quickStart = SkillFrontMatter.Read(SkillPack.Find("quick-start").File).Top["description"];
        var managed = SkillFrontMatter.Read(SkillPack.Find("managed-campaign-work").File).Top["description"];

        Assert.Contains("when somebody with no campaign yet asks where to begin", quickStart, StringComparison.Ordinal);
        Assert.Contains("where to begin", sentence, StringComparison.Ordinal);

        Assert.Contains("when a person wants a campaign set up and started, a new one", managed, StringComparison.Ordinal);
        Assert.Contains("a new campaign set up", sentence, StringComparison.Ordinal);

        // A press says the same words for everybody: no id, no name, nothing a card or the model passed.
        Assert.Matches(@"^[A-Za-z ,.:]+$", sentence);
    }

    /// <summary>The value of one <c>export const NAME = '...'</c> of the agents strip's core, as the plugin sends it.</summary>
    private static string PluginSentence(string name)
    {
        var core = File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "embedded", "claude-code", "hooks", "agents-core.ts"));
        var match = Regex.Match(core, $@"^export const {name} = '([^'\\]*)'$", RegexOptions.Multiline);
        Assert.True(match.Success, $"embedded/claude-code/hooks/agents-core.ts holds no single-quoted {name}.");
        return match.Groups[1].Value;
    }
}
