using System.Text.Json.Nodes;
using Jason.Cli.Cards;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// The item mark, jason-mark-1, which the strip under a card recomputes from its own read before a press: the worked
/// examples of its definition, and marks of items a scratch installation's <c>approval get</c> and <c>decision get</c>
/// printed, kept under <c>Cards/MarkReads/</c>.
/// </summary>
public sealed class ItemMarkTests
{
    private const string Letter = """
        {"id":"apr_01","operation":"message.send","status":"pending","subject":{"input":{"args":{"channel":"email","sender":{"external_id":"s_12","address":"robin@example.test"},"message":{"format":"email","subject":"Selo’s month-end","body":"Hi Joana,\n\nWould Thursday work?\n\nRobin"}},"follows":{"work_item":"wi_07","operation":"message.send","reference":"m_501","because":"line_root"}}},"preview":{"summary":"Send joana@example.test a message by email","contact":{"id":"cnt_1","name":"Joana Matos","channel":"email","value":"joana@example.test"},"doubts":[{"source":"ask_person","by":{"type":"role","id":"writer"},"role":null,"code":"sensitive_topic","note":"She asked about the price.","line":null}]}}
        """;

    private const string Reply = """
        {"id":"apr_02","operation":"conversation.reply","status":"pending","subject":{"input":{"args":{"channel":"email","thread":{"external_id":"t_501"},"body":"Thanks Kai, Thursday at ten works for me."},"follows":null}},"preview":{"summary":"Reply in thread t_501 by email","contact":{"id":"cnt_1","name":"Kai Lindt","channel":"email","value":"kai@example.test"},"doubts":null}}
        """;

    private const string Question = """
        {"id":"dec_03","status":"pending","question":"Add LinkedIn for the twelve who have not replied?","options":[{"label":"Yes, add LinkedIn","detail":"An invitation with no note, then one message."},{"label":"Não agora","detail":null}]}
        """;

    [Theory]
    [InlineData(Letter, "02b703f0e1a7497e")]
    [InlineData(Reply, "e81d8c407d9a263d")]
    [InlineData(Question, "5ab9ac37e9704973")]
    public void The_worked_examples_give_their_marks(string item, string mark) =>
        Assert.Equal(mark, ItemMark.Of(JsonNode.Parse(item)));

    [Fact]
    public void A_space_more_in_the_body_changes_the_mark_and_a_status_does_not()
    {
        var spaced = JsonNode.Parse(Letter)!;
        spaced["subject"]!["input"]!["args"]!["message"]!["body"] = "Hi Joana,\n\nWould Thursday work?\n\nRobin ";
        var decided = JsonNode.Parse(Letter)!;
        decided["status"] = "approved";

        Assert.Equal("f5deaedbd73bf061", ItemMark.Of(spaced));
        Assert.Equal("02b703f0e1a7497e", ItemMark.Of(decided));
    }

    /// <summary>A field that is not text where text is read, or a list that is not one, gives no mark: the strip then draws no deciding button.</summary>
    [Theory]
    [InlineData("""{"id":"apr_01","subject":{"input":{"args":{"message":{"body":7}}}}}""")]
    [InlineData("""{"id":"apr_01","preview":{"doubts":{"note":"x"}}}""")]
    [InlineData("""{"id":"apr_01","preview":{"doubts":["x"]}}""")]
    [InlineData("""{"id":"apr_01","subject":"text"}""")]
    [InlineData("""{"id":"dec_01","question":"Q?","options":[{"label":true}]}""")]
    [InlineData("""{"id":"wi_01"}""")]
    [InlineData("""{"id":7}""")]
    [InlineData("""[1]""")]
    public void A_malformed_item_gives_no_mark(string item) =>
        Assert.Null(ItemMark.Of(JsonNode.Parse(item)));

    [Fact]
    public void A_body_of_seven_gives_no_mark()
    {
        var item = JsonNode.Parse(Letter)!;
        item["subject"]!["input"]!["args"]!["message"]!["body"] = 7;

        Assert.Null(ItemMark.Of(item));
    }

    [Theory]
    [InlineData("approval-get-letter-doubted", "d035667de0ce9038")]
    [InlineData("approval-get-follow-up", "62de047550035d08")]
    [InlineData("decision-get-two-options", "9e50b1fe03e6ba45")]
    [InlineData("decision-get-three-options", "41993ce528d04796")]
    public void Items_a_scratch_installation_printed_give_their_marks(string read, string mark)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Cards", "MarkReads", read + ".json");

        Assert.Equal(mark, ItemMark.Of(JsonNode.Parse(File.ReadAllText(path))));
    }
}
