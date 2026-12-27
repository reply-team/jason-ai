using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Runtime.Configuration;
using Jason.Runtime.Contacts;
using Jason.Runtime.Domain;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Logging;
using Jason.Contracts.Operations;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Replies;
using Jason.Runtime.Routing;
using Jason.Runtime.WorkItems;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Jason.Runtime.Dispatch;

/// <summary>
/// The step of a scan between the inbound read and the summon: a reply the runtime says wakes the campaign's
/// responder at once. For each <c>inbound_reply_observed</c> line above the campaign's own watermark — whichever writer
/// said it, the inbound read or the events store, since both say a move under one key — it queues a read of the thread
/// (<c>conversation.get</c>) and the responder waiting on that read, or, when the thread's responder is still open,
/// records the further move on it. After the inbound read, so a line it says wakes the responder in the same scan;
/// before the summon, so the responder is queued ahead of the check-in the same line wakes.
/// <para>
/// One line, one short transaction: the look for the thread's open responder, the write and the watermark's guarded
/// move commit together, so nothing another writer does falls between them. One campaign's trouble is its own, as in
/// the summon.
/// </para>
/// </summary>
/// <remarks>
/// Nothing here reads meaning. It reads a kind, identifiers, a moment, which rule found the campaign and whether the
/// line was marked as the campaign's own; what the reply says, and what to do about it, is the responder's. A thread is
/// the campaign's own when the line was found by the campaign's pin, or by the person's pin and marked
/// <c>campaign_own</c>: the thread was already the campaign's own, or, where no campaign the reply was found in held it
/// yet and the reply named no provider campaign, the campaign was the one that had written to the person through the
/// plugin before the reply. A thread the campaign holds only through a person it may share with other campaigns,
/// unmarked, is left to the manager, which reads across them before anyone answers.
/// </remarks>
public sealed class Responder(
    WorkItemService items,
    AttemptOutcomes outcomes,
    EntryCommandResolver entryCommands,
    TimeProvider clock,
    LiveSettings<ResponderOptions> settings,
    LiveSettings<RolesOptions> roles,
    RouteRegistry routes,
    PluginRegistry plugins,
    ResponderSkips skips,
    JournalWriter journal,
    HeldSendCancels cancels,
    ILogger<Responder> logger)
{
    /// <summary>The role a reply wakes.</summary>
    public const string Role = "responder";

    /// <summary>The operation that reads the thread for it.</summary>
    public const string ReadOperation = "conversation.get";

    private static readonly OperationContract ReadContract = OperationCatalog.Find(ReadOperation)!;

    /// <summary>
    /// The reserved context key the runtime writes the inbound reply that woke the responder into, and reads an open
    /// responder's thread from; named as the line kind that says it is.
    /// </summary>
    public const string InboundReplyKey = "inbound_reply";

    /// <summary>How many lines one scan reads of one campaign at most; the rest are read by the scans after it.</summary>
    public const int LinesPerScan = 100;

    /// <summary>How many of a thread's moves a responder's reply keeps: the newest.</summary>
    public const int MovesKept = 20;

    /// <summary>How many messages of the thread the read asks for: the newest page.</summary>
    public const int ReadLimit = 20;

    /// <summary>
    /// What a responder's answer has to look like: what it did, in one of four words, and a summary a person can read
    /// at the manager's check-in; the work it queued and the questions it raised, by id.
    /// </summary>
    public static JsonNode ResultFormat { get; } = JsonNode.Parse(
        """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["outcome", "summary"],
          "properties": {
            "outcome": { "type": "string", "enum": ["acted", "drafted", "escalated", "nothing"] },
            "summary": { "type": "string", "maxLength": 500 },
            "verdict": { "type": "string" },
            "created_work_items": { "type": "array", "items": { "type": "string" } },
            "decisions_raised": { "type": "array", "items": { "type": "string" } }
          }
        }
        """)!;

    private static readonly Action<ILogger, string, string, Exception?> Woke = LoggerMessage.Define<string, string>(
        LogLevel.Information,
        new EventId(1, nameof(Woke)),
        "Dispatcher woke a responder for campaign {CampaignId}: {WorkItemId}");

    private static readonly Action<ILogger, string, string, Exception?> Skipped = LoggerMessage.Define<string, string>(
        LogLevel.Information,
        new EventId(2, nameof(Skipped)),
        "The respond step woke no responder for campaign {CampaignId}: {Code}");

    private static readonly Action<ILogger, string, string, Exception?> PassedOver = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(3, nameof(PassedOver)),
        "The respond step passed over a line of campaign {CampaignId} it could not act on: {Code}");

    private static readonly Action<ILogger, string, Exception?> Failed = LoggerMessage.Define<string>(
        LogLevel.Warning,
        new EventId(4, nameof(Failed)),
        "The respond step for campaign {CampaignId} failed; the rest of the scan continues without it");

    // The same event, for a failure while reading JSON: what kind and where, and no exception, because what the parser
    // quoted is somebody's text.
    private static readonly Action<ILogger, string, string, Exception?> FailedToParse = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(4, nameof(Failed)),
        "The respond step for campaign {CampaignId} failed; the rest of the scan continues without it: {Failure}");

    private static readonly Action<ILogger, string, string, Exception?> NotHeld = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(6, nameof(NotHeld)),
        "The respond step could not hold the line a reply of campaign {CampaignId} names: {Code}");

    /// <summary>Where the transaction that passes a line goes back to when the hold there is refused: past the watermark's move.</summary>
    private const string HoldSavepoint = "hold";

    private static readonly Action<ILogger, string, Exception?> Moved = LoggerMessage.Define<string>(
        LogLevel.Information,
        new EventId(5, nameof(Moved)),
        "Campaign {CampaignId} was accounted for by another writer while the respond step was reading it");

    /// <summary>Reads every active campaign's new replies, and answers how many responders it woke.</summary>
    public async Task<int> RespondAsync(JasonDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var options = settings.Current;
        var woke = 0;

        foreach (var campaign in await ActiveAsync(db, ct).ConfigureAwait(false))
        {
            // Per campaign, because the steps after this one summon and hand out the work there is.
            try
            {
                woke += await RespondOneAsync(db, campaign, options, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (ParseFailure.Is(ex))
                {
                    FailedToParse(logger, campaign.PublicId, ParseFailure.Describe(ex), null);
                }
                else
                {
                    Failed(logger, campaign.PublicId, ex);
                }

                db.ChangeTracker.Clear();
            }
        }

        return woke;
    }

    private async Task<int> RespondOneAsync(JasonDbContext db, Active campaign, ResponderOptions options, CancellationToken ct)
    {
        var before = campaign.Watermark;
        var lines = await db.Journal
            .AsNoTracking()
            .Where(entry => entry.CampaignId == campaign.Id && entry.Id > before && entry.Kind == JournalKinds.InboundReplyObserved)
            .OrderBy(entry => entry.Id)
            .Take(LinesPerScan)
            .Select(entry => new Line(entry.Id, entry.PublicId, entry.New, entry.ContactId))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (lines.Count == 0)
        {
            await LevelAsync(db, campaign, before, ct).ConfigureAwait(false);
            return 0;
        }

        bool? configured = null;
        var oldest = clock.GetUtcNow().UtcDateTime.AddSeconds(-options.MaxAgeSeconds);
        var woke = 0;
        foreach (var line in lines)
        {
            // Off, the step still reads and moves past every line, so turning it on later wakes nothing for a reply said
            // while it was off. A line that lacks a field the rule needs is passed over as off passes it.
            var reply = options.OnReply ? Reply.Read(line) : null;
            string? skip = null;
            if (reply is not null)
            {
                if (!reply.IsCampaignOwn)
                {
                    skip = ResponderSkipCodes.ThreadNotCampaignOwn;
                }
                else if (reply.LastActivityAt < oldest)
                {
                    skip = ResponderSkipCodes.ReplyTooOld;
                }
                else if (!(configured ??= await ConfiguredAsync(db, campaign, ct).ConfigureAwait(false)))
                {
                    skip = ResponderSkipCodes.NotConfigured;
                }
            }

            var acted = await OneLineAsync(db, campaign, before, line, skip is null ? reply : null, options, ct).ConfigureAwait(false);
            if (acted.Outcome == LineOutcome.Moved)
            {
                Moved(logger, campaign.PublicId, null);
                return woke;
            }

            before = line.Id;
            if (skip is not null && skips.FirstTime(campaign.Id, skip))
            {
                Skipped(logger, campaign.PublicId, skip, null);
            }

            if (acted is { Outcome: LineOutcome.Woke, WorkItemId: { } responder })
            {
                Woke(logger, campaign.PublicId, responder, null);
                woke++;
            }
        }

        return woke;
    }

    /// <summary>
    /// One line in one immediate transaction: the watermark moves past it from the value read, and, when it is to be
    /// acted on, the thread's open responder is looked for and patched or a pair is created. A line whose write the
    /// database or the domain refuses is rolled back and passed over alone; anything else is the campaign's failure.
    /// </summary>
    private async Task<Acted> OneLineAsync(
        JasonDbContext db,
        Active campaign,
        int before,
        Line line,
        Reply? reply,
        ResponderOptions options,
        CancellationToken ct)
    {
        await using (var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false))
        {
            try
            {
                if (await AccountForAsync(db, campaign.Id, before, line.Id, ct).ConfigureAwait(false) == 0)
                {
                    await transaction.RollbackAsync(ct).ConfigureAwait(false);
                    return new Acted(LineOutcome.Moved);
                }

                // Before any skip and whether or not a responder is woken: a reply holds the person's line.
                await HoldAsync(db, campaign, line, ct).ConfigureAwait(false);

                var outcome = new Acted(LineOutcome.Read);
                if (reply is not null)
                {
                    outcome = await ActAsync(db, campaign, line, reply, options, ct).ConfigureAwait(false);
                }

                await transaction.CommitAsync(ct).ConfigureAwait(false);
                db.ChangeTracker.Clear();
                return outcome;
            }
            catch (Exception ex) when (ex is DomainException || Refused(ex))
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                db.ChangeTracker.Clear();
                var code = ex is DomainException domain ? domain.Code : "write_refused";
                if (skips.FirstTime(campaign.Id, code))
                {
                    PassedOver(logger, campaign.PublicId, code, null);
                }
            }
        }

        // Past the poisoned line alone, so it is not tried again on every scan and the lines after it are still read.
        // Only a refusal is the line's: a write that failed for any other reason, a disk or a lock, is rethrown above and
        // fails the campaign for this scan, so the next scan reads the line again. The hold the rollback took back is set
        // again here: a responder that could not be written is no reason to let the person's touches go on.
        await using var passing = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        if (await AccountForAsync(db, campaign.Id, before, line.Id, ct).ConfigureAwait(false) == 0)
        {
            await passing.RollbackAsync(ct).ConfigureAwait(false);
            return new Acted(LineOutcome.Moved);
        }

        // The hold here is the line's too: one the domain or the database refuses is said once and taken back to where the
        // watermark had moved, which still commits, so the campaign's respond step never stops on one line.
        await passing.CreateSavepointAsync(HoldSavepoint, ct).ConfigureAwait(false);
        try
        {
            await HoldAsync(db, campaign, line, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DomainException || Refused(ex))
        {
            await passing.RollbackToSavepointAsync(HoldSavepoint, ct).ConfigureAwait(false);
            db.ChangeTracker.Clear();
            var code = ex is DomainException domain ? domain.Code : "write_refused";
            if (skips.FirstTime(campaign.Id, "hold " + code))
            {
                NotHeld(logger, campaign.PublicId, code, null);
            }
        }

        await passing.CommitAsync(ct).ConfigureAwait(false);
        db.ChangeTracker.Clear();
        return new Acted(LineOutcome.Read);
    }

    /// <summary>
    /// The hold a reply line sets (<see cref="LineHold"/>): the person the line names by its contact column, when they are
    /// an enrolled member of the campaign and the line is not Jason's own letter moving the thread, read by the line's
    /// thread and moment and, for a line the events store wrote, by whether its stored event names the other side, is
    /// paused, and what the provider still holds for them there is taken back
    /// (<see cref="HeldSendCancels"/>). A line that names nobody holds nobody. A take-back the domain or the database
    /// refuses is said once, under the take-back's own event, and costs neither the hold nor the line.
    /// </summary>
    private async Task HoldAsync(JasonDbContext db, Active campaign, Line line, CancellationToken ct)
    {
        if (line.ContactId is not { } contact)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var said = line.New as JsonObject;
        var thread = said?["thread"] is JsonValue named && named.TryGetValue<string>(out var t) ? t : null;
        DateTime? moved = said?["last_activity_at"] is JsonValue at && at.TryGetValue<string>(out var moment)
            && DateTime.TryParse(moment, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : null;
        var stored = said?["event_id"] is JsonValue evt && evt.TryGetValue<string>(out var e) ? e : null;
        if (!await LineHold.ApplyAsync(db, journal, now.UtcDateTime, campaign.Id, contact, line.PublicId, thread, moved, stored, ct).ConfigureAwait(false))
        {
            return;
        }

        await cancels.TakeBackAsync(db, campaign.Id, campaign.PublicId, [contact], now, ct).ConfigureAwait(false);
    }

    private async Task<Acted> ActAsync(JasonDbContext db, Active campaign, Line line, Reply reply, ResponderOptions options, CancellationToken ct)
    {
        var open = await OpenResponderAsync(db, campaign.Id, reply, ct).ConfigureAwait(false);
        if (open is not null)
        {
            await items.UpdateCoreAsync(
                new WorkItemUpdateRequest(
                    open.PublicId,
                    FurtherBrief(open.Context, line.PublicId, reply.LastActivityAtText),
                    Unset: null,
                    default,
                    default,
                    default,
                    default,
                    default,
                    default,
                    default,
                    default,
                    Actor: null,
                    Reason: "a further reply"),
                Actors.Dispatcher,
                ct).ConfigureAwait(false);
            return new Acted(LineOutcome.Recorded);
        }

        var contact = await MemberAsync(db, campaign.Id, reply.ContactId, ct).ConfigureAwait(false);
        var read = await ReadAsync(db, campaign, line, reply, contact, options, ct).ConfigureAwait(false);

        var responder = await items.CreateCoreAsync(
            new WorkItemCreateRequest(
                campaign.PublicId,
                WorkItemKind.AiRole,
                Role,
                Operation: null,
                contact,
                ExecutionProfile: null,
                options.Priority,
                NotBefore: null,
                DueAt: null,
                options.TimeoutSeconds,
                HeartbeatSeconds: null,
                options.MaxAttempts,
                Brief(reply.Plugin, reply.Thread, reply.Channel, reply.ContactId, read?.PublicId, line.PublicId, reply.LastActivityAtText),
                ResultFormat.DeepClone(),
                Actor: null,
                Reason: "a reply to answer"),
            Actors.Dispatcher,
            LineageRecord.Root,
            ct).ConfigureAwait(false);

        // Waiting on the read from the start: the responder is not claimed until the read has ended or the wait's deadline
        // has come, under a provider block or not, and spends no launch waiting for it. No attempt waited, so its first
        // run is told of no resumption and reads the read named in its context.
        if (read is not null)
        {
            outcomes.WaitFromCreation(db, responder, [read], Actors.Dispatcher);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return new Acted(LineOutcome.Woke, responder.PublicId);
    }

    /// <summary>One move of a thread as a responder's brief holds it: the line that said it, and its moment.</summary>
    private static JsonObject Move(string line, string at) => new() { ["line"] = line, ["at"] = at };

    /// <summary>The brief of a responder created for a reply: identifiers and moments, and nothing the conversation says.</summary>
    internal static JsonObject Brief(string plugin, string thread, string? channel, string? contactId, string? read, string line, string at) => new()
    {
        ["trigger"] = JournalKinds.InboundReplyObserved,
        [InboundReplyKey] = new JsonObject
        {
            ["plugin"] = plugin,
            ["thread"] = thread,
            ["channel"] = channel,
            ["contact_id"] = contactId,
            ["read"] = read,
            ["last_activity_at"] = at,
            ["moves"] = new JsonArray(Move(line, at)),
            ["move_count"] = 1,
        },
    };

    /// <summary>
    /// What a further reply writes into the brief <paramref name="context"/> of an open responder: the key
    /// <see cref="Brief"/> made, with one more move, the latest <see cref="MovesKept"/> of them kept, and everything else in it
    /// as it was.
    /// </summary>
    internal static JsonObject FurtherBrief(JsonObject context, string line, string at)
    {
        var recorded = context[InboundReplyKey]!.DeepClone().AsObject();
        var moves = recorded["moves"] as JsonArray ?? [];
        var kept = moves.Select(node => node?.DeepClone()).Append(Move(line, at)).TakeLast(MovesKept).ToArray();
        recorded["moves"] = new JsonArray(kept);
        recorded["move_count"] = (recorded["move_count"] is JsonValue counted && counted.TryGetValue<int>(out var count) ? count : moves.Count) + 1;
        recorded["last_activity_at"] = at;
        return new() { [InboundReplyKey] = recorded };
    }

    /// <summary>
    /// The read of the thread, where the thread was seen: the plugin the line names, and by preference the account its read
    /// ran under, taken from the line itself, when a route active now names that plugin (<see cref="RouteResolver.ForThread"/>)
    /// and it performs the read; none when no route names it, or when the thread's identifier is one the operation's
    /// input refuses — validation refuses before anything is added, so nothing is left behind. The route is resolved as
    /// the claim will resolve the read, over every line of the campaign naming the thread, and must name the line's plugin:
    /// an id the campaign saw at more than one plugin is read where the read's own route says, and where that is another
    /// plugin the read would fetch another conversation than the one this line answers, so none is made.
    /// </summary>
    private async Task<WorkItem?> ReadAsync(JasonDbContext db, Active campaign, Line line, Reply reply, string? contact, ResponderOptions options, CancellationToken ct)
    {
        var seen = await ThreadSightings.OfLineAsync(db, line.Id, ct).ConfigureAwait(false);
        if (seen is null || !string.Equals(seen.PluginId, reply.Plugin, StringComparison.Ordinal))
        {
            return null;
        }

        var all = await ThreadSightings.InCampaignAsync(db, campaign.Id, reply.Thread, ct).ConfigureAwait(false);
        if (RouteResolver.ForThread(routes.Snapshot, campaign.PublicId, ReadOperation, ThreadSightings.ListOperation, all.Count > 0 ? all : [seen]) is not { } resolution
            || !seen.NamesThePlugin(resolution.Route)
            || ProviderOpPreflight.Routable(plugins.Snapshot, ReadContract, resolution.Route) is not null)
        {
            return null;
        }

        try
        {
            return await items.CreateCoreAsync(
                new WorkItemCreateRequest(
                    campaign.PublicId,
                    WorkItemKind.ProviderOp,
                    Role: null,
                    ReadOperation,
                    contact,
                    ExecutionProfile: null,
                    options.Priority,
                    NotBefore: null,
                    DueAt: null,
                    TimeoutSeconds: null,
                    HeartbeatSeconds: null,
                    MaxAttempts: null,
                    new JsonObject
                    {
                        [WorkItemService.InputKey] = new JsonObject
                        {
                            ["thread"] = new JsonObject { ["external_id"] = reply.Thread },
                            ["limit"] = ReadLimit,
                            ["offset"] = 0,
                        },
                    },
                    ResultFormat: null,
                    Actor: null,
                    Reason: "a reply to read"),
                Actors.Dispatcher,
                LineageRecord.Root,
                ct).ConfigureAwait(false);
        }
        catch (ValidationException)
        {
            return null;
        }
    }

    /// <summary>
    /// The thread's open responder: one the runtime itself created, in this campaign, not finished, whose reply names the
    /// same plugin and thread. A responder a role or a person created is theirs, and not looked at.
    /// </summary>
    private static async Task<OpenResponder?> OpenResponderAsync(JasonDbContext db, int campaignId, Reply reply, CancellationToken ct)
    {
        // The statuses that are not final, named rather than negated, so the query seeks the campaign's live items by the
        // index on campaign and status instead of walking every item the campaign ever had, under the writer's lock.
        var open = await db.WorkItems
            .AsNoTracking()
            .Where(item => item.CampaignId == campaignId
                && (item.Status == WorkItemStatus.Created
                    || item.Status == WorkItemStatus.AwaitingApproval
                    || item.Status == WorkItemStatus.Scheduled
                    || item.Status == WorkItemStatus.Processing
                    || item.Status == WorkItemStatus.Waiting))
            .Where(IsOwnResponder)
            .OrderBy(item => item.Id)
            .Select(item => new OpenResponder(item.Id, item.PublicId, item.Context))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return open.FirstOrDefault(item => Recorded(item.Context) is { } recorded
            && recorded.PluginId == reply.Plugin
            && recorded.ThreadId == reply.Thread);
    }

    /// <summary>
    /// Whether a work item is the runtime's own responder: of this role, and created by the runtime itself. A responder a
    /// person or a role created is theirs. One rule with two readers — the respond step finding a thread's open responder,
    /// and a question's raise naming the thread the question is about — so the two never disagree about whose an item is.
    /// </summary>
    public static Expression<Func<WorkItem, bool>> IsOwnResponder { get; } =
        item => item.Role == Role && item.CreatedByType == ActorType.System;

    private static readonly Func<WorkItem, bool> OwnResponder = IsOwnResponder.Compile();

    /// <summary>
    /// These items without the two this step makes for a reply: its responder (<see cref="IsOwnResponder"/>) and the read of
    /// the thread, a <see cref="ReadOperation"/> the runtime itself created, which no other step of it creates. They are told
    /// by who made the row and what it does, so a responder or a read a person or a role made is among the items answered.
    /// What putting a person away cancels is read through this: neither of the two reaches anybody, and the reply they are
    /// for may ask to stop.
    /// </summary>
    public static IQueryable<WorkItem> WithoutItsOwn(IQueryable<WorkItem> items) =>
        items.Where(item => !(item.CreatedByType == ActorType.System && (item.Role == Role || item.Operation == ReadOperation)));

    /// <summary>
    /// The thread the runtime woke its own responder for, and vouches for: the plugin and the thread its reserved key
    /// records, both text, while nobody but the runtime has patched that key. None for any other item; none where the key
    /// does not hold both; and none once a person, a role or an attempt has patched it, since <c>workitem.update</c> may
    /// rewrite any key of an open item's context — the rule every reserved value is held to
    /// (<see cref="Warmth.PatchedOnlyBySystem"/>). The dispatcher's own patch of a further move is the runtime's and
    /// counts for nothing against it. Identifiers the runtime wrote, never what anybody wrote in the thread.
    /// </summary>
    public static async Task<DecisionThread?> ThreadAsync(JasonDbContext db, WorkItem item, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(item);
        if (!OwnResponder(item) || Recorded(item.Context) is not { } thread)
        {
            return null;
        }

        var untouched = await db.Database.SqlQuery<int>(FormattableStringFactory.Create(
                $$"""
                SELECT count(*) AS "Value" FROM work_items AS w
                WHERE w.id = {0} AND {{Warmth.PatchedOnlyBySystem("w", "p", InboundReplyKey)}}
                """,
                item.Id))
            .SingleAsync(ct)
            .ConfigureAwait(false);
        return untouched == 1 ? thread : null;
    }

    private static DecisionThread? Recorded(JsonObject context) =>
        context[InboundReplyKey] is JsonObject recorded
        && recorded["plugin"] is JsonValue plugin && plugin.TryGetValue<string>(out var p)
        && recorded["thread"] is JsonValue thread && thread.TryGetValue<string>(out var t)
            ? new DecisionThread(p, t)
            : null;

    /// <summary>
    /// The person the items are about, when the line names one the campaign may touch: not archived, and a member not
    /// excluded. Otherwise no one, and the reply still names them for the responder to read.
    /// </summary>
    private static async Task<string?> MemberAsync(JasonDbContext db, int campaignId, string? contactId, CancellationToken ct)
    {
        if (contactId is null)
        {
            return null;
        }

        var member = await db.CampaignContacts
            .AsNoTracking()
            .AnyAsync(
                m => m.CampaignId == campaignId
                    && m.State != MembershipState.Excluded
                    && m.Contact!.PublicId == contactId
                    && m.Contact.ArchivedAt == null,
                ct)
            .ConfigureAwait(false);
        return member ? contactId : null;
    }

    /// <summary>
    /// Whether the claim could launch a responder of this campaign (<see cref="RoleLaunch"/>): the responder is root work.
    /// Otherwise the claim would end it <c>role_not_launchable</c>, and nothing is created.
    /// </summary>
    private Task<bool> ConfiguredAsync(JasonDbContext db, Active campaign, CancellationToken ct) =>
        RoleLaunch.ConfiguredAsync(db, entryCommands, roles.Current, Role, campaign.ExecutionProfile, LineageRecord.Root, ct);

    /// <summary>
    /// No new line: the watermark goes to the campaign's own last line, read again inside the transaction that writes
    /// it, so a line said meanwhile is either seen here and left for the next scan or written after the move. A line said
    /// anywhere else leaves a level campaign alone, with no transaction: a quiet campaign costs one seek a scan.
    /// </summary>
    private static async Task LevelAsync(JasonDbContext db, Active campaign, int before, CancellationToken ct)
    {
        var last = await OwnLastLineAsync(db, campaign.Id, ct).ConfigureAwait(false);
        if (last <= before)
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var said = await db.Journal
            .AnyAsync(entry => entry.CampaignId == campaign.Id && entry.Id > before && entry.Kind == JournalKinds.InboundReplyObserved, ct)
            .ConfigureAwait(false);
        last = await OwnLastLineAsync(db, campaign.Id, ct).ConfigureAwait(false);
        if (said || await AccountForAsync(db, campaign.Id, before, last, ct).ConfigureAwait(false) == 0)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return;
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>A write the database refused by a constraint, which the line caused; every other failure of a write is not its own.</summary>
    private static bool Refused(Exception exception) =>
        exception is DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 19 } };

    /// <summary>The campaign's own last line, by the index on campaign and id; 0 for a campaign with none.</summary>
    private static async Task<int> OwnLastLineAsync(JasonDbContext db, int campaignId, CancellationToken ct) =>
        await db.Journal
            .Where(entry => entry.CampaignId == campaignId)
            .MaxAsync(entry => (int?)entry.Id, ct)
            .ConfigureAwait(false) ?? 0;

    /// <summary>Moves a campaign's watermark, and only from the value this step read.</summary>
    private static Task<int> AccountForAsync(JasonDbContext db, int campaignId, int before, int after, CancellationToken ct) =>
        db.Campaigns
            .Where(campaign => campaign.Id == campaignId && campaign.ResponderWatermark == before)
            .ExecuteUpdateAsync(set => set.SetProperty(campaign => campaign.ResponderWatermark, after), ct);

    /// <summary>Active campaigns, in the order they were made: a paused one holds its watermark until it resumes.</summary>
    private static async Task<IReadOnlyList<Active>> ActiveAsync(JasonDbContext db, CancellationToken ct) =>
        await db.Campaigns
            .AsNoTracking()
            .Where(campaign => campaign.Status == CampaignStatus.Active)
            .OrderBy(campaign => campaign.Id)
            .Select(campaign => new Active(campaign.Id, campaign.PublicId, campaign.ResponderWatermark, campaign.ExecutionProfile))
            .ToListAsync(ct)
            .ConfigureAwait(false);

    private sealed record Active(int Id, string PublicId, int Watermark, string? ExecutionProfile);

    private sealed record OpenResponder(int Id, string PublicId, JsonObject Context);

    private sealed record Line(int Id, string PublicId, JsonNode? New, int? ContactId);

    private sealed record Acted(LineOutcome Outcome, string? WorkItemId = null);

    private enum LineOutcome
    {
        Read,
        Woke,
        Recorded,
        Moved,
    }

    /// <summary>
    /// What a line says about a reply, in the runtime's own fields: identifiers, a moment, which rule found the campaign,
    /// and whether the store marked the thread as the campaign's own.
    /// </summary>
    private sealed record Reply(
        string Plugin,
        string Thread,
        string? Channel,
        string? ContactId,
        DateTime LastActivityAt,
        string LastActivityAtText,
        string? AttributedBy,
        bool CampaignOwn)
    {
        /// <summary>
        /// Whether the thread is the campaign's own: a line the inbound read said, one the events store found by the
        /// campaign's pin, or one it found by the person's pin and marked <c>campaign_own</c>.
        /// </summary>
        public bool IsCampaignOwn => AttributedBy switch
        {
            null => true,
            EventAttributionRules.CampaignPin => true,
            EventAttributionRules.ContactPin => CampaignOwn,
            _ => false,
        };

        /// <summary>The reply a line says, or none when the line lacks a field the rule needs.</summary>
        public static Reply? Read(Line line)
        {
            if (line.New is not JsonObject said
                || Text(said, "plugin") is not { } plugin
                || Text(said, "thread") is not { } thread
                || Text(said, "last_activity_at") is not { } moment
                || !DateTime.TryParse(moment, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at))
            {
                return null;
            }

            return new Reply(
                plugin,
                thread,
                Text(said, "channel"),
                Text(said, "contact_id"),
                at,
                moment,
                Text(said, "attributed_by"),
                said["campaign_own"] is JsonValue marked && marked.TryGetValue<bool>(out var own) && own);
        }

        private static string? Text(JsonObject said, string key) =>
            said[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }
}

/// <summary>Why a reply woke no responder, one code per reason.</summary>
public static class ResponderSkipCodes
{
    /// <summary>The claim could launch no responder of the campaign: no profile resolves for it and no entry command does.</summary>
    public const string NotConfigured = "responder_not_configured";

    /// <summary>
    /// The campaign holds the thread only through a person it may share with other campaigns, and the line was not marked
    /// <c>campaign_own</c> when it was written: the manager's.
    /// </summary>
    public const string ThreadNotCampaignOwn = "thread_not_campaign_own";

    /// <summary>The thread last moved longer ago than <c>Responder:MaxAgeSeconds</c>: the manager's.</summary>
    public const string ReplyTooOld = "reply_too_old";
}

/// <summary>
/// Which campaigns the respond step has said it woke no responder for, and why, in the life of this process: once for each
/// campaign and reason rather than once a line. A restart says each once more.
/// </summary>
public sealed class ResponderSkips
{
    private readonly ConcurrentDictionary<(int Campaign, string Code), bool> _said = new();

    /// <summary>True the first time this campaign is passed over for this reason, and never again.</summary>
    public bool FirstTime(int campaign, string code) => _said.TryAdd((campaign, code), true);
}
