using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Events;
using Jason.Runtime.Execution;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Routing;
using Jason.Runtime.Tests.Dispatch;
using Jason.Runtime.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static Jason.Runtime.Tests.Events.EventsBed;

namespace Jason.Runtime.Tests.Events;

/// <summary>
/// An account whose events were last refused on its credential is read again once a call of the same account succeeded: the
/// provider most likely takes the credential now. At most one such read a cadence, and no success that asks for one is lost, on a held
/// clock through the attempt's own end and the scan's own step.
/// </summary>
public sealed class ReadAgainAfterASuccessTests
{
    private const string Unauthorized = "events_unauthorized";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------------------------------------------------------------------------------------------------------------
    // What says so
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Any provider operation that succeeds says so — an act a block holds, a control one holds, a read none does — and no
    /// other end of one does: the provider's judgement of the work, a block, a failure that may pass, an answer outside the
    /// contract, a call nobody answered.
    /// </summary>
    [Theory]
    [InlineData("campaign.activate", "succeeded", true)]
    [InlineData("campaign.pause", "succeeded", true)]
    [InlineData("campaign.get", "succeeded", true)]
    [InlineData("campaign.activate", "permanent", false)]
    [InlineData("campaign.activate", "blocked", false)]
    [InlineData("campaign.get", "transient", false)]
    [InlineData("campaign.get", "outside", false)]
    [InlineData("campaign.get", "protocol", false)]
    [InlineData("campaign.get", "killed", false)]
    public async Task Only_a_call_that_succeeded_has_the_refused_account_read_again(string operation, string end, bool signalled)
    {
        using var harness = Create(End(operation, end));
        var source = await RefusedAsync(harness, started: Noon.AddHours(-1));

        var item = await RunAsync(harness, operation);

        Assert.Equal(end switch { "succeeded" => AttemptStatus.Succeeded, "blocked" => AttemptStatus.Blocked, _ => AttemptStatus.Failed }, await StatusAsync(harness, item));
        Assert.Equal(signalled ? Noon : null, (await RowAsync(harness, source.Id)).SignalAt);
    }

    /// <summary>A success answers a refused credential and nothing else: any other code, and a healthy source, are left as they are.</summary>
    [Theory]
    [InlineData("events_unsupported", "permanent")]
    [InlineData("events_unreachable", "transient")]
    [InlineData("result_invalid", "ambiguous")]
    [InlineData(null, null)]
    public async Task A_success_says_nothing_of_another_failure_or_of_a_healthy_account(string? code, string? failureClass)
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        var source = await RefusedAsync(harness, started: Noon.AddHours(-1), code: code, failureClass: failureClass);
        harness.Commands.Clear();

        var item = await RunAsync(harness, "campaign.get");

