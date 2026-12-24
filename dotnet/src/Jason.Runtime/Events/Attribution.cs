using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Runtime.Persistence;
using Jason.Runtime.Routing;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Events;

/// <summary>One campaign an event was found to concern, by the rule that found it.</summary>
/// <param name="CampaignId">The campaign.</param>
/// <param name="Rule">One of <see cref="EventAttributionRules"/>.</param>
/// <param name="SaidFrom">
/// The moment before which the event is history to the campaign beside its own <c>events_from</c>: when the person the
/// contact rule found it by joined the campaign. Null for the campaign rule.
/// </param>
public sealed record Attributed(int CampaignId, string Rule, DateTime? SaidFrom = null);

/// <summary>A campaign holding a provider's identifier pinned at the plugin a page was read from.</summary>
public sealed record CampaignPin(int CampaignId, string Value);

/// <summary>A contact holding a provider's identifier pinned at the plugin a page was read from.</summary>
public sealed record ContactPin(int ContactId, string ContactPublicId, string Value);

/// <summary>
/// A person as a read names them: the provider's identifier, the channel of the thread or the event, null where it says
/// none, the moment the thread moved or the event happened, in UTC, the campaign whose sequence it is in, by its internal
/// key, null outside one, and the thread, null where an event names none.
/// </summary>
public readonly record struct ProviderPerson(string Identifier, string? Channel, DateTime At, int? Reached, string? Thread);

/// <summary>
/// A contact's local membership — any state but <c>excluded</c> — in a campaign that is not archived, of a contact that
/// is not archived, and since when.
/// </summary>
public sealed record ContactMembership(int ContactId, int CampaignId, DateTime AddedAt);

/// <summary>
/// The pins a page's events can be found by, read once before anything is written: those of the plugin the page was read
/// from, for the identifiers the page names. The campaigns holding one; the one contact each person the page names is
/// (<see cref="ContactPinRule"/>), by all the read says of them; and the local memberships of those contacts. Campaigns that
/// are archived are not among them — what is over is told nothing — and a value kept only as a divergence beside a pin is
/// not a pin.
/// </summary>
public sealed record PinFacts(IReadOnlyList<CampaignPin> Campaigns, IReadOnlyDictionary<ProviderPerson, ContactPin> Contacts, IReadOnlyList<ContactMembership> Members)
{
    /// <summary>The person an event names, by the identifier the provider gave; nobody where it gave none, or one that names nobody.</summary>
    public ContactPin? ContactOf(ReadEvent read)
    {
        return PersonOf(read, Campaigns) is { } person ? Contacts.GetValueOrDefault(person) : null;
    }

    /// <summary>
    /// The person an event names, as <see cref="ContactPinRule"/> is asked about them; null where the provider gave no
    /// identifier. The campaign whose sequence it is in is the one the campaign rule finds by <paramref name="campaigns"/>, the
    /// pins the page's events are read with, so it costs no read of its own.
    /// </summary>
    public static ProviderPerson? PersonOf(ReadEvent read, IReadOnlyList<CampaignPin> campaigns)
    {
        ArgumentNullException.ThrowIfNull(read);
        return read.Contact is { } identifier
            ? new ProviderPerson(
                identifier,
                read.Channel,
                read.OccurredAt.UtcDateTime,
                read.Campaign is { } value ? CampaignPinRule.SoleHolder(campaigns, value) : null,
                read.Text("thread"))
            : null;
    }
}

/// <summary>
/// Which campaigns an event concerns. A list, so that an event may concern several; deterministic, reading identifiers
/// and pins and nothing an event says about anything. A list that names one campaign twice — two rules that both find it
/// — is one campaign to the store, which keeps the first.
/// </summary>
public interface IEventAttribution
{
    IReadOnlyList<Attributed> Attribute(ReadEvent read, PinFacts pins);
}

/// <summary>
/// The campaign rule: an event reaches a campaign by the provider's campaign identifier it names, when exactly one
/// campaign holds that identifier pinned at the event's plugin — and by nothing else: not a route, not a tag, not a name.
/// None or more than one, and this rule finds nobody.
/// </summary>
public sealed class CampaignPinAttribution : IEventAttribution
{
    public IReadOnlyList<Attributed> Attribute(ReadEvent read, PinFacts pins)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(pins);
        if (read.Campaign is not { } value)
        {
            return [];
        }

        return CampaignPinRule.SoleHolder(pins.Campaigns, value) is { } campaign ? [new Attributed(campaign, EventAttributionRules.CampaignPin)] : [];
    }
}

