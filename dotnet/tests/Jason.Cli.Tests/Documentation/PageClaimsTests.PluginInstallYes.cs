namespace Jason.Cli.Tests.Documentation;

public partial class PageClaimsTests
{
    /// <summary>
    /// Install sent from a Plugin card is the person's yes to that card's plugin only where no other Plugin card drawn showed
    /// Install for another plugin; otherwise the agent asks which plugin. Every place that states the Install yes carries the
    /// whole rule, so a page cannot promise the yes without its second condition.
    /// </summary>
    [Theory]
    [InlineData("docs/cards.md")]
    [InlineData("embedded/claude-code/README.md")]
    public void Every_place_that_states_the_install_yes_says_that_two_plugins_make_the_agent_ask_which(string page)
    {
        var text = Flat(Page(page.Split('/')));
        const string Clause = @"no other Plugin card (?:drawn |it drew )?showed Install for another plugin";
        var stated = System.Text.RegularExpressions.Regex.Matches(text, "(?i)the yes to (?:that|the last) card's plugin|your yes to that card's plugin|installs the plugin of the last Plugin card drawn|installs the plugin of that card")
            .Count;
        var carrying = System.Text.RegularExpressions.Regex.Matches(text, Clause).Count;

        Assert.True(stated >= 1, $"{page} no longer states the Install yes.");
        Assert.True(carrying >= stated, $"{page} states the Install yes {stated} time(s) and carries the two-cards clause {carrying} time(s).");
    }
}
