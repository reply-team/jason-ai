using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Contracts.Json;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Domain;
using Jason.Runtime.Persistence;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Replies;

/// <summary>
/// The reply a finished read of a conversation shows: the last message the other side wrote on the page a
/// <c>conversation.get</c> work item succeeded with. The one rule that goes from a read's <c>wi_</c> id to the reply, so
/// whatever takes a read in place of the reply's own name sees the same reply in it.
/// </summary>
/// <remarks>
/// <para>
/// It is read from the rows as they are stored, never from what a caller was answered. A succeeded item's result never
/// changes, so a read shows the same reply whenever it is asked. The plugin and the thread are those of the attempt that
/// succeeded, as its claim recorded them: an item may have run at more than one plugin, and its context may be edited while
/// an attempt runs, but what the page holds is what that attempt read. Whoever asked for the read, a person, a role, a run
/// or the runtime, it is taken.
/// </para>
/// <para>
/// The page has to end its thread, and says so itself (<c>has_more</c> false): the contract orders messages oldest first,
/// so a page that more follow may stop short of the latest reply. Every message after the last inbound one has to be
/// outbound: where the provider does not say whose one of them is, that message may be a later reply, so no reply is named.
/// A page further on in the thread is held to the same: it holds the thread's end, so the last inbound message on it is the
/// thread's last, and one that holds none shows no reply, though an earlier page may. The order is the provider's own, and
/// the messages' moments are not compared.
/// </para>
/// </remarks>
/// <param name="Plugin">The plugin the attempt that succeeded ran at.</param>
/// <param name="Thread">The provider's identifier of the thread that attempt was asked for.</param>
/// <param name="Channel">The thread's channel, in the operation's own words: <c>email</c>, <c>linkedin</c> or <c>other</c>.</param>
/// <param name="SentAt">When the message was sent, character for character as the read holds it; null where it holds no moment that can be read.</param>
/// <param name="Moment">The instant <paramref name="SentAt"/> names; null where that is.</param>
/// <param name="From">
/// Who wrote it as the provider says it: an address, or a display name where the channel has none, or null. What takes it
/// for an address takes <see cref="Address"/>, which holds it to the channel's rule.
/// </param>
public sealed record ReadReply(string Plugin, string Thread, string? Channel, string? SentAt, DateTimeOffset? Moment, string? From)
{
    private const string Inbound = "inbound";

    private const string Outbound = "outbound";

    /// <summary>What a moment is written with beside its digits.</summary>
    private const string MomentMarks = "-:.+TtZz";

    /// <summary>
    /// The address the reply came from: its writer as the channel's own rule keeps a value, which is the text a contact's
    /// channel and the do-not-contact register are compared by, whatever spelling the read holds. Null where the writer is
    /// given by no address of the channel: by a display name or not at all, or on a channel without a rule.
    /// </summary>
    public string? Address => ChannelHasRule ? ChannelRules.NormalizeValue(Channel!, From, out _) : null;

    /// <summary>Whether Jason has a rule for the channel's addresses; without one, no text there is known to be an address.</summary>
    public bool ChannelHasRule => Channel is { } channel && ChannelRules.IsKnown(channel);

    /// <summary>
    /// What a verdict calls a message by the moment it was sent: <c>at-</c> and the moment's text. A role that copies the
    /// text a read holds writes the same, so both are one reply.
    /// </summary>
    public static string NameAt(string moment) => "at-" + moment;