/// <summary>
/// The campaign-pin rule in its two halves: which campaigns hold a provider campaign's identifier pinned at a plugin, and
/// which one of them, if exactly one does, an event naming it reaches. One rule, read by the store when it attributes an
/// event and by the inbound read when it decides whether a campaign can be left to the events, so the two cannot come to
/// disagree about which campaign an event would reach.
/// </summary>
public static class CampaignPinRule
{
    /// <summary>The kind of pin that names a campaign at a plugin.</summary>
    public const string Kind = "campaign";

    /// <summary>
    /// The campaigns holding any of these values pinned at the plugin. A campaign that is archived is told nothing and is
    /// not among them, and a value kept only as a divergence beside a pin is not a pin.
    /// </summary>
    public static async Task<List<CampaignPin>> HoldersAsync(JasonDbContext db, string pluginId, IReadOnlyCollection<string> values, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
        {
            return [];
        }

        return await db.ExternalIds
            .AsNoTracking()
            .Where(pin => pin.PluginId == pluginId
                && pin.Kind == Kind
                && pin.CampaignId != null
                && values.Contains(pin.Value)
                && pin.Campaign!.Status != CampaignStatus.Archived)
            .Select(pin => new CampaignPin(pin.CampaignId!.Value, pin.Value))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Whether an event naming the campaign's provider campaign at the plugin would reach it: the campaign is the one, of
    /// those not archived, holding that identifier pinned there. The inbound read asks this before it leaves a campaign
    /// to the events; the store attributes by the same two halves.
    /// </summary>
    public static async Task<bool> ReachesAsync(JasonDbContext db, string pluginId, int campaignId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var values = await db.ExternalIds
            .AsNoTracking()
            .Where(pin => pin.CampaignId == campaignId && pin.PluginId == pluginId && pin.Kind == Kind)
            .Select(pin => pin.Value)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var holders = await HoldersAsync(db, pluginId, values, ct).ConfigureAwait(false);
        return values.Any(value => SoleHolder(holders, value) == campaignId);
    }

    /// <summary>The one campaign holding the value among these pins, or null when none does or more than one does.</summary>
    public static int? SoleHolder(IReadOnlyList<CampaignPin> pins, string value)
    {
        ArgumentNullException.ThrowIfNull(pins);
        var pinned = pins
            .Where(pin => string.Equals(pin.Value, value, StringComparison.Ordinal))
            .Select(pin => pin.CampaignId)
            .Distinct()
            .Take(2)
            .ToList();
        return pinned.Count == 1 ? pinned[0] : null;
    }
}

/// <summary>
/// The contact-pin rule: which one contact, if any, an identifier of the provider's names at a plugin. One function, read
/// by the store for the person an event names and by the inbound read for the person a thread is with, so the two cannot
/// come to disagree about whose a reply is.
/// </summary>
/// <remarks>
/// <para>
/// It is the one contact pinned with the identifier, on any channel. Where several are, an email thread's identifier names
/// one of them, and only if every one of them, an archived one included, would be written to at one email address: the
/// address the claim reads (<see cref="CanonicalInput.Reachable"/>), compared by its key
/// (<see cref="ChannelRules.KeyOfStored"/>), as the do-not-contact register compares it, so a stop of that address, recorded
/// for the one named, refuses every later email to the others too.
/// </para>
/// <para>
/// Which one, in this order: one that is not archived; then, on a thread outside a sequence, a local member of an active
/// campaign that already holds the thread as its own; then a local member of the campaign whose sequence the thread is in;
/// then one to whom exactly one campaign had written by the moment the read gives, where it is active and holds them; then
/// a local member of any campaign that is not archived; then the first made.
/// </para>
/// <para>
/// A reply in a sequence is its campaign's, whichever contact it names, and pauses a line only of that campaign's own member:
/// so its member comes first, or a letter it holds for them would go while nobody has read the reply. The campaign is what
/// the writer already knows, given with the question. A reply outside a sequence is heard only where the one named is a
/// member, and wakes a responder at once only in a campaign that holds the thread as its own (<see cref="CampaignOwnThreads"/>)
/// or, on a thread none holds, where one campaign alone had written to them and is not paused. So the second keeps a thread
/// where it is, whoever has written to either since, and the fourth asks what the events store marks <c>campaign_own</c> by,
/// with the same read (<see cref="SoleSenders"/>) and at the same moment.
/// </para>
/// <para>
/// Whichever read finds a move names the same contact, and a letter that went after it changes nothing. A later move may
/// name another, once one of them is archived, joins a campaign or leaves one, or a campaign is paused or live again; or, on
/// a thread no campaign holds, once one of them is written to by another.
/// </para>
/// <para>
/// Otherwise it names nobody. Two addresses may be two people, and a contact with no email, or with a text the rule refuses,
/// has no address to compare. On a channel that is not email the address says nothing of who wrote: the one it would name
/// may hold no value there, or somebody else's. Nothing is merged and no pin changes, and what the others are members of, or
/// were sent, is not read as the named one's.
/// </para>
/// </remarks>
public static class ContactPinRule
{
    /// <summary>The kind of pin that names a person at a plugin.</summary>
    private const string Kind = "contact";

