using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Runtime.Approvals;
using Jason.Runtime.Campaigns;
using Jason.Runtime.Contacts;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Domain;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Replies;
using Jason.Runtime.Tests.Events;
using Jason.Runtime.Tests.Harness;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Replies;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Jason.Runtime.Tests.Events.EventStoreFixture;

namespace Jason.Runtime.Tests.Dispatch;

/// <summary>
/// Whoever wrote is put away, archived or taken out of the campaign, while their reply waits to be read, as a person does
/// with one of two contacts of somebody who just wrote back. The two items the respond step made for the reply, the read of
/// the thread and the responder, reach nobody and go on to their end, since the reply may ask to stop. Everything else open
/// about the contact is cancelled, and what the run makes about them is refused.
/// </summary>
public class ReplyOfOnePutAwayTests
{
    private const string Archived = "contact.archive";

    private const string Removed = "campaign.remove_contacts";

    private const string Address = "marta@example.test";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The reply to its end, for one of two contacts of an address and for one contact alone. The read is claimed and the
    /// responder runs, though the one the reply names is put away before either has started. The answer the run makes for
    /// them is refused, saying why; the stop it records is on the register; the run ends as any run does, and wakes no
    /// manager. The next letter to the address is refused: the other contact's, which a person had approved, or that of a
    /// contact made of the address later.
    /// </summary>
    [Theory]
    [InlineData(Archived, true)]
    [InlineData(Archived, false)]
    [InlineData(Removed, true)]
    [InlineData(Removed, false)]
    [Critical(Family.S1, "a stop is recorded though the one who wrote is put away while it is read")]
    public async Task A_stop_is_recorded_though_the_one_who_wrote_is_put_away_while_it_is_read(string act, bool pair)
    {
        using var harness = Harness();
        var store = new EventStoreFixture(harness.Open, harness.Clock);
        var source = await store.SourceAsync();
        var campaign = await store.CampaignAsync(pins: (Reader, "p_1"));
        var wrote = await ContactAsync(store, campaign, pinned: true);
        var letter = pair ? await ApprovedLetterAsync(harness, campaign, await ContactAsync(store, campaign, pinned: true)) : null;
        await store.StoreAsync(source, null, Page("c-1", Moved()));
        Assert.Equal(1, await harness.RespondAsync(Ct));
        Assert.Equal(1, await harness.SummonAsync(Ct));
        await EndAsync(harness, item => item.Role == ManagerCheckIn.Role);

        await PutAwayAsync(harness, act, campaign, wrote);

        Assert.Equal(await IdAsync(harness, item => item.Operation == Responder.ReadOperation), Assert.Single(await harness.ClaimAsync(Ct)).WorkItemPublicId);
        await EndAsync(harness, item => item.Operation == Responder.ReadOperation);
        Assert.Equal(1, await harness.ResumeAsync(Ct));
        var run = Assert.Single(await harness.ClaimAsync(Ct));
        Assert.Equal(await IdAsync(harness, item => item.Role == Responder.Role), run.WorkItemPublicId);
        await StartAsync(harness, run);

        var refused = await Assert.ThrowsAsync<ConflictException>(() => AnswerAsync(harness, run, campaign, wrote));
        await StopAsync(harness, run, campaign, wrote);
        var ended = await CompleteAsync(harness, run);

        Assert.Equal(act == Archived ? "contact_archived" : "contact_not_member", refused.Code);
        Assert.Equal(WorkItemStatus.Succeeded, ended.Status);
        Assert.Equal(0, await harness.SummonAsync(Ct));
        letter ??= await LetterAsync(harness, campaign, await ContactAsync(store, campaign, pinned: false));
        Assert.Empty(await harness.ClaimAsync(Ct));
        var next = await harness.ReadItemAsync(letter, Ct);
        Assert.Equal((WorkItemStatus.Failed, AttemptErrors.Suppressed), (next.Status, Assert.Single(next.Attempts).Error?.Code));
        await using var db = harness.Open();
        Assert.Equal(("email", Address), await db.Suppressions.Select(entry => ValueTuple.Create(entry.Channel, entry.Value)).SingleAsync(Ct));
        Assert.NotNull(await OptOuts.StandingAsync(db, wrote.Id, Ct));
    }

