using Jason.Contracts.Api;
using Jason.Contracts.Plugins;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Domain;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jason.Runtime.Tests.Dispatch;

public class AttemptHandlerTests
{
    private static readonly DateTime Noon = new(2026, 9, 14, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// How long a row waits for an event it has been promised: a child saying it runs, a handler finishing. The event ends the
    /// wait the moment it comes; the bound only fails a hang, and is sized to the slowest runner's pause, not to a normal run.
    /// </summary>
    private static readonly TimeSpan EventBound = TimeSpan.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The project a role is told its notes are kept under is the project at the claim, where the person's memory files
    /// were decided: a campaign moved to another project before the attempt starts does not give the role the old
    /// project's read rule with the new project's note pointer. Claimed, moved and started as the scan does it, with
    /// nothing handed to the handler but what the claim produced, so both halves are held in one row.
    /// </summary>
    [Fact]
    public async Task The_command_is_told_the_project_the_claim_found_and_not_the_one_the_campaign_has_by_then()
    {
        var command = FakeCommand.Returning(new CommandOutcome.Completed(null));
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var first = Path.Combine(harness.Paths.Root, "projects", "first");
        string atTheClaim;
        await using (var db = harness.Open())
        {
            var project = await db.Projects.SingleAsync(p => p.Id == DefaultProject.Id, Ct);
            project.FolderPath = first;
            await db.SaveChangesAsync(Ct);
            atTheClaim = project.PublicId;
        }

        var item = await harness.SeedClaimableAsync(Ct);
        var claimed = Assert.Single(await harness.ClaimAsync(Ct));
        await using (var db = harness.Open())
        {
            var moved = new Project
            {
                PublicId = "prj_movedAfterTheClaim",
                Name = "Moved",
                Slug = "moved",
                FolderPath = Path.Combine(harness.Paths.Root, "projects", "moved"),
                CreatedAt = Noon,
                UpdatedAt = Noon,
            };
            db.Projects.Add(moved);
            await db.SaveChangesAsync(Ct);
            var campaign = await db.Campaigns.SingleAsync(c => c.Id == item.CampaignId, Ct);
            campaign.ProjectId = moved.Id;
            await db.SaveChangesAsync(Ct);
        }

        await RunAsync(harness, claimed);

        var context = Assert.Single(command.Contexts);
        Assert.Equal(atTheClaim, context.ProjectId);
        Assert.Equal(Path.Combine(first, "AGENTS.md"), context.MemoryFiles?.Project);
    }

    [Fact]
    public async Task Running_an_attempt_moves_the_item_and_tells_the_command_what_to_do()
    {
        var command = FakeCommand.Returning(new CommandOutcome.Completed(null));
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct, w => w.Context["brief"] = "read the room");
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await RunAsync(harness, work);

        var context = Assert.Single(command.Contexts);
        Assert.Equal(seeded.PublicId, context.WorkItemId);
        Assert.Equal(work.AttemptPublicId, context.AttemptId);
        Assert.Equal(1, context.AttemptNumber);
        Assert.Equal(WorkItemKind.AiRole, context.Kind);
        Assert.Equal("researcher", context.Role);
        Assert.Equal("read the room", (string?)context.ContextSnapshot["brief"]);
        Assert.Equal(3600, context.Limits.TimeoutSeconds);
        Assert.Equal(new[] { "agent-host" }, context.EntryCommand);
        Assert.Equal(Path.Combine(harness.Paths.WorkDirectory, seeded.PublicId, work.AttemptPublicId), context.WorkDir);
        Assert.Equal(WorkItemMapper.Utc(Noon.AddSeconds(3600)), context.LockUntil);

        var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
        Assert.Equal(WorkItemStatus.Processing, item.Status);
        var attempt = Assert.Single(item.Attempts);
        Assert.Equal(AttemptStatus.Running, attempt.Status);
        Assert.Equal(Noon, attempt.StartedAt);

        var kinds = (await harness.ReadJournalAsync(seeded.PublicId, Ct)).Select(e => e.Kind).ToList();
        Assert.Equal(new[] { JournalKinds.WorkItemScheduled, JournalKinds.WorkItemProcessing }, kinds);
    }

