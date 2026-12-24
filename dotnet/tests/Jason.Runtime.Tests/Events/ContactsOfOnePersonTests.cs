using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Runtime.Approvals;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Events;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Replies;
using Jason.Runtime.Tests.Approvals;
using Jason.Runtime.Tests.Dispatch;
using Jason.Runtime.Tests.Persistence;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Replies;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;
using static Jason.Runtime.Tests.Events.EventStoreFixture;

namespace Jason.Runtime.Tests.Events;

/// <summary>
/// An identifier of the provider's that several contacts are pinned with, as when one person was imported twice. Where every
/// one of them would be written to at one email address they are one person, and both reads that name a reply's person, the
/// events store and the campaign's own inbound read, name the same one of them; otherwise it names nobody. The reply is then
/// that one contact's alone. Only a stop reaches the others, by the address on the register.
/// </summary>
public class ContactsOfOnePersonTests
{
    private const string Identifier = "c_1001";

    private const string Address = "marta@example.test";

    /// <summary>The same address as a version up to 0.53.0 could store it.</summary>
    private const string Marked = "marta" + StoredBefore.Mark + "@example.test";

    private const string Profile = "https://www.linkedin.com/in/marta-example";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>One contact pinned with the identifier: its email addresses in the order they were stored, the first its primary.</summary>
    private sealed record Holder(params string[] Emails)
    {
        public bool Archived { get; init; }

        public bool NoPrimary { get; init; }

        public string? LinkedIn { get; init; }

        /// <summary>The state of the campaign they are a member of, each of a campaign of its own; null for a member of none.</summary>
        public CampaignStatus? In { get; init; }

        /// <summary>Where their line in that campaign stands.</summary>
        public MembershipState State { get; init; } = MembershipState.Enrolled;

        /// <summary>When that campaign first wrote to them; null where it never did.</summary>
        public DateTime? Wrote { get; init; }

        /// <summary>Where their line stands in the campaign whose sequence the reply is in; null for one who was never in it.</summary>
        public MembershipState? InReached { get; init; }

        /// <summary>Whether a campaign that does not hold them wrote to them, long before the reply.</summary>
        public bool WroteElsewhere { get; init; }

        /// <summary>What the provider calls by the identifier: a person, unless said otherwise.</summary>
        public string Kind { get; init; } = "contact";
    }

    /// <summary>The contacts in the order they were made, and which of them the identifier names: null for nobody.</summary>
    private sealed record Case(int? Named, params Holder[] Holders)
    {
        public bool LastPinnedFirst { get; init; }
    }

    private static readonly Holder Live = new(Address);

    private static readonly Holder Archived = new(Address) { Archived = true };

    /// <summary>The same contact, a member of a campaign that is live.</summary>
    private static readonly Holder Member = new(Address) { In = CampaignStatus.Active };

    /// <summary>The same member, whose campaign wrote to them before the reply, and nobody else did.</summary>
    private static readonly Holder Written = Member with { Wrote = Noon.AddDays(-1) };

    /// <summary>The same contact, a member of the campaign whose sequence the reply is in, and of no other.</summary>
    private static readonly Holder Reached = new(Address) { InReached = MembershipState.Enrolled };

    private static readonly Dictionary<string, Case> Table = new(StringComparer.Ordinal)
    {
        ["one contact, with no email"] = new(0, new Holder()),
        ["one contact, archived"] = new(0, Archived),
        ["one contact, for which it names no person"] = new(null, new Holder(Address) { Kind = "account" }),
        ["two of one address"] = new(0, Live, Live),
        ["two of one address, the later one pinned first"] = new(0, Live, Live) { LastPinnedFirst = true },
        ["two of one address, the first stored with a character nobody sees"] = new(0, new Holder(Marked), Live) { LastPinnedFirst = true },
        ["two of one address, the second stored with a character nobody sees"] = new(0, Live, new Holder(Marked)),
        ["two of one address, the first archived"] = new(1, Archived, Live),
        ["two of one address, the second archived"] = new(0, Live, Archived) { LastPinnedFirst = true },
        ["two of one address, both archived"] = new(0, Archived, Archived) { LastPinnedFirst = true },
        ["three of one address, the first archived"] = new(1, Archived, Live, Live) { LastPinnedFirst = true },
        ["three, the last of another address"] = new(null, Live, Live, new Holder("ines@example.test")),
        ["two of two addresses"] = new(null, Live, new Holder("ines@example.test")),
        ["two of two addresses, one of them archived"] = new(null, Live, new Holder("ines@example.test") { Archived = true }),
        ["two, one with no email"] = new(null, Live, new Holder()),
        ["two of one LinkedIn profile, with no email"] = new(null, new Holder() { LinkedIn = Profile }, new Holder() { LinkedIn = Profile }),
        ["two of one text that is no address"] = new(null, new Holder("marta..e@example.test"), new Holder("marta..e@example.test")),
        ["two, the one's primary beside the other's"] = new(null, Live, new Holder("ines@example.test", Address)),
        ["two of one address, the primary of neither"] = new(0, new Holder(Address, "ines@example.test") { NoPrimary = true }, Live) { LastPinnedFirst = true },
        ["two of one address, the second alone in a campaign"] = new(1, Live, Member),
        ["two of one address, each in a campaign"] = new(0, Member, Member) { LastPinnedFirst = true },
        ["two of one address, the first taken out of its campaign"] = new(1, Member with { State = MembershipState.Excluded }, Member),
        ["two of one address, the first in a campaign that is archived"] = new(1, Member with { In = CampaignStatus.Archived }, Member),
        ["two of one address, the first in a campaign that is paused, its line there ended"] = new(0, Member with { In = CampaignStatus.Paused, State = MembershipState.Finished }, Member),
        ["two of one address, neither in a campaign any more"] = new(0, Member with { In = CampaignStatus.Archived }, Member with { State = MembershipState.Excluded }),
        ["two of one address, the first archived and in a campaign"] = new(1, Member with { Archived = true }, Live),
        ["three of one address, the last alone in a campaign"] = new(2, Live, Live, Member),
        ["two of one address, only the second written to by its campaign"] = new(1, Member, Written),
        ["two of one address, each written to by its own campaign"] = new(0, Written, Written) { LastPinnedFirst = true },
        ["two of one address, the first written to by two campaigns"] = new(1, Written with { WroteElsewhere = true }, Written),
        ["two of one address, the first written to only by a campaign that does not hold it"] = new(1, Member with { WroteElsewhere = true }, Written),
        ["two of one address, the second written to only by a campaign that does not hold it"] = new(0, Member, Member with { WroteElsewhere = true }),
        ["two of one address, the first written to only after the reply"] = new(1, Member with { Wrote = Noon.AddMinutes(-10) }, Written),
        ["two of one address, the first written to and archived"] = new(1, Written with { Archived = true }, Live),
        ["three of one address, only the last written to by its campaign"] = new(2, Member, Member, Written),
        ["two of one address, the first written to by its campaign, paused since"] = new(1, Written with { In = CampaignStatus.Paused }, Written),
        ["two of one address, each written to by its campaign, both paused since"] = new(0, Written with { In = CampaignStatus.Paused }, Written with { In = CampaignStatus.Paused }) { LastPinnedFirst = true },
        ["two of one address, the first in the sequence's campaign, the second written to by another"] = new(0, Reached, Written) { LastPinnedFirst = true },
        ["two of one address, the second in the sequence's campaign, the first written to by another"] = new(1, Written, Reached),
        ["two of one address, the second in the sequence's campaign, its line there ended"] = new(1, Written, Reached with { InReached = MembershipState.Finished }),
        ["two of one address, the second taken out of the sequence's campaign"] = new(0, Member, Reached with { InReached = MembershipState.Excluded }),
        ["two of one address, both in the sequence's campaign, the second written to by another"] = new(1, Reached, Written with { InReached = MembershipState.Enrolled }),
        ["two of one address, the first in the sequence's campaign and archived"] = new(1, Reached with { Archived = true }, Live),
    };

