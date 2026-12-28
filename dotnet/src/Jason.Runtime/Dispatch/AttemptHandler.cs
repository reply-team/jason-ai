using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Operations;
using Jason.Runtime.Configuration;
using Jason.Runtime.Contacts;
using Jason.Runtime.Domain;
using Jason.Runtime.Events;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Logging;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Routing;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jason.Runtime.Dispatch;

/// <summary>
/// One claimed attempt, from start to verdict. The database is touched twice and only briefly — once to say the
/// work has begun, once to say how it ended — and the command runs between those two moments holding nothing:
/// a run that lasts an hour must not hold a connection, and a runtime that dies mid-run leaves a lease, not a
/// half-written row.
/// </summary>
public static class AttemptHandler
{
    private static readonly Action<ILogger, string, string, Exception?> AttemptStarted = LoggerMessage.Define<string, string>(
        LogLevel.Information,
        new EventId(1, nameof(AttemptStarted)),
        "Attempt {AttemptId} of work item {WorkItemId} started");

    private static readonly Action<ILogger, string, Exception?> AttemptVanished = LoggerMessage.Define<string>(
        LogLevel.Information,
        new EventId(2, nameof(AttemptVanished)),
        "Attempt {AttemptId} was no longer the one to run; the handler did nothing");

    private static readonly Action<ILogger, string, Exception?> OutcomeNotRecorded = LoggerMessage.Define<string>(
        LogLevel.Information,
        new EventId(3, nameof(OutcomeNotRecorded)),
        "Attempt {AttemptId} was decided elsewhere while its outcome was being written");

    private static readonly Action<ILogger, string, Exception?> CommandFailed = LoggerMessage.Define<string>(
        LogLevel.Error,
        new EventId(4, nameof(CommandFailed)),
        "The command of attempt {AttemptId} threw instead of reporting an outcome");

    // The same event, for a command that threw while reading JSON: its line says what kind of failure and where, and
    // the exception stays out of the log, because what the parser quoted is a person's text.
    private static readonly Action<ILogger, string, string, Exception?> CommandFailedToParse = LoggerMessage.Define<string, string>(
        LogLevel.Error,
        new EventId(4, nameof(CommandFailed)),
        "The command of attempt {AttemptId} threw instead of reporting an outcome: {Failure}");

