using System.Text.Json;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Runtime.Contacts;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Journal;
using Jason.Runtime.Tests.Persistence;
using Jason.Runtime.Tests.Replies;
using Microsoft.EntityFrameworkCore;
using static Jason.Runtime.Tests.Replies.ConversationReads;

namespace Jason.Runtime.Tests.Contacts;

/// <summary>
/// The contact list asked by the read of a conversation: it finds the people who hold the address the reply came from, and
/// answers what the same list answers when it is given that channel and that value.
/// </summary>
public class ContactListByReadTests
{
    private const string Address = "marta@example.test";

    private static readonly DateTime Noon = new(2026, 9, 14, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Everybody who holds the address and nobody else: none, one or two, and an archived one only where archived people are
    /// asked for. A person with another address, or with the same text on another channel, holds another address.
    /// </summary>
    [Theory]
    [InlineData("", false, "")]
    [InlineData("A", false, "A")]
    [InlineData("A B", false, "A B")]
    [InlineData("A C-archived", false, "A")]
    [InlineData("A C-archived", true, "A C")]
    [InlineData("C-archived", false, "")]
    [InlineData("C-archived", true, "C")]
    public async Task The_people_who_hold_the_address_the_reply_came_from_are_listed(string holders, bool archived, string listed)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var read = await SucceededAsync(db, await CampaignAsync(db));
        await PersonAsync(db, "X", ("email", "ada@example.test"));
        await PersonAsync(db, "Y", ("telegram", Address));
        foreach (var holder in holders.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            await PersonAsync(db, holder[..1], holder.EndsWith("archived", StringComparison.Ordinal), ("email", Address), ("phone", "+15555550100"));
        }

        var byRead = await ListAsync(database, ByRead(read) with { IncludeArchived = archived });
        var byHand = await ListAsync(database, ByHand with { IncludeArchived = archived });

        Assert.Equal(listed, Names(byRead));
        Assert.Equal(Written(byHand), Written(byRead));
        Assert.Equal(0, await LinesAsync(database));
    }

    /// <summary>However the provider writes the address, the person who holds it is found, since both are kept by the channel's one rule.</summary>
    [Theory]
    [InlineData("email", " Marta@Example.TEST ", Address)]
    [InlineData("email", "marta" + StoredBefore.Mark + "@example.test", Address)]
    [InlineData("email", Address, "marta" + StoredBefore.Mark + "@example.test")]
    [InlineData("email", "o'brien@example.test", "O'Brien@example.test")]
    [InlineData("email", "marta=ann@example.test", "marta=ann@example.test")]
    [InlineData("email", "r&&d@example.test", "r&&d@example.test")]
    [InlineData("email", "{Marta}@example.test", "{marta}@example.test")]
    [InlineData("email", "a|b@example.test", "a|b@example.test")]
    [InlineData("email", "marta~ann@example.test", "marta~ann@example.test")]
    [InlineData("email", "\"a;b\"@example.test", "\"a;b\"@example.test")]
    [InlineData("linkedin", "https://uk.linkedin.com/in/Marta-Example/?trk=feed", "https://www.linkedin.com/in/marta-example")]
    public async Task A_person_is_found_however_the_address_is_spelled(string channel, string from, string held)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        await PersonAsync(db, "A", (channel, held));
        await PersonAsync(db, "X", (channel, channel == "email" ? "ada@example.test" : "https://www.linkedin.com/in/ada-example"));
        var read = await SucceededAsync(db, await CampaignAsync(db), PageFrom(channel, from));

