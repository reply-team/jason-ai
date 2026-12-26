using Jason.Runtime.Replies;
using Jason.Runtime.Tests.Approvals;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Replies;

/// <summary>
/// The reads a verdict's record makes are bounded, and each plan is read from the very query the record runs. The one that
/// ties a decision to the reply its asker recorded a verdict on names the index it is answered from, as a standing
/// approval's later-verdict read does: the kind's own index, so the read is bounded by the verdicts and never walks the
/// chronicle. The one that finds the reply a read shows is one work item by its id, and that item's own attempts.
/// </summary>
public class ReplyRecordPlanTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_askers_verdict_is_read_through_the_kinds_index()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();

        var plan = await QueryPlans.PlanAsync(
            db, ReplyService.AskersVerdict(db, 3, "sha256:0f", "att_01K52JR0000000000000000007").ToQueryString(), Ct);

        Assert.True(
            plan.Any(detail => detail.Contains("SEARCH journal USING INDEX ix_journal_kind (kind=?)", StringComparison.Ordinal)),
            $"The plan is: {string.Join(" | ", plan)}");
        Assert.DoesNotContain(plan, detail => detail.StartsWith("SCAN journal", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(null)]
    public async Task The_read_that_names_the_reply_is_found_by_its_id_and_its_attempts_through_it(int? campaignId)
    {
        using var database = new TestDatabase();
        await using var db = database.Open();

        var plan = await QueryPlans.PlanAsync(db, ReadReply.Rows(db, "wi_01K52JR0000000000000000007", campaignId).ToQueryString(), Ct);

        Assert.Equal(
            [
                "SEARCH w USING INDEX ix_work_items_public_id (public_id=?)",
                "SEARCH a USING INDEX ix_attempts_work_item_id_number (work_item_id=?) LEFT-JOIN",
            ],
            plan);
    }
}
