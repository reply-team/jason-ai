using System.Text.Json.Nodes;
using Jason.Cli.Cards;
using Jason.Cli.Tests.Human;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// The first lock, "shown whole", where it can only be held on the server: a mark only for a message or a reply, only
/// where the address the person reads is the one the subject reaches, where the letter a follow-up goes under was read,
/// and where every doubt is of the shape the page draws. Every refusal is <c>whole: false</c>, no mark and an empty
/// <c>decide</c>.
/// </summary>
public sealed class MarkLockTests
{
    private static string Call(string arguments) =>
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"show_needs\",\"arguments\":" + arguments + "}}";

    private static async Task<JsonNode> OpenAsync(CardsRuntime runtime, string id) =>
        (await runtime.TranscriptAsync(Call("{\"item_id\":\"" + id + "\"}")))[0]["result"]!["structuredContent"]!;

    private static void Undecidable(JsonNode card)
    {
        Assert.False(card["opened"]!["whole"]!.GetValue<bool>());
        Assert.Null(card["opened"]!["mark"]);
        Assert.Empty(card["decide"]!["items"]!.AsArray());
    }

    /// <summary>
    /// The operation half of the first lock: an invitation with no note and a deletion of a person with no pin hold only
    /// highlights the card draws, and still are neither a message nor a reply.
    /// </summary>
    [Theory]
    [InlineData("social_invitation.send")]
    [InlineData("contact.delete")]
    public async Task An_operation_that_is_no_letter_gets_no_mark_even_where_every_highlight_is_drawn(string operation)
    {
        using var runtime = new CardsRuntime();
        var item = JsonNode.Parse(CopyPromptTests.Fixture("approval.get", "card-invitation"))!;
        item["operation"] = operation;
        var highlights = item["preview"]!["highlights"]!.AsObject();
        highlights["/args/note"] = null;
        if (operation == "contact.delete")
        {
            highlights.Remove("/args/sender");
            highlights.Remove("/args/note");
            highlights.Remove("/args/send_after");
        }

        runtime.Answer("approval.get", item.ToJsonString());

        Undecidable(await OpenAsync(runtime, "apr_01ARZ3NDEKTSV4RRFFQ69G5F01"));
    }

    /// <summary>The person reads the contact's address; a mark stands only where it is the address the subject reaches.</summary>
    [Fact]
    public async Task A_contact_address_that_is_not_the_highlighted_one_gives_no_mark()
    {
        using var runtime = new CardsRuntime();
        var letter = JsonNode.Parse(CopyPromptTests.Fixture("approval.get", "email-message"))!;
        letter["preview"]!["contact"]!["value"] = "someone.else@example.test";
        runtime.Answer("approval.get", letter.ToJsonString());

        var card = await OpenAsync(runtime, "apr_01ARZ3NDEKTSV4RRFFQ69G5F01");

        Undecidable(card);
        Assert.Contains("/contacts/0/channels/0/value", card["opened"]!["not_drawn"]!.AsArray().Select(each => each!.GetValue<string>()));
    }

    /// <summary>The letter a follow-up goes under carries its subject and moment, and nothing else of it.</summary>
    [Fact]
    public async Task The_followed_letter_carries_its_subject_and_moment_alone()
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", CopyPromptTests.Fixture("approval.get", "card-follow"));
        runtime.Answer("workitem.get", CopyPromptTests.Fixture("workitem.get", "card-follow-letter"));

        var card = await OpenAsync(runtime, "apr_01ARZ3NDEKTSV4RRFFQ69G5F02");

        Assert.Equal(["subject", "at"], card["opened"]!["followed"]!.AsObject().Select(pair => pair.Key));
        Assert.NotNull(card["opened"]!["mark"]);
    }

    /// <summary>A follow-up whose followed letter could not be read, or holds no subject, cannot show what it goes under.</summary>
    [Theory]
    [InlineData("unread")]
    [InlineData("no_subject")]
    public async Task A_follow_up_whose_followed_letter_is_not_known_gets_no_mark(string how)
    {
        using var runtime = new CardsRuntime();
        runtime.Answer("approval.get", CopyPromptTests.Fixture("approval.get", "card-follow"));
        if (how == "unread")
        {
            runtime.Refuse("workitem.get", System.Net.HttpStatusCode.NotFound, "work_item_not_found");
        }
        else
        {
            var followed = JsonNode.Parse(CopyPromptTests.Fixture("workitem.get", "card-follow-letter"))!;
            followed["context"]!["input"]!["message"]!.AsObject().Remove("subject");
            runtime.Answer("workitem.get", followed.ToJsonString());
        }

        var card = await OpenAsync(runtime, "apr_01ARZ3NDEKTSV4RRFFQ69G5F02");

        Undecidable(card);
        Assert.Contains("/follows", card["opened"]!["not_drawn"]!.AsArray().Select(each => each!.GetValue<string>()));
    }

    /// <summary>A doubt the page would not draw (no code, no source, not an object) gives no mark.</summary>
    [Theory]
    [InlineData("{\"source\":\"ask_person\",\"by\":{\"type\":\"role\",\"id\":\"writer\"},\"code\":null,\"note\":\"x\"}")]
    [InlineData("{\"source\":null,\"by\":{\"type\":\"role\",\"id\":\"writer\"},\"code\":\"sensitive_topic\",\"note\":\"x\"}")]
    [InlineData("\"a doubt\"")]
    public async Task A_doubt_not_of_the_drawn_shape_gives_no_mark(string doubt)
    {
        using var runtime = new CardsRuntime();
        var letter = JsonNode.Parse(CopyPromptTests.Fixture("approval.get", "email-message"))!;
        letter["preview"]!["doubts"] = new JsonArray(JsonNode.Parse(doubt));
        runtime.Answer("approval.get", letter.ToJsonString());

        var card = await OpenAsync(runtime, "apr_01ARZ3NDEKTSV4RRFFQ69G5F01");

        Undecidable(card);
        Assert.Contains("doubts", card["opened"]!["not_drawn"]!.AsArray().Select(each => each!.GetValue<string>()));
    }

    [Fact]
    public async Task A_doubt_of_the_drawn_shape_keeps_the_mark()
    {
        using var runtime = new CardsRuntime();
        var letter = JsonNode.Parse(CopyPromptTests.Fixture("approval.get", "email-message"))!;
        letter["preview"]!["doubts"] = new JsonArray(JsonNode.Parse("{\"source\":\"ask_person\",\"by\":{\"type\":\"role\",\"id\":\"writer\"},\"role\":null,\"code\":\"sensitive_topic\",\"note\":\"x\",\"line\":null}"));
        runtime.Answer("approval.get", letter.ToJsonString());

        var card = await OpenAsync(runtime, "apr_01ARZ3NDEKTSV4RRFFQ69G5F01");

        Assert.Equal(ItemMark.Of(letter), card["opened"]!["mark"]!.GetValue<string>());
    }
}
