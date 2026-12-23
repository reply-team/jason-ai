using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Ids;
using Jason.Runtime.Execution;
using Jason.Runtime.Hosting;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Execution;
using Jason.Runtime.Tests.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Contacts;

/// <summary>
/// An installation of a version that stored an email address with the characters nobody sees it was pasted with, started by
/// this one: a real runtime on such data, asked through its API. The addresses are keyed before it answers anything, so no
/// read shows one with a mark and no write meets one; and what happens to those people from then on is counted.
/// </summary>
public class MarkedEmailsAfterAnUpdateTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    private const string Marked = "ada" + StoredBefore.Mark + "@example.test";

    private const string Clean = "ada@example.test";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The first request a client can make already finds the addresses keyed: the step runs before the runtime listens. The
    /// same list imported again finds the person it made, however the address is given; and a marked and a clean contact of
    /// one person are listed together, which is how a person finds the pair. The log says what was done by count and never
    /// by address, once: the next start of the same data has nothing to say.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "the addresses are keyed before the runtime answers anything")]
    public async Task The_first_answer_of_a_runtime_updated_on_marked_addresses_shows_none_and_its_log_counts_them()
    {
        string marked = string.Empty, clean = string.Empty, campaign = string.Empty;
        await using var api = await RuntimeApiFixture.StartAsync(Ct, paths => Before(paths, db =>
        {
            (campaign, marked, clean) = (Campaign(db).PublicId, Person(db, Marked).PublicId, Person(db, Clean).PublicId);
            Stopped(db, "grace" + StoredBefore.Mark + "@example.test");
        }));

        var first = await api.PostOkAsync<ContactDto>(Operations.ContactGet, new { contact_id = marked }, Ct);
        Assert.Equal(Clean, Assert.Single(first.Channels).Value);
        Assert.Equal("grace@example.test", Assert.Single((await api.PostOkAsync<Page<SuppressionDto>>(Operations.SuppressionList, new { }, Ct)).Items).Value);
        foreach (var given in new[] { Marked, Clean })
        {
            var listed = await api.PostOkAsync<Page<ContactDto>>(Operations.ContactList, new { channel = "email", value = given }, Ct);
            Assert.Equal(new[] { marked, clean }.Order(StringComparer.Ordinal), listed.Items.Select(contact => contact.Id).Order(StringComparer.Ordinal));
        }

        await api.PostOkAsync<ContactDto>(Operations.ContactArchive, new { contact_id = clean }, Ct);
        var again = await api.PostOkAsync<AddContactsResult>(
            Operations.CampaignAddContacts,
            new { campaign_id = campaign, match_by = "email", contacts = new object[] { new { channels = new[] { new { channel = "email", value = " Ada" + StoredBefore.Mark + "@Example.test" } } } } },
            Ct);
        Assert.Equal((AddContactsItemStatus.Added, marked, false), (again.Items[0].Status, again.Items[0].ContactId, again.Items[0].ContactCreated));

        await api.Runtime.StopAsync();
        await using (var next = await RuntimeHost.StartAsync(api.Paths, TestRuntimeOptions.Quiet, Ct))
        {
            await next.StopAsync();
        }

        var said = Assert.Single(Log(api.Paths), line => line["Entries"] is not null);
        Assert.Equal(
            (1, 1, 0, 0, 0, 1),
            ((int)said["Entries"]!, (int)said["Addresses"]!, (int)said["Primaries"]!, (int)said["LeftBeside"]!, (int)said["Refused"]!, (int)said["SharedKeys"]!));
        Assert.Equal(Assert.Single(Directory.GetFiles(api.Paths.BackupsDirectory)), (string?)said["Backup"]);
        Assert.DoesNotContain(Log(api.Paths), line => line.ToJsonString().Contains("example.test", StringComparison.Ordinal));
    }

    /// <summary>
    /// People stored before the update who ask to be left alone, or whose address bounces, after it: they are out of their
    /// campaign, and the one who asked is counted, listed and told why under opted out. The counts find a person by their
    /// address as it is stored, so the entry the runtime writes and the address it is written for have to be one text.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "an opt-out and a bounce after an update are counted")]
    public async Task An_opt_out_and_a_hard_bounce_after_an_update_are_counted_for_the_people_stored_before_it()
    {
        string campaign = string.Empty, asked = string.Empty, bounced = string.Empty;
        await using var api = await RuntimeApiFixture.StartAsync(
            Ct,
            paths => Before(paths, db =>
            {
                var spring = Campaign(db);
                var (ada, grace) = (Person(db, Marked, spring), Person(db, "grace" + StoredBefore.Mark + "@example.test", spring));
                Person(db, "eva" + StoredBefore.Mark + "@example.test", spring);
                (campaign, asked, bounced) = (spring.PublicId, ada.PublicId, grace.PublicId);
            }),
            new FixedClock(Noon));

        await api.PostOkAsync<JournalEntryDto>(
            Operations.ReplyRecord,
            new
            {
                campaign_id = campaign,
                plugin_id = "mailbox",
                thread_id = "thr-1",
                message_id = "msg-1",
                message_at = Noon.AddHours(-1),
                category = "unsubscribe",
                confidence = 1.0,
                reaction = "none",
                contact_id = asked,
                nature = "opt_out",
                actor = new { type = "human", id = "ann" },
            },
            Ct);
        await BouncedAsync(api.Paths, bounced);

        var summary = await api.PostOkAsync<CampaignSummaryResponse>(Operations.CampaignSummary, new { campaign_ids = new[] { campaign } }, Ct);
        Assert.Equal((3, 2), (summary.Campaigns[0].People, summary.Campaigns[0].Out));
        var period = new { campaign_ids = new[] { campaign }, since = Noon.AddDays(-1), until = Noon.AddDays(1) };
        var activity = await api.PostOkAsync<CampaignActivityResponse>(Operations.CampaignActivity, period, Ct);
        Assert.Equal(1, activity.Campaigns[0].OptedOut);

        var listed = await api.PostOkAsync<Page<MembershipItemDto>>(
            Operations.CampaignListContacts, new { period.campaign_ids, activity = "opted_out", period.since, period.until }, Ct);
        var row = Assert.Single(listed.Items);
        Assert.Equal((asked, Noon), (row.Contact.Id, row.Why?.At));
        Assert.Equal(
            ["ada@example.test", "grace@example.test"],
            (await api.PostOkAsync<Page<SuppressionDto>>(Operations.SuppressionList, new { }, Ct)).Items.Select(entry => entry.Value).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Where the addresses cannot be keyed nothing runs: the start is refused where whoever asked for it hears it, in words
    /// that say why and that nothing was changed. The log says the same by the kind of failure, and neither names an address.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "a start that cannot key the addresses runs nothing")]
    public async Task A_start_that_cannot_key_the_addresses_is_refused_in_its_own_words_and_names_none()
    {
        using var dir = new TempDataDir();
        Before(dir.Paths, db => Person(db, Marked));
        Execute(dir.Paths, "CREATE TRIGGER stop_here BEFORE UPDATE OF value ON contact_channels BEGIN SELECT RAISE(ABORT, 'stopped where the test stops it'); END;");
        using var refusals = new StringWriter();

        // Bounded, because a runtime that started after all would run until it was stopped.
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        bound.CancelAfter(TimeSpan.FromSeconds(30));
        var exit = await RuntimeHost.RunAsync(dir.Paths, TestRuntimeOptions.Quiet with { Refusals = refusals }, bound.Token);

        var said = refusals.ToString().Trim();
        Assert.True(exit == 1, $"The start answered {exit}: {said}");
        Assert.StartsWith("The runtime did not start:", said, StringComparison.Ordinal);
        Assert.Contains("stopped where the test stops it", said, StringComparison.Ordinal);
        Assert.Contains("Nothing was changed", said, StringComparison.Ordinal);
        Assert.False(File.Exists(dir.Paths.DescriptorFile), "A runtime that refused its start published an endpoint.");

        var lines = Log(dir.Paths);
        var refused = Assert.Single(lines, line => (string?)line["@l"] == "Error");
        Assert.Equal(nameof(SqliteException), (string?)refused["ExceptionType"]);
        Assert.DoesNotContain("example.test", said + string.Concat(lines.Select(line => line.ToJsonString())), StringComparison.Ordinal);
    }

    /// <summary>A database as a version before left it: made at this version's schema, with the rows given written past every rule.</summary>
    private static void Before(JasonPaths paths, Action<JasonDbContext> store)
    {
        Directory.CreateDirectory(paths.ConfigDirectory);
        File.WriteAllText(paths.UserSettingsFile, RuntimeApiFixture.DispatcherOff);
        new DatabaseMigrator(paths).Migrate();
        using var db = Open(paths);
        store(db);
        db.SaveChanges();
    }

    private static Campaign Campaign(JasonDbContext db)
    {
        var campaign = WorkItemFactory.NewCampaign("Spring", now: Noon.UtcDateTime.AddDays(-7));
        db.Campaigns.Add(campaign);
        return campaign;
    }

    private static Contact Person(JasonDbContext db, string address, Campaign? memberOf = null)
    {
        var added = Noon.UtcDateTime.AddDays(-7);
        var contact = new Contact { PublicId = PublicId.New("cnt"), CreatedAt = added, UpdatedAt = added };
        contact.Channels.Add(new ContactChannel { Channel = "email", Value = address, IsPrimary = true });
        db.Contacts.Add(contact);
        if (memberOf is not null)
        {
            db.SaveChanges();
            db.CampaignContacts.Add(new CampaignContact { CampaignId = memberOf.Id, Contact = contact, State = MembershipState.Enrolled, AddedAt = added, UpdatedAt = added });
        }

        return contact;
    }

    private static void Stopped(JasonDbContext db, string address) =>
        db.Suppressions.Add(new Suppression { PublicId = PublicId.New("sup"), Channel = "email", Value = address, Reason = "said stop", CreatedAt = Noon.UtcDateTime.AddDays(-1) });

    /// <summary>A send to the person comes back as a hard bounce, and the read that learns it ends as every such read does.</summary>
    private static async Task BouncedAsync(JasonPaths paths, string contactId)
    {
        await using var db = Open(paths);
        var campaign = await db.Campaigns.SingleAsync(Ct);
        var send = WorkItemFactory.NewProviderOp(campaign, "message.send", Noon.UtcDateTime);
        send.Contact = await db.Contacts.SingleAsync(contact => contact.PublicId == contactId, Ct);
        var read = WorkItemFactory.NewProviderOp(campaign, "message.status", Noon.UtcDateTime);
        db.WorkItems.AddRange(send, read);
        await db.SaveChangesAsync(Ct);
        Assert.True(await new SentFacts(new JournalWriter(new FixedClock(Noon))).SayBounceAsync(db, read, "reply", BounceFactsTests.Input(send), BounceFactsTests.Bounced("hard", "hard"), Ct));
        await db.SaveChangesAsync(Ct);
    }

    private static JasonDbContext Open(JasonPaths paths) => new(JasonDbContext.CreateOptions(paths.DatabaseFile));

    private static void Execute(JasonPaths paths, string sql)
    {
        using var connection = new SqliteConnection(JasonDbContext.ConnectionString(paths.DatabaseFile));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>Every line of the runtime's own log, which a stopped runtime has flushed and closed.</summary>
    private static List<JsonObject> Log(JasonPaths paths) =>
        [.. Directory.GetFiles(paths.LogsDirectory, "*", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).Select(line => JsonNode.Parse(line)!.AsObject())];
}
