using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Contracts.Json;
using Jason.Runtime.Contacts;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Persistence;
using Jason.Runtime.Tests.Replies;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Dispatch;

/// <summary>
/// The register at the claim across an update from a version that stored an email address with the characters nobody sees
/// it was pasted with. The do-not-contact entry and the person's address were then one text, and the claim refused the
/// work. From the update on an address is stored without such characters, by whichever door it comes, so the entry has to be
/// that address too: what was refused before the update is refused after it.
/// </summary>
public partial class ClaimerTests
{
    /// <summary>The address as the list writes it, and as a version before stored it.</summary>
    private const string MarkedAddress = "marta" + StoredBefore.Mark + "@example.test";

    private const string CleanAddress = "marta@example.test";

    [Theory]
    [InlineData("nothing is stored after it")]
    [InlineData("a contact is made with the address as the list writes it")]
    [InlineData("the list is imported, matched by email")]
    [InlineData("the list is imported, matched by nothing")]
    [InlineData("the contact's list is imported again, matched by email")]
    [InlineData("the contact is archived and its list imported again")]
    [InlineData("the contact is given a phone, the address as the list writes it")]
    [InlineData("the contact is given a phone, the address as it is answered")]
    [InlineData("another contact of the address is given a phone")]
    [Critical(Family.S1, "a stop stored before an update holds by every door an address is stored by after it")]
    public async Task A_stop_stored_with_a_mark_before_an_update_still_refuses_the_work_when(string after)
    {
        using var database = new TestDatabase();
        var held = new List<string>();
        await using (var before = database.Open())
        {
            before.Suppressions.Add(new Suppression { PublicId = PublicId.New("sup"), Channel = "email", Value = MarkedAddress, Reason = "said stop", CreatedAt = Noon });
            if (after is not ("a contact is made with the address as the list writes it" or "the list is imported, matched by email" or "the list is imported, matched by nothing"))
            {
                held.Add(PersonStoredBefore(before));
                held.Add(PersonStoredBefore(before, archived: after.EndsWith("matched by email", StringComparison.Ordinal) || after.StartsWith("the contact is archived", StringComparison.Ordinal)));
            }

            await before.SaveChangesAsync(Ct);
        }

        StoredBefore.Start(database);

        await using var db = database.Open();
        var campaign = await OptOutRegisterTests.CampaignAsync(db, "Spring");
        var about = after switch
        {
            "nothing is stored after it" => held[0],
            "a contact is made with the address as the list writes it" => await MadeAsync(db, MarkedAddress),
            "the list is imported, matched by email" => await ImportedAsync(db, campaign, "email", made: true),
            "the list is imported, matched by nothing" => await ImportedAsync(db, campaign, matchBy: null, made: true),
            "the contact's list is imported again, matched by email" => await ImportedAsync(db, campaign, "email", made: false),
            "the contact is archived and its list imported again" => await ArchivedAndImportedAsync(db, campaign, held[0]),
            "the contact is given a phone, the address as the list writes it" => await GivenAPhoneAsync(db, held[0], MarkedAddress),
            "the contact is given a phone, the address as it is answered" => await GivenAPhoneAsync(db, held[0], await AnsweredAsync(db, held[0])),
            "another contact of the address is given a phone" => await GivenAPhoneAsync(db, held[1], await AnsweredAsync(db, held[1])),
            _ => throw new ArgumentOutOfRangeException(nameof(after), after, null),
        };

        Assert.Equal((AttemptErrors.Suppressed, CleanAddress), await ClaimedAboutAsync(database, campaign.Id, about));
    }

    /// <summary>
    /// The runtime's own stop, made after the update for a person stored before it: the entry an opt-out writes is the
    /// address, so it holds for that person and for a second contact of the address, given with the mark or without it.
    /// </summary>
    [Theory]
    [InlineData(MarkedAddress)]
    [InlineData(CleanAddress)]
    [Critical(Family.S1, "the runtime's own stop is written under the address's key")]
    public async Task An_opt_out_after_an_update_stops_every_contact_of_the_address_in_whatever_text_it_is_given(string given)
    {
        using var database = new TestDatabase();
        string held;
        await using (var before = database.Open())
        {
            held = PersonStoredBefore(before);
            await before.SaveChangesAsync(Ct);
        }

        StoredBefore.Start(database);

        await using var db = database.Open();
        var campaign = await OptOutRegisterTests.CampaignAsync(db, "Spring");
        var person = await db.Contacts.Include(contact => contact.Channels).SingleAsync(contact => contact.PublicId == held, Ct);
        await OptOutRegisterTests.Service(db).RecordAsync(OptOutRegisterTests.Request(campaign, person, ReplyNature.OptOut), Ct);
        var second = await MadeAsync(db, given);

        Assert.Equal(CleanAddress, (await db.Suppressions.AsNoTracking().SingleAsync(Ct)).Value);
        Assert.Equal((AttemptErrors.Suppressed, CleanAddress), await ClaimedAboutAsync(database, campaign.Id, held));
        Assert.Equal((AttemptErrors.Suppressed, CleanAddress), await ClaimedAboutAsync(database, campaign.Id, second));
    }