    /// <summary>
    /// The contact each of these people is at the plugin; one whose identifier names nobody is not there. A value kept only
    /// as a divergence beside a pin is not a pin. Addresses, memberships and who wrote are read only for contacts that share
    /// an identifier an email thread names, and whose own the thread is only where it is outside a sequence too, so a page
    /// where nobody shares one costs the one read of the pins.
    /// </summary>
    public static async Task<IReadOnlyDictionary<ProviderPerson, ContactPin>> NamedAsync(
        JasonDbContext db,
        string pluginId,
        IEnumerable<ProviderPerson> people,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(people);
        var named = new Dictionary<ProviderPerson, ContactPin>();
        var asked = people.Distinct().ToList();
        if (asked.Count == 0)
        {
            return named;
        }

        var values = asked.Select(person => person.Identifier).Distinct(StringComparer.Ordinal).ToList();
        var pins = await db.ExternalIds
            .AsNoTracking()
            .Where(pin => pin.PluginId == pluginId && pin.Kind == Kind && pin.ContactId != null && values.Contains(pin.Value))
            .Select(pin => new ContactPin(pin.ContactId!.Value, pin.Contact!.PublicId, pin.Value))
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var held = pins.ToLookup(pin => pin.Value, StringComparer.Ordinal);
        var shared = asked.Where(person => OnEmail(person) && held[person.Identifier].Count() > 1).ToList();
        var sharing = shared.SelectMany(person => held[person.Identifier]).Select(pin => pin.ContactId).Distinct().ToList();
        var contacts = sharing.Count == 0
            ? []
            : await db.Contacts
                .AsNoTracking()
                .Include(contact => contact.Channels)
                .Where(contact => sharing.Contains(contact.Id))
                .Select(contact => new Holder(
                    contact,
                    contact.Memberships
                        .Where(member => member.State != MembershipState.Excluded && member.Campaign!.Status != CampaignStatus.Archived)
                        .Select(member => new Place(member.CampaignId, member.Campaign!.Status == CampaignStatus.Active, member.AddedAt, member.Campaign!.EventsFrom))
                        .ToList()))
                .ToDictionaryAsync(holder => holder.Contact.Id, ct)
                .ConfigureAwait(false);
        var written = await SoleSenders.OfAsync(db, pluginId, sharing, ct).ConfigureAwait(false);
        var owned = await CampaignOwnThreads.OfAsync(
            db,
            pluginId,
            [.. contacts.Values.SelectMany(holder => holder.Campaigns).Where(place => place.Active).Select(place => place.CampaignId).Distinct()],
            [.. shared.Select(OutsideASequence).OfType<string>().Distinct(StringComparer.Ordinal)],
            ct).ConfigureAwait(false);

        foreach (var person in asked)
        {
            var holders = held[person.Identifier].ToList();
            var one = holders switch
            {
                [var alone] => alone.ContactId,
                _ when OnEmail(person) => OneOf([.. holders.Select(pin => contacts[pin.ContactId])], written, owned, person),
                _ => null,
            };
            if (holders.Find(pin => pin.ContactId == one) is { } pin)
            {
                named.Add(person, pin);
            }
        }

        return named;
    }

    /// <summary>Whether the person is named on an email thread, where one address makes several contacts one person.</summary>
    private static bool OnEmail(ProviderPerson person) => string.Equals(person.Channel, ChannelRules.Email, StringComparison.Ordinal);

    /// <summary>The thread the person is named on, where it is outside a sequence; null in one, or where none is named.</summary>
    private static string? OutsideASequence(ProviderPerson person) => person.Reached is null ? person.Thread : null;

