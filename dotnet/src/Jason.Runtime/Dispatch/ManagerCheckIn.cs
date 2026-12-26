using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Execution;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Persistence;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Dispatch;

/// <summary>
/// The work item the runtime creates to have a campaign reviewed — a <em>check-in</em>, which is the only word
/// for it. It is an <c>ai_role</c> item like any other: claimed by the same scan, launched through the same
/// profile resolution, held to the same lease, ended through the same routine. Nothing about the manager loop
/// is a second kind of work.
/// </summary>
public static class ManagerCheckIn
{
    public const string Role = "manager";

    /// <summary>Whether an item is a check-in: the manager's work the runtime itself created, rather than work a role raised for it.</summary>
    public static bool Is(WorkItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Role == Role && item.CreatedByType == ActorType.System;
    }

    /// <summary>
    /// What a review's answer has to look like. A check-in that reported prose would be a review nobody could
    /// count, and the three outcomes are the three things a review can honestly have done.
    /// </summary>
    /// <remarks>
    /// <c>decisions_raised</c> is there so a person reading the review sees what is now waiting on them.
    /// Nothing cross-checks that those are questions this attempt really raised: that would be validation
    /// reading what a result means, and the shape is all a runtime can honestly hold a review to.
    /// </remarks>
    public static JsonNode ResultFormat { get; } = JsonNode.Parse(
        """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "outcome": { "type": "string", "enum": ["acted", "escalated", "nothing"] },
            "summary": { "type": "string", "maxLength": 500 },
            "created_work_items": { "type": "array", "items": { "type": "string" } },
            "cancelled_work_items": { "type": "array", "items": { "type": "string" } },
            "decisions_raised": { "type": "array", "items": { "type": "string" } }
          },
          "required": ["outcome", "summary"]
        }
        """)!;

    /// <summary>
    /// What the review's job normally involves, written into the brief as guidance. It grants nothing: the
    /// runtime's answer to a call outside this list is the answer anybody gets, approvals still park what needs
    /// a person, and being the manager confers no authority. A second permission system here would be a second
    /// place for authority to be wrong.
    /// </summary>
    private static readonly string[] AllowedOperations =
    [
        "workitem.create",
        "workitem.update",
        "workitem.cancel",
        "campaign.update_context",
        Operations.CampaignFinishContacts,
        Operations.CampaignContinueContacts,
        Operations.CampaignReopenContacts,
        "journal.append",
        "rolenote.set",
        "approval.list",
        "report.list",
        Operations.ReplyRecord,
        Operations.DecisionRaise,
        Operations.DecisionList,
        Operations.CampaignPause,
    ];

    /// <summary>
    /// Creates the check-in through the routine every other work item is created by, with two things supplied
    /// rather than derived: the actor, which is the dispatcher, and the lineage, which is the chain of the
    /// thing the review is about.
    /// </summary>
    /// <param name="entry">
    /// The named way into the manager's job the check-in is created with, one of the manager's in
    /// <see cref="RoleEntries"/>, or null for none. This is the one writer of a work item's entry. A name the table does
    /// not give the manager is a programming error, refused before anything is written.
    /// </param>
    /// <param name="requested">
    /// Whether a person asked for this review (<c>campaign.review</c>) rather than the summon deciding it. A requested
    /// review has no cause, says <c>review_intent: requested</c>, moves the quick anchor as every check-in does, and never
    /// moves the deep review's grid, so the daily deep review still comes at its moment. A cause with it is a programming
    /// error.
    /// </param>
    public static async Task<WorkItem> CreateAsync(
        WorkItemService items,
        JasonDbContext db,
        Campaign campaign,
        ManagerCause? cause,
        ManagerOptions options,
        CancellationToken cancellationToken,
        string? entry = null,
        bool requested = false)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(options);
        if (requested && cause is not null)
        {
            throw new ArgumentException("A review a person asked for has no cause in the chronicle.", nameof(cause));
        }

        if (entry is not null && !RoleEntries.Carries(Role, entry))
        {
            throw new ArgumentOutOfRangeException(
                nameof(entry),
                entry,
                $"The {Role} has no entry of that name; its entries are {string.Join(", ", RoleEntries.Of(Role).Order(StringComparer.Ordinal))}.");
        }

        var lineage = await LineageAsync(db, cause, cancellationToken).ConfigureAwait(false);
        var request = new WorkItemCreateRequest(
            campaign.PublicId,
            WorkItemKind.AiRole,
            Role,
            Operation: null,
            ContactId: null,
            ExecutionProfile: null,
            options.Priority,
            NotBefore: null,
            DueAt: null,
            options.TimeoutSeconds,
            HeartbeatSeconds: null,
            options.MaxAttempts,
            Context(cause, requested),
            ResultFormat.DeepClone(),
            Actor: null,
            Reason: requested ? "a person asked for a review" : cause is null ? "the review cadence came round" : "the chronicle asked for a review");