    /// <summary>
    /// Two entries for one address, one of them with a mark, stood before the update and each stopped its own text. After it
    /// they read the same on the list, and lifting either one lifts that one alone: the work is refused until both are gone.
    /// </summary>
    [Theory]
    [InlineData(MarkedAddress, CleanAddress)]
    [InlineData(CleanAddress, CleanAddress)]
    [Critical(Family.F2, "one of two entries for an address is lifted and the other still stops it")]
    public async Task Of_two_entries_for_one_address_the_one_left_still_refuses_the_work(string first, string second)
    {
        using var database = new TestDatabase();
        string held;
        await using (var before = database.Open())
        {
            before.Suppressions.AddRange(
                new Suppression { PublicId = "sup_01K52JR0000000000000000001", Channel = "email", Value = MarkedAddress, Reason = "said stop", CreatedAt = Noon },
                new Suppression { PublicId = "sup_01K52JR0000000000000000002", Channel = "email", Value = CleanAddress, Reason = "said stop by phone", CreatedAt = Noon });
            held = PersonStoredBefore(before);
            await before.SaveChangesAsync(Ct);
        }

        StoredBefore.Start(database);

        await using var db = database.Open();
        var campaign = await OptOutRegisterTests.CampaignAsync(db, "Spring");
        Assert.True(await LiftedAsync(database, first));
        Assert.Equal((AttemptErrors.Suppressed, CleanAddress), await ClaimedAboutAsync(database, campaign.Id, held));

        Assert.True(await LiftedAsync(database, second));
        Assert.Equal((null, CleanAddress), await ClaimedAboutAsync(database, campaign.Id, held));
        Assert.Empty(await db.Suppressions.AsNoTracking().ToListAsync(Ct));
    }

    /// <summary>What became of one act that reaches the person, claimed now, and the address it was about: the refusal's code, or null where it went.</summary>
    private static async Task<(string? Refused, string Address)> ClaimedAboutAsync(TestDatabase database, int campaignId, string contactId)
    {
        await using var db = database.Open();
        using var harness = OptOutHarness(db, ["list_membership.add"]);
        var campaign = await db.Campaigns.SingleAsync(candidate => candidate.Id == campaignId, Ct);
        var contact = await db.Contacts.Include(person => person.Channels).SingleAsync(person => person.PublicId == contactId, Ct);
        var item = Adding(db, campaign, contact);
        await db.SaveChangesAsync(Ct);

        var claimed = await harness.Claimer.ClaimAsync(db, 4, Ct);

        await using var fresh = database.Open();
        return (claimed.Count > 0 ? null : await RefusalAsync(fresh, item), contact.Channels.Single(channel => channel.Channel == "email").Value);
    }

    /// <summary>A person as a version before stored them, the address with its mark; the contact's id.</summary>
    private static string PersonStoredBefore(JasonDbContext db, bool archived = false)
    {
        var contact = new Contact { PublicId = PublicId.New("cnt"), FirstName = "Marta", CreatedAt = Noon, UpdatedAt = Noon, ArchivedAt = archived ? Noon : null };
        contact.Channels.Add(new ContactChannel { Channel = "email", Value = MarkedAddress, IsPrimary = true });
        db.Contacts.Add(contact);
        return contact.PublicId;
    }

    private static async Task<string> MadeAsync(JasonDbContext db, string address) =>
        (await PeopleService(db).CreateAsync(new ContactCreateRequest("Marta", null, null, null, null, [Email(address)], null, null, null), Ct)).Id;

    private static async Task<string> ImportedAsync(JasonDbContext db, Campaign campaign, string? matchBy, bool made)
    {
        var clock = new FixedClock(new DateTimeOffset(Noon));
        var row = new AddContactsItem(null, "Marta", null, null, null, null, [Email(MarkedAddress)], null);
        var result = await new MembershipService(db, new JournalWriter(clock), clock, TestCanceller.New(clock))
            .AddAsync(new AddContactsRequest(campaign.PublicId, matchBy, [row], null, null), Ct);
        var item = Assert.Single(result.Items);
        Assert.Equal((AddContactsItemStatus.Added, made), (item.Status, item.ContactCreated));
        return item.ContactId!;
    }

    private static async Task<string> ArchivedAndImportedAsync(JasonDbContext db, Campaign campaign, string contactId)
    {
        await PeopleService(db).ArchiveAsync(new ContactArchiveRequest(contactId, null, "gone"), Ct);
        return await ImportedAsync(db, campaign, "email", made: true);
    }

    private static async Task<string> AnsweredAsync(JasonDbContext db, string contactId) =>
        (await PeopleService(db).GetAsync(new ContactGetRequest(contactId), Ct)).Channels.Single(channel => channel.Channel == "email").Value;

    /// <summary>The caller states the whole list of channels again, the address among them, as an update takes it.</summary>
    private static async Task<string> GivenAPhoneAsync(JasonDbContext db, string contactId, string address)
    {
        var updated = await PeopleService(db).UpdateAsync(
            new ContactUpdateRequest(
                contactId,
                Optional<string?>.Absent,
                Optional<string?>.Absent,
                Optional<string?>.Absent,
                Optional<string?>.Absent,
                Optional<string?>.Absent,
                Optional<IReadOnlyList<ChannelInput>?>.Of([Email(address), new ChannelInput("phone", "+15555550100", null, null, null)]),
                Optional<System.Text.Json.Nodes.JsonObject?>.Absent,
                null,
                null),
            Ct);
        Assert.Equal(2, updated.Channels.Count);
        return contactId;
    }

    private static async Task<bool> LiftedAsync(TestDatabase database, string address)
    {
        await using var db = database.Open();
        var clock = new FixedClock(new DateTimeOffset(Noon));
        return (await new SuppressionService(db, new JournalWriter(clock), clock).RemoveAsync(new SuppressionRemoveRequest("email", address, null, "asked again"), Ct)).Removed;
    }

    private static ChannelInput Email(string address) => new("email", address, null, true, null);

    private static ContactService PeopleService(JasonDbContext db)
    {
        var clock = new FixedClock(new DateTimeOffset(Noon));
        return new ContactService(db, new JournalWriter(clock), clock, TestCanceller.New(clock));
    }
}