    [Fact]
    [Critical(Family.W4, "no report, no success")]
    public async Task An_executor_that_exits_without_reporting_loses_its_attempt()
    {
        var command = FakeCommand.Returning(new CommandOutcome.Exited(3, "boom", Launch(2718)));
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await RunAsync(harness, work);

        var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
        Assert.Equal(WorkItemStatus.Created, item.Status);
        Assert.Equal(1, item.AttemptCount);
        Assert.Null(item.RetryAfter);
        var attempt = Assert.Single(item.Attempts);
        Assert.Equal(AttemptStatus.Failed, attempt.Status);
        Assert.Equal(AttemptErrors.ExecutorExited, attempt.Error!.Code);
        Assert.True(attempt.Error.Retriable);
        Assert.Equal("boom", attempt.Error.Trace);
        Assert.Contains("3", attempt.Error.Message, StringComparison.Ordinal);

        // The message is the runtime's own and says by which verb what the host said is read; the words are not in it.
        Assert.Equal(
            $"The executor exited with code 3 without calling workitem.complete. What the host said, if anything, is read with: jason workitem get {seeded.PublicId} --human",
            attempt.Error.Message);

        // The launch the command reported is provenance: it says which process ran and how it ended.
        Assert.Equal(2718, attempt.Launch!.Pid);
    }

    /// <summary>An executor the runtime stopped ends under the same code, so what it said is kept and pointed at alike.</summary>
    [Fact]
    public async Task An_executor_that_was_stopped_keeps_what_it_said()
    {
        var command = FakeCommand.Returning(new CommandOutcome.Killed(Launch(2718), "boom"));
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await RunAsync(harness, work);

        var attempt = Assert.Single((await harness.ReadItemAsync(seeded.PublicId, Ct)).Attempts);
        Assert.Equal(AttemptErrors.ExecutorExited, attempt.Error!.Code);
        Assert.Equal("boom", attempt.Error.Trace);
        Assert.Equal(
            $"The executor was stopped. What the host said, if anything, is read with: jason workitem get {seeded.PublicId} --human",
            attempt.Error.Message);
    }

    /// <summary>
    /// A host that says it cannot run here — not signed in, say — ends the attempt as a fact about the machine, which a
    /// repeat would only meet again. The sentence is the host's class's own, and none of what the host wrote travels.
    /// </summary>
    [Fact]
    public async Task A_host_that_says_it_cannot_run_here_ends_the_item_with_its_sentence_and_none_of_its_words()
    {
        const string Sentence = "The agent host is not signed in on this machine.";
        var command = FakeCommand.Returning(new CommandOutcome.Exited(1, "Error: not signed in as person@example.test", Launch(2718), Sentence));
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await RunAsync(harness, work);

        var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
        Assert.Equal(WorkItemStatus.Failed, item.Status);
        var attempt = Assert.Single(item.Attempts);
        Assert.Equal(AttemptErrors.HostNotAvailable, attempt.Error!.Code);
        Assert.False(attempt.Error.Retriable);
        Assert.Equal(Sentence, attempt.Error.Message);
        Assert.Null(attempt.Error.Trace);
        Assert.Equal(2718, attempt.Launch!.Pid);
    }

