using Jason.Contracts.Api;
using Jason.Runtime.Contacts;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Tests.Replies;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Dispatch;

/// <summary>
/// A stop made by the read of the reply that asked for it, at the claim: from then on a message to the address the reply
/// came from is refused, whoever here holds it and since when, until the entry is lifted by its id.
/// </summary>
public partial class ClaimerTests
{
    /// <summary>
    /// The address is held by a contact when the stop is made, or by nobody and by a contact made afterwards; the reply and
    /// the contact may each write it in a spelling of their own. Before the stop, and once its entry is lifted, the same
    /// message waits for a person's approval as any does, so it is the stop that refuses it.
    /// </summary>
    [Theory]
    [InlineData("a contact holds it", CleanAddress, CleanAddress)]
    [InlineData("a contact holds it", MarkedAddress, "Marta@Example.test")]
    // Critical: a stop made by a read holds at the claim, for a person who comes after it too.
    [InlineData("nobody holds it yet", CleanAddress, MarkedAddress, Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.S1)])]
    [InlineData("nobody holds it yet", "\"r&d;eu\"@example.test", "\"R&D;eu\"@example.test")]
    public async Task A_stop_made_by_a_read_refuses_every_message_to_the_address_the_reply_came_from(string when, string from, string held)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        var campaign = await OptOutRegisterTests.CampaignAsync(db, "Spring");
        var elsewhere = await OptOutRegisterTests.CampaignAsync(db, "Autumn");
        var read = await ConversationReads.SucceededAsync(db, elsewhere, ConversationReads.PageFrom("email", from));
        string? contact = null;
        if (when == "a contact holds it")
        {
            contact = await MadeAsync(db, held);
            Assert.Null(await RefusedOfAMessageAsync(database, campaign.Id, contact));
        }

        var entry = await StoppedByAsync(database, read.PublicId);
        contact ??= await MadeAsync(db, held);

        Assert.Equal(AttemptErrors.Suppressed, await RefusedOfAMessageAsync(database, campaign.Id, contact));
        Assert.Equal(AttemptErrors.Suppressed, await RefusedOfAMessageAsync(database, campaign.Id, await MadeAsync(db, held)));
        Assert.Null(await RefusedOfAMessageAsync(database, campaign.Id, await MadeAsync(db, "ada@example.test")));

        await LiftedByIdAsync(database, entry);
        Assert.Null(await RefusedOfAMessageAsync(database, campaign.Id, contact));
    }

    /// <summary>What a message to the contact by email, claimed now, was refused with, or null where it waits for a person's approval.</summary>
    private static async Task<string?> RefusedOfAMessageAsync(TestDatabase database, int campaignId, string contactId)
    {
        await using var db = database.Open();
        using var harness = OptOutHarness(db, ["message.send"]);
        var campaign = await db.Campaigns.SingleAsync(candidate => candidate.Id == campaignId, Ct);
        var contact = await db.Contacts.Include(person => person.Channels).SingleAsync(person => person.PublicId == contactId, Ct);
        var item = Sending(db, campaign, contact);
        await db.SaveChangesAsync(Ct);

        Assert.Empty(await harness.Claimer.ClaimAsync(db, 4, Ct));

        await using var fresh = database.Open();
        var row = await fresh.WorkItems.AsNoTracking().SingleAsync(sent => sent.Id == item.Id, Ct);
        return row.Status == WorkItemStatus.AwaitingApproval ? null : await RefusalAsync(fresh, item);
    }

    /// <summary>The reply's writer put on the register by its read; the entry's id.</summary>
    private static async Task<string> StoppedByAsync(TestDatabase database, string read)
    {
        await using var db = database.Open();
        return (await RegisterOf(db).AddAsync(new SuppressionAddRequest(null, null, null, "said stop", read), Ct)).Id;
    }

    private static async Task LiftedByIdAsync(TestDatabase database, string entry)
    {
        await using var db = database.Open();
        Assert.True((await RegisterOf(db).RemoveAsync(new SuppressionRemoveRequest(null, null, null, "asked again", entry), Ct)).Removed);
    }

    private static SuppressionService RegisterOf(Jason.Runtime.Persistence.JasonDbContext db)
    {
        var clock = new FixedClock(new DateTimeOffset(Noon));
        return new SuppressionService(db, new JournalWriter(clock), clock);
    }
}
