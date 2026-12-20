namespace Jason.Cli.Tests.Documentation;

public partial class PageClaimsTests
{
    /// <summary>
    /// Install sent from a Plugin card names its plugin, so it is the person's yes to that plugin with no question, whatever
    /// other Plugin cards showed; the agent asks which plugin only where the person's own words name none while cards showed
    /// Install for more than one. Every place that states the Install yes carries that second half, so a page cannot drop
    /// it, and no page keeps the sentence that named no plugin.
    /// </summary>
    [Theory]
    [InlineData("docs/cards.md")]
    [InlineData("embedded/claude-code/README.md")]
    public void Every_place_that_states_the_install_yes_says_the_agent_asks_only_where_the_person_s_words_name_no_plugin(string page)
    {
        var text = Flat(Page(page.Split('/')));
        const string Clause = @"only where (?:your|the person's) own words name (?:no plugin|none) while Plugin cards showed Install for more than one";
        var stated = System.Text.RegularExpressions.Regex.Matches(text, "(?i)with no question, whatever other Plugin cards showed").Count;
        var carrying = System.Text.RegularExpressions.Regex.Matches(text, Clause).Count;

        Assert.True(stated >= 1, $"{page} no longer states the Install yes.");
        Assert.True(carrying >= stated, $"{page} states the Install yes {stated} time(s) and carries the clause on asking which {carrying} time(s).");
        Assert.DoesNotContain("Install the plugin this card shows.", text, StringComparison.Ordinal);
        Assert.Contains("\"Install the plugin <id>.\"", text, StringComparison.Ordinal);
    }
}