    /// <summary>
    /// The two go on by who made them and what they do, never by the role's name: a responder or a read of a thread that a
    /// person or a role made about the same contact is cancelled, and so is every other open item, the runtime's own critic
    /// of a letter among them.
    /// </summary>
    [Theory]
    [InlineData(Archived)]
    [InlineData(Removed)]
    public async Task Everything_else_open_about_them_is_cancelled(string act)
    {
        using var harness = Harness();
        var (campaign, wrote) = await RepliedAsync(harness);
        var others = new List<string>();
        await using (var db = harness.Open())
        {
            foreach (var (by, id) in new[] { (ActorType.Human, "ada"), (ActorType.Role, "manager"), (ActorType.Attempt, "att_01JB6K8TQ2W9V4MZ0C3Y7H5NRD") })
            {
                others.Add(Add(db, campaign, wrote, WorkItemFactory.NewAiRole(campaign, Responder.Role, Noon), by, id));
                others.Add(Add(db, campaign, wrote, WorkItemFactory.NewProviderOp(campaign, Responder.ReadOperation, Noon), by, id));
            }

            others.Add(Add(db, campaign, wrote, WorkItemFactory.NewAiRole(campaign, "critic", Noon), ActorType.System, Actors.Runtime.Id));
            others.Add(Add(db, campaign, wrote, WorkItemFactory.NewProviderOp(campaign, "message.send", Noon), ActorType.Human, "ada"));
            others.Add(Add(db, campaign, wrote, WorkItemFactory.NewProviderOp(campaign, "conversation.reply", Noon), ActorType.Attempt, "att_01JB6K8TQ2W9V4MZ0C3Y7H5NRD"));
            await db.SaveChangesAsync(Ct);
        }

        await PutAwayAsync(harness, act, campaign, wrote);

        await using var check = harness.Open();
        Assert.Equal(others.Order(), (await check.WorkItems.Where(item => item.Status == WorkItemStatus.Cancelled).Select(item => item.PublicId).ToListAsync(Ct)).Order());
        Assert.Equal((WorkItemStatus.Created, WorkItemStatus.Waiting), await TheTwoAsync(check));
        Assert.Equal(WaitStatus.Open, (await check.WorkItemWaits.SingleAsync(Ct)).Status);
    }

    /// <summary>A campaign that is over reads no reply: archiving it cancels the two with everything else.</summary>
    [Fact]
    public async Task An_archived_campaign_cancels_the_two_as_well()
    {
        using var harness = Harness();
        var (campaign, _) = await RepliedAsync(harness);

        await using (var db = harness.Open())
        {
            await new CampaignService(db, new JournalWriter(harness.Clock), harness.Clock, TestCanceller.New(harness.Clock), TestHarness.FoldersFor(db))
                .ArchiveAsync(new CampaignTransitionRequest(campaign.PublicId, Ada, "it is over"), Ct);
        }

        await using var check = harness.Open();
        Assert.Equal((WorkItemStatus.Cancelled, WorkItemStatus.Cancelled), await TheTwoAsync(check));
        Assert.Equal(WaitStatus.Cancelled, (await check.WorkItemWaits.SingleAsync(Ct)).Status);
    }

    private static readonly ActorRef Ada = new(ActorType.Human, "ada");

    private static DispatchHarness Harness()
    {
        var harness = new DispatchHarness(Noon);
        InboundSyncHarvestTests.Load(harness, TestPlugins.Loaded(Reader, operations: ["conversation.list", Responder.ReadOperation, "conversation.reply", "message.send"]));
        InboundSyncHarvestTests.RouteAll(harness, Reader);
        return harness;
    }