    /// <summary>One address, and a LinkedIn profile on the second contact alone: by the address, the identifier names the first.</summary>
    private static readonly Case OneWithAProfile = new(0, Live, new Holder(Address) { LinkedIn = Profile });

    public static TheoryData<string> Cases => [.. Table.Keys];

    /// <summary>The events store: every kind of event names the same contact, stored with it and said by its line.</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task The_events_store_names_one_of_them_only_where_they_are_one_person(string holders)
    {
        using var store = new EventStoreFixture();
        var source = await store.SourceAsync();
        var sequence = await store.CampaignAsync(pins: (Reader, "p_1"));
        var named = await PinnedAsync(store.Open, Table[holders], sequence.Id);

        await store.StoreAsync(source, null, Page("c-1", Moved(contact: Identifier), Bounced(contact: Identifier), Sent(contact: Identifier)));

        await using var db = store.Open();
        Assert.Equal([named?.Id, named?.Id, named?.Id], await db.Events.OrderBy(stored => stored.Id).Select(stored => stored.ContactId).ToListAsync(Ct));
        var lines = await store.AllLinesAsync();
        Assert.Equal(3, lines.Count);
        Assert.All(lines, line => Assert.Equal((named?.Id, named?.PublicId), (line.ContactId, (string?)line.New!["contact_id"])));
    }

    /// <summary>The campaign's own inbound read names the same one, by the same rule.</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task The_inbound_read_names_the_one_the_events_store_does(string holders)
    {
        using var harness = new DispatchHarness(Noon);
        var read = await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
        var named = await PinnedAsync(harness.Open, Table[holders], read.CampaignId);
        await InboundSyncHarvestTests.SucceedAsync(harness, read, ReplyOn("t_501"));

        Assert.Equal(1, (await harness.SyncAsync(Ct)).Observed);

        await using var db = harness.Open();
        var line = await db.Journal.SingleAsync(entry => entry.Kind == JournalKinds.InboundReplyObserved, Ct);
        Assert.Equal((named?.Id, named?.PublicId), (line.ContactId, (string?)line.New!["contact_id"]));
    }

    /// <summary>
    /// The channel of a thread, whether two contacts hold the identifier or one, and whether it names one of them there. The
    /// address says who wrote on an email thread alone: on LinkedIn the one it names may hold no profile, or somebody else's.
    /// </summary>
    public static TheoryData<string, bool, bool> Channels => new()
    {
        { "email", true, true },
        { "linkedin", true, false },
        { "other", true, false },
        { "linkedin", false, true },
        { "other", false, true },
    };

    /// <summary>
    /// Of the two, one holds the address and nothing else and the other a LinkedIn profile too. On any channel but email the
    /// identifier names nobody, on the very page where it names the one for an email thread. One contact pinned with it
    /// alone is named whatever the channel.
    /// </summary>
    [Theory]
    [MemberData(nameof(Channels))]
    public async Task The_events_store_names_one_of_two_on_an_email_thread_alone(string channel, bool two, bool named)
    {
        using var store = new EventStoreFixture();
        var source = await store.SourceAsync();
        await store.CampaignAsync(pins: (Reader, "p_1"));
        var one = await PinnedAsync(store.Open, two ? OneWithAProfile : new Case(0, Live));

        await store.StoreAsync(source, null, Page("c-1", Moved("t_500"), On(channel, Moved()), On(channel, Detected()), On(channel, Sent())));

        await using var db = store.Open();
        int? there = named ? one!.Id : null;
        Assert.Equal([one!.Id, there, there, there], await db.Events.OrderBy(stored => stored.Id).Select(stored => stored.ContactId).ToListAsync(Ct));
        Assert.Equal([one.Id, there, there, there], (await store.AllLinesAsync()).Select(line => line.ContactId));
    }

    /// <summary>The campaign's own inbound read, by the same rule.</summary>
    [Theory]
    [MemberData(nameof(Channels))]
    public async Task The_inbound_read_names_one_of_two_on_an_email_thread_alone(string channel, bool two, bool named)
    {
        using var harness = new DispatchHarness(Noon);
        var read = await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
        var one = await PinnedAsync(harness.Open, two ? OneWithAProfile : new Case(0, Live));
        await InboundSyncHarvestTests.SucceedAsync(harness, read, InboundSyncHarvestTests.Page(
            InboundSyncHarvestTests.Thread("t_500", Noon.AddMinutes(-20), contact: Identifier),
            On(channel, InboundSyncHarvestTests.Thread("t_501", Noon.AddMinutes(-30), contact: Identifier))));

        Assert.Equal(2, (await harness.SyncAsync(Ct)).Observed);

        await using var db = harness.Open();
        var lines = await db.Journal.Where(entry => entry.Kind == JournalKinds.InboundReplyObserved).OrderBy(entry => entry.Id).ToListAsync(Ct);
        Assert.Equal([one!.Id, named ? one.Id : null], lines.Select(line => line.ContactId));
        Assert.Equal([one.PublicId, named ? one.PublicId : null], lines.Select(line => (string?)line.New!["contact_id"]));
    }

    /// <summary>Two kinds of event say no channel: a bounce is an email's, and an accepted invitation is not.</summary>
    [Fact]
    public async Task A_bounce_names_the_one_and_an_accepted_invitation_nobody()
    {
        using var store = new EventStoreFixture();
        var source = await store.SourceAsync();
        await store.CampaignAsync(pins: (Reader, "p_1"));
        var one = await PinnedAsync(store.Open, OneWithAProfile);

        await store.StoreAsync(source, null, Page("c-1", Bounced(), Accepted()));

        Assert.Equal([one!.Id, null], (await store.AllLinesAsync()).Select(line => line.ContactId));
    }

