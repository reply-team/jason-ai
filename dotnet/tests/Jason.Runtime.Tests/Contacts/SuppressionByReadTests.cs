using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Contracts.Ids;
using Jason.Runtime.Contacts;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Replies;
using Jason.Runtime.Tests.Persistence;
using Jason.Runtime.Tests.Replies;
using Microsoft.EntityFrameworkCore;
using static Jason.Runtime.Tests.Replies.ConversationReads;

namespace Jason.Runtime.Tests.Contacts;

/// <summary>
/// The do-not-contact register told whom to stop by the read of the reply that asked for it, and which entry to lift by the
/// entry's own id. Either way what is written is what the channel and the value write.
/// </summary>
public class SuppressionByReadTests
{
    private const string Address = "marta@example.test";

    private const string Marked = "marta" + StoredBefore.Mark + "@example.test";

    private static readonly DateTime Noon = new(2026, 9, 14, 12, 0, 0, DateTimeKind.Utc);

    private static readonly ActorRef Ada = new(ActorType.Human, "ada");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The entry and its line are the ones the address given by hand makes, whether a contact holds the address or nobody
    /// here does, and whichever campaign the read is of: the register is the installation's.
    /// </summary>
    [Theory]
    [InlineData(true, CampaignStatus.Active)]
    [InlineData(false, CampaignStatus.Active)]
    [InlineData(false, CampaignStatus.Archived)]
    public async Task The_entry_and_its_line_are_those_the_address_given_by_hand_makes(bool contact, CampaignStatus status)
    {
        var written = new List<string>();
        foreach (var byRead in (bool[])[true, false])
        {
            using var database = new TestDatabase();
            await using var db = database.Open();
            var campaign = WorkItemFactory.NewCampaign("Spring", status, Noon);
            db.Campaigns.Add(campaign);
            var read = await SucceededAsync(db, campaign);
            if (contact)
            {
                await OptOutRegisterTests.ContactAsync(db, "cnt_01K52JR000000000000000000A", ("email", Address), ("phone", "+15555550100"));
            }

            var added = await AddAsync(database, (byRead ? ByRead(read) : ByHand()) with { Actor = Ada, Reason = "asked to be left alone" });

            await using var fresh = database.Open();
            var entry = await fresh.Suppressions.AsNoTracking().SingleAsync(Ct);
            var line = await fresh.Journal.AsNoTracking().SingleAsync(Ct);
            Assert.Equal(new SuppressionDto(entry.PublicId, "email", Address, "asked to be left alone", new DateTimeOffset(Noon)), added);
            Assert.StartsWith("sup_", added.Id, StringComparison.Ordinal);
            written.Add(
                $"{entry.Channel}|{entry.Value}|{entry.Reason}|{entry.CreatedAt:O}|{line.Kind}|{line.Key}|{line.New!.ToJsonString()}|{line.Reason}|{line.ActorType}|{line.ActorId}|{line.CampaignId}|{line.ContactId}|{line.WorkItemId}|{line.Ts:O}");
        }

        Assert.Equal(written[1], written[0]);
        Assert.Contains($"|{JournalKinds.SuppressionAdded}|email|{{\"channel\":\"email\",\"value\":\"{Address}\"}}|", written[0], StringComparison.Ordinal);
    }

    /// <summary>The entry is kept under the address's key, whatever spelling the read holds, so it stops every spelling of it.</summary>
    [Theory]
    [InlineData("email", " Marta@Example.TEST ", Address)]
    [InlineData("email", Marked, Address)]
    [InlineData("email", "O'Brien@example.test", "o'brien@example.test")]
    [InlineData("email", "marta=ann@example.test", "marta=ann@example.test")]
    [InlineData("email", "r&&d@example.test", "r&&d@example.test")]
    [InlineData("email", "{Marta}@example.test", "{marta}@example.test")]
    [InlineData("email", "a|b@example.test", "a|b@example.test")]
    [InlineData("email", "marta~ann@example.test", "marta~ann@example.test")]
    [InlineData("email", "\"a;b\"@example.test", "\"a;b\"@example.test")]
    [InlineData("linkedin", "https://uk.linkedin.com/in/Marta-Example/?trk=feed", "https://www.linkedin.com/in/marta-example")]
    public async Task The_entry_is_kept_under_the_address_s_key(string channel, string from, string key)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var read = await SucceededAsync(db, await CampaignAsync(db), PageFrom(channel, from));

        var added = await AddAsync(database, ByRead(read));

