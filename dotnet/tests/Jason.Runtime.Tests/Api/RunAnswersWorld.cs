using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Contracts.Json;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Approvals;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Dispatch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// A runtime whose store holds a message's identifier, an address and a name in a form that is not plain in every place
/// <see cref="RunAnswerPlaces"/> lists for an answer. A value a run is answered plainly carries <see cref="Mark"/>: of a
/// conversation read, a list of conversations, a read whose answer its contract refused and one that failed, a reply that
/// names the message it answers with its approval and its edit, the do-not-contact register, and the journal's lines about
/// the register and about a verdict. A value a run is answered as it is stored, by decision, carries <see cref="Kept"/>.
/// Nothing else in the store carries either. Beside them stands what a request of any operation needs to be answered.
/// </summary>
internal sealed class RunAnswersWorld : IAsyncDisposable
{
    /// <summary>What every value here holds that is not written plainly and takes the plain form in an answer to a run.</summary>
    public const string Mark = "zephyrine";

    /// <summary>What every value here holds that is not written plainly and is answered to a run as it is stored.</summary>
    public const string Kept = "quillfeather";

    public const string MarkedAddress = "zephyrine&co@example.com";

    public const string MarkedMessage = "<zephyrine-2@mail.example.com>";

    /// <summary>The message a person's reply answers, by the provider's identifier.</summary>
    public const string MarkedAnswered = "<zephyrine-3@mail.example.com>";

    /// <summary>A thread the provider names by its first message.</summary>
    public const string KeptThread = "<quillfeather-root@mail.example.com>";

    private const string KeptAddress = "quillfeather&co@example.com";

