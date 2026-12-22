using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Operations;
using Jason.Runtime.Campaigns;
using Jason.Runtime.Decisions;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Routing;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Contacts;

/// <summary>
/// Who is in a campaign. Adding is an import: every row reports its own outcome and a bad row never fails the
/// batch, because a thousand-line file with one broken address must not cost the caller the other 999.
/// Removal is an exclusion rather than a deletion, so a re-import cannot quietly undo it.
/// </summary>
/// <param name="heldSends">
/// Takes back, in a removal's and a line's end's own save, what the provider still holds for the people they stop. Optional
/// only for the tests that build this service by hand and hold no such send; the runtime always supplies it.
/// </param>
public sealed class MembershipService(
    JasonDbContext db,
    JournalWriter journal,
    TimeProvider clock,
    WorkItemCanceller canceller,
    HeldSendCancels? heldSends = null)
{
    public const int MaxBatch = 1000;

    public async Task<AddContactsResult> AddAsync(AddContactsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var actor = Actors.Resolve(request.Actor);
        var campaign = await CampaignService.LoadAsync(db, request.CampaignId, cancellationToken).ConfigureAwait(false);
        if (campaign.ArchivedAt is not null)
        {
            throw DomainErrors.CampaignArchived(campaign.PublicId);
        }

        var items = request.Contacts ?? throw DomainErrors.Required("contacts");
        if (items.Count > MaxBatch)
        {
            throw DomainErrors.BatchTooLarge(MaxBatch);
        }

        var errors = new ValidationErrors();
        var matchKey = MatchKey.Parse(request.MatchBy, errors);
        errors.ThrowIfAny();

        var now = clock.GetUtcNow().UtcDateTime;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var memberships = await db.CampaignContacts
                .Where(membership => membership.CampaignId == campaign.Id)
                .ToDictionaryAsync(membership => membership.ContactId, cancellationToken)
                .ConfigureAwait(false);

            // A file that names the same person twice must add them once. Contacts created earlier in this
            // batch are not in the database yet, so the batch has to remember them itself.
            var createdInThisBatch = new Dictionary<string, Contact>(StringComparer.Ordinal);
            var results = new List<AddContactsItemResult>(items.Count);
            var addedIds = new List<string>();
            var createdIds = new List<string>();
            var added = 0;
            var alreadyMember = 0;
            var rejected = 0;

            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                AddContactsItemResult outcome;
                try
                {
                    outcome = item is null
                        ? throw new ValidationException([new ErrorDetail(ItemField(index), "invalid", "a contacts item must be an object.")])
                        : item.ContactId is not null
                            ? await AddByIdAsync(campaign, item, index, memberships, now, cancellationToken).ConfigureAwait(false)
                            : await AddByPayloadAsync(campaign, item, index, matchKey, memberships, createdInThisBatch, now, cancellationToken).ConfigureAwait(false);
                }
                catch (DomainException ex)
                {
                    outcome = new AddContactsItemResult(index, AddContactsItemStatus.Rejected, item?.ContactId, false, null, ErrorOf(ex));
                }

                switch (outcome.Status)
                {
                    case AddContactsItemStatus.Added:
                        added++;
                        addedIds.Add(outcome.ContactId!);
                        if (outcome.ContactCreated)
                        {
                            createdIds.Add(outcome.ContactId!);
                        }

                        break;
                    case AddContactsItemStatus.AlreadyMember:
                        alreadyMember++;
                        break;
                    default:
                        rejected++;
                        break;
                }

                results.Add(outcome);
            }

            // One entry for the whole import: a 500-row file is one thing that happened, not 500.
            journal.Append(
                db,
                actor,
                JournalKinds.ContactsAdded,
                campaign,
                updated: new JsonObject
                {
                    ["added"] = added,
                    ["already_member"] = alreadyMember,
                    ["rejected"] = rejected,
                    ["contact_ids"] = Ids(addedIds),
                    ["created_contact_ids"] = Ids(createdIds),
                },
                reason: request.Reason);

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return new AddContactsResult(campaign.PublicId, new AddContactsSummary(added, alreadyMember, rejected), results);
        }
    }

    public async Task<RemoveContactsResult> RemoveAsync(RemoveContactsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var actor = Actors.Resolve(request.Actor);
        var campaign = await CampaignService.LoadAsync(db, request.CampaignId, cancellationToken).ConfigureAwait(false);
        if (campaign.ArchivedAt is not null)
        {
            throw DomainErrors.CampaignArchived(campaign.PublicId);
        }

        var ids = request.ContactIds ?? throw DomainErrors.Required("contact_ids");
        if (ids.Count > MaxBatch)
        {
            throw DomainErrors.BatchTooLarge(MaxBatch);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var wanted = ids.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal).ToList();
            var contacts = await db.Contacts
                .Where(contact => wanted.Contains(contact.PublicId))
                .ToDictionaryAsync(contact => contact.PublicId, cancellationToken)
                .ConfigureAwait(false);
            var memberships = await db.CampaignContacts
                .Where(membership => membership.CampaignId == campaign.Id)
                .ToDictionaryAsync(membership => membership.ContactId, cancellationToken)
                .ConfigureAwait(false);

            var results = new List<RemoveContactsItemResult>(ids.Count);
            var removedIds = new List<string>();
            var excludedContactIds = new List<int>();
            var removed = 0;
            var notMember = 0;
            var alreadyExcluded = 0;
            var rejected = 0;

            for (var index = 0; index < ids.Count; index++)
            {
                var id = ids[index]?.Trim();
                if (string.IsNullOrEmpty(id))
                {
                    rejected++;
                    results.Add(new RemoveContactsItemResult(index, RemoveContactsItemStatus.Rejected, null, ErrorOf(DomainErrors.Required(string.Create(CultureInfo.InvariantCulture, $"contact_ids[{index}]")))));
                    continue;
                }

                if (!contacts.TryGetValue(id, out var contact))
                {
                    rejected++;
                    results.Add(new RemoveContactsItemResult(index, RemoveContactsItemStatus.Rejected, id, ErrorOf(DomainErrors.ContactNotFound(id))));
                    continue;
                }

                if (!memberships.TryGetValue(contact.Id, out var membership))
                {
                    notMember++;
                    results.Add(new RemoveContactsItemResult(index, RemoveContactsItemStatus.NotMember, contact.PublicId, null));
                    continue;
                }

                if (membership.State == MembershipState.Excluded)
                {
                    alreadyExcluded++;
                    results.Add(new RemoveContactsItemResult(index, RemoveContactsItemStatus.AlreadyExcluded, contact.PublicId, null));
                    continue;
                }

                membership.State = MembershipState.Excluded;
                membership.UpdatedAt = now;
                removed++;
                removedIds.Add(contact.PublicId);
                excludedContactIds.Add(contact.Id);
                results.Add(new RemoveContactsItemResult(index, RemoveContactsItemStatus.Removed, contact.PublicId, null));
            }

            // Removing somebody is "stop touching this person here": their open work in this campaign would
            // contradict that if it were left to run.
            foreach (var contactId in excludedContactIds)
            {
                await canceller.CancelOpenAsync(db, campaign.Id, contactId, actor, "contact removed from campaign", cancellationToken).ConfigureAwait(false);
            }

            // And what the provider already holds for them is taken back: a letter it took cannot be cancelled here.
            await TakeBackAsync(campaign, excludedContactIds, cancellationToken).ConfigureAwait(false);

            journal.Append(
                db,
                actor,
                JournalKinds.ContactsRemoved,
                campaign,
                updated: new JsonObject
                {
                    ["removed"] = removed,
                    ["not_member"] = notMember,
                    ["already_excluded"] = alreadyExcluded,
                    ["rejected"] = rejected,
                    ["contact_ids"] = Ids(removedIds),
                },
                reason: request.Reason);

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            canceller.StopCancelled();

            return new RemoveContactsResult(campaign.PublicId, new RemoveContactsSummary(removed, notMember, alreadyExcluded, rejected), results);
        }
    }

    /// <summary>
    /// Ends the line with each person named: an enrolled or a paused member becomes <c>finished</c>, which the claim refuses a
    /// touch, and in the same save their open touches in this campaign are cancelled — the operations
    /// <see cref="OperationCatalog.Touches"/> names, and nothing else, so a responder and its read, a reply and a cancel of
    /// a send go on. Any named actor may, a role inside a run among them: ending a line is the manager's judgement, and the
    /// reason it gives is required, because the line records why.
    /// </summary>
    public async Task<FinishContactsResult> FinishAsync(FinishContactsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var actor = Actors.Resolve(request.Actor);
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new ValidationException([new ErrorDetail("reason", "required", "reason is required: ending a line is a judgement, and the line records why.")]);
        }

        var (campaign, ids) = await LineRequestAsync(request.CampaignId, request.ContactIds, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow().UtcDateTime;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var results = new List<FinishContactsItemResult>(ids.Count);
            var finishedIds = new List<string>();
            var ended = new List<int>();
            foreach (var named in await NamedAsync(campaign, ids, cancellationToken).ConfigureAwait(false))
            {
                var status = named switch
                {
                    { Rejection: not null } => FinishContactsItemStatus.Rejected,
                    { Membership: null } => FinishContactsItemStatus.NotMember,
                    { Membership.State: MembershipState.Excluded } => FinishContactsItemStatus.Excluded,
                    { Membership.State: MembershipState.Finished } => FinishContactsItemStatus.AlreadyFinished,
                    _ => FinishContactsItemStatus.Finished,
                };

                if (status == FinishContactsItemStatus.Finished)
                {
                    named.Membership!.State = MembershipState.Finished;
                    named.Membership.UpdatedAt = now;
                    finishedIds.Add(named.Contact!.PublicId);
                    ended.Add(named.Contact.Id);
                }

                results.Add(new FinishContactsItemResult(named.Index, status, named.ContactId, named.Error));
            }

            // A finished line is "no more touches here": the person's touches still open would contradict it if left to run.
            // Their conversation is theirs, so it goes on.
            foreach (var contactId in ended)
            {
                await canceller.CancelOpenAsync(db, campaign.Id, contactId, actor, "line finished in campaign", cancellationToken, OperationCatalog.Touches).ConfigureAwait(false);
            }

            await TakeBackAsync(campaign, ended, cancellationToken).ConfigureAwait(false);

            var summary = new FinishContactsSummary(
                results.Count(item => item.Status == FinishContactsItemStatus.Finished),
                results.Count(item => item.Status == FinishContactsItemStatus.AlreadyFinished),
                results.Count(item => item.Status == FinishContactsItemStatus.NotMember),
                results.Count(item => item.Status == FinishContactsItemStatus.Excluded),
                results.Count(item => item.Status == FinishContactsItemStatus.Rejected));
            journal.Append(
                db,
                actor,
                JournalKinds.ContactsFinished,
                campaign,
                updated: new JsonObject
                {
                    ["finished"] = summary.Finished,
                    ["already_finished"] = summary.AlreadyFinished,
                    ["not_member"] = summary.NotMember,
                    ["excluded"] = summary.Excluded,
                    ["rejected"] = summary.Rejected,
                    ["contact_ids"] = Ids(finishedIds),
                },
                reason: request.Reason.Trim());

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            canceller.StopCancelled();

            return new FinishContactsResult(campaign.PublicId, summary, results);
        }
    }

    /// <summary>
    /// Continues the line with each person held: a <c>paused</c> member is enrolled again, and their held touches are
    /// candidates again by that alone. Any named actor may, a role inside a run among them.
    /// </summary>
    public async Task<ContinueContactsResult> ContinueAsync(ContinueContactsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var actor = Actors.Resolve(request.Actor);
        var (campaign, ids) = await LineRequestAsync(request.CampaignId, request.ContactIds, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow().UtcDateTime;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var results = new List<ContinueContactsItemResult>(ids.Count);
            var continuedIds = new List<string>();
            foreach (var named in await NamedAsync(campaign, ids, cancellationToken).ConfigureAwait(false))
            {
                var status = named switch
                {
                    { Rejection: not null } => ContinueContactsItemStatus.Rejected,
                    { Membership: null } => ContinueContactsItemStatus.NotMember,
                    { Membership.State: MembershipState.Excluded } => ContinueContactsItemStatus.Excluded,
                    { Membership.State: MembershipState.Paused } => ContinueContactsItemStatus.Continued,
                    _ => ContinueContactsItemStatus.NotPaused,
                };

                if (status == ContinueContactsItemStatus.Continued)
                {
                    named.Membership!.State = MembershipState.Enrolled;
                    named.Membership.UpdatedAt = now;
                    continuedIds.Add(named.Contact!.PublicId);
                }

                results.Add(new ContinueContactsItemResult(named.Index, status, named.ContactId, named.Error));
            }

            var summary = new ContinueContactsSummary(
                results.Count(item => item.Status == ContinueContactsItemStatus.Continued),
                results.Count(item => item.Status == ContinueContactsItemStatus.NotPaused),
                results.Count(item => item.Status == ContinueContactsItemStatus.NotMember),
                results.Count(item => item.Status == ContinueContactsItemStatus.Excluded),
                results.Count(item => item.Status == ContinueContactsItemStatus.Rejected));
            journal.Append(
                db,
                actor,
                JournalKinds.ContactsContinued,
                campaign,
                updated: new JsonObject
                {
                    ["continued"] = summary.Continued,
                    ["not_paused"] = summary.NotPaused,
                    ["not_member"] = summary.NotMember,
                    ["excluded"] = summary.Excluded,
                    ["rejected"] = summary.Rejected,
                    ["contact_ids"] = Ids(continuedIds),
                },
                reason: request.Reason);

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return new ContinueContactsResult(campaign.PublicId, summary, results);
        }
    }

    /// <summary>
    /// Reopens the line with each person named: a <c>finished</c> member is enrolled again. It is the person's decision,
    /// carried one of two ways. Their own word: a named <c>human</c>, from outside any run. Or a run that carries their
    /// answer: the request names, in <c>decision_id</c>, a question of this campaign that a named person answered and that
    /// names among its references the <c>contacts_finished</c> line of this campaign that ended those lines — checked here
    /// and only here, and each person reopened must be one that line ended (<c>not_in_decision</c> otherwise). The answer's
    /// words are never read: what the person chose is the run's to read before it asks.
    /// </summary>
    /// <remarks>
    /// The refusals come in one order: no named actor (<c>actor_required</c>); then, with no question named, a request from
    /// inside a run (<c>decided_inside_a_run</c>, the gate's code, decided here because a run naming a question is the
    /// second way) and an actor that is not a person (<c>reopen_not_human</c>); then the question's checks. Touches counted
    /// before the line ended stay counted: the line's ceiling counts work items, never a state.
    /// </remarks>
    public async Task<ReopenContactsResult> ReopenAsync(ReopenContactsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Actor is null || string.IsNullOrWhiteSpace(request.Actor.Id))
        {
            throw DomainErrors.ReopenActorRequired();
        }

        var actor = Actors.Resolve(request.Actor);
        if (request.DecisionId is not null && request.DecisionId.Trim().Length == 0)
        {
            throw new ValidationException([new ErrorDetail("decision_id", "invalid", "decision_id names the campaign's question whose answer this reopen carries, by its id, or is left out.")]);
        }

        var decisionId = request.DecisionId?.Trim();
        if (decisionId is null)
        {
            if (RunScope.Attempt is { } run)
            {
                throw DomainErrors.ReopenInsideARun(run);
            }

            if (actor.Type != ActorType.Human)
            {
                throw DomainErrors.ReopenNotHuman(actor.Type);
            }
        }

        var (campaign, ids) = await LineRequestAsync(request.CampaignId, request.ContactIds, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow().UtcDateTime;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var decided = decisionId is null ? null : await DecidedAsync(decisionId, campaign, cancellationToken).ConfigureAwait(false);
            var results = new List<ReopenContactsItemResult>(ids.Count);
            var reopenedIds = new List<string>();
            foreach (var named in await NamedAsync(campaign, ids, cancellationToken).ConfigureAwait(false))
            {
                var status = named switch
                {
                    { Rejection: not null } => ReopenContactsItemStatus.Rejected,
                    _ when decided is not null && !decided.Contains(named.Contact!.PublicId) => ReopenContactsItemStatus.NotInDecision,
                    { Membership: null } => ReopenContactsItemStatus.NotMember,
                    { Membership.State: MembershipState.Excluded } => ReopenContactsItemStatus.Excluded,
                    { Membership.State: MembershipState.Finished } => ReopenContactsItemStatus.Reopened,
                    _ => ReopenContactsItemStatus.NotFinished,
                };

                if (status == ReopenContactsItemStatus.Reopened)
                {
                    named.Membership!.State = MembershipState.Enrolled;
                    named.Membership.UpdatedAt = now;
                    reopenedIds.Add(named.Contact!.PublicId);
                }

                results.Add(new ReopenContactsItemResult(named.Index, status, named.ContactId, named.Error));
            }

            var summary = new ReopenContactsSummary(
                results.Count(item => item.Status == ReopenContactsItemStatus.Reopened),
                results.Count(item => item.Status == ReopenContactsItemStatus.NotFinished),
                results.Count(item => item.Status == ReopenContactsItemStatus.NotMember),
                results.Count(item => item.Status == ReopenContactsItemStatus.Excluded),
                results.Count(item => item.Status == ReopenContactsItemStatus.NotInDecision),
                results.Count(item => item.Status == ReopenContactsItemStatus.Rejected));
            journal.Append(
                db,
                actor,
                JournalKinds.ContactsReopened,
                campaign,
                updated: new JsonObject
                {
                    ["reopened"] = summary.Reopened,
                    ["not_finished"] = summary.NotFinished,
                    ["not_member"] = summary.NotMember,
                    ["excluded"] = summary.Excluded,
                    ["not_in_decision"] = summary.NotInDecision,
                    ["rejected"] = summary.Rejected,
                    ["contact_ids"] = Ids(reopenedIds),
                    ["decision_id"] = decisionId,
                },
                reason: request.Reason);

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return new ReopenContactsResult(campaign.PublicId, summary, results);
        }
    }

    /// <summary>
    /// The people whose lines the person's answered question is about: the question is of this campaign, answered, by a
    /// person who gave their name, and names among its references at least one <c>contacts_finished</c> line of this
    /// campaign; the people are those lines' own, each only where that line is the latest <c>contacts_finished</c> of the
    /// campaign naming them, by the journal's order, so one answer reopens the end it was asked about and never a later
    /// one. The lookup reads the journal's own columns and the ids a line lists, never a word of the question or its answer.
    /// </summary>
    private async Task<HashSet<string>> DecidedAsync(string id, Campaign campaign, CancellationToken cancellationToken)
    {
        var decision = await db.Decisions.AsNoTracking().SingleOrDefaultAsync(row => row.PublicId == id, cancellationToken).ConfigureAwait(false);
        if (decision is null || decision.CampaignId != campaign.Id)
        {
            throw DomainErrors.ReopenDecisionNotFound(id);
        }

        if (decision.Status != DecisionStatus.Answered)
        {
            throw DomainErrors.ReopenDecisionNotAnswered(decision.PublicId, decision.Status);
        }

        if (decision.AnsweredByType != ActorType.Human || string.IsNullOrWhiteSpace(decision.AnsweredById))
        {
            throw DomainErrors.ReopenDecisionNotHuman(decision.PublicId);
        }

        var entries = (DecisionMapper.FromJson<DecisionReference>(decision.References) ?? [])
            .Where(reference => reference.Kind == DecisionReferenceKind.JournalEntry)
            .Select(reference => reference.Id)
            .ToList();
        var lines = await db.Journal.AsNoTracking()
            .Where(entry => entries.Contains(entry.PublicId) && entry.CampaignId == campaign.Id && entry.Kind == JournalKinds.ContactsFinished)
            .Select(entry => new { entry.Id, entry.New })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (lines.Count == 0)
        {
            throw DomainErrors.ReopenDecisionNotAboutFinish(decision.PublicId);
        }

        // One answer reopens the end it is about: a person counts only where the line the question names is the latest
        // that ended their line here, so a yes spent on one reopen cannot reopen a later end the person never answered.
        var first = lines.Min(line => line.Id);
        var later = await db.Journal.AsNoTracking()
            .Where(entry => entry.CampaignId == campaign.Id && entry.Kind == JournalKinds.ContactsFinished && entry.Id > first)
            .Select(entry => new { entry.Id, entry.New })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var latest = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in later)
        {
            foreach (var contact in ContactIds(line.New))
            {
                latest[contact] = Math.Max(latest.GetValueOrDefault(contact), line.Id);
            }
        }

        return lines
            .SelectMany(line => ContactIds(line.New).Where(contact => latest.GetValueOrDefault(contact) <= line.Id))
            .ToHashSet(StringComparer.Ordinal);

        static IEnumerable<string> ContactIds(JsonNode? line) =>
            (line?["contact_ids"] as JsonArray ?? [])
            .OfType<JsonValue>()
            .Select(node => node.TryGetValue<string>(out var value) ? value : null)
            .OfType<string>();
    }

    /// <summary>
    /// Takes back what the provider still holds for the people a removal or a line's end stopped in the campaign, inside the
    /// act's transaction (<see cref="HeldSendCancels"/>): one <c>message.cancel</c> for each such send, as the dispatcher.
    /// </summary>
    private Task TakeBackAsync(Campaign campaign, IReadOnlyCollection<int> stopped, CancellationToken cancellationToken) =>
        heldSends is null || stopped.Count == 0
            ? Task.CompletedTask
            : heldSends.CancelForAsync(db, campaign.Id, campaign.PublicId, stopped, clock.GetUtcNow(), cancellationToken);

    /// <summary>The campaign a line's verb names, which is not archived, and the people it names, within the batch's bound.</summary>
    private async Task<(Campaign Campaign, IReadOnlyList<string> Ids)> LineRequestAsync(
        string? campaignId, IReadOnlyList<string>? contactIds, CancellationToken cancellationToken)
    {
        var campaign = await CampaignService.LoadAsync(db, campaignId, cancellationToken).ConfigureAwait(false);
        if (campaign.ArchivedAt is not null)
        {
            throw DomainErrors.CampaignArchived(campaign.PublicId);
        }

        var ids = contactIds ?? throw DomainErrors.Required("contact_ids");
        if (ids.Count > MaxBatch)
        {
            throw DomainErrors.BatchTooLarge(MaxBatch);
        }

        return (campaign, ids);
    }

    /// <summary>
    /// Each item of a line's verb, in the request's order: the person it names and their membership of this campaign, or the
    /// reason the item is refused — a blank id, or one no contact has — as <c>campaign.remove_contacts</c> refuses one.
    /// </summary>
    private async Task<List<NamedMember>> NamedAsync(Campaign campaign, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var contacts = await db.Contacts
            .Where(contact => wanted.Contains(contact.PublicId))
            .ToDictionaryAsync(contact => contact.PublicId, cancellationToken)
            .ConfigureAwait(false);
        var found = contacts.Values.Select(contact => contact.Id).ToList();
        var memberships = await db.CampaignContacts
            .Where(membership => membership.CampaignId == campaign.Id && found.Contains(membership.ContactId))
            .ToDictionaryAsync(membership => membership.ContactId, cancellationToken)
            .ConfigureAwait(false);

        var named = new List<NamedMember>(ids.Count);
        for (var index = 0; index < ids.Count; index++)
        {
            var id = ids[index]?.Trim();
            if (string.IsNullOrEmpty(id))
            {
                named.Add(new NamedMember(index, null, null, null, DomainErrors.Required(string.Create(CultureInfo.InvariantCulture, $"contact_ids[{index}]"))));
            }
            else if (!contacts.TryGetValue(id, out var contact))
            {
                named.Add(new NamedMember(index, id, null, null, DomainErrors.ContactNotFound(id)));
            }
            else
            {
                named.Add(new NamedMember(index, contact.PublicId, contact, memberships.GetValueOrDefault(contact.Id), null));
            }
        }

        return named;
    }

    /// <summary>One item of a line's verb, read: whom it names and their membership here, or why it is refused.</summary>
    private sealed record NamedMember(int Index, string? ContactId, Contact? Contact, CampaignContact? Membership, DomainException? Rejection)
    {
        public ErrorBody? Error => Rejection is null ? null : ErrorOf(Rejection);
    }

    public async Task<Page<MembershipItemDto>> ListAsync(ListContactsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var text = ValidateListing(request, out var period);
        List<(int Id, string PublicId)> campaigns = request.CampaignId is not null
            ? [await OneAsync(request.CampaignId, cancellationToken).ConfigureAwait(false)]
            : await CampaignNumbers.ResolveAsync(db, request.CampaignIds, cancellationToken).ConfigureAwait(false);
        var ids = campaigns.Select(campaign => campaign.Id).ToList();
        var publicIds = campaigns.ToDictionary(campaign => campaign.Id, campaign => campaign.PublicId);
        var order = campaigns.Select((campaign, index) => (campaign.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
        var limit = Paging.ResolveLimit(request.Limit);
        var audience = await CampaignNumbers.AudienceAsync(db, campaigns, request.Audience, cancellationToken).ConfigureAwait(false);

        // A summary count decides who is listed by its own definition — the counts' — so it takes no state. Under an activity
        // count the moments decide who is listed, and the page's people's memberships are few: one is counted exactly when
        // the count's why says what happened in it, removed since or not. An audience keeps each to the memberships a search
        // landed under it.
        IQueryable<CampaignContact> memberships;
        if (request.Summary is { } summary)
        {
            memberships = CampaignPeople.Matching(db, ids, summary, audience);
        }
        else if (request.Activity is not null)
        {
            memberships = db.CampaignContacts.Where(membership => ids.Contains(membership.CampaignId));
        }
        else
        {
            // Excluded members are the answer to "who did we take out", never to "who is in this campaign".
            memberships = db.CampaignContacts.Where(membership => ids.Contains(membership.CampaignId));
            memberships = request.State is { } state
                ? memberships.Where(membership => membership.State == state)
                : memberships.Where(membership => membership.State != MembershipState.Excluded);
        }

        if (audience is { } landedUnder && request.Summary is null)
        {
            memberships = CampaignPeople.LandedUnder(db, memberships, landedUnder);
        }

        // Asked to, the memberships of a person whose own record is archived are left out, as the counts leave them out:
        // the people a count's list shows are still the people the count counts.
        var withoutArchived = request.ExcludeArchivedContacts == true;
        if (withoutArchived)
        {
            memberships = OfPeopleNotArchived(memberships);
        }

        var (people, next) = request.Activity is { } happened
            ? await ByMomentAsync(ids, happened, period, text, request.Cursor, limit, audience, withoutArchived, cancellationToken).ConfigureAwait(false)
            : await ByIdAsync(memberships, text, request.Cursor, limit, cancellationToken).ConfigureAwait(false);

        var loaded = await db.Contacts.AsNoTracking()
            .Include(contact => contact.Channels)
            .Include(contact => contact.ExternalIds)
            .Where(contact => people.Contains(contact.Id))
            .ToDictionaryAsync(contact => contact.Id, cancellationToken)
            .ConfigureAwait(false);
        var page = people.Select(id => loaded[id]).ToList();
        var contacts = await ContactService.WithCampaignsAndLatestLineAsync(db, page, cancellationToken).ConfigureAwait(false);

        var counted = await Listed(memberships, people)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var pairs = counted.Select(membership => (membership.ContactId, membership.CampaignId)).ToList();
        var why = request switch
        {
            { Summary: { } count } => await CampaignWhy.ForSummaryAsync(db, pairs, page, count, cancellationToken).ConfigureAwait(false),
            { Activity: { } count } => await CampaignWhy.ForActivityAsync(db, pairs, page, count, period.Since, period.Until, cancellationToken).ConfigureAwait(false),
            _ => null,
        };
        if (request.Activity is not null)
        {
            counted = [.. counted.Where(membership => why!.ContainsKey((membership.ContactId, membership.CampaignId)))];
        }

        // How many touches each listed membership has had, read once for the page by the ceiling's own definition.
        var touches = counted.Count == 0
            ? []
            : await CampaignPeople.TouchesAsync(db, [.. counted.Select(membership => membership.CampaignId).Distinct()], people, cancellationToken).ConfigureAwait(false);

        var items = new List<MembershipItemDto>(page.Count);
        foreach (var (contact, dto) in page.Zip(contacts))
        {
            var mine = counted
                .Where(membership => membership.ContactId == contact.Id)
                .Select(membership => (Membership: membership, Why: why?.GetValueOrDefault((contact.Id, membership.CampaignId))))
                .OrderByDescending(entry => request.Activity is null ? null : entry.Why?.At)
                .ThenBy(entry => order[entry.Membership.CampaignId])
                .ToList();
            if (mine.Count == 0)
            {
                continue;
            }

            var lead = mine[0];
            var (touched, lastTouch) = touches.GetValueOrDefault((contact.Id, lead.Membership.CampaignId));
            items.Add(new MembershipItemDto(
                dto,
                lead.Membership.State,
                ContactMapper.ToOffset(lead.Membership.AddedAt),
                ContactMapper.ToOffset(lead.Membership.UpdatedAt),
                lead.Why,
                [.. mine.Select(entry => new CountedIn(publicIds[entry.Membership.CampaignId], entry.Why))],
                lead.Membership.Source is { } source
                    ? new MembershipSource(new AudienceRef(source.Audience, source.Number), source.Search, ContactMapper.ToOffset(source.LandedAt))
                    : null,
                touched,
                lastTouch is { } at ? ContactMapper.ToOffset(at) : null));
        }

        return new Page<MembershipItemDto>(items, next);
    }

    /// <summary>
    /// The memberships of the listed people, each with where it came from: the search that made it, read beside the
    /// membership by a left join on the row a landing wrote, through its unique index; null for a member added any other way.
    /// </summary>
    internal static IQueryable<ListedMembership> Listed(IQueryable<CampaignContact> memberships, IReadOnlyCollection<int> people) =>
        memberships
            .Where(membership => people.Contains(membership.ContactId))
            .Select(membership => new ListedMembership(
                membership.ContactId,
                membership.CampaignId,
                membership.State,
                membership.AddedAt,
                membership.UpdatedAt,
                membership.Landing == null
                    ? null
                    : new ListedSource(
                        membership.Landing.Audience!.PublicId,
                        membership.Landing.Audience.Number,
                        membership.Landing.SearchWorkItem!.PublicId,
                        membership.Landing.LandedAt)));

    /// <summary>The memberships among these of a person whose own record is not archived.</summary>
    internal static IQueryable<CampaignContact> OfPeopleNotArchived(IQueryable<CampaignContact> memberships) =>
        memberships.Where(membership => membership.Contact!.ArchivedAt == null);

    internal sealed record ListedMembership(int ContactId, int CampaignId, MembershipState State, DateTime AddedAt, DateTime UpdatedAt, ListedSource? Source);

    internal sealed record ListedSource(string Audience, int Number, string Search, DateTime LandedAt);

    private async Task<(int Id, string PublicId)> OneAsync(string campaignId, CancellationToken cancellationToken)
    {
        var campaign = await CampaignService.LoadAsync(db, campaignId, cancellationToken).ConfigureAwait(false);
        return (campaign.Id, campaign.PublicId);
    }

    /// <summary>A page of the people these memberships name, once each, by their public id.</summary>
    private async Task<(List<int> People, string? Next)> ByIdAsync(
        IQueryable<CampaignContact> memberships, string? text, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var fetched = await PageById(db, memberships, text, Paging.DecodeCursor(cursor), limit + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var kept = fetched.Take(limit).ToList();
        return ([.. kept.Select(person => person.Id)], fetched.Count > limit ? Paging.EncodeCursor(kept[^1].PublicId) : null);
    }

    /// <summary>
    /// The query behind <see cref="ByIdAsync"/>'s page, apart so that its plan can be read. It starts from the memberships, so
    /// it grows with the campaigns asked: started from the contacts, SQLite walks every contact of the installation.
    /// </summary>
    internal static IQueryable<PersonById> PageById(
        JasonDbContext db, IQueryable<CampaignContact> memberships, string? text, string? after, int take)
    {
        var people = memberships.Select(membership => new { membership.ContactId, membership.Contact!.PublicId }).Distinct();
        if (text is not null)
        {
            var found = ContactSearch.Apply(db.Contacts, text);
            people = people.Where(person => found.Any(contact => contact.Id == person.ContactId));
        }

        if (after is not null)
        {
            people = people.Where(person => string.Compare(person.PublicId, after) > 0);
        }

        return people
            .OrderBy(person => person.PublicId)
            .Select(person => new PersonById(person.ContactId, person.PublicId))
            .Take(take);
    }

    internal sealed record PersonById(int Id, string PublicId);

    /// <summary>
    /// A page of the people one activity count counts, once each, the latest to whom it happened first; the cursor carries
    /// the moment and the public id of the last one shown.
    /// </summary>
    private async Task<(List<int> People, string? Next)> ByMomentAsync(
        List<int> campaigns,
        CampaignActivityFilter count,
        (DateTime Since, DateTime Until) period,
        string? text,
        string? cursor,
        int limit,
        int? audience,
        bool withoutArchived,
        CancellationToken cancellationToken)
    {
        // A person's place is the latest moment it happened to them, so a page needs only what happened since the earliest
        // moment it shows: the window reads back from the page's top, growing until it holds a page or reaches the period's
        // start. Whoever's latest moment falls inside it is found with that moment; nobody outside it could rank higher.
        var after = MomentCursor(cursor);
        var top = after is { } last ? DateTimeOffset.FromUnixTimeMilliseconds(last.Ms).UtcDateTime : period.Until;
        var span = TimeSpan.FromTicks(Math.Max(TimeSpan.FromHours(1).Ticks, (period.Until - period.Since).Ticks / 32));
        List<PersonMoment> fetched;
        while (true)
        {
            // Compared as spans: near the calendar's start, top - span would fall before it.
            var from = top - period.Since <= span ? period.Since : top - span;
            fetched = await PageByMoment(db, campaigns, count, from, period.Until, text, after, limit + 1, audience, withoutArchived)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (fetched.Count > limit || from == period.Since)
            {
                break;
            }

            span *= 4;
        }

        var kept = fetched.Take(limit).ToList();
        var next = fetched.Count > limit
            ? Paging.EncodeCursor(string.Create(CultureInfo.InvariantCulture, $"{kept[^1].Ms}|{kept[^1].PublicId}"))
            : null;
        return ([.. kept.Select(row => row.ContactId)], next);
    }

    /// <summary>The query behind one pass of <see cref="ByMomentAsync"/>'s window, apart so that its plan can be read.</summary>
    internal static IQueryable<PersonMoment> PageByMoment(
        JasonDbContext db,
        List<int> campaigns,
        CampaignActivityFilter count,
        DateTime from,
        DateTime until,
        string? text,
        (long Ms, string PublicId)? after,
        int take,
        int? audience = null,
        bool withoutArchived = false)
    {
        var rows = CampaignPeople.ByMoment(db, campaigns, count, from, until, audience, withoutArchived);
        if (text is not null)
        {
            var found = ContactSearch.Apply(db.Contacts, text);
            rows = rows.Where(row => found.Any(contact => contact.Id == row.ContactId));
        }

        if (after is { } a)
        {
            rows = rows.Where(row => row.Ms < a.Ms || (row.Ms == a.Ms && string.Compare(row.PublicId, a.PublicId) > 0));
        }

        return rows.OrderByDescending(row => row.Ms).ThenBy(row => row.PublicId).Take(take);
    }

    private static readonly long MinMs = DateTimeOffset.MinValue.ToUnixTimeMilliseconds();

    private static readonly long MaxMs = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    private static (long Ms, string PublicId)? MomentCursor(string? cursor)
    {
        if (Paging.DecodeCursor(cursor) is not { } decoded)
        {
            return null;
        }

        var bar = decoded.IndexOf('|', StringComparison.Ordinal);
        if (bar <= 0
            || !long.TryParse(decoded.AsSpan(0, bar), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms)
            || ms < MinMs || ms > MaxMs)
        {
            throw new ValidationException([new ErrorDetail("cursor", "invalid", "cursor must be the next_cursor returned by an earlier page.")]);
        }

        return (ms, decoded[(bar + 1)..]);
    }

    /// <summary>One filter at most; an activity's period, and a period only with an activity; no state beside a filter.</summary>
    private static string? ValidateListing(ListContactsRequest request, out (DateTime Since, DateTime Until) period)
    {
        period = default;
        var errors = new ValidationErrors();
        if (request.CampaignId is not null && request.CampaignIds is not null)
        {
            errors.Add("campaign_ids", "invalid", "Name the campaigns in campaign_ids or one in campaign_id, not both.");
        }

        if (request.Summary is not null && request.Activity is not null)
        {
            errors.Add("activity", "invalid", "Ask for one count: summary or activity, not both.");
        }

        if ((request.Summary is not null || request.Activity is not null) && request.State is not null)
        {
            errors.Add("state", "invalid", "A count decides who is listed; send state without summary or activity.");
        }

        if (request.Activity is null && (request.Since is not null || request.Until is not null))
        {
            errors.Add(request.Since is not null ? "since" : "until", "invalid", "since and until bound an activity; send activity as well.");
        }

        CampaignNumbers.ValidateAudience(request.Audience, request.CampaignId is not null || request.CampaignIds is { Count: 1 }, errors);

        var text = string.IsNullOrWhiteSpace(request.Query) ? null : request.Query.Trim();
        if (text is { Length: > ContactSearch.MaxLength })
        {
            errors.Add("query", "too_long", string.Create(CultureInfo.InvariantCulture, $"query must be at most {ContactSearch.MaxLength} characters."));
        }

        errors.ThrowIfAny();
        if (request.Activity is not null && request.Summary is null)
        {
            period = CampaignNumbers.Period(request.Since, request.Until);
        }

        return text;
    }

    private async Task<AddContactsItemResult> AddByIdAsync(
        Campaign campaign,
        AddContactsItem item,
        int index,
        Dictionary<int, CampaignContact> memberships,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (HasPayload(item))
        {
            throw new ValidationException([new ErrorDetail(
                ItemField(index, "contact_id"),
                "not_allowed",
                "an item that names contact_id carries no other contact fields; change a contact through contact.update.")]);
        }

        var contact = await ContactService.LoadAsync(db, item.ContactId, cancellationToken).ConfigureAwait(false);
        if (contact.ArchivedAt is not null)
        {
            throw DomainErrors.ContactArchived(contact.PublicId);
        }

        return Enrol(campaign, contact, index, memberships, now, contactCreated: false, explicitReference: true);
    }

    private async Task<AddContactsItemResult> AddByPayloadAsync(
        Campaign campaign,
        AddContactsItem item,
        int index,
        MatchKey? matchKey,
        Dictionary<int, CampaignContact> memberships,
        Dictionary<string, Contact> createdInThisBatch,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var draft = ContactValidation.Validate(item, ItemField(index) + ".");
        if (matchKey is null)
        {
            return Enrol(campaign, NewContact(draft, now), index, memberships, now, contactCreated: true, explicitReference: false);
        }

        var keyValue = matchKey.ValueOf(draft)
            ?? throw new InvalidRequestException("no_match_key", "the item carries no value for the requested match_by key; dedup was asked for, so it is not created blind.");

        if (createdInThisBatch.TryGetValue(keyValue, out var earlier))
        {
            return new AddContactsItemResult(index, AddContactsItemStatus.AlreadyMember, earlier.PublicId, false, MembershipState.Enrolled, null);
        }

        var matches = await FindMatchesAsync(matchKey, keyValue, matchKey.StoredAs(item, keyValue), cancellationToken).ConfigureAwait(false);
        if (matches.Count > 1)
        {
            throw new ConflictException("ambiguous_match", "more than one contact matches the match_by key; resolve the duplicates and import again.");
        }

        if (matches.Count == 0)
        {
            var created = NewContact(draft, now);
            createdInThisBatch[keyValue] = created;
            return Enrol(campaign, created, index, memberships, now, contactCreated: true, explicitReference: false);
        }

        // The match decides identity and nothing else: the payload never patches the contact it found, or an
        // import would silently overwrite work done through contact.update.
        return Enrol(campaign, matches[0], index, memberships, now, contactCreated: false, explicitReference: false);
    }

    private Contact NewContact(ContactDraft draft, DateTime now)
    {
        var contact = ContactService.NewContact(draft, now);
        db.Contacts.Add(contact);
        return contact;
    }

    private AddContactsItemResult Enrol(
        Campaign campaign,
        Contact contact,
        int index,
        Dictionary<int, CampaignContact> memberships,
        DateTime now,
        bool contactCreated,
        bool explicitReference)
    {
        if (contact.Id != 0 && memberships.TryGetValue(contact.Id, out var existing))
        {
            // Naming a contact by id is a deliberate act and re-enrols it; a match found during an import
            // never does, or a bulk re-import would quietly undo every removal the user made.
            if (existing.State == MembershipState.Excluded && explicitReference)
            {
                existing.State = MembershipState.Enrolled;
                existing.UpdatedAt = now;
                return new AddContactsItemResult(index, AddContactsItemStatus.Added, contact.PublicId, false, MembershipState.Enrolled, null);
            }

            return new AddContactsItemResult(index, AddContactsItemStatus.AlreadyMember, contact.PublicId, false, existing.State, null);
        }

        var membership = new CampaignContact
        {
            CampaignId = campaign.Id,
            Contact = contact,
            State = MembershipState.Enrolled,
            AddedAt = now,
            UpdatedAt = now,
        };

        db.CampaignContacts.Add(membership);
        if (contact.Id != 0)
        {
            memberships[contact.Id] = membership;
        }

        return new AddContactsItemResult(index, AddContactsItemStatus.Added, contact.PublicId, contactCreated, MembershipState.Enrolled, null);
    }

    /// <summary>
    /// At most two matches are fetched: one is a hit, two is enough to know the key is ambiguous. Which two is decided by
    /// the contact's own key, so the answer to the same rows is the same answer, and EF Core has no unordered set to warn
    /// about taking a part of. A channel is asked for every text its value may be stored under: two contacts that hold one
    /// address in two of them are one person, and ambiguous.
    /// </summary>
    private async Task<List<Contact>> FindMatchesAsync(MatchKey key, string value, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        if (key is MatchKey.ByChannel byChannel)
        {
            var channel = byChannel.Channel;
            var ids = await db.ContactChannels
                .Where(entry => entry.Channel == channel && texts.Contains(entry.Value) && entry.Contact!.ArchivedAt == null)
                .Select(entry => entry.ContactId)
                .Distinct()
                .OrderBy(id => id)
                .Take(2)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            return await db.Contacts
                .Include(contact => contact.Channels)
                .Where(contact => ids.Contains(contact.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        // The field name is validated to letters, digits and underscores, and both it and the value travel as
        // parameters, so the JSON path cannot carry anything but a field name.
        var path = "$." + ((MatchKey.ByCustomField)key).Field;
        return await db.Contacts
            .FromSqlInterpolated($"SELECT * FROM contacts WHERE archived_at IS NULL AND CAST(json_extract(custom_json, {path}) AS TEXT) = {value}")
            .Include(contact => contact.Channels)
            .OrderBy(contact => contact.Id)
            .Take(2)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static bool HasPayload(AddContactsItem item) =>
        item.FirstName is not null
        || item.LastName is not null
        || item.Company is not null
        || item.Title is not null
        || item.TimeZone is not null
        || item.Channels is not null
        || item.Custom is not null;

    /// <summary>Per-item problems are addressed by row so the caller can find the line in the file it sent.</summary>
    private static string ItemField(int index, string? name = null) =>
        name is null
            ? string.Create(CultureInfo.InvariantCulture, $"contacts[{index}]")
            : string.Create(CultureInfo.InvariantCulture, $"contacts[{index}].{name}");

    private static ErrorBody ErrorOf(DomainException ex) => new(ex.Code, ex.Message, ex.Retryable, ex.Details);

    private static JsonArray Ids(List<string> ids) => new([.. ids.Select(id => (JsonNode?)JsonValue.Create(id))]);
}