    /// <summary>
    /// A campaign wrote to both, outside a sequence, and the person answers twice. Each move is said once and names the one;
    /// the first wakes one responder, about them, and the second is recorded on it. Their line is paused and the other's goes
    /// on. Both pins stay as they were.
    /// </summary>
    [Fact]
    public async Task A_reply_is_the_one_s_alone_and_wakes_one_responder()
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        var campaign = await store.CampaignAsync();
        foreach (var contact in new[] { first, second })
        {
            await store.MemberAsync(contact, campaign);
            await store.SentAsync(contact, campaign);
        }

        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null, at: Noon.AddHours(-3))));
        Assert.Equal(1, await harness.RespondAsync(Ct));
        await store.StoreAsync(source, "c-1", Page("c-2", Moved(campaign: null, at: Noon.AddHours(-1))));
        Assert.Equal(0, await harness.RespondAsync(Ct));

        var lines = await store.LinesAsync(campaign, JournalKinds.InboundReplyObserved);
        Assert.Equal([first.PublicId, first.PublicId], lines.Select(line => (string?)line.New!["contact_id"]));
        await using var db = harness.Open();
        var responder = await db.WorkItems.SingleAsync(item => item.Role == Responder.Role, Ct);
        Assert.Equal((first.Id, 2), (responder.ContactId, (int?)responder.Context["inbound_reply"]!["move_count"]));
        Assert.Equal((MembershipState.Paused, MembershipState.Enrolled), await StatesAsync(db, campaign, first, second));
        Assert.Equal(
            [(first.Id, Identifier, null), (second.Id, Identifier, null)],
            (await db.ExternalIds.Where(pin => pin.Kind == "contact").OrderBy(pin => pin.ContactId).ToListAsync(Ct)).Select(pin => (pin.ContactId!.Value, pin.Value, pin.DivergedValue)));
    }

    /// <summary>
    /// A campaign wrote to the second, outside a sequence, and the person answers. Unless exactly one campaign wrote to the
    /// first, holds them and is active, the reply is the second's: the campaign that wrote hears it, their line is paused,
    /// and its responder is woken for them, whatever campaigns the first is or was a member of.
    /// </summary>
    [Theory]
    [InlineData("a member of no campaign")]
    [InlineData("a member of a campaign archived since")]
    [InlineData("taken out of the campaign that wrote")]
    [InlineData("archived, a member of the campaign that wrote")]
    [InlineData("a member of another campaign, which never wrote to them")]
    [InlineData("a member of the campaign that wrote, which wrote to the second alone")]
    [InlineData("a member of two campaigns, which both wrote to them")]
    [InlineData("a member of the one campaign that wrote to them, paused since")]
    public async Task A_reply_to_a_letter_the_other_was_sent_is_theirs_where_no_one_campaign_is_the_first_s(string first)
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, duplicate, second) = await PairAsync(harness);
        var wrote = await store.CampaignAsync();
        await store.MemberAsync(second, wrote);
        await store.SentAsync(second, wrote);

        // The provider knows the first by a letter of a campaign that holds them no longer, or of the one that does.
        var paused = first.EndsWith("paused since", StringComparison.Ordinal);
        var gone = await store.CampaignAsync();
        await store.MemberAsync(duplicate, gone, paused ? MembershipState.Enrolled : MembershipState.Excluded);
        await store.SentAsync(duplicate, gone);
        if (paused)
        {
            await using var db = harness.Open();
            await db.Campaigns.Where(campaign => campaign.Id == gone.Id).ExecuteUpdateAsync(set => set.SetProperty(campaign => campaign.Status, CampaignStatus.Paused), Ct);
        }

        MembershipState? stands = null;
        switch (first)
        {
            case "a member of a campaign archived since":
                await store.MemberAsync(duplicate, await store.CampaignAsync(CampaignStatus.Archived));
                break;
            case "taken out of the campaign that wrote":
                await store.MemberAsync(duplicate, wrote, MembershipState.Excluded);
                stands = MembershipState.Excluded;
                break;
            case "archived, a member of the campaign that wrote":
                await store.MemberAsync(duplicate, wrote);
                stands = MembershipState.Enrolled;
                await using (var db = harness.Open())
                {
                    await db.Contacts.Where(contact => contact.Id == duplicate.Id).ExecuteUpdateAsync(set => set.SetProperty(contact => contact.ArchivedAt, Noon.AddDays(-1)), Ct);
                }

                break;
            case "a member of another campaign, which never wrote to them":
                await store.MemberAsync(duplicate, await store.CampaignAsync());
                break;
            case "a member of the campaign that wrote, which wrote to the second alone":
                await store.MemberAsync(duplicate, wrote);
                stands = MembershipState.Enrolled;
                break;
            case "a member of two campaigns, which both wrote to them":
                var another = await store.CampaignAsync();
                foreach (var campaign in new[] { wrote, another })
                {
                    await store.MemberAsync(duplicate, campaign);
                    await store.SentAsync(duplicate, campaign);
                }

                stands = MembershipState.Enrolled;
                break;
        }

        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null)));
        Assert.Equal(1, await harness.RespondAsync(Ct));

        var line = Assert.Single(await store.AllLinesAsync());
        Assert.Equal((wrote.Id, second.PublicId, true), (line.CampaignId, (string?)line.New!["contact_id"], (bool?)line.New!["campaign_own"]));
        await using var check = harness.Open();
        Assert.Equal(second.Id, (await check.WorkItems.SingleAsync(item => item.Role == Responder.Role, Ct)).ContactId);
        Assert.Equal((stands, MembershipState.Paused), await StatesAsync(check, wrote, duplicate, second));
    }

    /// <summary>
    /// The limit of the order: where one campaign wrote to each and holds them, a different one each, the reply is the
    /// first's and their campaign's, whichever letter it answers. The other campaign hears nothing and goes on with its own
    /// contact, until the stop is recorded.
    /// </summary>
    [Fact]
    public async Task Where_a_campaign_each_wrote_to_them_the_first_s_hears_the_reply_and_the_other_s_nothing()
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        var theirs = await store.CampaignAsync();
        var wrote = await store.CampaignAsync();
        foreach (var (contact, campaign) in new[] { (first, theirs), (second, wrote) })
        {
            await store.MemberAsync(contact, campaign);
            await store.SentAsync(contact, campaign);
        }

        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null)));
        Assert.Equal(1, await harness.RespondAsync(Ct));

        var line = Assert.Single(await store.AllLinesAsync());
        Assert.Equal((theirs.Id, first.PublicId, true), (line.CampaignId, (string?)line.New!["contact_id"], (bool?)line.New!["campaign_own"]));
        await using var db = harness.Open();
        Assert.Equal(first.Id, (await db.WorkItems.SingleAsync(item => item.Role == Responder.Role, Ct)).ContactId);
        Assert.Equal((MembershipState.Paused, null), await StatesAsync(db, theirs, first, second));
        Assert.Equal((null, MembershipState.Enrolled), await StatesAsync(db, wrote, first, second));
    }

    /// <summary>
    /// Where two campaigns wrote to each of them, no one campaign is either's: the first is named, and each campaign that
    /// holds them hears the reply with no mark, so managers are woken and no responder.
    /// </summary>
    [Fact]
    public async Task Where_two_campaigns_wrote_to_both_their_managers_alone_are_woken()
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        foreach (var campaign in new[] { await store.CampaignAsync(), await store.CampaignAsync() })
        {
            foreach (var contact in new[] { first, second })
            {
                await store.MemberAsync(contact, campaign);
                await store.SentAsync(contact, campaign);
            }
        }

        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null)));

        Assert.Equal((0, 2), (await harness.RespondAsync(Ct), await harness.SummonAsync(Ct)));
        Assert.Equal([first.Id, first.Id], (await store.AllLinesAsync()).Select(line => line.ContactId!.Value));
    }

    /// <summary>
    /// Who wrote to the contacts is read only where several share an identifier on an email thread: for one contact, or for
    /// two on another channel, neither writer asks. A reply in a sequence, so the store asks nothing for its own mark.
    /// </summary>
    [Theory]
    [InlineData("email", 1, 0)]
    [InlineData("linkedin", 2, 0)]
    [InlineData("email", 2, 1)]
    public async Task Who_wrote_is_read_only_for_contacts_that_share_an_identifier_on_an_email_thread(string channel, int contacts, int reads)
    {
        var holders = new Case(0, [.. Enumerable.Repeat(Written, contacts)]);
        using var store = new EventStoreFixture();
        var source = await store.SourceAsync();
        await store.CampaignAsync(pins: (Reader, "p_1"));
        await PinnedAsync(store.Open, holders);
        var stored = new DispatchHarness.CommandLog();
        await using (var db = store.Open(stored))
        {
            await store.Store.StoreAsync(db, source, null, Page("c-1", On(channel, Moved())), "evr_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", Ct);
        }

        using var harness = new DispatchHarness(Noon);
        var read = await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
        await PinnedAsync(harness.Open, holders);
        await InboundSyncHarvestTests.SucceedAsync(
            harness, read, InboundSyncHarvestTests.Page(On(channel, InboundSyncHarvestTests.Thread("t_501", Noon.AddMinutes(-30), contact: Identifier))));
        harness.Commands.Clear();
        Assert.Equal(1, (await harness.SyncAsync(Ct)).Observed);

        Assert.Equal((reads, reads), (Asked(stored), Asked(harness.Commands)));

        // The read's own text: which campaigns wrote to each, and when the first of their letters went.
        static int Asked(DispatchHarness.CommandLog log) => log.Texts.Count(text => text.Contains("AS \"FirstAt\"", StringComparison.Ordinal));
    }

    /// <summary>
    /// The campaign a reply in a sequence reaches is what the writer already holds, so it is asked of no read. The one
    /// function sends the same commands with it and without it, one for a contact alone and two more for a pair; and a page
    /// of either writer costs exactly those two more for a pair in the sequence than for a contact alone. Whose own a thread
    /// is costs one read more, for a pair outside a sequence and nobody else.
    /// </summary>
    [Fact]
    public async Task The_campaign_a_reply_reaches_costs_no_read()
    {
        var (alone, pair) = (new Case(0, Reached), new Case(0, Reached, Written));
        Assert.Equal((1, 1), (await AskedOfTheRuleAsync(alone, reached: false), await AskedOfTheRuleAsync(alone, reached: true)));
        Assert.Equal((3, 3), (await AskedOfTheRuleAsync(pair, reached: false), await AskedOfTheRuleAsync(pair, reached: true)));
        Assert.Equal((1, 1), (await AskedOfTheRuleAsync(alone, reached: false, "t_501"), await AskedOfTheRuleAsync(alone, reached: true, "t_501")));
        Assert.Equal((4, 3), (await AskedOfTheRuleAsync(pair, reached: false, "t_501"), await AskedOfTheRuleAsync(pair, reached: true, "t_501")));
        Assert.Equal(2, await SentByTheStoreAsync(pair) - await SentByTheStoreAsync(alone));
        Assert.Equal(2, await SentByTheInboundReadAsync(pair) - await SentByTheInboundReadAsync(alone));

        static async Task<int> AskedOfTheRuleAsync(Case holders, bool reached, string? thread = null)
        {
            using var store = new EventStoreFixture();
            var sequence = await store.CampaignAsync();
            var named = await PinnedAsync(store.Open, holders, sequence.Id);
            var log = new DispatchHarness.CommandLog();
            await using var db = store.Open(log);
            var person = new ProviderPerson(Identifier, "email", Noon.AddHours(-1), reached ? sequence.Id : null, thread);
            var answer = await ContactPinRule.NamedAsync(db, Reader, [person], Ct);
            Assert.Equal(reached || holders.Holders.Length == 1, answer[person].ContactId == named!.Id);
            return log.Texts.Count;
        }

        static async Task<int> SentByTheStoreAsync(Case holders)
        {
            using var store = new EventStoreFixture();
            var source = await store.SourceAsync();
            var sequence = await store.CampaignAsync(pins: (Reader, "p_1"));
            await PinnedAsync(store.Open, holders, sequence.Id);
            var log = new DispatchHarness.CommandLog();
            await using var db = store.Open(log);
            await store.Store.StoreAsync(db, source, null, Page("c-1", Moved()), "evr_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", Ct);
            return log.Texts.Count;
        }

        static async Task<int> SentByTheInboundReadAsync(Case holders)
        {
            using var harness = new DispatchHarness(Noon);
            var read = await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
            await PinnedAsync(harness.Open, holders, read.CampaignId);
            await InboundSyncHarvestTests.SucceedAsync(harness, read, ReplyOn("t_501"));
            harness.Commands.Clear();
            Assert.Equal(1, (await harness.SyncAsync(Ct)).Observed);
            return harness.Commands.Texts.Count;
        }
    }

    /// <summary>
    /// A reply in a sequence is said by the campaign that runs it, and names its own member first: the first where they are
    /// one, else the second, wherever else the first is and whoever wrote to them. The line of the one named is paused and
    /// the responder is about them. Only where neither is a member of it does it name one who is no member: nobody's line is
    /// paused and the responder is about nobody.
    /// </summary>
    [Theory]
    [InlineData("beside the second")]
    [InlineData("of nothing")]
    [InlineData("of another campaign")]
    [InlineData("of another campaign, which alone wrote to them")]
    [InlineData("of another campaign, the second taken out of this one")]
    public async Task A_reply_in_a_sequence_names_its_campaign_s_own_member_first(string member)
    {
        using var harness = new DispatchHarness(Noon);
        var read = await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
        var (store, _, first, second) = await PairAsync(harness);
        var campaign = await CampaignOfAsync(harness, read);
        var takenOut = member.EndsWith("taken out of this one", StringComparison.Ordinal);
        await store.MemberAsync(second, campaign, takenOut ? MembershipState.Excluded : MembershipState.Enrolled);
        if (member != "of nothing")
        {
            var theirs = member == "beside the second" ? campaign : await store.CampaignAsync();
            await store.MemberAsync(first, theirs);
            if (member.EndsWith("wrote to them", StringComparison.Ordinal))
            {
                await store.SentAsync(first, theirs);
            }
        }

        await InboundSyncHarvestTests.SucceedAsync(harness, read, ReplyOn("t_501"));
        Assert.Equal(1, (await harness.SyncAsync(Ct)).Observed);
        Assert.Equal(1, await harness.RespondAsync(Ct));

        await using var check = harness.Open();
        var responder = await check.WorkItems.SingleAsync(item => item.Role == Responder.Role, Ct);
        (int? About, string Named, MembershipState? First, MembershipState? Second) expected = member switch
        {
            "beside the second" => (first.Id, first.PublicId, MembershipState.Paused, MembershipState.Enrolled),
            _ when takenOut => (null, first.PublicId, null, MembershipState.Excluded),
            _ => (second.Id, second.PublicId, null, MembershipState.Paused),
        };
        Assert.Equal((expected.About, expected.Named), (responder.ContactId, (string?)responder.Context["inbound_reply"]!["contact_id"]));
        Assert.Equal((expected.First, expected.Second), await StatesAsync(check, campaign, first, second));
    }

    /// <summary>Which of the two the sequence's campaign holds, and which writer hears the reply.</summary>
    // Critical: an approved letter of a sequence waits while a reply in it, which may ask to stop, is not judged.
    public static TheoryData<bool, bool> Sequences() =>
        CriticalRows.Mark(
            new TheoryData<bool, bool> { { true, true }, { true, false }, { false, true }, { false, false } },
            Family.S1,
            data => data is [true, _]);

    /// <summary>
    /// A sequence's campaign holds one of the two, and another campaign alone wrote to the other. The person answers in the
    /// sequence, where a letter to its member was approved before. The line names that member, whichever writer says it, so
    /// their line is paused and the letter waits at the claim while the reply is not judged.
    /// </summary>
    [Theory]
    [MemberData(nameof(Sequences))]
    public async Task An_approved_letter_of_the_sequence_waits_while_the_reply_in_it_is_not_judged(bool holdsTheFirst, bool byEvents)
    {
        using var harness = new DispatchHarness(Noon);
        var read = byEvents ? null : await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
        var (store, source, first, second) = await PairAsync(harness);
        var sequence = read is null ? await store.CampaignAsync(pins: (Reader, "p_1")) : await CampaignOfAsync(harness, read);
        var elsewhere = await store.CampaignAsync();
        var (inside, outside) = holdsTheFirst ? (first, second) : (second, first);
        await store.MemberAsync(inside, sequence);
        await store.MemberAsync(outside, elsewhere);
        await store.SentAsync(outside, elsewhere);
        if (read is not null)
        {
            await InboundSyncHarvestTests.SucceedAsync(harness, read, ReplyOn("t_501"));
        }

        string letter;
        await using (var db = harness.Open())
        {
            letter = Letter(db, sequence, inside);
            await db.SaveChangesAsync(Ct);
        }

        Assert.Empty(await harness.ClaimAsync(Ct));
        await using (var db = harness.Open())
        {
            var asked = await db.Approvals.Where(approval => approval.Status == ApprovalStatus.Pending).Select(approval => approval.PublicId).SingleAsync(Ct);
            await new ApprovalService(db, new JournalWriter(harness.Clock), harness.Clock).ApproveAsync(new ApprovalDecisionRequest(asked, new ActorRef(ActorType.Human, "ada"), "reads well"), Ct);
        }

        if (read is null)
        {
            await store.StoreAsync(source, null, Page("c-1", Moved()));
        }
        else
        {
            Assert.Equal(1, (await harness.SyncAsync(Ct)).Observed);
        }

        Assert.Equal(1, await harness.RespondAsync(Ct));

        // The read of the thread and the responder are out of the queue, and no verdict is recorded.
        await using (var db = harness.Open())
        {
            await db.WorkItems.Where(item => item.CreatedByType == ActorType.System)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, WorkItemStatus.Succeeded).SetProperty(item => item.FinishedAt, Noon), Ct);
        }

        Assert.Empty(await harness.ClaimAsync(Ct));

        await using var check = harness.Open();
        Assert.Equal(inside.PublicId, (string?)Assert.Single(await store.AllLinesAsync()).New!["contact_id"]);
        Assert.Equal((WorkItemStatus.Created, ApprovalStatus.Approved), (
            (await check.WorkItems.SingleAsync(item => item.PublicId == letter, Ct)).Status,
            (await check.Approvals.SingleAsync(Ct)).Status));
        Assert.Equal(MembershipState.Paused, (await check.CampaignContacts.SingleAsync(member => member.CampaignId == sequence.Id && member.ContactId == inside.Id, Ct)).State);
    }

    /// <summary>
    /// The inbound read cannot say who moved a thread, so a line no later than Jason's own letter to the one named pauses
    /// nobody. A letter to the other is not among those compared: where the campaign wrote to both, and to the other last, the
    /// move that letter made is taken for a reply and pauses the one named, which is the safe side.
    /// </summary>
    [Theory]
    [InlineData(true, MembershipState.Enrolled)]
    [InlineData(false, MembershipState.Paused)]
    public async Task Jason_s_own_letter_explains_a_move_only_where_it_went_to_the_one_named(bool toTheNamed, MembershipState state)
    {
        using var harness = new DispatchHarness(Noon);
        var read = await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
        var (store, _, first, second) = await PairAsync(harness);
        Campaign campaign;
        await using (var db = harness.Open())
        {
            campaign = await db.Campaigns.SingleAsync(row => row.Id == read.CampaignId, Ct);
        }

        foreach (var contact in new[] { first, second })
        {
            await store.MemberAsync(contact, campaign);
            await store.SentAsync(contact, campaign);
        }

        await store.SentAsync(toTheNamed ? first : second, campaign, at: Noon.AddMinutes(-30));

        await InboundSyncHarvestTests.SucceedAsync(harness, read, ReplyOn("t_501"));
        await harness.SyncAsync(Ct);
        await harness.RespondAsync(Ct);

        await using var check = harness.Open();
        Assert.Equal((state, MembershipState.Enrolled), await StatesAsync(check, campaign, first, second));
    }

    /// <summary>
    /// A campaign is told nothing from before the person joined it, so a thread it holds as its own stays with its member only
    /// for a message it would be told of. One written before the member joined, and read after, goes where it is heard.
    /// </summary>
    [Fact]
    public async Task A_message_from_before_the_thread_s_member_joined_goes_where_it_is_heard()
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        await using (var starting = harness.Open())
        {
            StoredEmailKeys.Read(starting).Write(starting);
        }

        var own = await store.CampaignAsync();
        var elsewhere = await store.CampaignAsync();
        await store.MemberAsync(second, own);
        await store.SentAsync(second, own);
        await store.MemberAsync(first, elsewhere);
        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null, at: Noon.AddHours(-6))));
        await store.SentAsync(first, elsewhere, at: Noon.AddHours(-4));
        await using (var db = harness.Open())
        {
            await db.CampaignContacts.Where(member => member.CampaignId == own.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(member => member.AddedAt, Noon.AddMinutes(-1)), Ct);
        }

        await store.StoreAsync(source, "c-1", Page("c-2", Moved(campaign: null)));

        var line = Assert.Single(await store.AllLinesAsync(), line => line.CampaignId == elsewhere.Id);
        Assert.Equal(first.PublicId, (string?)line.New!["contact_id"]);
        await harness.RespondAsync(Ct);
        await using var woken = harness.Open();
        Assert.Equal(first.Id, (await woken.WorkItems.SingleAsync(item => item.Role == Responder.Role && item.CampaignId == elsewhere.Id, Ct)).ContactId);
    }

    private const string OtherWrittenOnce = "another campaign wrote to the other, once";

    private const string OtherNeverWritten = "another wrote to them too, and the other is where nobody wrote";

    private const string BothWritten = "another wrote to them too, and a third to the other";

    /// <summary>What happened since the thread became one campaign's own, and which writer hears the next message in it.</summary>
    // Critical: a stop in a thread that is one campaign's own is recorded, where a manager elsewhere alone would hear it.
    public static TheoryData<string, bool> OwnThreads() =>
        CriticalRows.Mark(
            new TheoryData<string, bool>
            {
                { OtherWrittenOnce, true },
                { OtherWrittenOnce, false },
                { OtherNeverWritten, true },
                { OtherNeverWritten, false },
                { BothWritten, true },
                { BothWritten, false },
            },
            Family.S1,
            data => data is [OtherNeverWritten, _]);

    /// <summary>
    /// A thread outside a sequence is one campaign's own, by an answer of the contact that campaign wrote to. Others write to
    /// either of the two since, and the person writes in the thread again. The line names the same contact, that campaign's
    /// responder is woken about them, and the stop it records refuses the next letter to either.
    /// </summary>
    [Theory]
    [MemberData(nameof(OwnThreads))]
    public async Task A_thread_that_is_one_campaign_s_own_stays_with_its_contact(string since, bool byEvents)
    {
        using var harness = new DispatchHarness(Noon);
        var read = byEvents ? null : await InboundSyncHarvestTests.StartedAsync(harness, watermark: Noon.AddHours(-2));
        var (store, source, first, second) = await PairAsync(harness);
        await using (var starting = harness.Open())
        {
            StoredEmailKeys.Read(starting).Write(starting);
        }

        var own = read is null ? await store.CampaignAsync() : await CampaignOfAsync(harness, read);
        var elsewhere = await store.CampaignAsync();
        var (inside, outside) = since == BothWritten ? (first, second) : (second, first);
        await store.MemberAsync(inside, own);
        await store.SentAsync(inside, own);
        await store.MemberAsync(outside, elsewhere);

        // The answer that made the thread the campaign's own; the campaign's own read lists no other's threads.
        if (read is null)
        {
            await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null, at: Noon.AddHours(-6))));
            Assert.True((bool?)Assert.Single(await store.AllLinesAsync(), line => line.CampaignId == own.Id).New!["campaign_own"]);
        }

        if (since != OtherNeverWritten)
        {
            await store.SentAsync(outside, elsewhere, at: Noon.AddHours(-4));
        }

        if (since != OtherWrittenOnce)
        {
            var another = await store.CampaignAsync();
            await store.MemberAsync(inside, another);
            await store.SentAsync(inside, another, at: Noon.AddHours(-4));
        }

        if (read is null)
        {
            await store.StoreAsync(source, "c-1", Page("c-2", Moved(campaign: null)));
        }
        else
        {
            await InboundSyncHarvestTests.SucceedAsync(harness, read, ReplyOn("t_501"));
            Assert.Equal(1, (await harness.SyncAsync(Ct)).Observed);
        }

        var lines = await store.AllLinesAsync();
        Assert.All(lines, line => Assert.Equal(inside.PublicId, (string?)line.New!["contact_id"]));
        Assert.Equal(byEvents ? 2 : 1, lines.Count(line => line.CampaignId == own.Id));
        Assert.Equal(1, await harness.RespondAsync(Ct));

        var later = await store.CampaignAsync();
        await store.MemberAsync(inside, later);
        string toInside, toOutside;
        await using (var db = harness.Open())
        {
            var responder = await db.WorkItems.SingleAsync(item => item.Role == Responder.Role, Ct);
            Assert.Equal((own.Id, inside.Id), (responder.CampaignId, responder.ContactId));
            await db.WorkItems.Where(item => item.CreatedByType == ActorType.System)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, WorkItemStatus.Succeeded).SetProperty(item => item.FinishedAt, Noon), Ct);
            await new ReplyService(db, new JournalWriter(harness.Clock)).RecordAsync(
                ReplyLines.Request(own, inside, "t_501", "m-1", Stamp(Noon.AddHours(-3)), ReplyNature.OptOut) with { PluginId = Reader },
                Ct);
            toInside = Letter(db, later, inside);
            toOutside = Letter(db, elsewhere, outside);
            await db.SaveChangesAsync(Ct);
        }

        Assert.Empty(await harness.ClaimAsync(Ct));
        foreach (var letter in new[] { toInside, toOutside })
        {
            var refused = await harness.ReadItemAsync(letter, Ct);
            Assert.Equal((WorkItemStatus.Failed, AttemptErrors.Suppressed), (refused.Status, Assert.Single(refused.Attempts).Error?.Code));
        }
    }

    /// <summary>
    /// The thread is no reason to name a contact who is archived, nor one whose campaign is paused since and reads no reply:
    /// the next message in it names the other, and the campaign that alone wrote to them hears it.
    /// </summary>
    [Theory]
    [InlineData("the contact archived")]
    [InlineData("the campaign paused")]
    public async Task A_thread_that_is_one_campaign_s_own_goes_to_the_other_once(string since)
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        var (own, elsewhere) = (await store.CampaignAsync(), await store.CampaignAsync());
        await store.MemberAsync(first, own);
        await store.SentAsync(first, own);
        await store.MemberAsync(second, elsewhere);
        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null, at: Noon.AddHours(-6))));
        await store.SentAsync(second, elsewhere, at: Noon.AddHours(-4));
        await using (var db = harness.Open())
        {
            _ = since == "the contact archived"
                ? await db.Contacts.Where(contact => contact.Id == first.Id).ExecuteUpdateAsync(set => set.SetProperty(contact => contact.ArchivedAt, Noon.AddHours(-4)), Ct)
                : await db.Campaigns.Where(campaign => campaign.Id == own.Id).ExecuteUpdateAsync(set => set.SetProperty(campaign => campaign.Status, CampaignStatus.Paused), Ct);
        }

        await store.StoreAsync(source, "c-1", Page("c-2", Moved(campaign: null)));

        Assert.Equal(
            [(own.Id, first.PublicId, true), (elsewhere.Id, second.PublicId, true)],
            (await store.AllLinesAsync()).OrderBy(line => line.Id).Select(line => (line.CampaignId!.Value, (string?)line.New!["contact_id"], (bool?)line.New!["campaign_own"] ?? false)));
    }

    /// <summary>
    /// Nor is it for a message from before the campaign went live, which the campaign is told nothing of: one read later, in a
    /// thread the campaign has come to hold since, names the other, and is heard where they were written to by then.
    /// </summary>
    [Fact]
    public async Task A_message_from_before_the_thread_s_campaign_went_live_goes_where_it_is_heard()
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        var (own, elsewhere) = (await store.CampaignAsync(eventsFrom: Noon.AddHours(-5)), await store.CampaignAsync());
        await store.MemberAsync(first, own);
        await store.SentAsync(first, own, at: Noon.AddMinutes(-270));
        await store.MemberAsync(second, elsewhere);
        await store.SentAsync(second, elsewhere);
        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null, at: Noon.AddHours(-4))));

        await store.StoreAsync(source, "c-1", Page("c-2", Moved(campaign: null, at: Noon.AddHours(-6))));

        Assert.Equal(
            [(own.Id, first.PublicId, true), (elsewhere.Id, second.PublicId, true)],
            (await store.AllLinesAsync()).OrderBy(line => line.Id).Select(line => (line.CampaignId!.Value, (string?)line.New!["contact_id"], (bool?)line.New!["campaign_own"] ?? false)));
    }

    /// <summary>
    /// A person written to as two contacts, one of them stored before the update with a character nobody sees, asks to be left
    /// alone. The reply is heard, by one responder; the stop it records for the contact its brief names is the address on the
    /// register; and the next letter to either is refused: to the other in the campaign that wrote to them, whose line no
    /// reply paused, and to the one named in a campaign they join later. So it is where one campaign wrote to both, and where
    /// a campaign each did and the other's hears nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Critical(Family.S1, "a stop heard for one of two contacts of an address holds both")]
    public async Task A_stop_in_a_reply_holds_every_contact_of_the_address(bool oneCampaign)
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        await using (var starting = harness.Open())
        {
            StoredEmailKeys.Read(starting).Write(starting);
        }

        var campaign = await store.CampaignAsync();
        var other = oneCampaign ? campaign : await store.CampaignAsync();
        foreach (var (contact, wrote) in new[] { (first, campaign), (second, other) })
        {
            await store.MemberAsync(contact, wrote);
            await store.SentAsync(contact, wrote);
        }

        await store.StoreAsync(source, null, Page("c-1", Moved(campaign: null)));
        Assert.Equal(1, await harness.RespondAsync(Ct));
        var later = await store.CampaignAsync();
        await store.MemberAsync(first, later);

        string toFirst, toSecond;
        await using (var db = harness.Open())
        {
            var read = await db.WorkItems.SingleAsync(item => item.Operation == Responder.ReadOperation, Ct);
            (read.Status, read.FinishedAt) = (WorkItemStatus.Succeeded, Noon);
            var responder = await db.WorkItems.SingleAsync(item => item.Role == Responder.Role, Ct);
            var heard = (string)responder.Context["inbound_reply"]!["contact_id"]!;
            var asked = await db.Contacts.SingleAsync(contact => contact.PublicId == heard, Ct);
            await new ReplyService(db, new JournalWriter(harness.Clock)).RecordAsync(
                ReplyLines.Request(campaign, asked, "t_501", "m-1", Stamp(Noon.AddHours(-3)), ReplyNature.OptOut) with { PluginId = Reader },
                Ct);
            toFirst = Letter(db, later, first);
            toSecond = Letter(db, other, second);
            await db.SaveChangesAsync(Ct);
        }

        Assert.Empty(await harness.ClaimAsync(Ct));

        await using var check = harness.Open();
        Assert.Equal(("email", Address), await check.Suppressions.Select(entry => ValueTuple.Create(entry.Channel, entry.Value)).SingleAsync(Ct));
        foreach (var letter in new[] { toFirst, toSecond })
        {
            var refused = await harness.ReadItemAsync(letter, Ct);
            Assert.Equal((WorkItemStatus.Failed, AttemptErrors.Suppressed), (refused.Status, Assert.Single(refused.Attempts).Error?.Code));
        }
    }

    /// <summary>
    /// Two contacts of one address, a LinkedIn profile each. The responder records the stop for the one its brief names and,
    /// as its skill says, the same verdict of the same message for the other. Both are then refused on every channel; the
    /// reply counts once; and no scan after it wakes a second responder, or a manager.
    /// </summary>
    [Fact]
    public async Task A_stop_recorded_for_each_contact_of_the_address_counts_once_and_wakes_nobody_again()
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        var campaign = await store.CampaignAsync(pins: (Reader, "p_1"));
        await using (var db = harness.Open())
        {
            foreach (var contact in new[] { first, second })
            {
                await store.MemberAsync(contact, campaign);
                db.ContactChannels.Add(new ContactChannel { ContactId = contact.Id, Channel = "linkedin", Value = $"{Profile}-{contact.Id}", IsPrimary = true });
            }

            await db.SaveChangesAsync(Ct);
        }

        await store.StoreAsync(source, null, Page("c-1", Moved()));
        Assert.Equal((1, 1), (await harness.RespondAsync(Ct), await harness.SummonAsync(Ct)));
        var letters = new List<string>();
        await using (var db = harness.Open())
        {
            await db.WorkItems.ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, WorkItemStatus.Succeeded).SetProperty(item => item.FinishedAt, Noon), Ct);
            foreach (var contact in new[] { first, second })
            {
                await new ReplyService(db, new JournalWriter(harness.Clock)).RecordAsync(
                    ReplyLines.Request(campaign, contact, "t_501", "m-1", Stamp(Noon.AddHours(-3)), ReplyNature.OptOut) with { PluginId = Reader, Actor = new ActorRef(ActorType.Role, Responder.Role) },
                    Ct);
            }

            var elsewhere = new[] { await store.CampaignAsync(), await store.CampaignAsync() };
            foreach (var (contact, other) in new[] { first, second }.Zip(elsewhere))
            {
                await store.MemberAsync(contact, other);
                letters.Add(Letter(db, other, contact, LinkedIn));
            }

            await db.SaveChangesAsync(Ct);
        }

        Assert.Equal((0, 0), (await harness.RespondAsync(Ct), await harness.SummonAsync(Ct)));
        Assert.Empty(await harness.ClaimAsync(Ct));

        await using var check = harness.Open();
        var counted = await new ReplyCounts(check).CountAsync(new ReplyCountRequest([campaign.PublicId], Noon.AddDays(-1), Noon.AddDays(1)), Ct);
        Assert.Equal((1, 1), (counted.Total.Replies, counted.Total.Threads));
        Assert.Equal(1, await check.WorkItems.CountAsync(item => item.Role == Responder.Role, Ct));
        Assert.NotNull(await OptOuts.StandingAsync(check, first.Id, Ct));
        Assert.NotNull(await OptOuts.StandingAsync(check, second.Id, Ct));
        foreach (var letter in letters)
        {
            var refused = await harness.ReadItemAsync(letter, Ct);
            Assert.Equal((WorkItemStatus.Failed, AttemptErrors.Suppressed), (refused.Status, Assert.Single(refused.Attempts).Error?.Code));
        }
    }

    /// <summary>
    /// The campaign sends on its own to people who answered, and the other contact did: they were linked first, wrote, and
    /// were judged a person. Now both are linked and the person writes again. The line names the one the rule chooses; a
    /// letter to the other still waits for a person, since nobody has judged what was written last.
    /// </summary>
    [Fact]
    [Critical(Family.S2, "the automatic mode: a reply nobody judged holds every contact of the person")]
    public async Task An_automatic_letter_to_the_other_waits_while_nobody_has_judged_the_reply()
    {
        using var harness = new DispatchHarness(Noon);
        var (store, source, first, second) = await PairAsync(harness);
        var campaign = await store.CampaignAsync(pins: (Reader, "p_1"));
        await store.MemberAsync(first, campaign);
        await store.MemberAsync(second, campaign);
        await using (var db = harness.Open())
        {
            await db.ExternalIds.Where(pin => pin.ContactId == first.Id).ExecuteDeleteAsync(Ct);
        }

        await store.StoreAsync(source, null, Page("c-1", Moved(at: Noon.AddHours(-3))));
        string letter;
        await using (var db = harness.Open())
        {
            await new ReplyService(db, new JournalWriter(harness.Clock)).RecordAsync(
                ReplyLines.Request(campaign, second, "t_501", "m-1", Stamp(Noon.AddHours(-3)), ReplyNature.Person) with { PluginId = Reader },
                Ct);
            Pin(db, await db.Contacts.SingleAsync(contact => contact.Id == first.Id, Ct));
            letter = Letter(db, campaign, second);
            db.Preferences.Add(new Preference
            {
                Key = "send_mode.warm",
                Value = new JsonObject { ["mode"] = "automatic" },
                ValueHash = "sha256:" + new string('a', 64),
                UpdatedByType = ActorType.Human,
                UpdatedById = "ines",
                CreatedAt = Noon,
                UpdatedAt = Noon,
            });
            await db.SaveChangesAsync(Ct);
            var item = await db.WorkItems.Include(row => row.Campaign).SingleAsync(row => row.PublicId == letter, Ct);
            await new ReviewService(db, new JournalWriter(harness.Clock), TheClaimReadsEveryReview.Instance).ReviewAsync(
                new WorkItemReviewRequest(letter, ReviewSubject.Hash(item), ReviewResult.Passed, null, null, new ActorRef(ActorType.Human, "ada")), Ct);
        }

        await store.StoreAsync(source, "c-1", Page("c-2", Moved(at: Noon.AddHours(-1))));
        Assert.Equal([second.PublicId, first.PublicId], (await store.LinesAsync(campaign, JournalKinds.InboundReplyObserved)).Select(line => (string?)line.New!["contact_id"]));

        Assert.Empty(await harness.ClaimAsync(Ct));

        await using var check = harness.Open();
        Assert.Equal((ApprovalStatus.Pending, "awaiting_judgement"), await check.Approvals.Select(approval => ValueTuple.Create(approval.Status, approval.Reason)).SingleAsync(Ct));
    }

    /// <summary>
    /// The case's contacts, made in their order and pinned with the identifier in that order or the other way round, those it
    /// says in the campaign whose sequence the reply is in; the one the identifier is to name.
    /// </summary>
    private static async Task<Contact?> PinnedAsync(Func<JasonDbContext> open, Case @case, int? sequence = null)
    {
        await using var db = open();
        var store = new EventStoreFixture(open, new FixedClock(Noon));
        var contacts = @case.Holders.Select(ContactOf).ToList();
        var held = contacts.Zip(@case.Holders).ToList();
        foreach (var (contact, holder) in held)
        {
            db.Contacts.Add(contact);
            Campaign? campaign = null;
            if (holder.In is { } status)
            {
                campaign = WorkItemFactory.NewCampaign(status: status, now: Noon.AddDays(-2));
                db.CampaignContacts.Add(new CampaignContact { Campaign = campaign, Contact = contact, State = holder.State, AddedAt = Noon.AddDays(-1), UpdatedAt = Noon.AddDays(-1) });
            }

            if (holder.InReached is { } line)
            {
                db.CampaignContacts.Add(new CampaignContact { CampaignId = sequence!.Value, Contact = contact, State = line, AddedAt = Noon.AddDays(-1), UpdatedAt = Noon.AddDays(-1) });
            }

            await db.SaveChangesAsync(Ct);
            if (holder.Wrote is { } at)
            {
                await store.SentAsync(contact, campaign!, at: at);
            }

            if (holder.WroteElsewhere)
            {
                await store.SentAsync(contact, await store.CampaignAsync(live: false));
            }
        }

        foreach (var (contact, holder) in @case.LastPinnedFirst ? Enumerable.Reverse(held) : held)
        {
            Pin(db, contact, holder.Kind);
            await db.SaveChangesAsync(Ct);
        }

        return @case.Named is { } named ? contacts[named] : null;
    }

    private static Contact ContactOf(Holder holder)
    {
        var contact = new Contact { PublicId = PublicId.New("cnt"), FirstName = "Marta", CreatedAt = Noon, UpdatedAt = Noon, ArchivedAt = holder.Archived ? Noon : null };
        contact.Channels.AddRange(holder.Emails.Select((email, at) => new ContactChannel { Channel = "email", Value = email, IsPrimary = at == 0 && !holder.NoPrimary }));
        if (holder.LinkedIn is { } profile)
        {
            contact.Channels.Add(new ContactChannel { Channel = "linkedin", Value = profile, IsPrimary = true });
        }

        return contact;
    }

    private static void Pin(JasonDbContext db, Contact contact, string kind = "contact") => db.ExternalIds.Add(new ExternalId
    {
        ContactId = contact.Id,
        PluginId = Reader,
        Kind = kind,
        Value = Identifier,
        RecordedAt = Noon.AddDays(-2),
        RecordedByAttemptId = "att_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
    });

    /// <summary>
    /// The account, and two contacts of one address linked to one record there, the second stored with a character nobody sees
    /// and pinned first. The rule names the first.
    /// </summary>
    private static async Task<(EventStoreFixture Store, EventSource Source, Contact First, Contact Second)> PairAsync(DispatchHarness harness)
    {
        InboundSyncHarvestTests.Load(harness, TestPlugins.Loaded(Reader, operations: ["conversation.list", Responder.ReadOperation, "message.send"]));
        InboundSyncHarvestTests.RouteAll(harness, Reader);
        var store = new EventStoreFixture(harness.Open, harness.Clock);
        var source = await store.SourceAsync();
        var first = await PinnedAsync(harness.Open, new Case(0, Live, new Holder(Marked)) { LastPinnedFirst = true });
        await using var db = harness.Open();
        return (store, source, first!, await db.Contacts.SingleAsync(contact => contact.Id != first!.Id, Ct));
    }

    /// <summary>The same thread or event, on the channel given.</summary>
    private static JsonObject On(string channel, JsonObject said)
    {
        said["channel"] = channel;
        return said;
    }

    /// <summary>A page of the inbound read with one thread of the person's, which moved half an hour ago.</summary>
    private static JsonObject ReplyOn(string thread) =>
        InboundSyncHarvestTests.Page(InboundSyncHarvestTests.Thread(thread, Noon.AddMinutes(-30), contact: Identifier));

    /// <summary>The campaign whose conversations the inbound read lists.</summary>
    private static async Task<Campaign> CampaignOfAsync(DispatchHarness harness, WorkItem read)
    {
        await using var db = harness.Open();
        return await db.Campaigns.AsNoTracking().SingleAsync(campaign => campaign.Id == read.CampaignId, Ct);
    }

    /// <summary>Where the two contacts' lines stand in the campaign: null for one that is no member.</summary>
    private static async Task<(MembershipState? First, MembershipState? Second)> StatesAsync(JasonDbContext db, Campaign campaign, Contact first, Contact second)
    {
        var states = await db.CampaignContacts.AsNoTracking()
            .Where(member => member.CampaignId == campaign.Id)
            .ToDictionaryAsync(member => member.ContactId, member => (MembershipState?)member.State, Ct);
        return (states.GetValueOrDefault(first.Id), states.GetValueOrDefault(second.Id));
    }

    /// <summary>What an email and a LinkedIn message are sent with.</summary>
    private static JsonObject Email => new()
    {
        ["channel"] = "email",
        ["sender"] = new JsonObject { ["external_id"] = "snd-1", ["address"] = "sales@example.test" },
        ["message"] = new JsonObject { ["format"] = "email", ["subject"] = "Hello", ["body"] = "Hello again." },
    };

    private static JsonObject LinkedIn => new()
    {
        ["channel"] = "linkedin",
        ["sender"] = new JsonObject { ["external_id"] = "snd-2", ["address"] = "https://www.linkedin.com/in/ann-owner" },
        ["message"] = new JsonObject { ["format"] = "linkedin_message", ["body"] = "One more thought." },
    };

    /// <summary>A letter to the contact, queued, an email unless said otherwise; its id.</summary>
    private static string Letter(JasonDbContext db, Campaign campaign, Contact contact, JsonObject? input = null)
    {
        var item = WorkItemFactory.NewProviderOp(campaign, "message.send", Noon);
        (item.Campaign, item.CampaignId, item.ContactId) = (null, campaign.Id, contact.Id);
        item.Context = new JsonObject { [WorkItemService.InputKey] = input ?? Email };
        db.WorkItems.Add(item);
        return item.PublicId;
    }
}
