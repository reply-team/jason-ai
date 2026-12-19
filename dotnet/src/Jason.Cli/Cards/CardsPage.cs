using System.Text.Json.Nodes;

namespace Jason.Cli.Cards;

/// <summary>
/// The one page that draws every card, <see cref="Uri"/>, embedded in this assembly from <c>Cards/cards.html</c>. The host
/// draws it in a frame and hands it the tool's answer; the page asks nothing of anybody, so its policy opens nothing.
/// </summary>
internal static class CardsPage
{
    public const string Uri = "ui://jason/cards.html";

    /// <summary>The MCP Apps type of a page.</summary>
    public const string MimeType = "text/html;profile=mcp-app";

    private const string ResourceName = "Jason.Cli.Cards.cards.html";

    private static readonly Lazy<string> Page = new(() =>
    {
        using var stream = typeof(CardsPage).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The cards page is not embedded in the CLI.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    public static string Html => Page.Value;

    public static JsonObject Listed() => new()
    {
        ["uri"] = Uri,
        ["name"] = "cards",
        ["title"] = "Jason's cards",
        ["description"] = "The page that draws Jason's cards: Today, an agent's report, Agents, Needs you, Start, Plugins and the card of one plugin.",
        ["mimeType"] = MimeType,
    };

    /// <summary>
    /// The page, and how it is to be framed: an empty policy, so it reaches no origin and loads nothing from one; no border
    /// of the host's, since each card draws its own.
    /// </summary>
    public static JsonObject Contents() => new()
    {
        ["uri"] = Uri,
        ["mimeType"] = MimeType,
        ["text"] = Html,
        ["_meta"] = new JsonObject
        {
            ["ui"] = new JsonObject
            {
                ["csp"] = new JsonObject(),
                ["prefersBorder"] = false,
            },
        },
    };
}