    public static readonly DateTimeOffset Nine = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    public static readonly object Ada = new { type = "human", id = "ada" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RunAnswersWorld(RuntimeApiFixture api) => Api = api;

    public RuntimeApiFixture Api { get; }

    /// <summary>The active campaign everything here belongs to, and one more with nobody in it.</summary>
    public string Campaign { get; private set; } = null!;

    public string Spare { get; private set; } = null!;

    /// <summary>The member the read and the verdict are about, and a contact of no campaign.</summary>
    public string Ingrid { get; private set; } = null!;

    public string Grace { get; private set; } = null!;

    /// <summary>The three reads: a thread, a list of threads, and one that failed because its contract refused the answer.</summary>
    public string Read { get; private set; } = null!;

    public string Listed { get; private set; } = null!;

    public string Refused { get; private set; } = null!;

    /// <summary>A read of <see cref="KeptThread"/>, whose person the provider names by an address, and one the provider answered with an error.</summary>
    public string Rooted { get; private set; } = null!;

    public string Failed { get; private set; } = null!;

    /// <summary>A list of threads whose answer its contract refused.</summary>
    public string ListRefused { get; private set; } = null!;

    /// <summary>A reply a person wrote to one message, edited once and tried once, and the approval it waited for.</summary>
    public string Reply { get; private set; } = null!;

    public string ReplyApproval { get; private set; } = null!;

    /// <summary>A role's work and its running attempt: the run a request of a run names. A second one, which ends by waiting.</summary>
    public string Running { get; private set; } = null!;

    public string Attempt { get; private set; } = null!;

    public string Waits { get; private set; } = null!;

    public string WaitsAttempt { get; private set; } = null!;

    /// <summary>A letter nobody has reviewed yet, and the hash a review of it names.</summary>
    public string Send { get; private set; } = null!;

    public string SendHash { get; private set; } = null!;

    public string Decision { get; private set; } = null!;

    public string Approval { get; private set; } = null!;

    public string Block { get; private set; } = null!;

    public string Source { get; private set; } = null!;

    public string Report { get; private set; } = null!;

    /// <summary>The register's entry for <see cref="MarkedAddress"/>, which the reply <see cref="Read"/> shows came from.</summary>
    public string Entry { get; private set; } = null!;

    public string Project { get; private set; } = null!;

    /// <summary>The headers of a request from inside this world's run.</summary>
    public IReadOnlyDictionary<string, string> Inside => new Dictionary<string, string> { ["Jason-Attempt"] = Attempt };

    /// <summary>The thread as the provider answered it, as the read stores it.</summary>
    public static JsonObject Thread => JsonNode.Parse("""
        {
          "thread": {
            "external_id": "501",
            "channel": "email",
            "subject": "Re: Q3 & the \"pilot\"",
            "contact": { "external_id": "48211", "name": "Zephyrine O'Brien" },
            "campaign_external_id": "7714",
            "unread": true,
            "vendor": { "category": { "id": "3", "name": "Interested" }, "has_ai_draft": false }
          },
          "messages": [
            {
              "external_id": "<9f2c@mail.vendor.example>",
              "direction": "outbound",
              "sent_at": "2026-10-14T08:00:00.000Z",
              "from": "sdr@vendor.example",
              "to": ["zephyrine&co@example.com", "marta@example.com"],
              "cc": ["zephyrine!cc@example.com"],
              "bcc": null,
              "subject": "Q3 & the \"pilot\"",
              "body": "<p>Hi, would a short pilot in Q3 help your team?</p>",
              "truncated": false,
              "vendor": { "state": "ok", "status_code": null, "ai_sent_type": "ai_generated_edited" }
            },
            {
              "external_id": "<zephyrine-1@mail.example.com>",
              "direction": "inbound",
              "sent_at": "2026-10-15T07:41:09Z",
              "from": "zephyrine&co@example.com",
              "to": ["sdr@vendor.example"],
              "cc": null,
              "bcc": ["zephyrine|bcc@example.com"],
              "subject": "Re: Q3 & the \"pilot\"",
              "body": "<p>Thanks \u2014 could we talk on Thursday?</p>",
              "truncated": false,
              "vendor": { "state": "needs_attention", "status_code": null, "ai_sent_type": null }
            }
          ],
          "has_more": false,
          "vendor": { "ordering": "oldest_first" }
        }
        """)!.AsObject();

    /// <summary>Another thread: every text of it that a run is answered as it is stored is written in a form that is not plain.</summary>
    public static JsonObject RootedThread
    {
        get
        {
            var thread = Thread;
            var about = thread["thread"]!.AsObject();
            about["external_id"] = KeptThread;
            about["subject"] = "Re: quillfeather & co";
            about["campaign_external_id"] = "quillfeather;7714";
            about["contact"] = new JsonObject { ["external_id"] = MarkedAddress, ["name"] = "Ada" };
            about["vendor"]!["category"] = new JsonObject { ["id"] = "quillfeather;3", ["name"] = "Quillfeather's" };
            var came = thread["messages"]![1]!;
            came["vendor"]!["status_code"] = "zephyrine;250";
            came["subject"] = "Re: quillfeather & co";
            came["body"] = "<p>Quillfeather & co, or me?</p>";
            return thread;
        }
    }

    /// <summary><see cref="Thread"/> as a run is answered it.</summary>
    public static JsonObject ThreadInARun
    {
        get
        {
            var plain = Thread;
            plain["thread"]!["contact"]!["name"] = null;
            var (sent, came) = (plain["messages"]![0]!, plain["messages"]![1]!);
            sent["external_id"] = "at-2026-10-14T08:00:00.000Z";
            sent["to"] = new JsonArray("marta@example.com");
            sent["cc"] = new JsonArray();
            came["external_id"] = "at-2026-10-15T07:41:09Z";
            came["from"] = null;
            came["bcc"] = new JsonArray();
            return plain;
        }
    }

    /// <summary>
    /// Three threads as the provider listed them: the first names its person in a form that is not plain, the second plainly,
    /// and the third by an address, beside the texts a run is answered as they are stored.
    /// </summary>
    public static JsonObject Threads => JsonNode.Parse("""
        {
          "items": [
            {
              "external_id": "501",
              "channel": "email",
              "subject": "Re: Q3 & the \"pilot\"",
              "preview": "Thanks \u2014 could we talk on Thursday?",
              "last_activity_at": "2026-10-15T07:41:09Z",
              "unread": true,
              "contact": { "external_id": "48211", "name": "Zephyrine O'Brien" },
              "campaign_external_id": "7714",
              "has_meeting_intent": null,
              "vendor": { "is_last_message_planned": false, "state": null, "category": null }
            },
            {
              "external_id": "502",
              "channel": "linkedin",
              "subject": null,
              "preview": null,
              "last_activity_at": "2026-10-13T10:00:00.000Z",
              "unread": false,
              "contact": { "external_id": "48212", "name": "Marta Alvarez" },
              "campaign_external_id": "7714",
              "has_meeting_intent": null,
              "vendor": { "is_last_message_planned": false, "state": null, "category": null }
            },
            {
              "external_id": "<quillfeather-root@mail.example.com>",
              "channel": "email",
              "subject": "Re: quillfeather & co",
              "preview": "Quillfeather & co, or me?",
              "last_activity_at": "2026-10-12T10:00:00.000Z",
              "unread": false,
              "contact": { "external_id": "zephyrine&co@example.com", "name": "Ada" },
              "campaign_external_id": "quillfeather;7714",
              "has_meeting_intent": null,
              "vendor": { "is_last_message_planned": false, "state": null, "category": { "id": "quillfeather;3", "name": "Quillfeather's" } }
            }
          ],
          "has_more": false,
          "vendor": { "ordering": "last_activity_desc" }
        }
        """)!.AsObject();

    /// <summary>The request that made the read, under its key: sent again, it answers with the read.</summary>
    public object ReadRequest => new
    {
        campaign_id = Campaign,
        kind = "provider_op",
        operation = "conversation.get",
        context = new { input = new { thread = new { external_id = "501" }, limit = 20, offset = 0 } },
        idempotency_key = "read-501",
        actor = Ada,
    };

    public static async Task<RunAnswersWorld> StartAsync()
    {
        var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        var world = new RunAnswersWorld(api);
        try
        {
            await world.SeedAsync();
            return world;
        }
        catch
        {
            await api.DisposeAsync();
            throw;
        }
    }

    /// <summary>A request from inside this world's run where <paramref name="insideARun"/> says so, and from outside any otherwise.</summary>
    public Task<(HttpStatusCode Status, string Body)> AskAsync(string operation, object body, bool insideARun) =>
        Api.PostAsync(operation, body, insideARun ? Inside : null, Ct);

    public ValueTask DisposeAsync() => Api.DisposeAsync();

    private async Task SeedAsync()
    {
        Campaign = (await Api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Autumn outreach", actor = Ada }, Ct)).Id;
        Spare = (await Api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Spring outreach", actor = Ada }, Ct)).Id;
        await Api.PostOkAsync<CampaignDto>(Operations.CampaignStart, new { campaign_id = Campaign, actor = Ada }, Ct);
        Ingrid = await PersonAsync("Ingrid", "ingrid&quillfeather@fjordline.example", "O'Quillfeather");
        Grace = await PersonAsync("Grace", "grace@navy.example");
        await Api.PostOkAsync<AddContactsResult>(Operations.CampaignAddContacts, new { campaign_id = Campaign, contacts = new[] { new { contact_id = Ingrid } }, actor = Ada }, Ct);

        Read = (await Api.PostOkAsync<WorkItemDto>(Operations.WorkItemCreate, ReadRequest, Ct)).Id;
        Listed = await WorkAsync("conversation.list", new { limit = 20, offset = 0, source = "inbound" });
        Refused = await WorkAsync("conversation.get", new { thread = new { external_id = "502" }, limit = 20, offset = 0 });
        Rooted = await WorkAsync("conversation.get", new { thread = new { external_id = KeptThread }, limit = 20, offset = 0 });
        Failed = await WorkAsync("conversation.get", new { thread = new { external_id = "503" }, limit = 20, offset = 0 });
        ListRefused = await WorkAsync("conversation.list", new { limit = 20, offset = 20, source = "inbound" });
        Reply = await WorkAsync("conversation.reply", Replying("Thursday at 10 works."), Ingrid);
        await Api.PostOkAsync<WorkItemDto>(Operations.WorkItemUpdate, new { work_item_id = Reply, set = new { input = Replying("Thursday at 11 works.") }, actor = Ada }, Ct);
        Send = await WorkAsync(
            "message.send",
            new
            {
                channel = "email",
                sender = new { external_id = "12", address = "sdr@vendor.example" },
                message = new { format = "email", subject = "Thursday", body = "Thursday at 10 works." },
            },
            Ingrid);
        SendHash = (await Api.PostOkAsync<WorkItemDto>(Operations.WorkItemGet, new { work_item_id = Send }, Ct)).ReviewHash!;
        await StoreAsync();

        // The register, through its own verbs: an entry that stands, and one that was put on it and taken off again.
        Entry = (await Api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = MarkedAddress, reason = "Asked not to be emailed.", actor = Ada }, Ct)).Id;
        await Api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = "zephyrine!left@example.com", actor = Ada }, Ct);
        await Api.PostOkAsync<SuppressionRemovedDto>(Operations.SuppressionRemove, new { channel = "email", value = "zephyrine!left@example.com", reason = "They asked to be written to again.", actor = Ada }, Ct);
        await Api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = "marta@example.com", actor = Ada }, Ct);

        Report = (await Api.PostOkAsync<ReportDto>(Operations.ReportSubmit, new { effect = "email_sent", tool = "some-other-cli", summary = "Sent by hand.", campaign_id = Campaign, actor = Ada, idempotency_key = "report-1" }, Ct)).Id;
        Project = (await Api.PostOkAsync<ProjectDto>(Operations.ProjectCreate, new { name = "Fjordline", actor = Ada }, Ct)).Id;
        await Api.PostOkAsync<RoleNoteDto>(Operations.RoleNoteSet, new { campaign_id = Campaign, role = "planner", note = new { plan = "two letters" }, actor = Ada }, Ct);

        // The verdict last: it is then the newest line about the member, which their own record carries.
        await Api.PostOkAsync<JournalEntryDto>(Operations.ReplyRecord, Verdict(MarkedMessage), Ct);
    }

    /// <summary>A verdict on the thread's reply that names it as <paramref name="message"/>.</summary>
    public object Verdict(string message) => new
    {
        campaign_id = Campaign,
        plugin_id = "mailbox",
        thread_id = "501",
        message_id = message,
        message_at = "2026-10-15T07:41:09Z",
        contact_id = Ingrid,
        category = "interested",
        confidence = 0.9,
        reaction = "draft",
        nature = "person",
        actor = Ada,
    };

    /// <summary>A reply in <see cref="KeptThread"/> that names the message it answers by the provider's identifier.</summary>
    private static object Replying(string body) =>
        new { channel = "email", thread = new { external_id = KeptThread }, body, reply_to_message = new { external_id = MarkedAnswered } };

    private async Task<string> PersonAsync(string firstName, string email, string? lastName = null) =>
        (await Api.PostOkAsync<ContactDto>(Operations.ContactCreate, new { first_name = firstName, last_name = lastName, channels = new[] { new { channel = "email", value = email } }, actor = Ada }, Ct)).Id;

    private async Task<string> WorkAsync(string operation, object input, string? contact = null) =>
        (await Api.PostOkAsync<WorkItemDto>(Operations.WorkItemCreate, new { campaign_id = Campaign, kind = "provider_op", operation, contact_id = contact, context = new { input }, actor = Ada }, Ct)).Id;

    /// <summary>What no verb writes: the reads' results as the dispatcher records them, a running role, and the rows a listing opens.</summary>
    private async Task StoreAsync()
    {
        var now = Nine.UtcDateTime;
        using var scope = Api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var campaign = await db.Campaigns.SingleAsync(c => c.PublicId == Campaign, Ct);
        var items = await db.WorkItems.Include(w => w.Attempts).ToDictionaryAsync(w => w.PublicId, StringComparer.Ordinal, Ct);

        Ended(items[Read], AttemptStatus.Succeeded).WorkItem!.Result = Thread;
        Ended(items[Listed], AttemptStatus.Succeeded).WorkItem!.Result = Threads;
        AnswerRefused(items[Refused], Thread);
        AnswerRefused(items[ListRefused], Threads);

        Ended(items[Rooted], AttemptStatus.Succeeded).WorkItem!.Result = RootedThread;
        var failed = Ended(items[Failed], AttemptStatus.Failed);
        failed.WorkItem!.LastError = new AttemptErrorDto("conversation_not_found", $"The provider holds no thread of {KeptAddress}.", false, Class: FailureClass.Permanent);
        failed.Error = failed.WorkItem.LastError;
        failed.Provenance = failed.Provenance! with { ExternalIdsReturned = Returned() };
        Api.Resolve<JournalWriter>().Append(db, Actors.Dispatcher, JournalKinds.WorkItemFailed, campaign: null, key: failed.PublicId, updated: JsonSerializer.SerializeToNode(failed.Error, JasonJson.Options), workItem: failed.WorkItem, attempt: failed);

        var tried = AnswerRefused(items[Reply], new JsonObject { ["answered"] = MarkedAnswered });
        tried.ContextSnapshot = tried.WorkItem!.Context.DeepClone().AsObject();

        (Running, Attempt) = Run(db, campaign, now);
        (Waits, WaitsAttempt) = Run(db, campaign, now);
        await db.SaveChangesAsync(Ct);

        var asked = await db.Attempts.Include(a => a.WorkItem).SingleAsync(a => a.PublicId == Attempt, Ct);
        Decision = PublicId.New("dec");
        db.Decisions.Add(new Decision
        {
            PublicId = Decision,
            Campaign = campaign,
            WorkItem = asked.WorkItem,
            Attempt = asked,
            Question = "Which subject line for the second letter?",
            Status = DecisionStatus.Pending,
            RaisedAt = now,
        });

        var held = WorkItemFactory.NewProviderOp(campaign, "message.send", now);
        db.WorkItems.Add(held);
        var block = BlockRows.Block(held, now, now.AddHours(1));
        db.ProviderBlocks.Add(block);
        Block = block.PublicId;

        var source = new EventSource { PublicId = PublicId.New("evs"), PluginId = "mailbox", BindingIdentity = EventSource.NoBinding, CreatedAt = now };
        db.EventSources.Add(source);
        Source = source.PublicId;
        await db.SaveChangesAsync(Ct);

        await ReplyParkedAsync(db, campaign);
        var line = await db.Journal.OrderBy(entry => entry.Id).FirstAsync(entry => entry.Kind == JournalKinds.WorkItemFailed, Ct);
        db.SubscriptionRuns.Add(new SubscriptionRun
        {
            PublicId = PublicId.New("sbr"),
            Kind = JournalKinds.WorkItemFailed,
            LineId = line.Id,
            LinePublicId = line.PublicId,
            Status = SubscriptionRunStatus.Succeeded,
            Envelope = new JsonObject { ["seen"] = new JsonObject { ["address"] = KeptAddress } },
            StartedAt = now,
            EndedAt = now,
        });
        await db.SaveChangesAsync(Ct);

        Approval = "apr_01K7QN0000000000000000000A";
        await RecordedExchangesTests.Seed.ApprovalAsync(Api, Approval, "Ada", "Lovelace", decided: false);
    }

    /// <summary>The one attempt of an item whose plugin's answer its contract refused, the answer kept whole and in the trace.</summary>
    private static Attempt AnswerRefused(WorkItem item, JsonObject answer)
    {
        var refused = Ended(item, AttemptStatus.Failed);
        item.LastError = new AttemptErrorDto("result_invalid", $"The plugin's answer is not the shape '{item.Operation}' publishes, so nothing can read it as a result.", false, Class: FailureClass.Ambiguous);
        refused.Error = item.LastError with { Trace = answer.ToJsonString() };
        refused.Provenance = refused.Provenance! with { RejectedResult = answer, ExternalIdsReturned = Returned() };
        return refused;
    }

    /// <summary>What a plugin named beside an answer that was refused, or beside its error.</summary>
    private static Dictionary<string, string> Returned() => new() { ["message"] = "<zephyrine-1@mail.example.com>", ["contact"] = MarkedAddress };

    /// <summary>The approval the reply was parked under, its preview composed as the claim composes it.</summary>
    private async Task ReplyParkedAsync(JasonDbContext db, Campaign campaign)
    {
        var item = await db.WorkItems.SingleAsync(w => w.PublicId == Reply, Ct);
        var contact = await db.Contacts.Include(c => c.Channels).SingleAsync(c => c.PublicId == Ingrid, Ct);
        var document = new JsonObject
        {
            ["binding_identity"] = null,
            ["input"] = new JsonObject
            {
                ["args"] = item.Context["input"]!.DeepClone(),
                ["contacts"] = new JsonArray(new JsonObject
                {
                    ["id"] = contact.PublicId,
                    ["channels"] = new JsonArray(new JsonObject { ["channel"] = "email", ["value"] = contact.Channels.Single().Value, ["primary"] = true }),
                    ["external_ids"] = new JsonObject(),
                }),
                ["idempotency_key"] = item.PublicId,
            },
            ["operation"] = "conversation.reply",
            ["operation_version"] = 1,
            ["plugin"] = "mailbox",
            ["work_item"] = item.PublicId,
        };
        var subject = new ApprovalSubject(document, "sha256:" + new string('c', 64));
        ReplyApproval = PublicId.New("apr");
        db.Approvals.Add(new Approval
        {
            PublicId = ReplyApproval,
            WorkItem = item,
            CampaignId = campaign.Id,
            Operation = "conversation.reply",
            OperationVersion = 1,
            Subject = subject.Document,
            SubjectHash = subject.Hash,
            Preview = ApprovalPreview.Of(OperationCatalog.Find("conversation.reply")!, subject, campaign, contact, "email"),
            PluginId = "mailbox",
            RouteScope = RouteScope.GlobalDefault,
            PluginSnapshotId = "snp_01K7QN00000000000000000001",
            RoutingSnapshotId = "rts_01K7QN00000000000000000001",
            Reason = ApprovalGate.ApprovalRequired,
            RequestedAt = Nine.UtcDateTime,
            Status = ApprovalStatus.Approved,
            DecidedAt = Nine.UtcDateTime,
            DecidedByType = ActorType.Human,
            DecidedById = "ada",
        });
    }

    private static Attempt Ended(WorkItem item, AttemptStatus status)
    {
        var now = Nine.UtcDateTime;
        item.Status = status == AttemptStatus.Succeeded ? WorkItemStatus.Succeeded : WorkItemStatus.Failed;
        item.AttemptCount = 1;
        item.FinishedAt = now;
        var attempt = WorkItemFactory.NewAttempt(item, 1, status, now);
        attempt.StartedAt = now;
        attempt.FinishedAt = now;
        attempt.Provenance = new AttemptProvenanceDto(
            "mailbox", "1.0.0", "sha256:0", PluginProtocol.CurrentVersion, PluginProtocol.OperationContractVersion, item.Operation, 1,
            "snp_01K7QN00000000000000000001", "rts_01K7QN00000000000000000001", RouteScope.GlobalDefault, "sha256:0", CorrelationId: attempt.PublicId);
        return attempt;
    }

    private static (string Item, string Attempt) Run(JasonDbContext db, Campaign campaign, DateTime now)
    {
        var item = WorkItemFactory.NewAiRole(campaign, "planner", now);
        item.Status = WorkItemStatus.Processing;
        var attempt = WorkItemFactory.NewAttempt(item, 1, AttemptStatus.Running, now);
        db.WorkItems.Add(item);
        db.Attempts.Add(attempt);
        return (item.PublicId, attempt.PublicId);
    }
}