    /// <summary>A campaign one of whose people wrote back: the read of the thread is queued and the responder waits on it.</summary>
    private static async Task<(Campaign Campaign, Contact Wrote)> RepliedAsync(DispatchHarness harness)
    {
        var store = new EventStoreFixture(harness.Open, harness.Clock);
        var source = await store.SourceAsync();
        var campaign = await store.CampaignAsync(pins: (Reader, "p_1"));
        var wrote = await ContactAsync(store, campaign, pinned: true);
        await store.StoreAsync(source, null, Page("c-1", Moved()));
        Assert.Equal(1, await harness.RespondAsync(Ct));
        return (campaign, wrote);
    }

    /// <summary>A member of the campaign with the one address, linked to the one record at the provider or to none.</summary>
    private static async Task<Contact> ContactAsync(EventStoreFixture store, Campaign campaign, bool pinned)
    {
        var contact = new Contact { PublicId = PublicId.New("cnt"), FirstName = "Marta", CreatedAt = Noon, UpdatedAt = Noon };
        contact.Channels.Add(new ContactChannel { Channel = "email", Value = Address, IsPrimary = true });
        await using (var db = store.Open())
        {
            db.Contacts.Add(contact);
            if (pinned)
            {
                db.ExternalIds.Add(new ExternalId
                {
                    Contact = contact,
                    PluginId = Reader,
                    Kind = "contact",
                    Value = "c_1001",
                    RecordedAt = Noon.AddDays(-2),
                    RecordedByAttemptId = "att_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
                });
            }

            await db.SaveChangesAsync(Ct);
        }

        await store.MemberAsync(contact, campaign);
        return contact;
    }

    private static async Task PutAwayAsync(DispatchHarness harness, string act, Campaign campaign, Contact contact)
    {
        await using var db = harness.Open();
        var (journal, canceller) = (new JournalWriter(harness.Clock), TestCanceller.New(harness.Clock));
        if (act == Archived)
        {
            await new ContactService(db, journal, harness.Clock, canceller).ArchiveAsync(new ContactArchiveRequest(contact.PublicId, Ada, "a duplicate"), Ct);
        }
        else
        {
            await new MembershipService(db, journal, harness.Clock, canceller).RemoveAsync(new RemoveContactsRequest(campaign.PublicId, [contact.PublicId], Ada, "a duplicate"), Ct);
        }
    }

    /// <summary>The respond step's own two: where the read and the responder stand.</summary>
    private static async Task<(WorkItemStatus Read, WorkItemStatus Responder)> TheTwoAsync(JasonDbContext db)
    {
        var own = await db.WorkItems.AsNoTracking().Where(item => item.CreatedByType == ActorType.System && item.CreatedById == Actors.Dispatcher.Id).ToListAsync(Ct);
        return (own.Single(item => item.Operation == Responder.ReadOperation).Status, own.Single(item => item.Role == Responder.Role).Status);
    }

    private static string Add(JasonDbContext db, Campaign campaign, Contact contact, WorkItem item, ActorType by, string? id)
    {
        (item.Campaign, item.CampaignId, item.ContactId, item.CreatedByType, item.CreatedById) = (null, campaign.Id, contact.Id, by, id);
        db.WorkItems.Add(item);
        return item.PublicId;
    }

    private static async Task<string> LetterAsync(DispatchHarness harness, Campaign campaign, Contact contact)
    {
        await using var db = harness.Open();
        var item = WorkItemFactory.NewProviderOp(campaign, "message.send", Noon);
        item.Context = new JsonObject
        {
            [WorkItemService.InputKey] = new JsonObject
            {
                ["channel"] = "email",
                ["sender"] = new JsonObject { ["external_id"] = "snd-1", ["address"] = "sales@example.test" },
                ["message"] = new JsonObject { ["format"] = "email", ["subject"] = "Hello", ["body"] = "Hello again." },
            },
        };
        var id = Add(db, campaign, contact, item, ActorType.Human, "ada");
        await db.SaveChangesAsync(Ct);
        return id;
    }

