using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Runtime.Contacts;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Contacts;

public class SuppressionServiceTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 14, 12, 0, 0, TimeSpan.Zero);

    private static SuppressionService NewService(JasonDbContext db, TimeProvider clock) => new(db, new JournalWriter(clock), clock);

    [Fact]
    [Critical(Family.S1, "the register stores keys")]
    public async Task An_entry_is_stored_under_the_normalized_value_of_its_channel()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));

        var added = await service.AddAsync(new SuppressionAddRequest("Email", " Foo@Bar.com ", null, "unsubscribed"), TestContext.Current.CancellationToken);

        Assert.StartsWith("sup_", added.Id, StringComparison.Ordinal);
        Assert.Equal("email", added.Channel);
        Assert.Equal("foo@bar.com", added.Value);
        Assert.Equal("unsubscribed", added.Reason);
        Assert.Equal(Noon, added.CreatedAt);

        var entry = Assert.Single(await db.Journal.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(JournalKinds.SuppressionAdded, entry.Kind);
        Assert.Null(entry.CampaignId);
        Assert.Equal("email", entry.Key);
        Assert.Equal("foo@bar.com", (string?)entry.New!.AsObject()["value"]);
    }

    [Fact]
    public async Task Adding_the_same_pair_again_answers_with_the_entry_that_is_already_there()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        var first = await service.AddAsync(new SuppressionAddRequest("email", "foo@bar.com", null, "unsubscribed"), TestContext.Current.CancellationToken);

        var again = await service.AddAsync(new SuppressionAddRequest("email", "FOO@BAR.com", null, "asked twice"), TestContext.Current.CancellationToken);

        Assert.Equal(first.Id, again.Id);
        Assert.Equal("unsubscribed", again.Reason);
        Assert.Single(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Single(await db.Journal.ToListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A LinkedIn profile link names a person by its slug, so a stop written under one spelling and asked about under
    /// another is the same stop — its case, a doubled slash, a query, another of LinkedIn's hosts, no scheme or an escape
    /// make no second one — and the value a contact's channel is stored under, by the same rule, is refused whichever
    /// spelling it was written in.
    /// </summary>
    [Fact]
    [Critical(Family.F1, "one stop per LinkedIn person")]
    public async Task A_linkedin_stop_is_one_stop_under_any_spelling_of_the_profile()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        string[] spellings =
        [
            "https://www.linkedin.com/in/Marta-Example",
            "https://WWW.linkedin.com/in/MARTA-example//",
            "https://www.linkedin.com/in/marta-example?trk=public_profile",
            "uk.linkedin.com/in/marta%2Dexample/",
        ];

        var first = await service.AddAsync(new SuppressionAddRequest("linkedin", spellings[0], null, "said stop"), TestContext.Current.CancellationToken);
        foreach (var spelling in spellings.Skip(1))
        {
            var again = await service.AddAsync(new SuppressionAddRequest("linkedin", spelling, null, "asked twice"), TestContext.Current.CancellationToken);
            Assert.True(again.Id == first.Id, $"'{spelling}' was recorded as a stop of its own, '{again.Value}'.");
        }

        Assert.Equal("https://www.linkedin.com/in/marta-example", first.Value);
        Assert.Single(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));

        foreach (var spelling in spellings)
        {
            var stored = ChannelRules.KeyOf("linkedin", spelling);
            Assert.True(await service.IsSuppressedAsync(db, "linkedin", stored!, TestContext.Current.CancellationToken), $"'{stored}', stored for '{spelling}', is not refused.");
        }
    }

    /// <summary>A stop is lifted by any spelling of the profile it was recorded under.</summary>
    [Fact]
    [Critical(Family.F2, "the lift finds the key")]
    public async Task A_linkedin_stop_is_lifted_by_another_spelling_of_its_profile()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        await service.AddAsync(new SuppressionAddRequest("linkedin", "https://www.linkedin.com/in/marta-example", null, "said stop"), TestContext.Current.CancellationToken);

        var removed = await service.RemoveAsync(
            new SuppressionRemoveRequest("linkedin", "https://uk.linkedin.com/in/Marta-Example/?trk=feed", null, "asked to be in touch again"),
            TestContext.Current.CancellationToken);

        Assert.Equal(new SuppressionRemovedDto("linkedin", "https://www.linkedin.com/in/marta-example", true), removed);
        Assert.Empty(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// An entry written before the rule, under a text the rule now refuses — the start that re-keyed the register left it
    /// as it stood — is found by that exact text: listed by it, and lifted by it, so no stop is beyond the API's reach.
    /// The text is looked up as it stands before the rule is asked, so it is found whatever the rule refuses it for: not
    /// a profile link, or longer than a value may be given.
    /// </summary>
    [Theory]
    [Critical(Family.F2, "a pre-key entry is lifted by its own text")]
    [InlineData(ChannelRefusal.Invalid)]
    [InlineData(ChannelRefusal.TooLong)]
    public async Task An_entry_under_a_text_the_rule_now_refuses_is_listed_and_lifted_by_that_text(ChannelRefusal refusedFor)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        var left = "https://www.linkedin.com/pub/marta-example/" + (refusedFor == ChannelRefusal.TooLong ? new string('x', ChannelRules.MaxValueLength) : "1/2/3");
        Assert.Null(ChannelRules.NormalizeValue("linkedin", left, out var refusal));
        Assert.True(refusal == refusedFor, $"the text is refused as {refusal}.");
        db.Suppressions.Add(new Suppression { PublicId = "sup_left", Channel = "linkedin", Value = left, Reason = "said stop", CreatedAt = Noon.UtcDateTime });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var listed = await service.ListAsync(new SuppressionListRequest("linkedin", " " + left + " ", null, null), TestContext.Current.CancellationToken);
        Assert.Equal("sup_left", Assert.Single(listed.Items).Id);

        var removed = await service.RemoveAsync(new SuppressionRemoveRequest("linkedin", left, null, "the stop was recorded twice"), TestContext.Current.CancellationToken);
        Assert.Equal(new SuppressionRemovedDto("linkedin", left, true), removed);
        Assert.Empty(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Single(await db.Journal.Where(line => line.Kind == JournalKinds.SuppressionRemoved).ToListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>A text the rule refuses that no entry holds is what it always was: a value of the wrong form.</summary>
    [Fact]
    public async Task A_text_the_rule_refuses_that_no_entry_holds_is_still_invalid()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));

        var removing = await Assert.ThrowsAsync<ValidationException>(() =>
            service.RemoveAsync(new SuppressionRemoveRequest("linkedin", "https://www.linkedin.com/pub/marta-example/1/2/3", null, "lift it"), TestContext.Current.CancellationToken));
        var listing = await Assert.ThrowsAsync<ValidationException>(() =>
            service.ListAsync(new SuppressionListRequest("linkedin", "https://www.linkedin.com/pub/marta-example/1/2/3", null, null), TestContext.Current.CancellationToken));

        Assert.Equal(("value", "invalid"), (Assert.Single(removing.Details!).Field, Assert.Single(removing.Details!).Code));
        Assert.Equal(("value", "invalid"), (Assert.Single(listing.Details!).Field, Assert.Single(listing.Details!).Code));
    }

    /// <summary>
    /// An entry on a channel no contact has stops nothing, and an entry that stops nothing must not be taken: somebody who
    /// put a company's domain on the register, or mistyped the channel, would believe a person is out of reach.
    /// </summary>
    [Theory]
    [Critical(Family.S1, "the register takes no entry that stops nothing")]
    [InlineData("domain", "example.com", "domain")]
    [InlineData("emails", "ada@example.com", "emails")]
    [InlineData(" E_Mail ", "ada@example.com", "e_mail")]
    public async Task An_add_on_a_channel_jason_does_not_know_is_refused_and_leaves_nothing(string channel, string value, string named)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        await StoreAsync(db, "email", "ada@example.com");
        var service = NewService(db, new FixedClock(Noon));

        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            service.AddAsync(new SuppressionAddRequest(channel, value, null, "asked to be left alone"), TestContext.Current.CancellationToken));

        var detail = Assert.Single(refused.Details!);
        Assert.Equal(("channel", "unknown"), (detail.Field, detail.Code));
        Assert.Equal(
            $"Jason knows no channel '{named}': channel is email, phone, whatsapp or linkedin, or one that a contact here already has. An entry stops one value of one channel, never a whole domain. Where the channel is a contact's own, the contact comes first.",
            detail.Message);
        await using var fresh = database.Open();
        Assert.Empty(await fresh.Suppressions.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await fresh.Journal.ToListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The four channels with a rule are taken with no contact stored: a stop may come before the person does.</summary>
    [Theory]
    [InlineData("Email", "ada@example.com")]
    [InlineData("phone", "+15555550100")]
    [InlineData("WhatsApp", "+15555550100")]
    [InlineData("linkedin", "https://www.linkedin.com/in/ada-example")]
    public async Task An_add_on_a_known_channel_needs_no_contact(string channel, string value)
    {
        using var database = new TestDatabase();
        using var db = database.Open();

        var added = await NewService(db, new FixedClock(Noon)).AddAsync(new SuppressionAddRequest(channel, value, null, null), TestContext.Current.CancellationToken);

        Assert.Equal(channel.ToLowerInvariant(), added.Channel);
    }

    /// <summary>
    /// A channel of the person's own is taken once a contact here has it, whatever value is given and however the name is
    /// typed, an archived contact's too: they are stored, and a restore puts them back in reach.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_add_on_a_channel_a_stored_contact_has_is_taken(bool archived)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        await StoreAsync(db, "telegram", "@ada", archived);

        var added = await NewService(db, new FixedClock(Noon)).AddAsync(new SuppressionAddRequest(" Telegram", "@grace", null, null), TestContext.Current.CancellationToken);

        Assert.Equal(("telegram", "@grace"), (added.Channel, added.Value));
    }

    /// <summary>
    /// An entry made before the refusal is still there to be found: an add of its very pair answers it, as any repeated add
    /// does, and it is listed and lifted by its channel. It opens the channel to no other value.
    /// </summary>
    [Fact]
    public async Task An_entry_already_on_an_unknown_channel_is_answered_listed_and_lifted()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        db.Suppressions.Add(new Suppression { PublicId = "sup_left", Channel = "domain", Value = "example.com", Reason = "the whole company", CreatedAt = Noon.UtcDateTime });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var again = await service.AddAsync(new SuppressionAddRequest("Domain", " example.com ", null, "asked twice"), TestContext.Current.CancellationToken);
        Assert.Equal(("sup_left", "the whole company"), (again.Id, again.Reason));
        Assert.Empty(await db.Journal.ToListAsync(TestContext.Current.CancellationToken));

        var other = await Assert.ThrowsAsync<ValidationException>(() =>
            service.AddAsync(new SuppressionAddRequest("domain", "example.org", null, null), TestContext.Current.CancellationToken));
        Assert.Equal(("channel", "unknown"), (Assert.Single(other.Details!).Field, Assert.Single(other.Details!).Code));

        var listed = await service.ListAsync(new SuppressionListRequest("domain", "example.com", null, null), TestContext.Current.CancellationToken);
        Assert.Equal("sup_left", Assert.Single(listed.Items).Id);
        var removed = await service.RemoveAsync(new SuppressionRemoveRequest("domain", "example.com", null, "it stopped nothing"), TestContext.Current.CancellationToken);
        Assert.Equal(new SuppressionRemovedDto("domain", "example.com", true), removed);
    }

    /// <summary>One answer names every problem the add has, the unknown channel beside the missing value.</summary>
    [Fact]
    public async Task An_unknown_channel_and_a_missing_value_are_named_at_once()
    {
        using var database = new TestDatabase();
        using var db = database.Open();

        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            NewService(db, new FixedClock(Noon)).AddAsync(new SuppressionAddRequest("domain", " ", null, null), TestContext.Current.CancellationToken));

        Assert.Equal(["channel unknown", "value required"], refused.Details!.Select(detail => $"{detail.Field} {detail.Code}").Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The runtime's own entries, an opt-out's and a bounce's, are staged with the act that made them and never pass the
    /// refusal of a person's add: a stop the runtime owes is written whatever its channel is called.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "the runtime's own stop is never refused for its channel")]
    public async Task The_runtime_s_own_entry_is_taken_on_a_channel_no_contact_has()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var clock = new FixedClock(Noon);

        var staged = await SuppressionService.StageAsync(db, new JournalWriter(clock), Noon.UtcDateTime, Actors.OptOut, [("signal", "@ada")], "Said stop.", TestContext.Current.CancellationToken);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, staged);
        Assert.Equal("signal", Assert.Single(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken)).Channel);
    }

    /// <summary>
    /// The register is asked about a contact's value as it is stored, and a value that is not its own key is stopped by the
    /// entry for the address it names, as well as by one left under the very text it holds: a start keys what an earlier
    /// version stored, and a stop does not rest on that alone.
    /// </summary>
    [Theory]
    [InlineData("b@example.com", true)]
    [InlineData("b" + StoredBefore.Mark + "@example.com", true)]
    [InlineData("c@example.com", false)]
    [Critical(Family.S1, "a stored address with an invisible mark is still stopped")]
    public async Task An_address_stored_with_a_mark_nobody_sees_is_stopped_by_the_entry_for_the_address(string entry, bool stopped)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        db.Suppressions.Add(new Suppression { PublicId = "sup_01K52JR0000000000000000001", Channel = "email", Value = entry, CreatedAt = Noon.UtcDateTime });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(stopped, await NewService(db, new FixedClock(Noon)).IsSuppressedAsync(db, "email", "b" + StoredBefore.Mark + "@example.com", TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// An entry stored with a mark before an update is listed and lifted by the address however it is given, with the mark
    /// or without it and in any case, since a start gave it the address's key; adding the address again answers with it.
    /// </summary>
    [Theory]
    [InlineData("b" + StoredBefore.Mark + "@example.com")]
    [InlineData(" B" + StoredBefore.Mark + "@Example.com")]
    [InlineData("b@example.com")]
    public async Task An_entry_stored_with_a_mark_is_found_and_lifted_by_the_address_however_it_is_given(string given)
    {
        using var database = new TestDatabase();
        await using (var before = database.Open())
        {
            before.Suppressions.Add(new Suppression { PublicId = "sup_01K52JR0000000000000000001", Channel = "email", Value = "b" + StoredBefore.Mark + "@example.com", CreatedAt = Noon.UtcDateTime });
            await before.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        StoredBefore.Start(database);
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));

        var added = await service.AddAsync(new SuppressionAddRequest("email", given, null, "said stop"), TestContext.Current.CancellationToken);
        var listed = await service.ListAsync(new SuppressionListRequest("email", given, null, null), TestContext.Current.CancellationToken);
        var removed = await service.RemoveAsync(new SuppressionRemoveRequest("email", given, null, "asked again"), TestContext.Current.CancellationToken);

        Assert.Equal(("sup_01K52JR0000000000000000001", "b@example.com"), (added.Id, added.Value));
        Assert.Equal("sup_01K52JR0000000000000000001", Assert.Single(listed.Items).Id);
        Assert.Equal(new SuppressionRemovedDto("email", "b@example.com", true), removed);
        Assert.Empty(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A text the rule refuses now, because nothing of an address is left once its marks are gone, stands as it stood: the
    /// contact that holds it is stopped by the entry under the same text, and that entry is listed and lifted by the text.
    /// </summary>
    [Fact]
    public async Task An_entry_whose_text_the_rule_refuses_still_stops_lists_and_is_lifted_by_that_text()
    {
        const string refused = StoredBefore.Mark + "@example.com";
        using var database = new TestDatabase();
        await using (var before = database.Open())
        {
            before.Suppressions.Add(new Suppression { PublicId = "sup_01K52JR0000000000000000001", Channel = "email", Value = refused, CreatedAt = Noon.UtcDateTime });
            await StoreAsync(before, "email", refused);
        }

        StoredBefore.Start(database);
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));

        Assert.True(await service.IsSuppressedAsync(db, "email", (await db.ContactChannels.SingleAsync(TestContext.Current.CancellationToken)).Value, TestContext.Current.CancellationToken));
        Assert.Single((await service.ListAsync(new SuppressionListRequest("email", refused, null, null), TestContext.Current.CancellationToken)).Items);
        Assert.Equal(
            new SuppressionRemovedDto("email", refused, true),
            await service.RemoveAsync(new SuppressionRemoveRequest("email", refused, null, "no address at all"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// An address stored before that the rule refuses now stands as it stood, and is still handed to a provider: so a person
    /// can ask the register about exactly that text and put it there by hand, for an archived contact too, and the claim's
    /// question answers yes from then on. Added again it is the entry already there, and it is lifted by the text.
    /// </summary>
    [Theory]
    [InlineData(StoredBefore.Mark + "@example.com", false)]
    [InlineData("b." + StoredBefore.Mark + ".c@example.com", false)]
    [InlineData("e" + StoredBefore.Mark + "\u0301@example.com", false)]
    [InlineData("j\u030C@example.com", false)]
    [InlineData(StoredBefore.Mark + "@example.com", true)]
    [Critical(Family.S1, "a stored address the rule refuses can be stopped by hand")]
    public async Task An_address_a_contact_holds_that_the_rule_refuses_is_put_on_the_register_by_that_text(string held, bool archived)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        await StoreAsync(db, "email", held, archived);
        Assert.Null(ChannelRules.NormalizeValue("email", held, out _));
        var service = NewService(db, new FixedClock(Noon));

        Assert.Empty((await service.ListAsync(new SuppressionListRequest("email", held, null, null), TestContext.Current.CancellationToken)).Items);
        var added = await service.AddAsync(new SuppressionAddRequest("Email", $" {held} ", null, "said stop"), TestContext.Current.CancellationToken);
        var again = await service.AddAsync(new SuppressionAddRequest("email", held, null, "said stop again"), TestContext.Current.CancellationToken);

        Assert.True(string.Equals(held, added.Value, StringComparison.Ordinal), "The entry does not stand under the text the contact holds.");
        Assert.Equal(added.Id, again.Id);
        Assert.True(await service.IsSuppressedAsync(db, "email", held, TestContext.Current.CancellationToken));
        Assert.Equal(added.Id, Assert.Single((await service.ListAsync(new SuppressionListRequest("email", held, null, null), TestContext.Current.CancellationToken)).Items).Id);
        Assert.Single(await db.Journal.Where(line => line.Kind == JournalKinds.SuppressionAdded).ToListAsync(TestContext.Current.CancellationToken));
        Assert.True((await service.RemoveAsync(new SuppressionRemoveRequest("email", held, null, "asked again"), TestContext.Current.CancellationToken)).Removed);
    }

    /// <summary>
    /// Anywhere else such a text is refused as it always was: where no contact holds it, where one holds another text that
    /// reads the same, and where one holds it on another channel. An entry there would stop nobody and look like one that
    /// does. A contact that holds an address the rule takes changes nothing about how that address is kept.
    /// </summary>
    [Theory]
    [InlineData("email", "b@example.com", StoredBefore.Mark + "@example.com")]
    [InlineData("email", StoredBefore.Mark + "@example.com", StoredBefore.Mark + StoredBefore.Mark + "@example.com")]
    [InlineData("telegram", StoredBefore.Mark + "@example.com", StoredBefore.Mark + "@example.com")]
    public async Task A_text_the_rule_refuses_that_no_contact_holds_on_that_channel_is_still_invalid(string channel, string held, string given)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        await StoreAsync(db, channel, held);
        var service = NewService(db, new FixedClock(Noon));

        var adding = await Assert.ThrowsAsync<ValidationException>(() =>
            service.AddAsync(new SuppressionAddRequest("email", given, null, null), TestContext.Current.CancellationToken));
        var listing = await Assert.ThrowsAsync<ValidationException>(() =>
            service.ListAsync(new SuppressionListRequest("email", given, null, null), TestContext.Current.CancellationToken));

        Assert.Equal(("value", "invalid"), (Assert.Single(adding.Details!).Field, Assert.Single(adding.Details!).Code));
        Assert.Equal(("value", "invalid"), (Assert.Single(listing.Details!).Field, Assert.Single(listing.Details!).Code));
        Assert.Empty(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Entries that read the same on the list, all but one left with their marks by the start that found the key held. The
    /// one holding the key is lifted alone: the earliest of the others takes the key in the same save, with its own
    /// identifier, reason and moment, so nobody the list still names is written to. An entry of another address is not
    /// touched, and on another channel, whose entries no start keys, nothing takes a key.
    /// </summary>
    [Fact]
    [Critical(Family.F2, "the entry left beside the one lifted takes the key")]
    public async Task Lifting_the_entry_that_holds_an_address_s_key_leaves_the_next_one_holding_it()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        const string marked = "b" + StoredBefore.Mark + "@example.com";
        db.Suppressions.AddRange(
            new Suppression { PublicId = "sup_01K52JR0000000000000000001", Channel = "email", Value = "b@example.com", Reason = "the key", CreatedAt = Noon.UtcDateTime },
            new Suppression { PublicId = "sup_01K52JR0000000000000000002", Channel = "email", Value = marked + StoredBefore.Mark, Reason = "later", CreatedAt = Noon.UtcDateTime.AddDays(-1) },
            new Suppression { PublicId = "sup_01K52JR0000000000000000003", Channel = "email", Value = marked, Reason = "earliest", CreatedAt = Noon.UtcDateTime.AddDays(-2) },
            new Suppression { PublicId = "sup_01K52JR0000000000000000004", Channel = "email", Value = "c" + StoredBefore.Mark + "@example.com", CreatedAt = Noon.UtcDateTime.AddDays(-3) },
            new Suppression { PublicId = "sup_01K52JR0000000000000000005", Channel = "linkedin", Value = "https://www.linkedin.com/in/marta-example", CreatedAt = Noon.UtcDateTime },
            new Suppression { PublicId = "sup_01K52JR0000000000000000006", Channel = "linkedin", Value = "https://www.linkedin.com/in/marta-example?trk=feed", CreatedAt = Noon.UtcDateTime });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var service = NewService(db, new FixedClock(Noon));

        await service.RemoveAsync(new SuppressionRemoveRequest("email", "b@example.com", null, "asked again"), TestContext.Current.CancellationToken);
        await service.RemoveAsync(new SuppressionRemoveRequest("linkedin", "https://www.linkedin.com/in/marta-example", null, "asked again"), TestContext.Current.CancellationToken);

        // As text, never as tuples: those are compared in the machine's language, which passes over a character nobody sees.
        var left = await db.Suppressions.AsNoTracking().OrderBy(entry => entry.PublicId).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(
            [
                $"sup_01K52JR0000000000000000002|{marked}{StoredBefore.Mark}|later",
                "sup_01K52JR0000000000000000003|b@example.com|earliest",
                $"sup_01K52JR0000000000000000004|c{StoredBefore.Mark}@example.com|",
                "sup_01K52JR0000000000000000006|https://www.linkedin.com/in/marta-example?trk=feed|",
            ],
            left.Select(entry => $"{entry.PublicId}|{entry.Value}|{entry.Reason}"));
        var lines = await db.Journal.Where(entry => entry.Kind == JournalKinds.SuppressionRemoved).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["b@example.com", "https://www.linkedin.com/in/marta-example"], lines.Select(line => (string?)line.New!["value"]));
    }

    /// <summary>
    /// A stop the runtime writes for a contact stored with such a mark is written for the address, so it holds for the same
    /// person stored again without it; two of the contact's own spellings are one entry.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "the runtime's own stop is written under the key")]
    public async Task The_runtime_s_own_entry_for_an_address_stored_with_a_mark_is_the_address()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var clock = new FixedClock(Noon);

        var staged = await SuppressionService.StageAsync(
            db,
            new JournalWriter(clock),
            Noon.UtcDateTime,
            Actors.OptOut,
            [("email", "b" + StoredBefore.Mark + "@example.com"), ("email", "b@example.com")],
            "Said stop.",
            TestContext.Current.CancellationToken);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, staged);
        Assert.Equal("b@example.com", Assert.Single(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken)).Value);
    }

    private static async Task StoreAsync(JasonDbContext db, string channel, string value, bool archived = false)
    {
        var contact = new Contact { PublicId = "cnt_01K52JR0000000000000000001", CreatedAt = Noon.UtcDateTime, UpdatedAt = Noon.UtcDateTime, ArchivedAt = archived ? Noon.UtcDateTime : null };
        contact.Channels.Add(new ContactChannel { Channel = channel, Value = value, IsPrimary = true });
        db.Contacts.Add(contact);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_channel_and_a_value_are_both_required_and_both_are_checked_at_once()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));

        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            service.AddAsync(new SuppressionAddRequest(null, null, null, null), TestContext.Current.CancellationToken));

        Assert.Equal(["channel", "value"], ex.Details!.Select(detail => detail.Field).Order(StringComparer.Ordinal));
    }

    [Fact]
    [Critical(Family.S1, "a lift needs a reason")]
    public async Task Lifting_a_suppression_without_a_reason_is_refused()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        await service.AddAsync(new SuppressionAddRequest("email", "foo@bar.com", null, "unsubscribed"), TestContext.Current.CancellationToken);

        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            service.RemoveAsync(new SuppressionRemoveRequest("email", "foo@bar.com", null, "  "), TestContext.Current.CancellationToken));

        var detail = Assert.Single(ex.Details!);
        Assert.Equal("reason", detail.Field);
        Assert.Equal("required", detail.Code);
        Assert.Single(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Lifting_a_suppression_removes_the_row_and_says_so_in_the_chronicle()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        await service.AddAsync(new SuppressionAddRequest("email", "foo@bar.com", null, "unsubscribed"), TestContext.Current.CancellationToken);

        var removed = await service.RemoveAsync(new SuppressionRemoveRequest("Email", " FOO@bar.com ", null, "they asked to be reinstated"), TestContext.Current.CancellationToken);

        Assert.Equal(new SuppressionRemovedDto("email", "foo@bar.com", true), removed);
        Assert.Empty(await db.Suppressions.ToListAsync(TestContext.Current.CancellationToken));

        var entry = Assert.Single(await db.Journal.Where(e => e.Kind == JournalKinds.SuppressionRemoved).ToListAsync(TestContext.Current.CancellationToken));
        Assert.Null(entry.CampaignId);
        Assert.Equal("email", entry.Key);
        Assert.Equal("they asked to be reinstated", entry.Reason);
        Assert.Equal("foo@bar.com", (string?)entry.New!.AsObject()["value"]);
    }

    [Fact]
    public async Task Lifting_a_suppression_that_is_not_there_is_a_quiet_no()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));

        var removed = await service.RemoveAsync(new SuppressionRemoveRequest("email", "foo@bar.com", null, "housekeeping"), TestContext.Current.CancellationToken);

        Assert.Equal(new SuppressionRemovedDto("email", "foo@bar.com", false), removed);
        Assert.Empty(await db.Journal.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_listing_filters_by_channel_and_by_the_normalized_value()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        await service.AddAsync(new SuppressionAddRequest("email", "foo@bar.com", null, "unsubscribed"), TestContext.Current.CancellationToken);
        await service.AddAsync(new SuppressionAddRequest("email", "other@bar.com", null, "bounced"), TestContext.Current.CancellationToken);
        await service.AddAsync(new SuppressionAddRequest("linkedin", "https://www.linkedin.com/in/ada-example", null, "asked to stop"), TestContext.Current.CancellationToken);

        var all = await service.ListAsync(new SuppressionListRequest(null, null, null, null), TestContext.Current.CancellationToken);
        Assert.Equal(3, all.Items.Count);

        var byChannel = await service.ListAsync(new SuppressionListRequest("Email", null, null, null), TestContext.Current.CancellationToken);
        Assert.Equal(2, byChannel.Items.Count);

        var byValue = await service.ListAsync(new SuppressionListRequest("email", "FOO@BAR.com", null, null), TestContext.Current.CancellationToken);
        Assert.Equal("foo@bar.com", Assert.Single(byValue.Items).Value);
    }

    [Fact]
    public async Task A_value_filter_without_a_channel_is_a_usage_error()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));

        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            service.ListAsync(new SuppressionListRequest(null, "foo@bar.com", null, null), TestContext.Current.CancellationToken));

        Assert.Equal("value", Assert.Single(ex.Details!).Field);
    }

    [Fact]
    public async Task A_listing_walks_its_pages_in_creation_order()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var service = NewService(db, new FixedClock(Noon));
        var created = new List<string>();
        for (var index = 0; index < 5; index++)
        {
            created.Add((await service.AddAsync(new SuppressionAddRequest("email", $"a{index}@bar.com", null, "bounced"), TestContext.Current.CancellationToken)).Id);
        }

        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var page = await service.ListAsync(new SuppressionListRequest(null, null, 2, cursor), TestContext.Current.CancellationToken);
            seen.AddRange(page.Items.Select(item => item.Id));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(created.Order(StringComparer.Ordinal), seen);
    }
}