        Assert.Equal(channel, added.Channel);
        Assert.Equal(key, added.Value);
        await using var fresh = database.Open();
        Assert.True(await Service(fresh).IsSuppressedAsync(fresh, channel, key, Ct));
    }

    /// <summary>The address is the reply's writer's: not that of whoever wrote before them in the thread, nor ours, who answered after.</summary>
    [Fact]
    public async Task The_address_is_that_of_the_last_who_wrote_to_us()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var page = Page(
            Message("inbound", "2026-09-14T09:00:00Z", from: "paul@example.test"),
            Message("outbound", "2026-09-14T10:00:00Z", from: "ada@example.test"),
            Message("inbound", SentAt),
            Message("outbound", "2026-09-14T11:45:00Z", from: "ada@example.test"));

        await AddAsync(database, ByRead(await SucceededAsync(db, await CampaignAsync(db), page)));

        await using var fresh = database.Open();
        Assert.Equal(Address, (await fresh.Suppressions.AsNoTracking().SingleAsync(Ct)).Value);
    }

    /// <summary>
    /// An address already on the register is answered by the entry there, with its own reason, and gets no second one and no
    /// line: put there by the same read before, by another read of the reply, by hand, or by the runtime for an opt-out.
    /// </summary>
    [Theory]
    [InlineData("the same read")]
    [InlineData("another read of the reply")]
    [InlineData("the address by hand")]
    [InlineData("an opt-out")]
    public async Task An_address_already_on_the_register_is_answered_by_the_entry_there(string first)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        var read = await SucceededAsync(db, campaign);
        SuppressionDto? made = null;
        switch (first)
        {
            case "an opt-out":
                var contact = await OptOutRegisterTests.ContactAsync(db, "cnt_01K52JR000000000000000000A", ("email", Address));
                await OptOutRegisterTests.Service(db).RecordAsync(OptOutRegisterTests.Request(campaign, contact, ReplyNature.OptOut), Ct);
                break;
            case "the address by hand":
                made = await AddAsync(database, ByHand() with { Reason = "said stop by phone" });
                break;
            case "another read of the reply":
                made = await AddAsync(database, ByRead(await SucceededAsync(db, campaign, PageFrom("email", Marked))) with { Reason = "said stop" });
                break;
            default:
                made = await AddAsync(database, ByRead(read) with { Reason = "said stop" });
                break;
        }

        var again = await AddAsync(database, ByRead(read) with { Reason = "asked twice" });

        await using var fresh = database.Open();
        var entry = await fresh.Suppressions.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((entry.PublicId, Address, entry.Reason), (again.Id, again.Value, again.Reason));
        Assert.Equal(made ?? again, again);
        Assert.NotEqual("asked twice", entry.Reason);
        Assert.Equal(1, await fresh.Journal.CountAsync(line => line.Kind == JournalKinds.SuppressionAdded, Ct));

        // And by hand after it: the read left the same entry either way.
        Assert.Equal(entry.PublicId, (await AddAsync(database, ByHand())).Id);
    }

    /// <summary>
    /// A text the rule refuses now that a contact here still holds, archived or not, is taken as it stands, as it is given by
    /// hand: it is the address the claim hands on, and the entry stops it. Added again, it is the entry already there.
    /// </summary>
    [Theory]
    [InlineData(StoredBefore.Mark + "@example.test", false)]
    [InlineData("b." + StoredBefore.Mark + ".c@example.test", false)]
    [InlineData("ǰ@example.test", false)]
    [InlineData(StoredBefore.Mark + "@example.test", true)]
    public async Task A_text_the_rule_refuses_that_a_contact_holds_is_taken_as_it_stands(string held, bool archived)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        Assert.Null(ChannelRules.NormalizeValue("email", held, out _));
        db.Contacts.Add(Early("email", held, archived));
        var read = await SucceededAsync(db, await CampaignAsync(db), PageFrom("email", $" {held} "));

        var added = await AddAsync(database, ByRead(read));
        var again = await AddAsync(database, ByRead(read));

        Assert.Equal(held, added.Value);
        Assert.Equal(added.Id, again.Id);
        await using var fresh = database.Open();
        Assert.True(await Service(fresh).IsSuppressedAsync(fresh, "email", held, Ct));
        Assert.Equal(1, await fresh.Journal.CountAsync(line => line.Kind == JournalKinds.SuppressionAdded, Ct));
    }

    /// <summary>
    /// A read that names no reply is refused as it is for a verdict, and one whose reply came from no address of its channel
    /// by a code of its own. That holds of a name a contact here has as a channel of their own too, and of a channel the
    /// register would take from hand: an entry for a name would look like a stop. Nothing is written.
    /// </summary>
    [Fact]
    public async Task A_read_that_gives_no_address_is_refused_by_its_reason_and_writes_nothing()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await CampaignAsync(db);
        await OptOutRegisterTests.ContactAsync(db, "cnt_01K52JR000000000000000000A", ("email", Address), ("other", "Marta Example"));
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
        foreach (var (channel, from) in ((string, string?)[])
            [("email", "Marta Example"), ("email", StoredBefore.Mark + "@example.test"), ("email", null), ("linkedin", "Marta Example"), ("other", "Marta Example"), ("other", Address)])
        {
            await RefusedAsync(database, (await SucceededAsync(db, campaign, PageFrom(channel, from))).PublicId, "read_names_no_address");
        }

        await using var fresh = database.Open();
        Assert.Equal((0, 0), (await fresh.Suppressions.CountAsync(Ct), await fresh.Journal.CountAsync(Ct)));
    }

    /// <summary>
    /// By email alone is a text the rule refuses taken as it stands: on LinkedIn the writer may be given by a name, and a
    /// contact of an early version may hold that very name, or an old link, as its value. An entry for it would stop whoever
    /// holds the text and not whoever wrote, so the read is refused, whoever holds what.
    /// </summary>
    [Theory]
    [InlineData("Marta Example")]
    [InlineData("https://www.linkedin.com/pub/marta-example/1/2/3")]
    public async Task On_linkedin_a_text_the_rule_refuses_is_no_address_though_a_contact_holds_it(string from)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        Assert.Null(ChannelRules.NormalizeValue("linkedin", from, out _));
        db.Contacts.Add(Early("linkedin", from));
        await OptOutRegisterTests.ContactAsync(db, "cnt_01K52JR000000000000000000B", ("linkedin", "https://www.linkedin.com/in/marta-example"));

        await RefusedAsync(database, (await SucceededAsync(db, await CampaignAsync(db), PageFrom("linkedin", from))).PublicId, "read_names_no_address");

        await using var fresh = database.Open();
        Assert.Equal((0, 0), (await fresh.Suppressions.CountAsync(Ct), await fresh.Journal.CountAsync(Ct)));
    }

    /// <summary>A read whose reply has a moment that makes no name is refused at <c>read</c>, as it is for a verdict, and nothing is written.</summary>
    [Theory]
    [InlineData("2026-09-14 11:30:00Z", 0, "read/invalid")]
    [InlineData("2026-09-14T11:30:00.", 300, "read/too_long")]
    public async Task A_read_whose_reply_has_a_moment_that_makes_no_name_is_refused_at_the_read(string sentAt, int digits, string problem)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var page = Page(Message("inbound", digits == 0 ? sentAt : sentAt + new string('2', digits) + "Z"));
        var read = await SucceededAsync(db, await CampaignAsync(db), page, asStored: true);

        var refused = await Assert.ThrowsAsync<ValidationException>(() => AddAsync(database, ByRead(read)));

        Assert.Equal([problem], Problems(refused));
        await using var fresh = database.Open();
        Assert.Equal((0, 0), (await fresh.Suppressions.CountAsync(Ct), await fresh.Journal.CountAsync(Ct)));
    }

    [Theory]
    [InlineData("channel", "read/conflict")]
    [InlineData("value", "read/conflict")]
    [InlineData("channel and value", "read/conflict")]
    [InlineData("a blank read", "read/invalid")]
    public async Task A_read_beside_the_channel_or_the_value_is_refused_at_the_read(string beside, string problem)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var byRead = ByRead(await SucceededAsync(db, await CampaignAsync(db)));
        var request = beside switch
        {
            "channel" => byRead with { Channel = "email" },
            "value" => byRead with { Value = Address },
            "channel and value" => byRead with { Channel = "email", Value = Address },
            _ => byRead with { Read = "  " },
        };

        var refused = await Assert.ThrowsAsync<ValidationException>(() => AddAsync(database, request));

        Assert.Equal([problem], Problems(refused));
        Assert.DoesNotContain("marta", refused.Details![0].Message, StringComparison.OrdinalIgnoreCase);
        await using var fresh = database.Open();
        Assert.Equal((0, 0), (await fresh.Suppressions.CountAsync(Ct), await fresh.Journal.CountAsync(Ct)));
    }

    /// <summary>
    /// An entry lifted by its id is lifted as one named by its channel and its value is: the same answer and the same line,
    /// whatever it is an entry for, one whose text the rule now refuses or whose channel Jason has no rule for among them.
    /// </summary>
    [Theory]
    [InlineData("email", Address)]
    [InlineData("email", StoredBefore.Mark + "@example.test")]
    [InlineData("linkedin", "https://www.linkedin.com/pub/marta-example/1/2/3")]
    [InlineData("domain", "example.test")]
    public async Task An_entry_is_lifted_by_its_id_as_by_its_channel_and_its_value(string channel, string value)
    {
        var written = new List<string>();
        foreach (var byId in (bool[])[true, false])
        {
            using var database = new TestDatabase();
            await using var db = database.Open();
            db.Suppressions.AddRange(Entry("A", channel, value), Entry("B", "phone", "+15555550100"));
            await db.SaveChangesAsync(Ct);

            var removed = await RemoveAsync(
                database,
                new SuppressionRemoveRequest(byId ? null : channel, byId ? null : value, Ada, "asked to hear from us again", byId ? $" {IdOf("A")} " : null));

            await using var fresh = database.Open();
            Assert.Equal(new SuppressionRemovedDto(channel, value, true), removed);
            Assert.Equal(value, removed.Value);
            Assert.Equal(IdOf("B"), (await fresh.Suppressions.AsNoTracking().SingleAsync(Ct)).PublicId);
            var line = await fresh.Journal.AsNoTracking().SingleAsync(Ct);
            written.Add($"{line.Kind}|{line.Key}|{line.New!.ToJsonString()}|{line.Reason}|{line.ActorType}|{line.ActorId}|{line.CampaignId}");
        }

        Assert.Equal(written[1], written[0]);
        Assert.StartsWith($"{JournalKinds.SuppressionRemoved}|{channel}|", written[0], StringComparison.Ordinal);
    }

    /// <summary>
    /// Two entries that read the same, one left with its mark beside the one that holds the address's key: an id lifts the
    /// entry it names and leaves the other, which goes on stopping the address, and holds its key from then on.
    /// </summary>
    [Theory]
    // Critical: an id lifts its own entry, and the one left beside it takes the address's key.
    [InlineData("A", "B", Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.F2)])]
    [InlineData("B", "A")]
    public async Task Of_two_entries_for_one_address_the_id_lifts_its_own_and_the_other_still_stops_it(string lifted, string left)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        db.Suppressions.AddRange(Entry("A", "email", Address), Entry("B", "email", Marked), Entry("C", "email", "ada" + StoredBefore.Mark + "@example.test"));
        await db.SaveChangesAsync(Ct);

        var removed = await RemoveAsync(database, new SuppressionRemoveRequest(null, null, Ada, "asked again", IdOf(lifted)));

        Assert.True(removed.Removed);
        Assert.Equal(lifted == "A" ? Address : Marked, removed.Value);
        await using (var fresh = database.Open())
        {
            var entries = await fresh.Suppressions.AsNoTracking().OrderBy(entry => entry.PublicId).ToListAsync(Ct);
            Assert.Equal([$"{IdOf(left)} {Address}", $"{IdOf("C")} ada{StoredBefore.Mark}@example.test"], entries.Select(entry => $"{entry.PublicId} {entry.Value}"));
            Assert.True(await Service(fresh).IsSuppressedAsync(fresh, "email", Address, Ct));
        }

        await RemoveAsync(database, new SuppressionRemoveRequest(null, null, Ada, "asked again", IdOf(left)));
        await using var after = database.Open();
        Assert.False(await Service(after).IsSuppressedAsync(after, "email", Address, Ct));
    }

    /// <summary>An id nobody holds is a 404, as elsewhere, and so is the id of an entry already lifted: nothing is left that says whose it was.</summary>
    [Fact]
    public async Task An_id_no_entry_has_is_not_found_and_changes_nothing()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        db.Suppressions.AddRange(Entry("A", "email", Address), Entry("B", "email", "ada@example.test"));
        await db.SaveChangesAsync(Ct);
        var lift = new SuppressionRemoveRequest(null, null, Ada, "asked again", IdOf("A"));
        await RemoveAsync(database, lift);

        foreach (var id in (string[])[IdOf("A"), PublicId.New("sup"), IdOf("B").ToLowerInvariant()])
        {
            var unknown = await Assert.ThrowsAsync<NotFoundException>(() => RemoveAsync(database, lift with { EntryId = id }));
            Assert.Equal(("suppression_not_found", 404), (unknown.Code, unknown.StatusCode));
        }

        await using var fresh = database.Open();
        Assert.Equal(IdOf("B"), (await fresh.Suppressions.AsNoTracking().SingleAsync(Ct)).PublicId);
        Assert.Equal(1, await fresh.Journal.CountAsync(Ct));
    }

    /// <summary>An id names its entry alone, a lift needs a reason however the entry is named, and one answer says all that is wrong.</summary>
    [Theory]
    [InlineData("channel", "entry_id/conflict")]
    [InlineData("value", "entry_id/conflict")]
    [InlineData("channel and value", "entry_id/conflict")]
    [InlineData("a blank id", "entry_id/invalid")]
    [InlineData("no reason", "reason/required")]
    [InlineData("a blank reason and a value", "entry_id/conflict,reason/required")]
    public async Task What_a_lift_by_an_id_may_not_be_is_refused_on_its_field(string wrong, string problems)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        db.Suppressions.Add(Entry("A", "email", Address));
        await db.SaveChangesAsync(Ct);
        var lift = new SuppressionRemoveRequest(null, null, Ada, "asked again", IdOf("A"));
        var request = wrong switch
        {
            "channel" => lift with { Channel = "email" },
            "value" => lift with { Value = Address },
            "channel and value" => lift with { Channel = "email", Value = Address },
            "a blank id" => lift with { EntryId = " " },
            "no reason" => lift with { Reason = null },
            _ => lift with { Reason = " ", Value = Address },
        };

        var refused = await Assert.ThrowsAsync<ValidationException>(() => RemoveAsync(database, request));

        Assert.Equal(problems.Split(','), Problems(refused));
        Assert.All(refused.Details!, detail => Assert.DoesNotContain("marta", detail.Message, StringComparison.OrdinalIgnoreCase));
        await using var fresh = database.Open();
        Assert.Equal((1, 0), (await fresh.Suppressions.CountAsync(Ct), await fresh.Journal.CountAsync(Ct)));
    }

    private static async Task RefusedAsync(TestDatabase database, string read, string code)
    {
        var refused = await Assert.ThrowsAsync<InvalidRequestException>(() => AddAsync(database, new SuppressionAddRequest(null, null, Ada, "said stop", read)));
        Assert.Equal((code, 400), (refused.Code, refused.StatusCode));
        Assert.DoesNotContain("marta", refused.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Problems(ValidationException refused) =>
        refused.Details!.Select(detail => $"{detail.Field}/{detail.Code}").Order(StringComparer.Ordinal);

    private static SuppressionAddRequest ByRead(WorkItem read) => new(null, null, null, null, $" {read.PublicId} ");

    private static SuppressionAddRequest ByHand() => new("email", Address, null, null);

    private static string IdOf(string letter) => "sup_01K52JR000000000000000000" + letter;

    /// <summary>A contact stored before the channel's rule refused the text it holds.</summary>
    private static Contact Early(string channel, string held, bool archived = false)
    {
        var contact = new Contact { PublicId = PublicId.New("cnt"), CreatedAt = Noon, UpdatedAt = Noon, ArchivedAt = archived ? Noon : null };
        contact.Channels.Add(new ContactChannel { Channel = channel, Value = held, IsPrimary = true });
        return contact;
    }

    private static Suppression Entry(string letter, string channel, string value) =>
        new() { PublicId = IdOf(letter), Channel = channel, Value = value, Reason = "said stop", CreatedAt = Noon };

    /// <summary>One request, through a context of its own, as the API gives each.</summary>
    private static async Task<SuppressionDto> AddAsync(TestDatabase database, SuppressionAddRequest request)
    {
        await using var db = database.Open();
        return await Service(db).AddAsync(request, Ct);
    }

    private static async Task<SuppressionRemovedDto> RemoveAsync(TestDatabase database, SuppressionRemoveRequest request)
    {
        await using var db = database.Open();
        return await Service(db).RemoveAsync(request, Ct);
    }

    private static SuppressionService Service(JasonDbContext db)
    {
        var clock = new FixedClock(new DateTimeOffset(Noon));
        return new SuppressionService(db, new JournalWriter(clock), clock);
    }

    private static Task<Campaign> CampaignAsync(JasonDbContext db) => OptOutRegisterTests.CampaignAsync(db);
}
