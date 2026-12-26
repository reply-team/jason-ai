using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Operations;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Persistence;
using Jason.Runtime.WorkItems;

namespace Jason.Runtime.Tests.Replies;

/// <summary>
/// A read of a conversation as it stands once it has ended: the <c>conversation.get</c> work item, the attempt that ran it
/// with the plugin it ran at, and the page it answered, in the shape the operation's contract publishes. Shared by the
/// tests that name a reply by such a read.
/// </summary>
internal static class ConversationReads
{
    internal const string Mailbox = "mailbox";

    internal const string InThread = "thr-1042";

    /// <summary>When the reply was sent, as its provider writes it: to the second, where the runtime writes the millisecond.</summary>
    internal const string SentAt = "2026-09-14T11:30:00Z";

    private static readonly DateTime Noon = new(2026, 9, 14, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A read that succeeded at <paramref name="plugin"/> with <paramref name="page"/>, or with one page that is the whole
    /// thread and holds the reply. The page is held to the operation's contract, as a plugin's answer is, unless
    /// <paramref name="asStored"/> says it stands for a row no plugin answered.
    /// </summary>
    internal static async Task<WorkItem> SucceededAsync(
        JasonDbContext db,
        Campaign campaign,
        JsonNode? page = null,
        string plugin = Mailbox,
        string thread = InThread,
        int offset = 0,
        ActorRef? by = null,
        bool asStored = false)
    {
        var read = Asked(campaign, thread, offset, by);
        read.Status = WorkItemStatus.Succeeded;
        read.FinishedAt = Noon;
        read.AttemptCount = 1;
        read.Result = asStored ? page : page ?? Page(Message("inbound", SentAt));
        if (!asStored)
        {
            Assert.Empty(OutcomeContract.CheckResult(OperationCatalog.Find(Responder.ReadOperation)!, read.Result));
        }

        db.WorkItems.Add(read);
        db.Attempts.Add(Ran(read, 1, AttemptStatus.Succeeded, plugin));
        await db.SaveChangesAsync(Ct);
        return read;
    }

    /// <summary>A read of the thread asked for and not yet claimed; nothing is saved.</summary>
    internal static WorkItem Asked(Campaign campaign, string thread = InThread, int offset = 0, ActorRef? by = null)
    {
        var read = WorkItemFactory.NewProviderOp(campaign, Responder.ReadOperation, now: Noon);
        var creator = by ?? new ActorRef(ActorType.System, "dispatcher");
        read.CreatedByType = creator.Type;
        read.CreatedById = creator.Id;
        read.Context = new JsonObject
        {
            [WorkItemService.InputKey] = new JsonObject
            {
                ["thread"] = new JsonObject { ["external_id"] = thread },
                ["limit"] = Responder.ReadLimit,
                ["offset"] = offset,
            },
        };
        return read;
    }

    /// <summary>One attempt of the read, claimed with the context the read has now, its provenance naming the plugin it ran at.</summary>
    internal static Attempt Ran(WorkItem read, int number, AttemptStatus status, string plugin)
    {
        var attempt = WorkItemFactory.NewAttempt(read, number, status, Noon);
        attempt.FinishedAt = Noon;
        attempt.Provenance = new AttemptProvenanceDto(
            plugin, "1.0.0", "sha256:0", 1, 1, Responder.ReadOperation, 1, "snp_01K5B7Q2WE5X3M9T0YH4C6RDNC", "rts_01K5B7Q2WE5X3M9T0YH4C6RDND", RouteScope.GlobalDefault, "sha256:1");
        return attempt;
    }

    /// <summary>A page that ends its thread and holds these messages, the oldest first.</summary>
    internal static JsonObject Page(params JsonObject[] messages) => new()
    {
        ["thread"] = new JsonObject
        {
            ["external_id"] = InThread,
            ["channel"] = "email",
            ["subject"] = "Spring",
            ["contact"] = new JsonObject { ["external_id"] = "p-77", ["name"] = "Marta Example" },
            ["campaign_external_id"] = null,
            ["unread"] = true,
            ["vendor"] = new JsonObject { ["category"] = null, ["has_ai_draft"] = false },
        },
        ["messages"] = new JsonArray([.. messages]),
        ["has_more"] = false,
        ["vendor"] = new JsonObject { ["ordering"] = "oldest_first" },
    };

    /// <summary>A page of a thread on this channel that ends with a reply from this writer.</summary>
    internal static JsonObject PageFrom(string channel, string? from)
    {
        var page = Page(Message("inbound", SentAt, from: from));
        page["thread"]!["channel"] = channel;
        return page;
    }

    /// <summary>One message of a page, by whose it is and when it was sent.</summary>
    internal static JsonObject Message(string direction, string? sentAt, string? id = "<r1@mail.example.test>", string? from = "marta@example.test") => new()
    {
        ["external_id"] = id,
        ["direction"] = direction,
        ["sent_at"] = sentAt,
        ["from"] = from,
        ["to"] = new JsonArray("ada@example.test"),
        ["cc"] = null,
        ["bcc"] = null,
        ["subject"] = "Re: Spring",
        ["body"] = "Thursday at 10 would work.",
        ["truncated"] = false,
        ["vendor"] = new JsonObject { ["state"] = "ok", ["status_code"] = null, ["ai_sent_type"] = null },
    };
}