        Assert.Equal(AttemptStatus.Succeeded, await StatusAsync(harness, item));
        Assert.Null((await RowAsync(harness, source.Id)).SignalAt);
        Assert.DoesNotContain(harness.Commands.Texts, text => text.Contains("UPDATE \"event_sources\"", StringComparison.Ordinal));
    }

    /// <summary>The account is the plugin and the binding the attempt ran under: another binding of the plugin, and the same binding at another plugin, are other accounts.</summary>
    [Fact]
    public async Task Another_account_is_not_read_again()
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        var own = await RefusedAsync(harness, started: Noon.AddHours(-1));
        var binding = await RefusedAsync(harness, started: Noon.AddHours(-1), account: "b");
        var unbound = await RefusedAsync(harness, started: Noon.AddHours(-1), account: EventSource.NoBinding);
        var plugin = await RefusedAsync(harness, started: Noon.AddHours(-1), plugin: "another");

        await RunAsync(harness, "campaign.get");

        Assert.Equal(Noon, (await RowAsync(harness, own.Id)).SignalAt);
        foreach (var other in new[] { binding, unbound, plugin })
        {
            Assert.Null((await RowAsync(harness, other.Id)).SignalAt);
        }
    }

    /// <summary>
    /// A route that binds nothing: the claim writes no binding identity into the attempt's provenance, and the source is known
    /// by the word for none. The two are one account.
    /// </summary>
    [Fact]
    public async Task An_attempt_through_a_route_with_no_binding_is_the_source_of_none()
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        Route(harness, new Route(Reader, null, null));
        var source = await RefusedAsync(harness, started: Noon.AddHours(-1), account: EventSource.NoBinding);
        var bound = await RefusedAsync(harness, started: Noon.AddHours(-1));

        var item = await RunAsync(harness, "campaign.get");

        var provenance = Assert.Single((await harness.ReadItemAsync(item, Ct)).Attempts).Provenance;
        Assert.NotNull(provenance);
        Assert.Null(provenance.BindingIdentity);
        Assert.Equal(EventSource.NoBinding, ProviderBlocks.Identity(provenance.BindingIdentity));
        Assert.Equal(EventSource.NoBinding, Assert.Single(EventAccounts.Bound(harness.Resolve<RouteRegistry>().Snapshot, harness.Resolve<PluginRegistry>().Snapshot)).BindingIdentity);
        Assert.Equal(Noon, (await RowAsync(harness, source.Id)).SignalAt);
        Assert.Null((await RowAsync(harness, bound.Id)).SignalAt);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // For when
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The read is wanted from now, or from a cadence after the last read started where that is later. A signal that already asks
    /// for a read as soon is kept, one that asks for a later one is brought forward, and one the last read answered is no signal.
    /// </summary>
    [Theory]
    [InlineData(-3600, null, 0)]
    [InlineData(-Cadence, null, 0)]
    [InlineData(-10, null, Cadence - 10)]
    [InlineData(-10, -5, -5)]
    [InlineData(-3600, -5, -5)]
    [InlineData(-10, Cadence - 20, Cadence - 20)]
    [InlineData(-10, Cadence + 20, Cadence - 10)]
    [InlineData(-10, -20, Cadence - 10)]
    [InlineData(-10, -10, Cadence - 10)]
    public async Task The_read_is_wanted_from_a_cadence_after_the_last_and_never_later_than_asked_already(int startedSeconds, int? signalSeconds, int expectedSeconds)
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        var source = await RefusedAsync(harness, started: Noon.AddSeconds(startedSeconds), signal: signalSeconds is { } at ? Noon.AddSeconds(at) : null);

        await RunAsync(harness, "campaign.get");

        Assert.Equal(Noon.AddSeconds(expectedSeconds), (await RowAsync(harness, source.Id)).SignalAt);
    }

    /// <summary>A moment that is no whole second is kept to the millisecond, and is still later than the read it follows.</summary>
    [Fact]
    public async Task A_read_that_started_within_a_second_is_followed_a_cadence_later()
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        var started = Noon.AddSeconds(-10).AddTicks(1_234_567);
        var source = await RefusedAsync(harness, started: started);

        await RunAsync(harness, "campaign.get");

        var signal = (await RowAsync(harness, source.Id)).SignalAt!.Value;
        Assert.InRange(signal, started.AddSeconds(Cadence).AddMilliseconds(-1), started.AddSeconds(Cadence).AddMilliseconds(1));
        Assert.Equal(DateTimeKind.Utc, signal.Kind);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Whole, through the scan
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The one success after a refused read, ten seconds later: the account is read a cadence after the refused read, not a day,
    /// though nothing else ever succeeds, and is on its cadence again.
    /// </summary>
    [Fact]
    public async Task One_success_inside_the_cadence_is_kept_until_the_cadence_has_passed()
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        harness.Events.Answer(FakeEventsInvoker.Failure(Unauthorized, FailureClass.Permanent));
        await ScanAndReadAsync(harness);

        harness.Clock.Advance(TimeSpan.FromSeconds(10));
        await RunAsync(harness, "campaign.get");
        harness.Clock.Advance(TimeSpan.FromSeconds(Cadence - 11));
        Assert.Equal(0, await harness.EventScanAsync(Ct));
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        var read = await ScanAndReadAsync(harness);

        Assert.Equal(EventReadReport.Succeeded, read?.Outcome);
        var row = await SourceOfAsync(harness, "a");
        Assert.Equal((null, 0, Noon.AddSeconds(Cadence)), (row.LastCode, row.Failures, row.SucceededAt));
        Assert.Equal(0, await harness.EventScanAsync(Ct));
        harness.Clock.Advance(TimeSpan.FromSeconds(Cadence));
        Assert.Equal(1, await harness.EventScanAsync(Ct));
    }

    /// <summary>
    /// A key that may send and not read: a success every minute for an hour, each read refused. The account is read once a
    /// cadence and no oftener, and a day apart again once nothing goes through any more.
    /// </summary>
    [Fact]
    public async Task A_key_that_may_send_and_not_read_costs_one_read_a_cadence()
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        harness.Events.Otherwise = (_, _) => FakeEventsInvoker.Failure(Unauthorized, FailureClass.Permanent);
        await ScanAndReadAsync(harness);

        var starts = new List<int>();
        for (var minute = 1; minute <= 60; minute++)
        {
            harness.Clock.Advance(TimeSpan.FromMinutes(1));
            await RunAsync(harness, "campaign.get");
            if (await ScanAndReadAsync(harness) is not null)
            {
                starts.Add(minute);
            }
        }

        Assert.Equal([10, 20, 30, 40, 50, 60], starts);
        harness.Clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        Assert.Equal(0, await harness.EventScanAsync(Ct));
    }

    /// <summary>
    /// A success that ends while the account is being read again: the signal and the read's own writes are on different columns of
    /// one row, so the read's end keeps the signal and the signal keeps the read's end. A read refused again is followed a cadence
    /// after its start; one that succeeded is on its cadence, which is the same moment.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_success_while_the_account_is_being_read_undoes_nothing(bool refusedAgain)
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        var source = await RefusedAsync(harness, started: Noon.AddDays(-2));
        harness.Events.Answer((_, _) =>
        {
            RunAsync(harness, "campaign.get").GetAwaiter().GetResult();
            return refusedAgain ? FakeEventsInvoker.Failure(Unauthorized, FailureClass.Permanent) : FakeEventsInvoker.Page("c-1", false);
        });

        await ScanAndReadAsync(harness);

        var row = await RowAsync(harness, source.Id);
        Assert.Equal(
            (Noon, Noon.AddSeconds(Cadence), refusedAgain ? 2 : 0, refusedAgain ? Unauthorized : null),
            (row.ReadStartedAt, row.SignalAt, row.Failures, row.LastCode));
        harness.Clock.Advance(TimeSpan.FromSeconds(Cadence - 1));
        Assert.Equal(0, await harness.EventScanAsync(Ct));
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await harness.EventScanAsync(Ct));
    }

    /// <summary>A signal is worth no success: where it cannot be written, the attempt has succeeded all the same, and the log says so by a code.</summary>
    [Fact]
    public async Task A_signal_that_cannot_be_written_costs_the_success_nothing()
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        var source = await RefusedAsync(harness, started: Noon.AddHours(-1));
        await TriggerAsync(harness, "UPDATE OF signal_at ON event_sources");
        var logs = new RecordingLogs();

        var item = await RunAsync(harness, "campaign.get", logs.CreateLogger("test"));

        Assert.Equal(AttemptStatus.Succeeded, await StatusAsync(harness, item));
        Assert.Null((await RowAsync(harness, source.Id)).SignalAt);
        Assert.Contains("could not be signalled (sqlite_19)", Assert.Single(logs.Warnings), StringComparison.Ordinal);
    }

    /// <summary>The signal is the success's own transaction: a success that could not be saved has signalled nothing.</summary>
    [Fact]
    public async Task A_success_that_is_not_saved_signals_nothing()
    {
        using var harness = Create(End("campaign.get", "succeeded"));
        var source = await RefusedAsync(harness, started: Noon.AddHours(-1));
        await TriggerAsync(harness, "UPDATE OF status ON attempts WHEN NEW.status = 'succeeded'");

        await Assert.ThrowsAsync<DbUpdateException>(() => RunAsync(harness, "campaign.get"));

        await using var db = harness.Open();
        Assert.Equal(AttemptStatus.Running, (await db.Attempts.AsNoTracking().SingleAsync(Ct)).Status);
        Assert.Null((await RowAsync(harness, source.Id)).SignalAt);
    }

    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The events bed with a provider that answers every operation with <paramref name="outcome"/>.</summary>
    private static DispatchHarness Create(CommandOutcome outcome)
    {
        var harness = new DispatchHarness(Noon, commands: FakeCommand.Returning(outcome, WorkItemKind.ProviderOp));
        Load(harness, Plugins.TestPlugins.Loaded(Reader, operations: ["campaign.get", "campaign.activate", "campaign.pause"], events: [1]));
        Route(harness, Bound(Reader, "a"));
        return harness;
    }

    private static async Task<EventSource> RefusedAsync(
        DispatchHarness harness,
        DateTime started,
        string account = "a",
        string plugin = Reader,
        string? code = Unauthorized,
        string? failureClass = "permanent",
        DateTime? signal = null)
    {
        var source = await SourceAsync(harness, account, started: started, plugin: plugin);
        await using var db = harness.Open();
        await db.EventSources.Where(row => row.Id == source.Id).ExecuteUpdateAsync(
            set => set
                .SetProperty(row => row.LastCode, code)
                .SetProperty(row => row.LastClass, failureClass)
                .SetProperty(row => row.Failures, code == null ? 0 : 1)
                .SetProperty(row => row.SignalAt, signal),
            Ct);
        return source;
    }

    /// <summary>One item of the operation, claimed as the claim decides it and run to its end; its public id.</summary>
    private static async Task<string> RunAsync(DispatchHarness harness, string operation, ILogger? logger = null)
    {
        var now = harness.Clock.GetUtcNow().UtcDateTime;
        string id;
        ClaimedWork work;
        await using (var db = harness.Open())
        {
            var campaign = WorkItemFactory.NewCampaign(now: now);
            var item = WorkItemFactory.NewProviderOp(campaign, operation, now);
            item.Context = new JsonObject { [WorkItemService.InputKey] = new JsonObject { ["campaign"] = new JsonObject { ["external_id"] = "c_7714" } } };
            db.WorkItems.Add(item);
            id = item.PublicId;
            if (operation == "campaign.get")
            {
                await db.SaveChangesAsync(Ct);
                work = Assert.Single(await harness.ClaimAsync(Ct));
            }
            else
            {
                // The other two wait for a person's yes: claimed here as the claim leaves one, with what it wrote of the route.
                item.Status = WorkItemStatus.Scheduled;
                var attempt = WorkItemFactory.NewAttempt(item, 1, AttemptStatus.Scheduled, now);
                var route = harness.Resolve<RouteRegistry>().Snapshot;
                var plugins = harness.Resolve<PluginRegistry>().Snapshot;
                var plan = new ProviderOpPlan(
                    plugins.Find(Reader)!, plugins.Id, route.Id, RouteScope.GlobalDefault, route.Global.Default!.Binding, route.Global.Default.BindingIdentity,
                    OperationCatalog.Find(operation)!, new JsonObject { ["campaign"] = new JsonObject { ["external_id"] = "c_7714" } });
                attempt.Provenance = new AttemptProvenanceDto(null, null, null, null, null, null, null, null, null, null, null)
                {
                    PluginId = Reader,
                    BindingIdentity = plan.BindingIdentity,
                };
                db.Attempts.Add(attempt);
                await db.SaveChangesAsync(Ct);
                work = new ClaimedWork(item.Id, attempt.Id, item.PublicId, attempt.PublicId, campaign.PublicId, plan);
            }
        }

        await AttemptHandler.RunAsync(harness.Scopes, work, harness.Registry, logger ?? NullLogger.Instance);
        return id;
    }

    private static async Task<AttemptStatus> StatusAsync(DispatchHarness harness, string item) =>
        Assert.Single((await harness.ReadItemAsync(item, Ct)).Attempts).Status;

    private static async Task TriggerAsync(DispatchHarness harness, string on)
    {
        await using var db = harness.Open();
#pragma warning disable EF1002 // The text is this test's own.
        await db.Database.ExecuteSqlRawAsync($"CREATE TRIGGER refuse_by_test BEFORE {on} BEGIN SELECT RAISE(ABORT, 'refused by the test'); END", Ct);
#pragma warning restore EF1002
    }

    private static CommandOutcome End(string operation, string end) => end switch
    {
        "succeeded" => Answered(new InvocationOutcome.Succeeded(Result(operation), null, Diagnostics)),
        "permanent" => Failed("campaign_not_activatable", FailureClass.Permanent),
        "blocked" => Failed("provider_blocked", FailureClass.Blocked, new JsonObject { ["scope"] = "account", ["reason"] = "credential" }),
        "transient" => Failed("rate_limited", FailureClass.Transient),
        "outside" => Answered(new InvocationOutcome.Succeeded(new JsonObject { ["nothing"] = "like it" }, null, Diagnostics)),
        "protocol" => Answered(new InvocationOutcome.ProtocolFailure("plugin_crashed", "the child ended without an answer", null, null)),
        "killed" => new CommandOutcome.Killed(null),
        _ => throw new ArgumentOutOfRangeException(nameof(end), end, "No such end."),
    };

    private static readonly OutcomeDiagnostics Diagnostics = new(12, 1, 0, 1);

    private static JsonNode Result(string operation) => operation switch
    {
        "campaign.activate" => new JsonObject { ["items"] = new JsonArray(new JsonObject { ["campaign_external_id"] = "c_7714", ["status"] = "already_live", ["was"] = null, ["enrolled"] = 3 }) },
        "campaign.pause" => new JsonObject { ["items"] = new JsonArray(new JsonObject { ["campaign_external_id"] = "c_7714", ["status"] = "paused" }) },
        _ => new JsonObject { ["campaign"] = new JsonObject { ["external_id"] = "c_7714", ["name"] = "Lisbon", ["status"] = "live", ["counts"] = new JsonObject() } },
    };

    private static CommandOutcome Failed(string code, FailureClass failureClass, JsonObject? block = null) =>
        Answered(new InvocationOutcome.Failed(new OutcomeError(failureClass, code, "the provider said no", null, null, block), Diagnostics));

    private static CommandOutcome Answered(InvocationOutcome outcome) => new CommandOutcome.Provider(
        new PluginInvocationResult(
            outcome,
            new InvocationProvenance(Reader, "1.0.0", "sha256:0", 1, 1, "pin_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", "att_01JB6K8TQ2W9V4MZ0C3Y7H5NRE", "snp_1"),
            Launch: null),
        Launch: null);
}