    /// <summary>
    /// The same end, read where else it lands: the journal line that ends the item carries the sentence, and neither the
    /// journal nor the log carries a piece of what the host wrote — a login, an address, the host's own first word.
    /// </summary>
    [Fact]
    public async Task A_host_that_says_it_cannot_run_here_leaves_none_of_its_words_in_the_journal_or_the_log()
    {
        const string Sentence = "The agent host is not signed in on this machine.";
        const string Tail = "Error: not signed in as person@example.test (plan 7f3a9c-made-up)";
        var command = FakeCommand.Returning(new CommandOutcome.Exited(1, Tail, Launch(2718), Sentence));
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await AttemptHandler.RunAsync(harness.Scopes, work, harness.Registry, harness.Resolve<ILoggerFactory>().CreateLogger("Jason.Runtime.Tests"));

        var journal = await harness.ReadJournalAsync(seeded.PublicId, Ct);
        var failed = Assert.Single(journal, entry => entry.Kind == JournalKinds.WorkItemFailed);
        Assert.Contains(Sentence, failed.New!.ToJsonString(), StringComparison.Ordinal);
        var written = journal
            .SelectMany(entry => new[] { entry.Old?.ToJsonString(), entry.New?.ToJsonString(), entry.Reason, entry.Key })
            .Concat(harness.Logs.Lines.SelectMany(line =>
                line.Scope.Values.Select(value => value?.ToString()).Append(line.Message).Append(line.Exception?.ToString())))
            .OfType<string>()
            .ToList();
        foreach (var piece in new[] { "person@example.test", "example.test", "7f3a9c", "Error:" })
        {
            Assert.DoesNotContain(written, text => text.Contains(piece, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task An_attempt_the_executor_already_finished_is_left_alone()
    {
        DispatchHarness? harness = null;
        var command = new FakeCommand(WorkItemKind.AiRole, async context =>
        {
            await CompleteThroughTheApiAsync(harness!, context.AttemptId);
            return new CommandOutcome.Exited(0, null, Launch(4242));
        });
        using (harness = new DispatchHarness(Noon, commands: command))
        {
            var seeded = await harness.SeedClaimableAsync(Ct);
            var work = Assert.Single(await harness.ClaimAsync(Ct));

            await RunAsync(harness, work);

            var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
            Assert.Equal(WorkItemStatus.Succeeded, item.Status);
            Assert.Equal(AttemptStatus.Succeeded, Assert.Single(item.Attempts).Status);
            var kinds = (await harness.ReadJournalAsync(seeded.PublicId, Ct)).Select(e => e.Kind).ToList();
            Assert.Equal(new[] { JournalKinds.WorkItemScheduled, JournalKinds.WorkItemProcessing, JournalKinds.WorkItemSucceeded }, kinds);
        }
    }

    [Fact]
    public async Task A_command_that_cannot_be_started_ends_the_item()
    {
        var command = FakeCommand.Returning(new CommandOutcome.LaunchFailed("agent-host is not on the path", Launch(null)));
        using var harness = new DispatchHarness(Noon, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await RunAsync(harness, work);

        var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
        Assert.Equal(WorkItemStatus.Failed, item.Status);
        Assert.Equal(AttemptErrors.ExecutorLaunchFailed, item.LastError!.Code);
        Assert.False(item.LastError.Retriable);

        // An agent's launch happened inside this machine, so the runtime's own code table answers for it and
        // there is no class to carry: a class is what a provider operation's contract is read against.
        Assert.Null(item.LastError.Class);
        Assert.Equal("agent-host is not on the path", Assert.Single(item.Attempts).Error!.Message);
    }

    /// <summary>
    /// A1. A provider command that could not be started is an end nobody answered for, and a missing answer
    /// says nothing about whether the provider acted — so the class is ambiguous and the operation's own
    /// contract decides what follows, exactly as for a lease that ran out. It is barely reachable, because the
    /// invoker turns kills, timeouts, launch failures and pin mismatches into outcomes of its own; the sentence
    /// has to be true anyway, or the one path that does reach it fails a claim the runtime cannot account for.
    /// </summary>
    [Fact]
    public async Task A_provider_command_that_cannot_be_started_ends_ambiguous()
    {
        var command = FakeCommand.Returning(new CommandOutcome.LaunchFailed("the plugin host is not there", Launch(null)), WorkItemKind.ProviderOp);
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var (seeded, work) = await SeedClaimedProviderAsync(harness);

        await RunAsync(harness, work);

        var item = await harness.ReadItemAsync(seeded, Ct);
        var attempt = Assert.Single(item.Attempts);
        Assert.Equal(AttemptErrors.ExecutorLaunchFailed, attempt.Error!.Code);
        Assert.Equal(FailureClass.Ambiguous, attempt.Error.Class);

        // campaign.get says a repeat after an ambiguous end is safe, so the item goes back into the queue.
        Assert.True(attempt.Error.Retriable);
        Assert.Equal(WorkItemStatus.Created, item.Status);
    }

    /// <summary>
    /// The same for a provider command that was stopped. The runtime gave up on the child; whether the child
    /// had already reached the provider is exactly what nobody can say.
    /// </summary>
    [Fact]
    [Critical(Family.W5, "a stopped provider call is ambiguous")]
    public async Task A_provider_command_that_was_stopped_ends_ambiguous()
    {
        var command = FakeCommand.Returning(new CommandOutcome.Killed(Launch(2718)), WorkItemKind.ProviderOp);
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        var (seeded, work) = await SeedClaimedProviderAsync(harness);

        await RunAsync(harness, work);

        var item = await harness.ReadItemAsync(seeded, Ct);
        var attempt = Assert.Single(item.Attempts);
        Assert.Equal(AttemptErrors.ExecutorExited, attempt.Error!.Code);
        Assert.Equal(FailureClass.Ambiguous, attempt.Error.Class);
        Assert.True(attempt.Error.Retriable);
        Assert.Equal(WorkItemStatus.Created, item.Status);
    }

    [Fact]
    public async Task A_kind_no_command_serves_fails_the_attempt_instead_of_hanging()
    {
        using var harness = new DispatchHarness(Noon);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await RunAsync(harness, work);

        var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
        Assert.Equal(WorkItemStatus.Failed, item.Status);
        Assert.Equal(AttemptErrors.ExecutorLaunchFailed, item.LastError!.Code);
        Assert.Contains("ai_role", Assert.Single(item.Attempts).Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_command_registered_last_is_the_one_that_runs()
    {
        var first = FakeCommand.Returning(new CommandOutcome.Completed(null));
        var second = FakeCommand.Returning(new CommandOutcome.Completed(null));
        using var harness = new DispatchHarness(Noon, commands: [first, second]);
        await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await RunAsync(harness, work);

        Assert.Empty(first.Contexts);
        Assert.Single(second.Contexts);
    }

    [Fact]
    public async Task A_kill_reaches_the_command_and_the_cancelled_attempt_is_left_as_it_is()
    {
        DispatchHarness? harness = null;
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = new FakeCommand(WorkItemKind.AiRole, async context =>
        {
            running.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, context.Kill);
            }
            catch (OperationCanceledException)
            {
                // The kill is how a cancellation reaches a running child.
            }

            return new CommandOutcome.Killed(null);
        });

        using (harness = new DispatchHarness(Noon, commands: command))
        {
            var seeded = await harness.SeedClaimableAsync(Ct);
            var work = Assert.Single(await harness.ClaimAsync(Ct));
            var handler = RunAsync(harness, work);
            await running.Task.WaitAsync(EventBound, Ct);

            await CancelThroughTheApiAsync(harness, work.AttemptPublicId);
            Assert.True(harness.Registry.TryKill(work.AttemptPublicId));
            await handler.WaitAsync(EventBound, Ct);

            var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
            Assert.Equal(WorkItemStatus.Cancelled, item.Status);
            Assert.Equal(AttemptStatus.Cancelled, Assert.Single(item.Attempts).Status);
        }
    }

    /// <summary>
    /// <c>workitem.cancel</c>, the whole of it: the cancellation is committed before the child is told to stop. A
    /// child stopped first exits while no cancellation exists yet, so the handler watching it records the exit as
    /// how the attempt ended and hands the work back to the queue; the cancellation then finds the item no longer
    /// where it read it, and answers Conflict — the person is refused, and the work they stopped runs again. On a
    /// busy machine the handler is sometimes the faster writer. Here it always is: if the child has been told to
    /// stop by the time the cancellation saves, that save waits until the handler has written what it will.
    /// </summary>
    [Fact]
    [Critical(Family.W2, "cancel commits first")]
    public async Task A_cancellation_is_committed_before_the_child_it_stops_can_answer_for_the_attempt()
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = new FakeCommand(WorkItemKind.AiRole, async context =>
        {
            running.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, context.Kill);
            }
            catch (OperationCanceledException)
            {
                stopped.SetResult();
            }

            return new CommandOutcome.Killed(null);
        });

        using var harness = new DispatchHarness(Noon, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));
        var handler = RunAsync(harness, work);
        await running.Task.WaitAsync(EventBound, Ct);

        harness.InterfereOnceBeforeSaving(
            context => context.ChangeTracker.Entries<WorkItem>().Any(entry => entry.Entity.Status == WorkItemStatus.Cancelled),
            () =>
            {
                if (stopped.Task.IsCompleted)
                {
                    handler.Wait(EventBound, Ct);
                }
            });

        await using (var scope = harness.Scopes.CreateAsyncScope())
        {
            var cancelled = await scope.ServiceProvider.GetRequiredService<WorkItemService>()
                .CancelAsync(new WorkItemCancelRequest(seeded.PublicId, null, "not this quarter"), Ct);
            Assert.Equal(WorkItemStatus.Cancelled, cancelled.Status);
        }

        // And the child is still stopped, now that the cancellation stands.
        await stopped.Task.WaitAsync(EventBound, Ct);
        await handler.WaitAsync(EventBound, Ct);
        var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
        Assert.Equal(WorkItemStatus.Cancelled, item.Status);
        Assert.Equal(AttemptStatus.Cancelled, Assert.Single(item.Attempts).Status);
    }

    [Fact]
    public async Task An_attempt_decided_while_its_verdict_is_being_written_still_records_how_it_ran()
    {
        DispatchHarness? harness = null;
        var command = new FakeCommand(WorkItemKind.AiRole, context =>
        {
            // A cancellation stops the child before its own change is committed, so the handler can reach the
            // row still believing the attempt is running; this puts the cancellation exactly there.
            harness!.InterfereOnceBeforeSaving(() => CancelThroughTheApiAsync(harness!, context.AttemptId).GetAwaiter().GetResult());
            return Task.FromResult<CommandOutcome>(new CommandOutcome.Killed(Launch(2718)));
        });

        using (harness = new DispatchHarness(Noon, commands: command))
        {
            var seeded = await harness.SeedClaimableAsync(Ct);
            var work = Assert.Single(await harness.ClaimAsync(Ct));

            await RunAsync(harness, work);

            // The cancellation stands, and how the attempt was run is kept even though its verdict was not.
            var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
            Assert.Equal(WorkItemStatus.Cancelled, item.Status);
            var attempt = Assert.Single(item.Attempts);
            Assert.Equal(AttemptStatus.Cancelled, attempt.Status);
            Assert.Equal(2718, attempt.Launch!.Pid);
        }
    }

    [Fact]
    public async Task An_attempt_cancelled_before_the_handler_started_is_never_run()
    {
        var command = FakeCommand.Returning(new CommandOutcome.Completed(null));
        using var harness = new DispatchHarness(Noon, commands: command);
        var seeded = await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));
        await CancelThroughTheApiAsync(harness, work.AttemptPublicId);

