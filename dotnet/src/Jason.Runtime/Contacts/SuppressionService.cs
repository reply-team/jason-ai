using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Contracts.Ids;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Replies;
using Jason.Runtime.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Contacts;

/// <summary>
/// The do-not-contact list, global across campaigns and scoped to one channel: opting out of email is not
/// opting out of LinkedIn. Entries are keyed by the normalized value, so a suppression matches however the
/// address was typed the next time somebody imports it.
/// </summary>
public sealed class SuppressionService(JasonDbContext db, JournalWriter journal, TimeProvider clock) : ISuppressionCheck
{
    /// <summary>
    /// Whether this address is out of reach, asked of the caller's own context: the claim asks inside its
    /// transaction, and the entries are keyed by the normalized value, which is also how a channel is stored. The register
    /// is asked for the value's key as well as for the text it stands as, two reads of its one index: a start keys what an
    /// earlier rule stored, and a value that is not its own key all the same is stopped by the entry for what it names.
    /// </summary>
    public Task<bool> IsSuppressedAsync(JasonDbContext context, string channel, string value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var key = KeyOf(channel, value);
        return context.Suppressions.AnyAsync(
            suppression => suppression.Channel == channel && (suppression.Value == value || suppression.Value == key),
            cancellationToken);
    }

    /// <summary>
    /// Idempotent: an existing pair answers with the entry that is already there and writes no second chronicle line. That
    /// holds of a pair another writer — an opt-out's stop, a bounce's — puts on the register between this one's read and its
    /// save: the register's index of a pair refuses the save, and the add answers the entry that writer saved, with nothing
    /// it staged left on the context. A channel no contact has and Jason has no rule for is refused, since an entry there
    /// stops nothing while it looks like one that does; a pair already on the register is answered before that is asked. A
    /// value the channel's rule refuses is refused, but for one a contact holds as it stands
    /// (<see cref="HeldAsItStandsAsync"/>). A read given in place of the pair names it (<see cref="OfTheReplyAsync"/>), and
    /// from there on the add is the same.
    /// </summary>
    public async Task<SuppressionDto> AddAsync(SuppressionAddRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var actor = Actors.Resolve(request.Actor);
        var errors = new ValidationErrors();
        string? channel;
        string? value;
        if (request.Read is not null)
        {
            (channel, value) = await OfTheReplyAsync(request, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var named = ChannelRules.NormalizeChannelName(request.Channel, out _);
            var held = named is null ? null : await HeldAsItStandsAsync(named, request.Value, cancellationToken).ConfigureAwait(false);
            (channel, value) = held is not null ? (named, held) : Normalize(request.Channel, request.Value, errors);
        }

        if (channel is not null && value is not null
            && await FindAsync(channel, value, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return ToDto(existing);
        }

        if (channel is not null && !await StopsSomebodyAsync(channel, cancellationToken).ConfigureAwait(false))
        {
            errors.Add(
                "channel",
                "unknown",
                $"Jason knows no channel '{channel}': channel is email, phone, whatsapp or linkedin, or one that a contact here already has. An entry stops one value of one channel, never a whole domain. Where the channel is a contact's own, the contact comes first.");
        }

        errors.ThrowIfAny();

        var suppression = Stage(db, journal, clock.GetUtcNow().UtcDateTime, actor, channel!, value!, request.Reason, out var line);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException failure) when (HeldFirstElsewhere(failure))
        {
            // The save was refused whole, so neither the entry nor its line is in the database; they are let go of here so
            // the context, which a request scope may ask again, saves nothing of this add later.
            db.Entry(suppression).State = EntityState.Detached;
            db.Entry(line).State = EntityState.Detached;
            var first = await FindAsync(channel!, value!, cancellationToken).ConfigureAwait(false);
            // A pair lifted again between the refusal and this read leaves nothing to answer: a lost race, a 409 as for any
            // other, not a failure of the runtime.
            return first is null ? throw DomainErrors.ConcurrentUpdate() : ToDto(first);
        }

        return ToDto(suppression);
    }

    /// <summary>
    /// Puts each pair on the register that is not on it yet, in the caller's change set and unsaved, so the entries commit
    /// with the act that made them or not at all: the same entry and the same <c>suppression_added</c> line as
    /// <see cref="AddAsync"/> writes, and none for a pair already there. The values are a stored channel's, each registered
    /// under its key, or as it stands where the rule now refuses it; each entry is dated <paramref name="at"/>, the act's moment.
    /// No channel is refused here: a stop the runtime owes is written whatever its channel is called.
    /// </summary>
    internal static async Task<int> StageAsync(
        JasonDbContext db,
        JournalWriter journal,
        DateTime at,
        ActorRef actor,
        IEnumerable<(string Channel, string Value)> pairs,
        string reason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var staged = 0;
        foreach (var (channel, value) in pairs.Select(pair => (pair.Channel, Value: KeyOf(pair.Channel, pair.Value))).Distinct())
        {
            var held = await db.Suppressions.AnyAsync(s => s.Channel == channel && s.Value == value, cancellationToken).ConfigureAwait(false);
            if (!held)
            {
                Stage(db, journal, at, actor, channel, value, reason);
                staged++;
            }
        }

        return staged;
    }

    /// <summary>
    /// Whether a save was refused because a pair it puts on the register is already there — put there by another writer
    /// that read the register before this one saved and saved first. Only the register's one index of a pair answers yes;
    /// any other refusal, of this table or another, is not this one. A writer that stages an entry in an act's change set
    /// decides that act once more, and the pair it finds held is "already on the register".
    /// </summary>
    public static bool HeldFirstElsewhere(DbUpdateException failure) =>
        failure?.InnerException is SqliteException { SqliteErrorCode: 19 } refused
        && refused.Message.Contains(OnePairRefused, StringComparison.Ordinal);

    /// <summary>What SQLite says when the register's index of a pair refuses an entry.</summary>
    private const string OnePairRefused = "UNIQUE constraint failed: suppressions.channel, suppressions.value";

    private static Suppression Stage(JasonDbContext db, JournalWriter journal, DateTime at, ActorRef actor, string channel, string value, string? reason) =>
        Stage(db, journal, at, actor, channel, value, reason, out _);

    private static Suppression Stage(JasonDbContext db, JournalWriter journal, DateTime at, ActorRef actor, string channel, string value, string? reason, out JournalEntry line)
    {
        var suppression = new Suppression
        {
            PublicId = PublicId.New("sup"),
            Channel = channel,
            Value = value,
            Reason = reason,
            CreatedAt = at,
        };

        db.Suppressions.Add(suppression);

        // The chronicle is authoritative domain history a role reads, not a log line: what was suppressed is
        // the whole point of the entry, so the value belongs in it.
        line = journal.Append(db, actor, JournalKinds.SuppressionAdded, campaign: null, key: channel, updated: Pair(channel, value), reason: reason);
        return suppression;
    }

    /// <summary>
    /// Lifting a suppression is a deliberate act, so the reason is mandatory; removing nothing is still a 200. An entry may be
    /// named by its id in place of its channel and its value; an id names one entry, so one that names none is a 404.
    /// </summary>
    public async Task<SuppressionRemovedDto> RemoveAsync(SuppressionRemoveRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var actor = Actors.Resolve(request.Actor);
        var errors = new ValidationErrors();
        Suppression? left = null;
        string? channel = null;
        string? value = null;
        if (request.EntryId is null)
        {
            var named = ChannelRules.NormalizeChannelName(request.Channel, out _);
            left = named is null ? null : await LeftAsItStoodAsync(named, request.Value, cancellationToken).ConfigureAwait(false);
            (channel, value) = left is not null ? (named, left.Value) : Normalize(request.Channel, request.Value, errors);
        }
        else if (string.IsNullOrWhiteSpace(request.EntryId))
        {
            errors.Add("entry_id", "invalid", "entry_id is the sup_ id of an entry on the do-not-contact list, or is left out.");
        }
        else if (request.Channel is not null || request.Value is not null)
        {
            errors.Add("entry_id", "conflict", "entry_id names the entry alone: give it, or channel and value, not both.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            errors.Add("reason", "required", "reason is required: putting somebody back in reach has to be explainable later.");
        }

        errors.ThrowIfAny();

        var existing = request.EntryId is not null
            ? await LoadAsync(request.EntryId, cancellationToken).ConfigureAwait(false)
            : left ?? await FindAsync(channel!, value!, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return new SuppressionRemovedDto(channel!, value!, false);
        }

        db.Suppressions.Remove(existing);
        if (await LeftBesideAsync(existing, cancellationToken).ConfigureAwait(false) is { } beside)
        {
            // One entry is lifted, not the stop another makes: that one reads the same on the list, and takes the key now
            // rather than at the next start, so between the two nobody is written to whom the list still names.
            beside.Value = existing.Value;
        }

        journal.Append(db, actor, JournalKinds.SuppressionRemoved, campaign: null, key: existing.Channel, updated: Pair(existing.Channel, existing.Value), reason: request.Reason);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new SuppressionRemovedDto(existing.Channel, existing.Value, true);
    }

    public async Task<Page<SuppressionDto>> ListAsync(SuppressionListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new ValidationErrors();
        string? channel = null;
        string? value = null;
        if (!string.IsNullOrWhiteSpace(request.Channel))
        {
            channel = ChannelValidation.Name(request.Channel, "channel", errors);
        }

        if (!string.IsNullOrWhiteSpace(request.Value))
        {
            if (string.IsNullOrWhiteSpace(request.Channel))
            {
                // A value has no canonical form until its channel says which rule normalizes it.
                errors.Add("value", "invalid", "value narrows a channel; send channel as well.");
            }
            else if (channel is not null)
            {
                value = await LeftAsItStoodAsync(channel, request.Value, cancellationToken).ConfigureAwait(false) is { } left
                    ? left.Value
                    : await HeldAsItStandsAsync(channel, request.Value, cancellationToken).ConfigureAwait(false)
                        ?? ChannelValidation.Value(channel, request.Value, "value", errors);
            }
        }

        errors.ThrowIfAny();
        var limit = Paging.ResolveLimit(request.Limit);
        var after = Paging.DecodeCursor(request.Cursor);

        var query = db.Suppressions.AsQueryable();
        if (channel is not null)
        {
            query = query.Where(suppression => suppression.Channel == channel);
        }

        if (value is not null)
        {
            query = query.Where(suppression => suppression.Value == value);
        }

        if (after is not null)
        {
            query = query.Where(suppression => string.Compare(suppression.PublicId, after) > 0);
        }

        var fetched = await query.OrderBy(suppression => suppression.PublicId).Take(limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return Paging.ToPage(fetched, limit, suppression => suppression.PublicId, ToDto);
    }

    /// <summary>The key of a stored channel's value, or the value as it stands where the rule now refuses it.</summary>
    private static string KeyOf(string channel, string value) => ChannelRules.KeyOfStored(channel, value) ?? value;

    /// <summary>Both parts are required; the channel decides the rule the value is normalized with.</summary>
    private static (string? Channel, string? Value) Normalize(string? rawChannel, string? rawValue, ValidationErrors errors)
    {
        var channel = ChannelValidation.Name(rawChannel, "channel", errors);

        // Without a usable channel there is no rule to normalize the value with, but a missing value is still
        // reported: one round trip has to name every problem the payload has.
        var value = channel is null
            ? Missing(rawValue, errors)
            : ChannelValidation.Value(channel, rawValue, "value", errors);

        return (channel, value);
    }

    private static string? Missing(string? rawValue, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            errors.Add("value", "required", "value is required.");
        }

        return null;
    }

    /// <summary>
    /// The channel and the value a read names: the address its reply came from (<see cref="ReadReply.Address"/>), or, by
    /// email, the writer's text as it stands where the rule refuses it and a contact holds exactly that, as for a value given
    /// by hand. The read may be of any campaign, since the register is the installation's. A writer given by no address is
    /// refused, on every other channel whatever a contact holds, where a value given by hand may be taken: what a read holds
    /// there may as well be a name, and an entry for a name does not stop whoever wrote and looks like one that does.
    /// </summary>
    private async Task<(string Channel, string Value)> OfTheReplyAsync(SuppressionAddRequest request, CancellationToken cancellationToken)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(request.Read))
        {
            errors.Add("read", "invalid", "read is the wi_ id of the read Jason made of a conversation, or is left out.");
        }
        else if (request.Channel is not null || request.Value is not null)
        {
            errors.Add("read", "conflict", "read names the channel and the value itself: give it, or channel and value, not both.");
        }

        errors.ThrowIfAny();
        var read = request.Read!.Trim();
        var reply = await ReadReply.OfAsync(db, read, campaignId: null, cancellationToken).ConfigureAwait(false);
        var value = reply.Address;
        if (value is null && reply.Channel == ChannelRules.Email)
        {
            value = await HeldAsItStandsAsync(reply.Channel!, reply.From, cancellationToken).ConfigureAwait(false);
        }

        return (reply.Channel!, value ?? throw DomainErrors.ReadNamesNoAddress(read));
    }

