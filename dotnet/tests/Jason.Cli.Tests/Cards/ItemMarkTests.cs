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
        {"id":"apr_01","operation":"message.send","status":"pending","subject_hash":"sha256:5d41402abc4b2a76b9719d911017c592ae16c5f8e7e1b3c5d2b4f6a8c0e2d4f6","subject":{"input":{"args":{"channel":"email","sender":{"external_id":"s_12","address":"robin@example.test"},"message":{"format":"email","subject":"Selo\u2019s month-end","body":"Hi Joana,\n\nWould Thursday work?\n\nRobin"}},"follows":{"work_item":"wi_07","operation":"message.send","reference":"m_501","because":"line_root"}}},"preview":{"summary":"Send joana@example.test a message by email","contact":{"id":"cnt_1","name":"Joana Matos","channel":"email","value":"joana@example.test"},"doubts":[{"source":"ask_person","by":{"type":"role","id":"writer"},"role":null,"code":"sensitive_topic","note":"She asked about the price.","line":null}]}}
        """;

    private const string Reply = """
        {"id":"apr_02","operation":"conversation.reply","status":"pending","subject_hash":"sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08","subject":{"input":{"args":{"channel":"email","thread":{"external_id":"t_501"},"body":"Thanks Kai, Thursday at ten works for me."},"follows":null}},"preview":{"summary":"Reply in thread t_501 by email","contact":{"id":"cnt_1","name":"Kai Lindt","channel":"email","value":"kai@example.test"},"doubts":null}}
        """;

    private const string Question = """
        {"id":"dec_03","status":"pending","question":"Add LinkedIn for the twelve who have not replied?","options":[{"label":"Yes, add LinkedIn","detail":"An invitation with no note, then one message."},{"label":"N\u00e3o agora","detail":null}]}
        """;

    [Theory]
    [InlineData(Letter, "73165c18fc829e9a")]
    [InlineData(Reply, "ec3f9745549faf87")]
    [InlineData(Question, "5ab9ac37e9704973")]
    public void The_worked_examples_give_their_marks(string item, string mark) =>
        Assert.Equal(mark, ItemMark.Of(JsonNode.Parse(item)));

    /// <summary>The runtime's own hash of the subject speaks for it: a new hash changes the mark, a changed body under the same hash and a status do not.</summary>
    [Fact]
    public void The_mark_follows_the_subject_hash_and_not_the_subjects_fields()
    {
        var channel = JsonNode.Parse(Letter)!;
        channel["subject"]!["input"]!["contacts"] = new JsonArray(new JsonObject { ["channels"] = new JsonArray(new JsonObject { ["channel"] = "email" }, new JsonObject { ["channel"] = "linkedin" }) });
        channel["subject_hash"] = "sha256:d4735e3a265e16eee03f59718b9b5d03019c07d8b6c51f90da3a666eec13ab35";
        var spaced = JsonNode.Parse(Letter)!;
        spaced["subject"]!["input"]!["args"]!["message"]!["body"] = "Hi Joana,\n\nWould Thursday work?\n\nRobin ";
        spaced["subject_hash"] = "sha256:6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b";
        var sameHash = JsonNode.Parse(Letter)!;
        sameHash["subject"]!["input"]!["args"]!["message"]!["body"] = "Something else entirely.";
        var decided = JsonNode.Parse(Letter)!;
        decided["status"] = "approved";

        Assert.Equal("4ab82051426432bf", ItemMark.Of(channel));
        Assert.Equal("2f0fe71c93227ece", ItemMark.Of(spaced));
        Assert.Equal("73165c18fc829e9a", ItemMark.Of(sameHash));
        Assert.Equal("73165c18fc829e9a", ItemMark.Of(decided));
    }

    [Fact]
    public void An_approval_without_a_subject_hash_that_is_text_gives_no_mark()
    {
        var missing = JsonNode.Parse(Letter)!.AsObject();
        missing.Remove("subject_hash");
        var number = JsonNode.Parse(Letter)!;
        number["subject_hash"] = 7;

        Assert.Null(ItemMark.Of(missing));
        Assert.Null(ItemMark.Of(number));
    }

    /// <summary>A field that is not text where text is read, or a list that is not one, gives no mark: the strip then draws no deciding button.</summary>
    [Theory]
    [InlineData("""{"id":"apr_01","subject_hash":"sha256:a","preview":{"summary":7}}""")]
    [InlineData("""{"id":"apr_01","subject_hash":"sha256:a","preview":{"doubts":{"note":"x"}}}""")]
    [InlineData("""{"id":"apr_01","subject_hash":"sha256:a","preview":{"doubts":["x"]}}""")]
    [InlineData("""{"id":"apr_01","subject_hash":"sha256:a","preview":"text"}""")]
    [InlineData("""{"id":"apr_01","preview":{"summary":"x"}}""")]
    [InlineData("""{"id":"dec_01","question":"Q?","options":[{"label":true}]}""")]
    [InlineData("""{"id":"wi_01"}""")]
    [InlineData("""{"id":7}""")]
    [InlineData("""[1]""")]
    public void A_malformed_item_gives_no_mark(string item) =>
        Assert.Null(ItemMark.Of(JsonNode.Parse(item)));

    [Fact]
    public void A_contact_name_of_seven_gives_no_mark()
    {
        var item = JsonNode.Parse(Letter)!;
        item["preview"]!["contact"]!["name"] = 7;

        Assert.Null(ItemMark.Of(item));
    }

    [Theory]
    [InlineData("approval-get-letter-doubted", "1ebbf90f77927d3a")]
    [InlineData("approval-get-follow-up", "498bf0b7b58fbfcc")]
    [InlineData("decision-get-two-options", "9e50b1fe03e6ba45")]
    [InlineData("decision-get-three-options", "41993ce528d04796")]
    public void Items_a_scratch_installation_printed_give_their_marks(string read, string mark)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Cards", "MarkReads", read + ".json");

        Assert.Equal(mark, ItemMark.Of(JsonNode.Parse(File.ReadAllText(path))));
    }
}