    /// <summary>
    /// The reply the read <paramref name="read"/> shows, or the refusal that says why it shows none.
    /// </summary>
    /// <param name="read">The read's <c>wi_</c> id, trimmed.</param>
    /// <param name="campaignId">The campaign the request is about, whose own read it has to be; null where the request is about none.</param>
    /// <exception cref="InvalidRequestException">
    /// <c>read_not_a_conversation</c>, <c>read_not_succeeded</c>, <c>read_not_whole</c> or <c>read_names_no_reply</c>. None
    /// repeats what the page holds.
    /// </exception>
    /// <exception cref="ValidationException">
    /// At <c>read</c>, where the name made of the message's moment is longer than <see cref="ReplyService.MaxIdentifierLength"/>
    /// or the moment is written with a character outside a moment's own.
    /// </exception>
    public static async Task<ReadReply> OfAsync(JasonDbContext db, string read, int? campaignId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(read);

        var item = (await Rows(db, read, campaignId).ToListAsync(ct).ConfigureAwait(false)).SingleOrDefault() ?? throw DomainErrors.ReadNotAConversation();
        if (item.Status != WorkItemStatus.Succeeded)
        {
            throw DomainErrors.ReadNotSucceeded(item.PublicId, item.Status);
        }

        // Every attempt a plugin answered says both; an item that says neither where nor what it read is no read of a thread.
        var attempt = item.Attempts.SingleOrDefault();
        var asked = (attempt?.ContextSnapshot[WorkItemService.InputKey] as JsonObject)?["thread"] as JsonObject;
        if (attempt?.Provenance?.PluginId is not { } plugin || Text(asked, "external_id") is not { } thread || string.IsNullOrWhiteSpace(thread))
        {
            throw DomainErrors.ReadNotAConversation();
        }

        if (item.Result is not JsonObject page || page["has_more"] is not JsonValue more || !more.TryGetValue<bool>(out var follow) || follow)
        {
            throw DomainErrors.ReadNotWhole(item.PublicId);
        }

        var messages = (page["messages"] as JsonArray ?? []).Select(message => message as JsonObject).ToList();
        var last = messages.FindLastIndex(message => Text(message, "direction") == Inbound);
        if (last < 0 || messages.Skip(last + 1).Any(message => Text(message, "direction") != Outbound))
        {
            throw DomainErrors.ReadNamesNoReply(item.PublicId);
        }

        var reply = messages[last];
        var sentAt = Text(reply, "sent_at");
        DateTimeOffset? moment = IsoMoment.TryRead(sentAt, out var at) ? at : null;
        if (moment is not null)
        {
            HoldName(sentAt!);
        }

        return new ReadReply(plugin, thread, Text(page["thread"] as JsonObject, "channel"), moment is null ? null : sentAt, moment, Text(reply, "from"));
    }

    /// <summary>
    /// Holds the name made of a moment to the length a verdict's <c>message_id</c> is held to, and to the characters the
    /// contract writes a moment in, in either case of its letters. Every answer a plugin gives passes; the reader of a
    /// moment also takes a space between the date and the time, which the contract does not.
    /// </summary>
    private static void HoldName(string sentAt)
    {
        if (NameAt(sentAt).Length > ReplyService.MaxIdentifierLength)
        {
            throw new ValidationException([new ErrorDetail("read", "too_long", string.Create(CultureInfo.InvariantCulture, $"The read gives the reply a moment too long to name it by: at- and the moment are at most {ReplyService.MaxIdentifierLength} characters, as message_id is. Make another read of the conversation, and name that one."))]);
        }

        if (!sentAt.All(character => char.IsAsciiDigit(character) || MomentMarks.Contains(character, StringComparison.Ordinal)))
        {
            throw new ValidationException([new ErrorDetail("read", "invalid", "The read gives the reply a moment written in another form than a name takes: a date, a T and a time with its offset, without spaces. Make another read of the conversation, and name that one.")]);
        }
    }

    /// <summary>The read by its id, of the campaign where one is given, with the attempt that succeeded: one row, or none.</summary>
    internal static IQueryable<WorkItem> Rows(JasonDbContext db, string read, int? campaignId) =>
        db.WorkItems
            .AsNoTracking()
            .Include(row => row.Attempts.Where(attempt => attempt.Status == AttemptStatus.Succeeded))
            .Where(row => row.PublicId == read
                && row.Kind == WorkItemKind.ProviderOp
                && row.Operation == Responder.ReadOperation
                && (campaignId == null || row.CampaignId == campaignId));

    private static string? Text(JsonObject? holder, string member) =>
        holder?[member] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