    /// <summary>
    /// Which of several contacts pinned with one identifier it names for the person asked about, by internal key; null where
    /// they are not one person.
    /// </summary>
    private static int? OneOf(IReadOnlyList<Holder> holders, SoleSenders.Written written, HashSet<(int CampaignId, string Thread)> owned, ProviderPerson person) =>
        holders.Select(holder => AddressKey(holder.Contact)).Distinct(StringComparer.Ordinal).ToList() is [not null]
            ? holders
                .OrderBy(holder => holder.Contact.ArchivedAt is not null)
                .ThenBy(holder => !(OutsideASequence(person) is { } thread && holder.Campaigns.Any(place => place.IsToldOf(person.At) && owned.Contains((place.CampaignId, thread)))))
                .ThenBy(holder => person.Reached is { } reached && !holder.Campaigns.Any(place => place.CampaignId == reached))
                .ThenBy(holder => !(written.SoleBefore(holder.Contact.Id, person.At) is { } wrote && holder.Campaigns.Any(place => place.CampaignId == wrote && place.Active)))
                .ThenBy(holder => holder.Campaigns.Count == 0)
                .ThenBy(holder => holder.Contact.Id)
                .First().Contact.Id
            : null;

    /// <summary>
    /// One of several contacts pinned with one identifier, and the campaigns that are not archived they are a local member
    /// of, in any state but <c>excluded</c>: what the contact rule reaches a campaign by.
    /// </summary>
    private sealed record Holder(Contact Contact, List<Place> Campaigns);

    /// <summary>A campaign a contact is a member of, and whether it is active: a paused one, or a draft, reads no reply.</summary>
    private sealed record Place(int CampaignId, bool Active, DateTime AddedAt, DateTime? EventsFrom)
    {
        /// <summary>
        /// Whether the campaign is told of a message of this moment from the person: it is active, and neither its first event
        /// nor their joining it is later. One it is not told of stays with nobody by the campaign's holding the thread.
        /// </summary>
        public bool IsToldOf(DateTime moment) => Active && AddedAt <= moment && EventsFrom <= moment;
    }

    /// <summary>The key of the email address the claim would write to the contact at, or null where it has none.</summary>
    private static string? AddressKey(Contact contact) =>
        CanonicalInput.Reachable(contact, ChannelRules.Email) is { } email ? ChannelRules.KeyOfStored(email.Channel, email.Value) : null;
}

/// <summary>
/// The contact rule: an event reaches every campaign that is not archived and holds, as a local member, the contact the
/// event's contact identifier names at the event's plugin (<see cref="ContactPinRule"/>) — each said from when the person
/// joined it. Nothing else about the person counts: a contact pinned at another plugin, a value kept as a divergence, an
/// identifier that names nobody, an excluded membership and an archived contact all find nobody.
/// </summary>
public sealed class ContactPinAttribution : IEventAttribution
{
    public IReadOnlyList<Attributed> Attribute(ReadEvent read, PinFacts pins)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(pins);
        if (pins.ContactOf(read) is not { } contact)
        {
            return [];
        }

        return
        [
            .. pins.Members
                .Where(member => member.ContactId == contact.ContactId)
                .OrderBy(member => member.CampaignId)
                .Select(member => new Attributed(member.CampaignId, EventAttributionRules.ContactPin, member.AddedAt)),
        ];
    }
}

/// <summary>
/// Rules asked in their order, the first that finds any campaign deciding alone: a later rule is asked only where every
/// rule before it found nobody, so it is never a second audience beside a campaign already found.
/// </summary>
/// <remarks>
/// A message the account sent is found by the campaign rule alone, decided here once for every rule the sequence holds,
/// so that no rule after it can place a send by anything else. The person's rule is there for what no provider campaign
/// places, a direct email's reply, and for a send that audience is wrong: a direct send of one campaign to a person who is
/// also in another would read as the other's. A send that names no provider campaign, or one no sole campaign holds,
/// reaches no campaign.
/// </remarks>
public sealed class EventAttributionSequence(params IEventAttribution[] rules) : IEventAttribution
{
    /// <summary>The rules a send is asked by: the campaign rule, wherever the sequence holds it, and nothing else.</summary>
    private readonly IEventAttribution[] _forSends = [.. rules.OfType<CampaignPinAttribution>()];

    /// <summary>
    /// The rules of this version: the campaign rule, then the contact rule. A sequence's event is the campaign's that runs
    /// the sequence, as the inbound read, which lists a campaign's own threads, holds it; the person's campaigns are reached
    /// by an event that names no provider campaign, or one no live campaign or more than one holds.
    /// </summary>
    public static EventAttributionSequence OfThisVersion() => new(new CampaignPinAttribution(), new ContactPinAttribution());

    public IReadOnlyList<Attributed> Attribute(ReadEvent read, PinFacts pins)
    {
        ArgumentNullException.ThrowIfNull(read);
        foreach (var rule in read.Kind == ReadEvent.MessageSent ? _forSends : rules)
        {
            var found = rule.Attribute(read, pins);
            if (found.Count > 0)
            {
                return found;
            }
        }

        return [];
    }
}