        var item = await items.CreateCoreAsync(request, Actors.Dispatcher, lineage, cancellationToken, entry).ConfigureAwait(false);

        // The cadence is measured from the last check-in the runtime created, not from the last one that
        // finished: a review whose host was missing, or whose answer was refused, must not stop the loop. The
        // next one comes round on time either way.
        campaign.ManagerReviewAnchor = item.CreatedAt;

        // A deep review, and only a deep review the summon decided, moves the grid: on by whole intervals to its first moment
        // after this one, read from the interval in force now, so a runtime that was down for days owes one deep review and
        // not one a day. One a person asked for leaves it, so the daily one still comes at its moment.
        if (!requested && string.Equals(entry, ManagerEntryChoice.DeepReview, StringComparison.Ordinal))
        {
            campaign.DeepReviewDueAt = DeepReviewSchedule.Next(campaign.DeepReviewDueAt, options.DeepReviewSeconds, item.CreatedAt);
        }

        return item;
    }

    /// <summary>
    /// The brief, which is identifiers and constants and nothing else. The dispatcher knows why it woke a
    /// manager and not one thing about what the manager will find; a sentence here would be the dispatcher
    /// reading meaning, which is the one thing it must never do.
    /// </summary>
    internal static JsonObject Context(ManagerCause? cause, bool requested)
    {
        var context = new JsonObject
        {
            // Three values: scheduled when a clock came round, triggered when a line of the chronicle asked, and requested
            // when a person asked (campaign.review). A requested review names no trigger and no cause, as a scheduled one.
            ["review_intent"] = requested ? "requested" : cause is null ? "scheduled" : "triggered",
            ["allowed_operations"] = new JsonArray([.. AllowedOperations.Select(operation => (JsonNode?)JsonValue.Create(operation))]),

            // The one verb that changes what happens next, in a key of its own beside a list that also holds
            // it: a role should not have to pick it out of a list. A scheduled review may find something worth
            // asking about just as a triggered one may, so it is on every brief.
            ["escalation"] = Operations.DecisionRaise,
        };

        if (cause is { } because)
        {
            context["trigger"] = because.Kind;
            context["cause"] = new JsonObject
            {
                ["journal_entry_id"] = because.JournalEntryId,
                ["work_item_id"] = because.WorkItemId,
                ["attempt_id"] = because.AttemptId,

                // The question whose answer woke this review, and null otherwise — the key stays either way,
                // as it does for the others, which is what ManagerCheckInTests pins. A scan's read is one
                // review, so a decision answered behind a failure is read by the manager rather than named
                // in its brief.
                ["decision_id"] = because.DecisionId,
                ["qualifying_count"] = because.QualifyingCount,
            };
        }

        return context;
    }

    /// <summary>
    /// Whose chain this review belongs to. The dispatcher creates the row, but a review of a failed attempt
    /// belongs to that attempt's chain — so lineage is read from the <em>cause</em> and not from the actor,
    /// which would have made every check-in root work and cut the chain at exactly the step that matters.
    /// </summary>
    /// <remarks>
    /// Reading it through <see cref="Lineage.ForCreationAsync"/> rather than by hand is what keeps a failed
    /// provider operation out of <c>Unresolved</c>: an attempt that pinned no profile hands on its own item's
    /// record, and that function is where that rule lives.
    /// </remarks>
    private static async Task<LineageRecord> LineageAsync(JasonDbContext db, ManagerCause? cause, CancellationToken cancellationToken)
    {
        if (cause is not { } because)
        {
            // Nothing caused a scheduled review but the clock, and the clock is the runtime itself: root work,
            // which resolves its profile from the campaign, the role or the default like any other root work.
            return LineageRecord.Root;
        }

        if (because.AttemptId is { Length: > 0 } attempt)
        {
            return await Lineage
                .ForCreationAsync(db, new ActorRef(ActorType.Attempt, attempt), cancellationToken)
                .ConfigureAwait(false);
        }

        // A line with an item but no attempt — a person rejecting an approval is the one that matters — still
        // names the chain the review is about. The rejected item's own record is that chain.
        if (because.WorkItemId is { Length: > 0 } workItem)
        {
            var caused = await db.WorkItems
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.PublicId == workItem, cancellationToken)
                .ConfigureAwait(false);

            return caused is null ? LineageRecord.Root : LineageRecord.Of(caused);
        }

        return LineageRecord.Root;
    }
}