        await RunAsync(harness, work);

        Assert.Empty(command.Contexts);
        var item = await harness.ReadItemAsync(seeded.PublicId, Ct);
        Assert.Equal(WorkItemStatus.Cancelled, item.Status);
        Assert.Null(Assert.Single(item.Attempts).StartedAt);
    }

    /// <summary>
    /// A command that throws while reading JSON is a failed launch like any command that throws, and its line says
    /// the kind of failure and where the reader stopped. What the parser quoted and the keys its path names are a
    /// person's text, and the sink writes an exception whole, so the exception is not handed to the log.
    /// </summary>
    [Fact]
    public async Task A_command_that_throws_reading_json_is_logged_by_where_it_stopped_and_not_by_what_it_read()
    {
        var command = new FakeCommand(WorkItemKind.AiRole, _ => throw UnreadableJson.Failure());
        using var harness = new DispatchHarness(Noon, o => o.RetryDelaySeconds = 0, commands: command);
        await harness.SeedClaimableAsync(Ct);
        var work = Assert.Single(await harness.ClaimAsync(Ct));

        await AttemptHandler.RunAsync(harness.Scopes, work, harness.Registry, harness.Resolve<ILoggerFactory>().CreateLogger("Jason.Runtime.Tests"));

        var failed = Assert.Single(harness.Logs.Lines, line => line.Message.StartsWith("The command of attempt", StringComparison.Ordinal));
        Assert.Equal($"The command of attempt {work.AttemptPublicId} threw instead of reporting an outcome: {UnreadableJson.Described}", failed.Message);
        Assert.Null(failed.Exception);
        Assert.False(UnreadableJson.ReachedTheLog(harness.Logs), "what the parser read reached the log");
    }

    private static Task RunAsync(DispatchHarness harness, ClaimedWork work) =>
        AttemptHandler.RunAsync(harness.Scopes, work, harness.Registry, NullLogger.Instance);

    /// <summary>
    /// A provider attempt as a claim leaves it, written without the claim: what is proven here is how the
    /// handler answers for an outcome, and which plugin would have run it is the pre-flight's subject. No plan
    /// is carried, because neither outcome here is one a plugin answered.
    /// </summary>
    private static async Task<(string WorkItemId, ClaimedWork Work)> SeedClaimedProviderAsync(DispatchHarness harness)
    {
        await using var db = harness.Open();
        var campaign = WorkItemFactory.NewCampaign(now: Noon);
        var item = WorkItemFactory.NewProviderOp(campaign, now: Noon);
        item.Status = WorkItemStatus.Scheduled;
        var attempt = WorkItemFactory.NewAttempt(item, 1, AttemptStatus.Scheduled, Noon);
        db.Campaigns.Add(campaign);
        db.WorkItems.Add(item);
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync(Ct);
        return (item.PublicId, new ClaimedWork(item.Id, attempt.Id, item.PublicId, attempt.PublicId, campaign.PublicId));
    }

    private static AttemptLaunchDto Launch(int? pid) => new(["agent-host"], "work", pid, null);

    /// <summary>What the executor operations do, without the service that will own them.</summary>
    private static async Task CompleteThroughTheApiAsync(DispatchHarness harness, string attemptId)
    {
        await using var db = harness.Open();
        var attempt = await db.Attempts.Include(a => a.WorkItem).SingleAsync(a => a.PublicId == attemptId, Ct);
        var item = attempt.WorkItem!;
        var outcomes = new AttemptOutcomes(new JournalWriter(harness.Clock), harness.Clock, TestOptions.Settings(harness.Options));
        outcomes.Succeed(db, item, attempt, null, Actors.ForAttempt(attempt));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>What the shared canceller does: the attempt is dropped and the item ends.</summary>
    private static async Task CancelThroughTheApiAsync(DispatchHarness harness, string attemptId)
    {
        await using var db = harness.Open();
        var attempt = await db.Attempts.Include(a => a.WorkItem).SingleAsync(a => a.PublicId == attemptId, Ct);
        var item = attempt.WorkItem!;
        new AttemptOutcomes(new JournalWriter(harness.Clock), harness.Clock, TestOptions.Settings(harness.Options)).CancelAttempt(attempt);
        WorkItemTransitions.Apply(item, WorkItemStatus.Cancelled, harness.Clock.Now.UtcDateTime);
        await db.SaveChangesAsync(Ct);
    }
}