        Assert.Equal("A", Names(await ListAsync(database, ByRead(read))));
    }

    /// <summary>
    /// A campaign keeps its own members of them, whichever campaign the read is of: the address is the person's, and the
    /// directory is the installation's. A member who was taken off is left out, and a campaign nobody holds is refused as ever.
    /// </summary>
    [Fact]
    public async Task A_campaign_narrows_them_to_its_members_whichever_campaign_read_the_reply()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var (spring, autumn) = (await CampaignAsync(db), await CampaignAsync(db, "Autumn"));
        await MemberAsync(db, spring, await PersonAsync(db, "A", ("email", Address)));
        await MemberAsync(db, autumn, await PersonAsync(db, "B", ("email", Address)));
        await MemberAsync(db, autumn, await PersonAsync(db, "C", ("email", Address)), MembershipState.Excluded);
        await MemberAsync(db, autumn, await PersonAsync(db, "X", ("email", "ada@example.test")));
        var read = await SucceededAsync(db, spring);

        Assert.Equal("A B C", Names(await ListAsync(database, ByRead(read))));
        Assert.Equal("A", Names(await ListAsync(database, ByRead(read) with { CampaignId = spring.PublicId })));
        Assert.Equal("B", Names(await ListAsync(database, ByRead(read) with { CampaignId = autumn.PublicId })));
        var gone = await Assert.ThrowsAsync<NotFoundException>(() => ListAsync(database, ByRead(read) with { CampaignId = "cmp_nobody" }));
        Assert.Equal("campaign_not_found", gone.Code);
    }

    /// <summary>The pages go on by the read as they do by a value, in either order: each cursor continues the list it came from.</summary>
    [Theory]
    [InlineData(null, "A B C")]
    [InlineData(ContactListOrder.Activity, "B A C")]
    public async Task The_pages_and_the_order_are_those_of_the_list_by_the_value(ContactListOrder? order, string expected)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        foreach (var name in (string[])["A", "B", "C", "X"])
        {
            await PersonAsync(db, name, ("email", name == "X" ? "ada@example.test" : Address));
        }

        var clock = new FixedClock(new DateTimeOffset(Noon));
        foreach (var name in (string[])["A", "B", "X"])
        {
            clock.Advance(TimeSpan.FromHours(1));
            var person = await db.Contacts.SingleAsync(contact => contact.FirstName == name, Ct);
            new JournalWriter(clock).AppendDocumented(db, Actors.Runtime, JournalKinds.ContactUpdated, campaign: null, key: person.PublicId, contact: person);
            await db.SaveChangesAsync(Ct);
        }

        var read = await SucceededAsync(db, await CampaignAsync(db));

        var walked = new List<string>();
        string? cursor = null;
        do
        {
            var byRead = await ListAsync(database, ByRead(read) with { Limit = 1, Order = order, Cursor = cursor });
            var byHand = await ListAsync(database, ByHand with { Limit = 1, Order = order, Cursor = cursor });
            Assert.Equal(Written(byHand), Written(byRead));
            walked.Add(Names(byRead));
            cursor = byRead.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(expected, string.Join(' ', walked));
    }

    /// <summary>
    /// A read names the channel and the address itself, so anything else that names people by what they hold is refused
    /// beside it, at <c>read</c>; and a count lists people by where they stand, so it takes no read, as it takes no channel.
    /// </summary>
    [Theory]
    [InlineData("channel", "read/conflict")]
    [InlineData("value", "read/conflict")]
    [InlineData("channel and value", "read/conflict")]
    [InlineData("query", "read/conflict")]
    [InlineData("summary", "summary/invalid")]
    [InlineData("query and summary", "read/conflict,summary/invalid")]
    [InlineData("a blank read", "read/invalid")]
    public async Task What_a_read_does_not_go_with_is_refused_on_its_field(string beside, string problems)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        await PersonAsync(db, "A", ("email", Address));
        var byRead = ByRead(await SucceededAsync(db, await CampaignAsync(db)));
        var request = beside switch
        {
            "channel" => byRead with { Channel = "email" },
            "value" => byRead with { Value = Address },
            "channel and value" => byRead with { Channel = "email", Value = Address },
            "query" => byRead with { Query = "marta" },
            "summary" => byRead with { Summary = CampaignSummaryFilter.Waiting },
            "query and summary" => byRead with { Query = "marta", Summary = CampaignSummaryFilter.Waiting },
            _ => byRead with { Read = Optional<string?>.Of("  ") },
        };

        var refused = await Assert.ThrowsAsync<ValidationException>(() => ListAsync(database, request));

        Assert.Equal(problems, string.Join(',', refused.Details!.Select(detail => $"{detail.Field}/{detail.Code}").Order(StringComparer.Ordinal)));
        Assert.All(refused.Details!, detail => Assert.DoesNotContain("marta", detail.Message, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A read that names no reply is refused as it is for a verdict, and one whose reply came from no address of its channel
    /// by a code of its own: a list of everybody, or of nobody, would answer a question that was not asked.
    /// </summary>
    [Fact]
    public async Task A_read_that_gives_no_address_is_refused_by_its_reason()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        await PersonAsync(db, "A", ("email", Address), ("other", "Marta Example"));
        var more = Page(Message("inbound", SentAt));
        more["has_more"] = true;
        var open = Asked(campaign);
        db.WorkItems.Add(open);
        await db.SaveChangesAsync(Ct);

        await RefusedAsync(database, "wi_nobody", "read_not_a_conversation");
        await RefusedAsync(database, open.PublicId, "read_not_succeeded");
        await RefusedAsync(database, (await SucceededAsync(db, campaign, more)).PublicId, "read_not_whole");
        await RefusedAsync(database, (await SucceededAsync(db, campaign, Page(Message("outbound", SentAt)))).PublicId, "read_names_no_reply");
        await RefusedAsync(
            database,
            (await SucceededAsync(db, campaign, Page(Message("inbound", SentAt), Message("unknown", "2026-09-14T11:35:00Z", from: "paul@example.test"), Message("outbound", "2026-09-14T11:45:00Z")))).PublicId,
            "read_names_no_reply");
        foreach (var (channel, from) in ((string, string?)[])[("email", "Marta Example"), ("email", "marta@localhost"), ("email", null), ("linkedin", "Marta Example"), ("other", "Marta Example"), ("other", Address)])
        {
            await RefusedAsync(database, (await SucceededAsync(db, campaign, PageFrom(channel, from))).PublicId, "read_names_no_address");
        }
    }

    /// <summary>A read whose reply has a moment that makes no name is refused at <c>read</c>, as it is for a verdict: every use of a read sees one reply in it.</summary>
    [Theory]
    [InlineData("2026-09-14 11:30:00Z", 0, "read/invalid")]
    [InlineData("2026-09-14T11:30:00.", 300, "read/too_long")]
    public async Task A_read_whose_reply_has_a_moment_that_makes_no_name_is_refused_at_the_read(string sentAt, int digits, string problem)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        await PersonAsync(db, "A", ("email", Address));
        var page = Page(Message("inbound", digits == 0 ? sentAt : sentAt + new string('2', digits) + "Z"));
        var read = await SucceededAsync(db, await CampaignAsync(db), page, asStored: true);

        var refused = await Assert.ThrowsAsync<ValidationException>(() => ListAsync(database, ByRead(read)));

        Assert.Equal(problem, $"{Assert.Single(refused.Details!).Field}/{refused.Details![0].Code}");
    }

    private static async Task RefusedAsync(TestDatabase database, string read, string code)
    {
        var refused = await Assert.ThrowsAsync<InvalidRequestException>(() => ListAsync(database, new ContactListRequest(null, null, null, null, null, Read: Optional<string?>.Of(read))));
        Assert.Equal((code, 400), (refused.Code, refused.StatusCode));
        Assert.DoesNotContain("marta", refused.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static ContactListRequest ByRead(WorkItem read) => new(null, null, null, null, null, Read: Optional<string?>.Of($" {read.PublicId} "));

    private static readonly ContactListRequest ByHand = new("email", Address, null, null, null);

    /// <summary>One request, through a context of its own, as the API gives each.</summary>
    private static async Task<Page<ContactDto>> ListAsync(TestDatabase database, ContactListRequest request)
    {
        await using var db = database.Open();
        var clock = new FixedClock(new DateTimeOffset(Noon));
        return await new ContactService(db, new JournalWriter(clock), clock, TestCanceller.New(clock)).ListAsync(request, Ct);
    }

    private static string Names(Page<ContactDto> page) => string.Join(' ', page.Items.Select(contact => contact.FirstName));

    private static string Written(Page<ContactDto> page) => JsonSerializer.Serialize(page, JasonJson.Options);

    private static async Task<int> LinesAsync(TestDatabase database)
    {
        await using var db = database.Open();
        return await db.Journal.CountAsync(Ct);
    }

    private static Task<Campaign> CampaignAsync(JasonDbContext db, string name = "Spring") => OptOutRegisterTests.CampaignAsync(db, name);

    private static Task<Contact> PersonAsync(JasonDbContext db, string name, params (string Channel, string Value)[] channels) =>
        PersonAsync(db, name, archived: false, channels);

    /// <summary>A person by one capital letter, which is their name and the end of their id, so the ids sort as the names do.</summary>
    private static async Task<Contact> PersonAsync(JasonDbContext db, string name, bool archived, params (string Channel, string Value)[] channels)
    {
        var contact = await OptOutRegisterTests.ContactAsync(db, "cnt_01K52JR000000000000000000" + name, channels);
        contact.FirstName = name;
        contact.ArchivedAt = archived ? Noon : null;
        await db.SaveChangesAsync(Ct);
        return contact;
    }

    private static async Task MemberAsync(JasonDbContext db, Campaign campaign, Contact contact, MembershipState state = MembershipState.Enrolled)
    {
        db.CampaignContacts.Add(new CampaignContact { Campaign = campaign, Contact = contact, State = state, AddedAt = Noon, UpdatedAt = Noon });
        await db.SaveChangesAsync(Ct);
    }
}