    private static readonly Action<ILogger, string, string, Exception?> AccountNotSignalled = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(5, nameof(AccountNotSignalled)),
        "Attempt {AttemptId} succeeded, and its account, whose events were refused, could not be signalled ({Code}); the success stands");

    public static async Task RunAsync(IServiceScopeFactory scopes, ClaimedWork work, RunningAttemptRegistry registry, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(logger);

        // Everything the attempt logs from here to its verdict — including what the command's own services write,
        // which know nothing of whose work it is — is written under the three ids, so that a log can be read for
        // one campaign. Held to the end, and opened here because the claim's own scope closed before the pool was
        // handed the work.
        using var attemptScope = AttemptLogScope.Begin(logger, work.CampaignPublicId, work.WorkItemPublicId, work.AttemptPublicId);

        var start = await StartAsync(scopes, work, logger).ConfigureAwait(false);
        if (start is not { } begun)
        {
            return;
        }

        var outcome = await RunCommandAsync(begun.Command, begun.Context, work, registry, logger).ConfigureAwait(false);
        await RecordAsync(scopes, work, outcome, logger).ConfigureAwait(false);
    }

    /// <summary>
    /// The work item becomes <c>processing</c> and the attempt starts running, or the handler finds the claim
    /// is no longer its to run — cancelled, taken back, or already decided — and quietly leaves it alone.
    /// </summary>
    private static async Task<(CommandContext Context, ICommand? Command)?> StartAsync(IServiceScopeFactory scopes, ClaimedWork work, ILogger logger)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<JasonDbContext>();
        // Where the person's memory files are, and the project the role is told its notes are kept under, are not read
        // again here: the claim decided them with the command that may read them.
        var item = await db.WorkItems.WithNavigation().Include(w => w.Attempts)
            .FirstOrDefaultAsync(w => w.Id == work.WorkItemId)
            .ConfigureAwait(false);
        var attempt = item?.Attempts.FirstOrDefault(a => a.Id == work.AttemptId);
        if (item is null || attempt is null || item.Status != WorkItemStatus.Scheduled || attempt.Status != AttemptStatus.Scheduled)
        {
            AttemptVanished(logger, work.AttemptPublicId, null);
            return null;
        }

        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        WorkItemTransitions.Apply(item, WorkItemStatus.Processing, now);
        attempt.Status = AttemptStatus.Running;
        attempt.StartedAt = now;
        services.GetRequiredService<JournalWriter>().Append(
            db,
            Actors.Dispatcher,
            JournalKinds.WorkItemProcessing,
            campaign: null,
            key: "attempt",
            updated: JsonValue.Create(attempt.Number),
            workItem: item,
            attempt: attempt);

        try
        {
            await db.SaveChangesAsync().ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            AttemptVanished(logger, work.AttemptPublicId, null);
            return null;
        }

        AttemptStarted(logger, work.AttemptPublicId, work.WorkItemPublicId, null);
        var limits = EffectiveLimits.For(item, services.GetRequiredService<LiveSettings<DispatcherOptions>>().Current);
        return (Context(item, attempt, limits, work), Pick(services, item.Kind));
    }

    /// <summary>
    /// The command runs outside every scope and is never given the runtime's own cancellation: stopping this
    /// process must not kill a child that is doing real work. Only a kill — a cancellation, or a lease the
    /// runtime gave up on — reaches it, through the token the registry holds.
    /// </summary>
    private static async Task<CommandOutcome> RunCommandAsync(
        ICommand? command,
        CommandContext context,
        ClaimedWork work,
        RunningAttemptRegistry registry,
        ILogger logger)
    {
        var launch = new AttemptLaunchDto(context.EntryCommand, context.WorkDir, null, null);
        if (command is null)
        {
            return new CommandOutcome.LaunchFailed(
                $"No command is registered for kind '{SnakeCaseEnumConverter<WorkItemKind>.Format(context.Kind)}'.",
                launch);
        }

        using var kill = new CancellationTokenSource();
        using var registration = registry.Register(work.AttemptPublicId, kill.Cancel);
        try
        {
            return await command.RunAsync(context with { Kill = kill.Token }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // A command that throws never started anything the runtime can observe, so it is a failed launch.
            if (ParseFailure.Is(ex))
            {
                CommandFailedToParse(logger, work.AttemptPublicId, ParseFailure.Describe(ex), null);
            }
            else
            {
                CommandFailed(logger, work.AttemptPublicId, ex);
            }

            return new CommandOutcome.LaunchFailed(ex.Message, launch);
        }
    }

    /// <summary>
    /// What the run meant for the attempt — unless the executor already said so itself through the API, in
    /// which case its own word stands and the handler only records how the process was run. <paramref name="again"/>
    /// is the one second decision a provider block another attempt opened first asks for.
    /// </summary>
    private static async Task RecordAsync(IServiceScopeFactory scopes, ClaimedWork work, CommandOutcome outcome, ILogger logger, bool again = false)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<JasonDbContext>();

        // What only the invocation could know, added to the record the claim already wrote. It happens before
        // anything else here, so it lands whether or not this handler still owns the verdict; a record that was
        // never written is an answer about the record, not a failure of the work. It saved on its own the first time;
        // the recorder's own step of the same kind runs again on a second decision, and writes the values it wrote.
        if (!again && outcome is CommandOutcome.Provider provider)
        {
            _ = await AttemptProvenance.CompleteAsync(db, work.AttemptPublicId, Learned(provider.Result), CancellationToken.None)
                .ConfigureAwait(false);
        }

        var attempt = await db.Attempts.Include(a => a.WorkItem)
            .FirstOrDefaultAsync(a => a.Id == work.AttemptId)
            .ConfigureAwait(false);
        if (attempt?.WorkItem is not { } item)
        {
            return;
        }

        if (Launch(outcome) is { } launch)
        {
            attempt.Launch = launch;
        }

        var decided = attempt.Status == AttemptStatus.Running;
        if (decided)
        {
            await DecideAsync(services, db, work, item, attempt, outcome).ConfigureAwait(false);
        }

        try
        {
            if (decided && attempt.Status == AttemptStatus.Succeeded && outcome is CommandOutcome.Provider && work.Plan is { } ran)
            {
                await SaveSuccessAsync(services, db, attempt, ran.Plugin.Manifest.Id, logger).ConfigureAwait(false);
            }
            else
            {
                await db.SaveChangesAsync().ConfigureAwait(false);
            }

            // A transaction opened on the way — by a recorder step before its reads, as a search's landing does, or by the
            // save of a success that signals its account — commits with the save.
            if (db.Database.CurrentTransaction is { } open)
            {
                await open.CommitAsync().ConfigureAwait(false);
            }

            // A touch this verdict ended in success may be one a reply held the person against while it was on its way:
            // what the provider now holds for them is taken back, after the save the take-back reads.
            if (decided)
            {
                await services.GetRequiredService<AttemptOutcomes>()
                    .TakeBackAfterSuccessAsync(db, item, services.GetRequiredService<HeldSendCancels>(), CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }
        catch (DbUpdateException failure) when (!again
            && (ProviderBlocks.OpenedFirstElsewhere(failure) || ProviderBlocks.ClearedFirstElsewhere(failure)
                || SuppressionService.HeldFirstElsewhere(failure)))
        {
            await RollBackAsync(db).ConfigureAwait(false);

            // Another attempt on the same account changed its blocks between this one's read of them and its save: it
            // opened first the block this one met, or cleared first a block this one got past or met again. One block
            // is kept open per account and per sender and a block's status guards it, so this save was refused whole.
            // What the provider answered is still true, and it is decided once more against the blocks as they now
            // stand: a block opened first is met again instead of opened, and one cleared first is not cleared twice.
            // The same holds of the register: a read that found a bounce staged the address another writer put on the
            // register between this one's read of it and its save. The address is already on the register, so deciding
            // again stages nothing and the read ends as it answered. One refusal is decided once more; a second refusal
            // in that decision, a block's race after the register's or the other way round, is left to the lease, and
            // the read is made again. So is a third refusal, by the bounce line's own index, a second line under one key:
            // the read is held to the lease and made again, and the repeat finds the line said. The claim never lets two
            // items of one campaign be processing at once, so that one is not reached through it.
            await RecordAsync(scopes, work, outcome, logger, again: true).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            await RollBackAsync(db).ConfigureAwait(false);
            OutcomeNotRecorded(logger, work.AttemptPublicId, null);
            await RecordLaunchAsync(scopes, work, outcome).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Saves a provider operation's success and, where the events of the account it ran on were last refused on the account's
    /// credential, has the account read again, in one transaction: the provider most likely takes it now. On any other account
    /// the success is saved as every end is, for the price of one look at the account's row. A signal is worth no success, so
    /// one that cannot be written is logged and the success stands.
    /// </summary>
    private static async Task SaveSuccessAsync(IServiceProvider services, JasonDbContext db, Attempt attempt, string pluginId, ILogger logger)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var cadence = services.GetRequiredService<LiveSettings<DispatcherOptions>>().Current.EventsCadenceSeconds;
        var identity = ProviderBlocks.Identity(attempt.Provenance?.BindingIdentity);
        var refused = false;
        try
        {
            refused = await EventSignals.Refused(db, pluginId, identity, now, cadence).AnyAsync().ConfigureAwait(false);
            if (refused && db.Database.CurrentTransaction is null)
            {
                await db.Database.BeginTransactionAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            refused = false;
            AccountNotSignalled(logger, attempt.PublicId, EventSignals.Code(ex), null);
        }

        await db.SaveChangesAsync().ConfigureAwait(false);
        if (!refused)
        {
            return;
        }

        try
        {
            await EventSignals.SucceededAsync(db, pluginId, identity, now, cadence, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AccountNotSignalled(logger, attempt.PublicId, EventSignals.Code(ex), null);
        }
    }

    /// <summary>Gives back a transaction opened on the way, before another context is asked to write.</summary>
    private static async Task RollBackAsync(JasonDbContext db)
    {
        if (db.Database.CurrentTransaction is { } open)
        {
            await open.RollbackAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The verdict was someone else's — a cancellation stops the child before its own change is committed, so
    /// the handler can reach the row believing the attempt is still running. How the attempt was actually run
    /// is a fact either way, and it is written on its own where it contradicts nobody.
    /// </summary>
    private static async Task RecordLaunchAsync(IServiceScopeFactory scopes, ClaimedWork work, CommandOutcome outcome)
    {
        if (Launch(outcome) is not { } launch)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var attempt = await db.Attempts.FirstOrDefaultAsync(a => a.Id == work.AttemptId).ConfigureAwait(false);
        if (attempt is null)
        {
            return;
        }

        attempt.Launch = launch;
        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    private static async Task DecideAsync(
        IServiceProvider services,
        JasonDbContext db,
        ClaimedWork work,
        WorkItem item,
        Attempt attempt,
        CommandOutcome outcome)
    {
        var outcomes = services.GetRequiredService<AttemptOutcomes>();
        switch (outcome)
        {
            case CommandOutcome.Provider provider:

                // What a plugin answered means something only against the operation it was asked to perform, and
                // the claim is what decided which operation and which plugin that was. The handler carries the
                // plan here and reads none of it: how an answer becomes an outcome is the recorder's alone. Whether the
                // package settles the operation by the key is asked as every other end asks it, of the registry by the
                // package the attempt ran under, since one replaced while the child ran no longer answers for it.
                var plan = work.Plan ?? throw new InvalidOperationException(
                    $"Attempt {attempt.PublicId} answered as a provider operation without the plan its claim built.");
                var keyed = services.GetRequiredService<UnansweredEnd>().SettlesByKey(attempt, plan.Contract.Id);
                await services.GetRequiredService<ProviderOutcomeRecorder>()
                    .RecordAsync(db, item, attempt, plan.Contract, plan.Plugin.Manifest.Id, keyed, provider.Result, CancellationToken.None, plan.Input)
                    .ConfigureAwait(false);
                break;
            case CommandOutcome.Exited { Unavailable: { } sentence }:

                // The host said it cannot run on this machine. A fact about the machine, which a repeat would only
                // meet again, so the code is final; and the sentence is the host's class's own, so none of what the
                // host wrote — its login, an address — reaches the attempt's error and the journal that carries it.
                outcomes.Fail(
                    db,
                    item,
                    attempt,
                    AttemptErrors.HostNotAvailable,
                    sentence,
                    trace: null,
                    details: null,
                    Actors.Dispatcher);
                break;
            case CommandOutcome.Exited exited:
                outcomes.Fail(
                    db,
                    item,
                    attempt,
                    AttemptErrors.ExecutorExited,
                    string.Create(CultureInfo.InvariantCulture, $"The executor exited with code {exited.ExitCode} without calling workitem.complete. {WhereItsWordsAre(item)}"),
                    exited.Trace,
                    details: null,
                    Actors.Dispatcher);
                break;
            case CommandOutcome.LaunchFailed failed:
                Unanswered(services, outcomes, db, item, attempt, failed.Code, failed.Message);
                break;
            case CommandOutcome.Killed killed:
                Unanswered(services, outcomes, db, item, attempt, AttemptErrors.ExecutorExited, $"The executor was stopped. {WhereItsWordsAre(item)}", killed.Trace);
                break;
            default:
                // Completed: the executor reported through the API and the attempt is already finished there.
                break;
        }

        // A provider operation that never answered says nothing about the provider's blocks; where it was a trial, the
        // block's next trial is a cadence off rather than never.
        if (outcome is CommandOutcome.LaunchFailed or CommandOutcome.Killed
            && work.Plan is { } unanswered
            && OperationCatalog.HeldByProviderBlock.Contains(unanswered.Contract.Id))
        {
            await outcomes.AnsweredAsync(
                    db, item, attempt, unanswered.Plugin.Manifest.Id, unanswered.Input, BlockAnswer.Undecided, said: null, error: null, CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Where what the host said is read, in the runtime's own words: never the host's, which stay on the attempt's trace,
    /// because this sentence goes on the item and into the journal.
    /// </summary>
    private static string WhereItsWordsAre(WorkItem item) =>
        $"What the host said, if anything, is read with: jason workitem get {item.PublicId} --human";

    /// <summary>
    /// A1. The two ends where the command reported no answer at all: it could not be started, or it was
    /// stopped part-way. For provider work either one is ambiguous — a missing answer says nothing about
    /// whether the provider acted — and the operation's own contract decides what follows. For agent work the
    /// verdict is null and the runtime's own code table answers, exactly as it always has.
    /// </summary>
    private static void Unanswered(
        IServiceProvider services,
        AttemptOutcomes outcomes,
        JasonDbContext db,
        WorkItem item,
        Attempt attempt,
        string code,
        string message,
        string? trace = null)
    {
        var end = services.GetRequiredService<UnansweredEnd>().Verdict(item, attempt);
        outcomes.Fail(
            db,
            item,
            attempt,
            code,
            message,
            trace,
            details: null,
            Actors.Dispatcher,
            failureClass: end?.Class,
            retriable: end?.Retriable);
    }

    /// <summary>
    /// The half of an invocation's record the claim could not write: the id the child's diagnostics are found
    /// again by, and what the run cost. What the plugin actually answered is read elsewhere — the handler
    /// records how an attempt was run and never what it means.
    /// </summary>
    private static InvocationRecord Learned(PluginInvocationResult result) => new(
        result.Provenance.InvocationId,
        result.Outcome switch
        {
            InvocationOutcome.Succeeded succeeded => succeeded.Diagnostics,
            InvocationOutcome.Failed failed => failed.Diagnostics,

            // A protocol failure means the runtime never got an answer, so there is nothing measured to record.
            _ => null,
        });

    private static AttemptLaunchDto? Launch(CommandOutcome outcome) => outcome switch
    {
        CommandOutcome.Completed completed => completed.Launch,
        CommandOutcome.Exited exited => exited.Launch,
        CommandOutcome.LaunchFailed failed => failed.Launch,
        CommandOutcome.Killed killed => killed.Launch,
        CommandOutcome.Provider provider => provider.Launch,
        _ => null,
    };

    /// <summary>The last registration wins, so a test can put its own command in front of the runtime's.</summary>
    private static ICommand? Pick(IServiceProvider services, WorkItemKind kind) =>
        services.GetServices<ICommand>().LastOrDefault(command => command.Kind == kind);

    private static CommandContext Context(WorkItem item, Attempt attempt, EffectiveLimits limits, ClaimedWork work) => new(
        item.PublicId,
        attempt.PublicId,
        attempt.Number,
        item.Campaign!.PublicId,
        item.Contact?.PublicId,
        item.Kind,
        item.Role,
        item.ExecutionProfile,
        attempt.ContextSnapshot.DeepClone().AsObject(),
        item.ResultFormat?.DeepClone(),
        limits,
        WorkItemMapper.Utc(attempt.LockUntil),
        attempt.Launch?.EntryCommand ?? [],
        attempt.Launch?.WorkDir ?? string.Empty,
        CancellationToken.None,
        item.Operation,
        work.Plan,
        work.Agent?.Deny,
        work.Agent?.CliCommand,
        work.ProjectPublicId,
        work.MemoryFiles,
        work.Resumption,
        work.Agent?.Host,
        work.Agent?.Allow,
        item.Entry,
        work.EarlierWork);
}