    /// <summary>A letter the claim parked for a person, who approved it: the next claim would send it.</summary>
    private static async Task<string> ApprovedLetterAsync(DispatchHarness harness, Campaign campaign, Contact contact)
    {
        var letter = await LetterAsync(harness, campaign, contact);
        Assert.Empty(await harness.ClaimAsync(Ct));
        await using var db = harness.Open();
        var asked = await db.Approvals.Where(approval => approval.Status == ApprovalStatus.Pending).Select(approval => approval.PublicId).SingleAsync(Ct);
        await new ApprovalService(db, new JournalWriter(harness.Clock), harness.Clock).ApproveAsync(new ApprovalDecisionRequest(asked, Ada, "reads well"), Ct);
        return letter;
    }

    private static async Task<string> IdAsync(DispatchHarness harness, System.Linq.Expressions.Expression<Func<WorkItem, bool>> which)
    {
        await using var db = harness.Open();
        return (await db.WorkItems.SingleAsync(which, Ct)).PublicId;
    }

    private static async Task EndAsync(DispatchHarness harness, System.Linq.Expressions.Expression<Func<WorkItem, bool>> which)
    {
        await using var db = harness.Open();
        var item = await db.WorkItems.SingleAsync(which, Ct);
        (item.Status, item.FinishedAt) = (WorkItemStatus.Succeeded, Noon);
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>The responder's process, started as its handler starts it.</summary>
    private static async Task StartAsync(DispatchHarness harness, ClaimedWork run)
    {
        await using var db = harness.Open();
        var attempt = await db.Attempts.Include(row => row.WorkItem).SingleAsync(row => row.PublicId == run.AttemptPublicId, Ct);
        (attempt.Status, attempt.StartedAt, attempt.WorkItem!.Status) = (AttemptStatus.Running, Noon, WorkItemStatus.Processing);
        await db.SaveChangesAsync(Ct);
    }

    private static ActorRef Run(ClaimedWork run) => new(ActorType.Attempt, run.AttemptPublicId);

    /// <summary>The answer a run makes in the person's thread, as <c>workitem.create</c> takes it.</summary>
    private static async Task<WorkItemDto> AnswerAsync(DispatchHarness harness, ClaimedWork run, Campaign campaign, Contact contact)
    {
        using var scope = harness.Scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<WorkItemService>().CreateAsync(
            new WorkItemCreateRequest(
                campaign.PublicId, WorkItemKind.ProviderOp, Role: null, "conversation.reply", contact.PublicId, ExecutionProfile: null, Priority: null, NotBefore: null, DueAt: null,
                TimeoutSeconds: null, HeartbeatSeconds: null, MaxAttempts: null,
                new JsonObject
                {
                    [WorkItemService.InputKey] = new JsonObject
                    {
                        ["channel"] = "email",
                        ["thread"] = new JsonObject { ["external_id"] = "t_501" },
                        ["body"] = "Understood.",
                    },
                },
                ResultFormat: null, Run(run), Reason: "an answer"),
            Ct);
    }

    private static async Task StopAsync(DispatchHarness harness, ClaimedWork run, Campaign campaign, Contact contact)
    {
        await using var db = harness.Open();
        await new ReplyService(db, new JournalWriter(harness.Clock)).RecordAsync(
            ReplyLines.Request(campaign, contact, "t_501", "m-1", Stamp(Noon.AddHours(-3)), ReplyNature.OptOut) with { PluginId = Reader, Actor = Run(run) },
            Ct);
    }

    private static async Task<WorkItemDto> CompleteAsync(DispatchHarness harness, ClaimedWork run)
    {
        await using var db = harness.Open();
        var settings = TestOptions.Settings();
        return await new ExecutorService(db, harness.Clock, new AttemptOutcomes(new JournalWriter(harness.Clock), harness.Clock, settings), settings).CompleteAsync(
            new WorkItemCompleteRequest(
                run.WorkItemPublicId, run.AttemptPublicId, CompletionStatus.Succeeded, new JsonObject { ["outcome"] = "acted", ["summary"] = "They asked to stop." }, Error: null, Reason: null),
            Ct);
    }
}