    /// <summary>The entry by its id, or the 404 the caller is owed.</summary>
    private async Task<Suppression> LoadAsync(string publicId, CancellationToken cancellationToken)
    {
        var id = publicId.Trim();
        return await db.Suppressions.SingleOrDefaultAsync(entry => entry.PublicId == id, cancellationToken).ConfigureAwait(false)
            ?? throw DomainErrors.SuppressionNotFound(id);
    }

    /// <summary>
    /// The entry kept under exactly the text given, trimmed, looked up before the channel's rule is asked anything: the text
    /// is keyed, and the key looked up, only where no entry holds the text itself. So an entry the start that re-keyed the
    /// register left as it stood — beside the entry holding its key, or under a text the rule now refuses, whatever it
    /// refuses it for — is listed and lifted by its own text, and lifting it leaves the entry holding the key, and the stop
    /// it makes, where they are. A text that is its own key finds the entry holding it on this step. Null where nothing was
    /// given or no entry holds the text.
    /// </summary>
    private async Task<Suppression?> LeftAsItStoodAsync(string channel, string? raw, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(raw) ? null : await FindAsync(channel, raw.Trim(), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// The value to ask the register about, and to put on it, for a text the channel's rule refuses while a contact, archived
    /// or not, holds exactly that text: stored before the rule refused it, it is still the address the claim hands on, so it
    /// is one a person can stop, and see on the register, by that text. It is the value a stop of the runtime's own takes, the
    /// text as it stands. Null where the rule takes the text, and where no contact holds it: such an entry would stop nobody.
    /// </summary>
    private async Task<string?> HeldAsItStandsAsync(string channel, string? raw, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(raw) || ChannelRules.NormalizeValue(channel, raw, out _) is not null)
        {
            return null;
        }

        var text = raw.Trim();
        return await db.ContactChannels.AnyAsync(held => held.Channel == channel && held.Value == text, cancellationToken).ConfigureAwait(false)
            ? KeyOf(channel, text)
            : null;
    }

    /// <summary>
    /// The earliest entry left beside this one whose address reads the same: made before the characters nobody sees were
    /// dropped, and left with them by the start that found its key held. An email address's alone, since only those are
    /// keyed at every start; and only a text that may differ from its key is read, the rest passed over in the index.
    /// </summary>
    private async Task<Suppression?> LeftBesideAsync(Suppression entry, CancellationToken cancellationToken)
    {
        if (entry.Channel != ChannelRules.Email)
        {
            return null;
        }

        var others = await db.Suppressions
            .Where(other => other.Channel == ChannelRules.Email && other.Id != entry.Id && EF.Functions.Glob(other.Value, StoredEmailKeys.MayDifferFromItsKey))
            .OrderBy(other => other.CreatedAt)
            .ThenBy(other => other.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return others.Find(other => KeyOf(other.Channel, other.Value) == entry.Value);
    }

    /// <summary>
    /// Whether an entry on this channel could stop anybody: it is one of the four with a rule, or a stored contact has it,
    /// an archived one included. The contacts are asked by the channel's half of their (channel, value) index.
    /// </summary>
    private async Task<bool> StopsSomebodyAsync(string channel, CancellationToken cancellationToken) =>
        ChannelRules.IsKnown(channel)
        || await db.ContactChannels.AnyAsync(held => held.Channel == channel, cancellationToken).ConfigureAwait(false);

    private Task<Suppression?> FindAsync(string channel, string value, CancellationToken cancellationToken) =>
        db.Suppressions.FirstOrDefaultAsync(suppression => suppression.Channel == channel && suppression.Value == value, cancellationToken);

    private static JsonObject Pair(string channel, string value) => new() { ["channel"] = channel, ["value"] = value };

    private static SuppressionDto ToDto(Suppression suppression) =>
        new(suppression.PublicId, suppression.Channel, suppression.Value, suppression.Reason, ContactMapper.ToOffset(suppression.CreatedAt));
}
