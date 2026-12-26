using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Runtime.Domain;
using Jason.Runtime.Persistence;
using Jason.Runtime.Replies;
using Jason.Runtime.Tests.Persistence;
using static Jason.Runtime.Tests.Replies.ConversationReads;

namespace Jason.Runtime.Tests.Replies;

/// <summary>
/// The reply a finished read of a conversation shows: the last message the other side wrote on its page, with the plugin
/// and the thread of the attempt that read it. One rule, asked by its work item's id, and one code for each reason a work
/// item shows none.
/// </summary>
public class ReadReplyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_last_inbound_message_of_the_page_is_the_reply()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(
            db,
            campaign,
            Page(
                Message("inbound", "2026-09-14T09:00:00Z", from: "earlier@example.test"),
                Message("outbound", "2026-09-14T10:00:00Z", from: "ada@example.test"),
                Message("inbound", SentAt),
                Message("outbound", "2026-09-14T11:45:00Z", from: "ada@example.test")));

        var reply = await ReplyOf(database, read.PublicId, campaign);

        Assert.Equal(
            new ReadReply("mailbox", "thr-1042", "email", SentAt, new DateTimeOffset(2026, 9, 14, 11, 30, 0, TimeSpan.Zero), "marta@example.test"),
            reply);
    }

    /// <summary>A read is asked again until an attempt succeeds, and a route may change between two of them: the reply was read where the last one ran.</summary>
    [Fact]
    public async Task The_plugin_is_the_one_the_attempt_that_succeeded_ran_at()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = Asked(campaign);
        read.Status = WorkItemStatus.Succeeded;
        read.Result = Page(Message("inbound", SentAt));
        db.WorkItems.Add(read);
        db.Attempts.AddRange(Ran(read, 1, AttemptStatus.Failed, "first-mailbox"), Ran(read, 2, AttemptStatus.Succeeded, "second-mailbox"));
        await db.SaveChangesAsync(Ct);

        Assert.Equal("second-mailbox", (await ReplyOf(database, read.PublicId, campaign)).Plugin);
    }

    /// <summary>An open item's context can still be edited while its attempt runs, and what the attempt read is what it was asked for.</summary>
    [Fact]
    public async Task The_thread_is_the_one_the_attempt_was_claimed_with()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, thread: "thr-2001");
        var edited = read.Context.DeepClone().AsObject();
        edited["input"]!["thread"]!["external_id"] = "thr-9999";
        read.Context = edited;
        await db.SaveChangesAsync(Ct);

        Assert.Equal("thr-2001", (await ReplyOf(database, read.PublicId, campaign)).Thread);
    }

    [Theory]
    [InlineData(ActorType.Human, "ada")]
    [InlineData(ActorType.Role, "manager")]
    [InlineData(ActorType.Attempt, "att_01K52JR0000000000000000007")]
    [InlineData(ActorType.System, "dispatcher")]
    public async Task Whoever_asked_for_the_read_it_shows_the_reply(ActorType type, string id)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, by: new ActorRef(type, id));

        Assert.Equal(SentAt, (await ReplyOf(database, read.PublicId, campaign)).SentAt);
    }

    /// <summary>
    /// A read of the campaign the request is about, and nothing else: what is no such read is refused alike, and the answer
    /// repeats nothing of what was given, which is the caller's text.
    /// </summary>
    [Theory]
    [InlineData("an id nobody holds")]
    [InlineData("a text that is no id")]
    [InlineData("a read of the threads")]
    [InlineData("a role's work")]
    [InlineData("a read of another campaign")]
    [InlineData("a read that names no thread")]
    [InlineData("a read that names a blank thread")]
    [InlineData("a read no plugin performed")]
    public async Task What_is_no_read_of_a_conversation_here_is_refused(string named)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var id = named switch
        {
            "an id nobody holds" => PublicId.New("wi"),
            "a text that is no id" => "the-read-of-marta",
            "a read of another campaign" => (await SucceededAsync(db, await CampaignAsync(db, "Autumn"))).PublicId,
            _ => await OtherAsync(db, campaign, named),
        };

        var refused = await Assert.ThrowsAsync<InvalidRequestException>(() => ReplyOf(database, id, campaign));

        Assert.Equal(("read_not_a_conversation", 400), (refused.Code, refused.StatusCode));
        Assert.DoesNotContain(id, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A request that is about no campaign may name any campaign's read.</summary>
    [Fact]
    public async Task Asked_for_no_campaign_any_campaign_s_read_shows_its_reply()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var read = await SucceededAsync(db, await CampaignAsync(db, "Autumn"));

        Assert.Equal("thr-1042", (await ReplyOf(database, read.PublicId, null)).Thread);
    }

    [Theory]
    [InlineData(WorkItemStatus.Created, "created")]
    [InlineData(WorkItemStatus.AwaitingApproval, "awaiting_approval")]
    [InlineData(WorkItemStatus.Scheduled, "scheduled")]
    [InlineData(WorkItemStatus.Processing, "processing")]
    [InlineData(WorkItemStatus.Waiting, "waiting")]
    [InlineData(WorkItemStatus.Failed, "failed")]
    [InlineData(WorkItemStatus.Cancelled, "cancelled")]
    [InlineData(WorkItemStatus.Expired, "expired")]
    public async Task A_read_that_has_not_succeeded_is_refused_by_its_status(WorkItemStatus status, string word)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = Asked(campaign);
        read.Status = status;
        db.WorkItems.Add(read);
        await db.SaveChangesAsync(Ct);

        var refused = await Assert.ThrowsAsync<InvalidRequestException>(() => ReplyOf(database, read.PublicId, campaign));

        Assert.Equal(("read_not_succeeded", 400), (refused.Code, refused.StatusCode));
        Assert.Contains($"'{read.PublicId}' is {word}", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The latest reply is on the page that ends the thread, and only a page that says it does: one that says more follow,
    /// or says nothing that reads as no, may stop short of it.
    /// </summary>
    [Theory]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("0")]
    [InlineData("\"false\"")]
    [InlineData(null)]
    public async Task A_page_that_does_not_say_it_ends_the_thread_is_refused(string? hasMore)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var page = Page(Message("inbound", SentAt));
        page.Remove("has_more");
        if (hasMore is not null)
        {
            page["has_more"] = JsonNode.Parse(hasMore);
        }

        var read = await SucceededAsync(db, campaign, page, asStored: true);

        await RefusedAsync(database, read, campaign, "read_not_whole");
    }

    [Fact]
    public async Task A_read_that_holds_no_page_is_refused()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var none = await SucceededAsync(db, campaign, page: null, asStored: true);
        var list = await SucceededAsync(db, campaign, page: new JsonArray(), asStored: true);

        await RefusedAsync(database, none, campaign, "read_not_whole");
        await RefusedAsync(database, list, campaign, "read_not_whole");
    }

    /// <summary>
    /// No inbound message, no reply; and where the provider does not say whose a message after the last inbound one is, that
    /// message may be a later reply, wherever after it our own stand, so none is named.
    /// </summary>
    [Theory]
    [InlineData]
    [InlineData("outbound")]
    [InlineData("outbound", "outbound")]
    [InlineData("unknown")]
    [InlineData("inbound", "unknown")]
    [InlineData("inbound", "outbound", "unknown")]
    [InlineData("inbound", "unknown", "outbound")]
    [InlineData("inbound", "outbound", "unknown", "outbound")]
    public async Task A_page_that_shows_no_latest_reply_is_refused(params string[] directions)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, Page([.. directions.Select(direction => Message(direction, SentAt))]));

        await RefusedAsync(database, read, campaign, "read_names_no_reply");
    }

    /// <summary>A message before the last inbound one is no later reply, whoever wrote it, so the last inbound one is named.</summary>
    [Fact]
    public async Task A_message_of_an_unknown_direction_before_the_last_inbound_one_changes_nothing()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(
            db,
            campaign,
            Page(Message("unknown", "2026-09-14T11:00:00Z"), Message("inbound", SentAt), Message("outbound", "2026-09-14T11:45:00Z")));

        Assert.Equal(SentAt, (await ReplyOf(database, read.PublicId, campaign)).SentAt);
    }

    /// <summary>
    /// A caller refused is told what to do next: the reply may be on an earlier page of a long thread, and the read to name
    /// is one that starts earlier and still ends the thread.
    /// </summary>
    [Fact]
    public async Task The_refusal_of_a_page_with_no_reply_says_which_read_to_name_instead()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, Page(Message("outbound", SentAt)), offset: 20);

        var refused = await Assert.ThrowsAsync<InvalidRequestException>(() => ReplyOf(database, read.PublicId, campaign));

        Assert.Contains("Where the reply is on an earlier page, name a read that starts earlier and still ends the thread.", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A stored page of another shape shows no reply; it is refused as such, and never a fault.</summary>
    [Theory]
    [InlineData("""{"has_more":false}""")]
    [InlineData("""{"has_more":false,"messages":null}""")]
    [InlineData("""{"has_more":false,"messages":"two"}""")]
    [InlineData("""{"has_more":false,"messages":[null]}""")]
    [InlineData("""{"has_more":false,"messages":["inbound"]}""")]
    [InlineData("""{"has_more":false,"messages":[{"direction":"inbound"},{"direction":7}]}""")]
    [InlineData("""{"has_more":false,"messages":[{"direction":"inbound"},{}]}""")]
    [InlineData("""{"has_more":false,"messages":[{"direction":"inbound"},null,{"direction":"outbound"}]}""")]
    public async Task A_stored_page_of_another_shape_is_refused(string stored)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, JsonNode.Parse(stored), asStored: true);

        await RefusedAsync(database, read, campaign, "read_names_no_reply");
    }

    /// <summary>
    /// A page further on in the thread that says nothing follows it holds the thread's last messages, so the latest inbound
    /// one on it is the thread's; where it holds none, the latest reply is on an earlier page, and this read shows none.
    /// </summary>
    [Fact]
    public async Task The_last_page_of_a_long_thread_shows_the_thread_s_latest_reply()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var last = await SucceededAsync(db, campaign, Page(Message("outbound", "2026-09-14T11:00:00Z"), Message("inbound", SentAt)), offset: 20);
        var ours = await SucceededAsync(db, campaign, Page(Message("outbound", "2026-09-14T11:45:00Z")), offset: 20);

        Assert.Equal(SentAt, (await ReplyOf(database, last.PublicId, campaign)).SentAt);
        await RefusedAsync(database, ours, campaign, "read_names_no_reply");
    }

    /// <summary>A message may carry no moment, or one no clock here has, a leap second: the reply is shown, without one.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("2016-12-31T23:59:60Z")]
    public async Task A_reply_whose_moment_cannot_be_read_is_shown_without_one(string? sentAt)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, Page(Message("inbound", sentAt)));

        var reply = await ReplyOf(database, read.PublicId, campaign);

        Assert.Equal((null, null), (reply.SentAt, reply.Moment));
        Assert.Equal("marta@example.test", reply.From);
    }

    /// <summary>What the provider calls the message plays no part: the reply is the same with any name, a long one, or none.</summary>
    [Fact]
    public async Task What_the_provider_calls_the_message_plays_no_part()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var named = await SucceededAsync(db, campaign);
        var longer = await SucceededAsync(db, campaign, Page(Message("inbound", SentAt, id: new string('m', 998))));
        var unnamed = await SucceededAsync(db, campaign, Page(Message("inbound", SentAt, id: null)));

        var reply = await ReplyOf(database, named.PublicId, campaign);

        Assert.Equal(reply, await ReplyOf(database, longer.PublicId, campaign));
        Assert.Equal(reply, await ReplyOf(database, unnamed.PublicId, campaign));
    }

    /// <summary>
    /// The address the reply came from is the writer as the channel's own rule keeps one, whatever spelling the read holds, so
    /// it is the text a contact's channel and the do-not-contact register are compared by.
    /// </summary>
    [Theory]
    [InlineData("email", "marta@example.test", "marta@example.test")]
    [InlineData("email", " Marta@Example.TEST ", "marta@example.test")]
    [InlineData("email", "marta" + StoredBefore.Mark + "@example.test", "marta@example.test")]
    [InlineData("email", "marta~ann@example.test", "marta~ann@example.test")]
    [InlineData("email", "o'brien@example.test", "o'brien@example.test")]
    [InlineData("email", "marta+spring@example.test", "marta+spring@example.test")]
    [InlineData("email", "a|b@example.test", "a|b@example.test")]
    [InlineData("email", "marta_ann@example.test", "marta_ann@example.test")]
    [InlineData("email", "r&d@example.test", "r&d@example.test")]
    [InlineData("email", "marta=ann@example.test", "marta=ann@example.test")]
    [InlineData("email", "m\u00e4rta@example.test", "m\u00e4rta@example.test")]
    [InlineData("email", "$marta@example.test", "$marta@example.test")]
    [InlineData("email", "marta#2@example.test", "marta#2@example.test")]
    [InlineData("email", "{marta}@example.test", "{marta}@example.test")]
    [InlineData("email", "r&&d@example.test", "r&&d@example.test")]
    [InlineData("email", "marta-ann@example.test", "marta-ann@example.test")]
    [InlineData("email", "a`b@example.test", "a`b@example.test")]
    [InlineData("email", "marta!@example.test", "marta!@example.test")]
    [InlineData("email", "\"a;b\"@example.test", "\"a;b\"@example.test")]
    [InlineData("email", "marta/ann@example.test", "marta/ann@example.test")]
    [InlineData("email", "marta?@example.test", "marta?@example.test")]
    [InlineData("linkedin", "https://uk.linkedin.com/in/Marta-Example/?trk=feed", "https://www.linkedin.com/in/marta-example")]
    public async Task The_address_is_the_writer_as_the_channel_s_rule_keeps_one(string channel, string from, string address)
    {
        var reply = await FromAsync(channel, from);

        Assert.Equal(channel, reply.Channel);
        Assert.Equal(from, reply.From);
        Assert.Equal(address, reply.Address);
    }

    /// <summary>
    /// There is none where the writer is given by a name or not at all, where the text is not one address and nothing else,
    /// and on a channel Jason has no rule for, whatever the text looks like.
    /// </summary>
    [Theory]
    [InlineData("email", "Marta Example")]
    [InlineData("email", "Marta Example <marta@example.test>")]
    [InlineData("email", "marta@example.test, ada@example.test")]
    [InlineData("email", "a;b@example.test")]
    [InlineData("email", "marta@localhost")]
    [InlineData("email", null)]
    [InlineData("email", " ")]
    [InlineData("linkedin", "Marta Example")]
    [InlineData("linkedin", "marta@example.test")]
    [InlineData("other", "marta@example.test")]
    [InlineData("other", "Marta Example")]
    public async Task There_is_no_address_where_the_writer_is_given_by_none_of_the_channel_s(string channel, string? from)
    {
        var reply = await FromAsync(channel, from);

        Assert.Equal(from, reply.From);
        Assert.Null(reply.Address);
    }

    /// <summary>A stored page that does not say its thread's channel gives no address, and still shows the reply.</summary>
    [Theory]
    [InlineData("""{"has_more":false,"messages":[{"direction":"inbound","from":"marta@example.test"}]}""")]
    [InlineData("""{"has_more":false,"thread":{"channel":null},"messages":[{"direction":"inbound","from":"marta@example.test"}]}""")]
    [InlineData("""{"has_more":false,"thread":{"channel":" "},"messages":[{"direction":"inbound","from":"marta@example.test"}]}""")]
    public async Task A_page_that_does_not_say_its_channel_gives_no_address(string stored)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, JsonNode.Parse(stored), asStored: true);

        var reply = await ReplyOf(database, read.PublicId, campaign);

        Assert.Equal(("thr-1042", null), (reply.Thread, reply.Address));
    }

    /// <summary>The reply of a read whose thread is on this channel and whose last message is from this writer.</summary>
    private static async Task<ReadReply> FromAsync(string channel, string? from)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign, PageFrom(channel, from));
        return await ReplyOf(database, read.PublicId, campaign);
    }

    /// <summary>The rule asked as a request asks it: of the rows as they are stored, through a context of its own.</summary>
    private static async Task<ReadReply> ReplyOf(TestDatabase database, string read, Campaign? campaign)
    {
        await using var fresh = database.Open();
        return await ReadReply.OfAsync(fresh, read, campaign?.Id, Ct);
    }

    private static async Task RefusedAsync(TestDatabase database, WorkItem read, Campaign campaign, string code)
    {
        var refused = await Assert.ThrowsAsync<InvalidRequestException>(() => ReplyOf(database, read.PublicId, campaign));
        Assert.Equal((code, 400), (refused.Code, refused.StatusCode));
        Assert.Contains(read.PublicId, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>An item of the campaign that succeeded and is no read a reply can be taken from.</summary>
    private static async Task<string> OtherAsync(JasonDbContext db, Campaign campaign, string named)
    {
        if (named == "a role's work")
        {
            var role = WorkItemFactory.NewAiRole(campaign, "responder");
            role.Status = WorkItemStatus.Succeeded;
            role.Result = Page(Message("inbound", SentAt));
            db.WorkItems.Add(role);
            await db.SaveChangesAsync(Ct);
            return role.PublicId;
        }

        var read = await SucceededAsync(db, campaign);
        switch (named)
        {
            case "a read of the threads":
                read.Operation = "conversation.list";
                break;
            case "a read that names no thread":
                read.Attempts[0].ContextSnapshot = [];
                break;
            case "a read that names a blank thread":
                var blank = read.Attempts[0].ContextSnapshot.DeepClone().AsObject();
                blank["input"]!["thread"]!["external_id"] = "  ";
                read.Attempts[0].ContextSnapshot = blank;
                break;
            case "a read no plugin performed":
                read.Attempts[0].Provenance = null;
                break;
        }

        await db.SaveChangesAsync(Ct);
        return read.PublicId;
    }

    private static async Task<Campaign> CampaignAsync(JasonDbContext db, string name = "Spring")
    {
        var campaign = WorkItemFactory.NewCampaign(name);
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(Ct);
        return campaign;
    }
}
