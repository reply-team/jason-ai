using Jason.Contracts.Api;
using Jason.Contracts.Execution;
using Jason.Contracts.Ids;
using Jason.Runtime.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Dispatch;

/// <summary>
/// What a role's later run is told its item's earlier runs created: read by the claim from the rows' own creators, so a run
/// that was cut short right after a create is followed by one that knows of it, whatever key the create carried.
/// </summary>
public class EarlierWorkTests
{
    private static readonly DateTime Noon = new(2026, 9, 14, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_first_run_of_an_item_is_told_of_no_earlier_work()
    {
        using var harness = new DispatchHarness(Noon);
        await harness.SeedClaimableAsync(Ct);

        Assert.Null(Assert.Single(await harness.ClaimAsync(Ct)).EarlierWork);
    }

    [Fact]
    [Critical(Family.W2, "a later run is told what the earlier ones created")]
    public async Task A_run_after_one_cut_short_is_told_each_item_the_earlier_runs_created_and_nothing_else()
    {
        using var harness = new DispatchHarness(Noon);
        string letterId, researchId, contactId;
        await using (var db = harness.Open())
        {
            var campaign = WorkItemFactory.NewCampaign(now: Noon);
            var contact = new Contact { PublicId = PublicId.New("cnt"), FirstName = "Marta", CreatedAt = Noon, UpdatedAt = Noon };
            var planner = WorkItemFactory.NewAiRole(campaign, "planner", Noon, w => (w.AttemptCount, w.Priority) = (2, 100));
            var first = WorkItemFactory.NewAttempt(planner, 1, AttemptStatus.Failed, Noon);
            var second = WorkItemFactory.NewAttempt(planner, 2, AttemptStatus.Failed, Noon);
            db.WorkItems.Add(planner);
            await db.SaveChangesAsync(Ct);

            var research = By(WorkItemFactory.NewAiRole(campaign, "researcher", Noon), ActorType.Attempt, first.PublicId);
            research.Status = WorkItemStatus.Cancelled;
            var letter = By(WorkItemFactory.NewProviderOp(campaign, "message.send", Noon.AddMinutes(1)), ActorType.Attempt, second.PublicId);
            (letter.Contact, letter.IdempotencyKey, letter.Status) = (contact, "a-key-of-the-role", WorkItemStatus.AwaitingApproval);

            // Not this item's runs' work: a person's, another run's, and one whose creator only shares the attempt's text.
            var persons = By(WorkItemFactory.NewProviderOp(campaign, "message.send", Noon), ActorType.Human, "marta");
            var other = WorkItemFactory.NewAiRole(campaign, "analyst", Noon, w => w.Status = WorkItemStatus.Succeeded);
            var others = WorkItemFactory.NewAttempt(other, 1, AttemptStatus.Succeeded, Noon);
            var anothers = By(WorkItemFactory.NewProviderOp(campaign, "message.send", Noon), ActorType.Attempt, others.PublicId);
            var claimed = By(WorkItemFactory.NewProviderOp(campaign, "message.send", Noon), ActorType.Role, first.PublicId);
            foreach (var item in (WorkItem[])[persons, anothers, claimed])
            {
                item.NotBefore = Noon.AddDays(30);
            }

            // And nothing deeper: what an item the runs created went on to create itself is that item's own.
            var childs = WorkItemFactory.NewAttempt(research, 1, AttemptStatus.Cancelled, Noon);
            var grandchild = By(WorkItemFactory.NewAiRole(campaign, "critic", Noon, w => w.NotBefore = Noon.AddDays(30)), ActorType.Attempt, childs.PublicId);

            db.WorkItems.AddRange(research);
            await db.SaveChangesAsync(Ct);
            db.WorkItems.AddRange(letter, persons, other, anothers, claimed, grandchild);
            await db.SaveChangesAsync(Ct);
            (letterId, researchId, contactId) = (letter.PublicId, research.PublicId, contact.PublicId);
        }

        var told = Assert.Single(await harness.ClaimAsync(Ct)).EarlierWork!;

        Assert.Equal(
            [
                new EarlierWorkItem(letterId, WorkItemKind.ProviderOp, null, "message.send", contactId, WorkItemStatus.AwaitingApproval, "a-key-of-the-role", new DateTimeOffset(Noon.AddMinutes(1))),
                new EarlierWorkItem(researchId, WorkItemKind.AiRole, "researcher", null, null, WorkItemStatus.Cancelled, null, new DateTimeOffset(Noon)),
            ],
            told.Items);
        Assert.Equal(0, told.Omitted);
    }

    [Fact]
    public async Task A_run_whose_earlier_runs_created_nothing_is_told_so_by_an_empty_list()
    {
        using var harness = new DispatchHarness(Noon);
        await SeedPlannerAsync(harness, created: 0);

        var told = Assert.Single(await harness.ClaimAsync(Ct)).EarlierWork!;

        Assert.Empty(told.Items);
        Assert.Equal(0, told.Omitted);
    }

    [Fact]
    [Critical(Family.W2, "the earlier work a run is told of is bounded")]
    public async Task The_newest_hundred_are_named_and_the_rest_are_counted()
    {
        using var harness = new DispatchHarness(Noon);
        var ids = await SeedPlannerAsync(harness, created: EarlierWork.MaxItems + 3);

        var told = Assert.Single(await harness.ClaimAsync(Ct)).EarlierWork!;

        Assert.Equal(3, told.Omitted);
        Assert.Equal(ids.AsEnumerable().Reverse().Take(EarlierWork.MaxItems), told.Items.Select(i => i.WorkItemId));
    }

    /// <summary>Provider work has no envelope, so its retry composes nothing and reads nothing.</summary>
    [Fact]
    public async Task Provider_work_run_again_is_told_nothing()
    {
        using var harness = new DispatchHarness(Noon);
        await using (var db = harness.Open())
        {
            var item = WorkItemFactory.NewProviderOp(WorkItemFactory.NewCampaign(now: Noon), now: Noon);
            item.AttemptCount = 1;
            WorkItemFactory.NewAttempt(item, 1, AttemptStatus.Failed, Noon);
            db.WorkItems.Add(item);
            await db.SaveChangesAsync(Ct);
        }

        Assert.All(await harness.ClaimAsync(Ct), claimed => Assert.Null(claimed.EarlierWork));
    }

    private static WorkItem By(WorkItem item, ActorType type, string id)
    {
        (item.CreatedByType, item.CreatedById) = (type, id);
        return item;
    }

    /// <summary>A planner whose first run failed after it created this many researchers, none yet due; their ids in the order made.</summary>
    private static async Task<List<string>> SeedPlannerAsync(DispatchHarness harness, int created)
    {
        await using var db = harness.Open();
        var campaign = WorkItemFactory.NewCampaign(now: Noon);
        var planner = WorkItemFactory.NewAiRole(campaign, "planner", Noon, w => (w.AttemptCount, w.Priority) = (1, 100));
        var attempt = WorkItemFactory.NewAttempt(planner, 1, AttemptStatus.Failed, Noon);
        db.WorkItems.Add(planner);
        await db.SaveChangesAsync(Ct);

        var ids = new List<string>();
        for (var i = 0; i < created; i++)
        {
            var child = By(WorkItemFactory.NewAiRole(campaign, "researcher", Noon, w => w.NotBefore = Noon.AddDays(30)), ActorType.Attempt, attempt.PublicId);
            db.WorkItems.Add(child);
            await db.SaveChangesAsync(Ct);
            ids.Add(child.PublicId);
        }

        return ids;
    }
}
