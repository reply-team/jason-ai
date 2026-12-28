using System.Collections.Frozen;
using System.Data.Common;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Contracts.Plugins;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Domain;
using Jason.Runtime.Events;
using Jason.Runtime.Execution;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Dispatch;
using Jason.Runtime.Tests.Integration;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Events;

/// <summary>
/// An account is read again once its plugin changed: every reload that is activated signals the accounts of each plugin
/// whose settings, grants, package or status differ from the snapshot before, after the swap, and of no other plugin.
/// Through the Runtime API and the scan's own step, on a held clock, over two packages on disk.
/// </summary>
public sealed class ReadAgainAfterAReloadTests
{
    private const string Mail = "mail-provider";
    private const string Other = "other-mail";

    private static readonly DateTimeOffset Noon = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Every door of a change signals the plugin's own account at the moment of the change, and leaves the other plugin's alone.</summary>
    [Theory]
    [InlineData("set-config")]
    [InlineData("unset-config")]
    [InlineData("grant")]
    [InlineData("revoke")]
    [InlineData("package")]
    public async Task Each_change_of_a_plugin_signals_its_accounts_and_no_other_plugin_s(string door)
    {
        await using var bed = await Bed.StartAsync();
        if (door == "revoke")
        {
            await bed.GrantAsync();
        }

        await bed.SourcesAsync(started: Noon.AddMinutes(-5));
        switch (door)
        {
            case "set-config": await bed.SetAsync("made-up-password"); break;
            case "unset-config": await bed.Api.PostOkAsync<PluginRegistryDto>(Operations.PluginUnsetConfig, new { plugin_id = Mail, key = "region", actor = Marta }, Ct); break;
            case "grant": await bed.GrantAsync(); break;
            case "revoke": await bed.Api.PostOkAsync<PluginRegistryDto>(Operations.PluginRevoke, new { plugin_id = Mail, capability = "env", entry = "MAIL_TOKEN", actor = Marta }, Ct); break;
            case "package":
                File.AppendAllText(Path.Combine(bed.Api.Paths.PluginPackageDirectory(Mail), "main.js"), "\n// changed\n");
                await bed.ReloadAsync();
                break;
        }

        Assert.Equal((Noon.UtcDateTime, null), await bed.SignalsAsync());
    }

    /// <summary>
    /// A reload that finds everything as it was signals nothing, though it makes every record anew; neither does a setting
    /// set to the text it already holds, a reload that is refused, or a change of a plugin that reads no account.
    /// </summary>
    [Fact]
    public async Task An_unchanged_or_a_refused_reload_signals_nothing()
    {
        await using var bed = await Bed.StartAsync();
        await bed.GrantAsync();
        await bed.SetAsync("made-up-password");
        await bed.SourcesAsync(started: Noon.AddMinutes(-5));

        var before = bed.Plugin();
        await bed.ReloadAsync();
        Assert.NotSame(before, bed.Plugin());
        Assert.Equal((null, null), await bed.SignalsAsync());

        await bed.SetAsync("made-up-password");
        Assert.Equal((null, null), await bed.SignalsAsync());

        TestPlugins.Write(bed.Api.Paths, "idle", TestPlugins.Manifest("idle"), PluginConfigWriteTests.NoCode);
        await bed.ReloadAsync();
        Assert.Equal((null, null), await bed.SignalsAsync());

        File.AppendAllText(Path.Combine(bed.Api.Paths.PluginPackageDirectory(Mail), "main.js"), "\n// changed\n");
        TestPlugins.Write(bed.Api.Paths, "broken", "not a manifest", PluginConfigWriteTests.NoCode);
        await bed.Api.PostErrorAsync(Operations.PluginReload, new { }, HttpStatusCode.Conflict, Ct);
        Assert.Equal((null, null), await bed.SignalsAsync());
    }

    /// <summary>An account of the plugin no route binds now is not signalled: it is not read, and its row stays as it was.</summary>
    [Fact]
    public async Task An_account_no_route_binds_is_not_signalled()
    {
        await using var bed = await Bed.StartAsync();
        await bed.SourcesAsync(started: Noon.AddMinutes(-5));
        await using (var db = bed.Open())
        {
            db.EventSources.Add(Bed.Source(Mail, "sha256:gone", Noon.AddMinutes(-5)));
            await db.SaveChangesAsync(Ct);
        }

        await bed.SetAsync("made-up-password");

        await using var read = bed.Open();
        Assert.Null((await read.EventSources.AsNoTracking().SingleAsync(source => source.BindingIdentity == "sha256:gone", Ct)).SignalAt);
        Assert.Equal((Noon.UtcDateTime, null), await bed.SignalsAsync());
    }

    /// <summary>The write comes after the swap: a scan that finds the signal finds the new settings with it.</summary>
    [Fact]
    public async Task The_signal_is_written_once_the_new_settings_are_in_force()
    {
        var writes = new SignalWrites();
        await using var bed = await Bed.StartAsync(writes);
        await bed.SourcesAsync(started: Noon.AddMinutes(-5));
        string? inForce = null;
        writes.Before = () => inForce = bed.Plugin().Config.GetValueOrDefault("password");

        await bed.SetAsync("made-up-password");

        Assert.Equal("made-up-password", inForce);
    }

    /// <summary>
    /// A signal that cannot be written costs the reload nothing: it is answered as activated, the setting stays in the file and in
    /// force, and the log names the plugin and a code, never a value or what the failure said.
    /// </summary>
    [Fact]
    public async Task A_signal_that_cannot_be_written_never_fails_the_reload()
    {
        var writes = new SignalWrites { Before = () => throw new InvalidOperationException("SECRETMARK") };
        await using var bed = await Bed.StartAsync(writes);
        await bed.SourcesAsync(started: Noon.AddMinutes(-5));

        var answer = await bed.SetAsync("made-up-password");

        Assert.True(answer.Activated);
        Assert.Equal("made-up-password", bed.Plugin().Config["password"]);
        Assert.Contains("made-up-password", File.ReadAllText(bed.Api.Paths.UserSettingsFile), StringComparison.Ordinal);
        Assert.Equal((null, null), await bed.SignalsAsync());
        var log = string.Empty;
        await DispatchHarness.EventuallyAsync(() => (log = bed.Log()).Contains("could not be signalled", StringComparison.Ordinal), Ct);
        var line = Assert.Single(log.Split('\n'), said => said.Contains("could not be signalled", StringComparison.Ordinal));
        Assert.Contains(Mail, line, StringComparison.Ordinal);
        Assert.Contains("write_refused", line, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRETMARK", line, StringComparison.Ordinal);
        Assert.DoesNotContain("made-up-password", log, StringComparison.Ordinal);
    }

    /// <summary>
    /// The whole case: the provider refuses the account, the next read is a day off, the person sets the right password ten seconds
    /// later, and the account is read a minute after the refused read started, with the new setting, and is healthy again.
    /// </summary>
    [Fact]
    public async Task An_account_refused_on_its_settings_is_read_a_minute_later_once_they_are_set()
    {
        await using var bed = await Bed.StartAsync();
        bed.Events.Otherwise = (request, _) => request.PluginId == Mail && request.Pinned!.Plugin.Config.GetValueOrDefault("password") != "right"
            ? FakeEventsInvoker.Failure("events_unauthorized", FailureClass.Permanent)
            : FakeEventsInvoker.Page("c-1", false);
        await bed.ScanAsync();
        await bed.ScanAsync();
        var refused = await bed.SourceAsync(Mail);
        Assert.Equal(("events_unauthorized", 1), (refused.LastCode, refused.Failures));

        bed.Clock.Advance(TimeSpan.FromSeconds(10));
        await bed.SetAsync("right");
        bed.Clock.Advance(TimeSpan.FromSeconds(49));
        Assert.Equal(0, await bed.ScanAsync());
        bed.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await bed.ScanAsync());

        var read = await bed.SourceAsync(Mail);
        Assert.Equal((null, 0, Noon.AddSeconds(60).UtcDateTime), (read.LastCode, read.Failures, read.SucceededAt));
        Assert.Equal(0, await bed.ScanAsync());
    }

    /// <summary>
    /// A read under way with the old settings when they are changed: it has not failed yet, and the signal is kept, so the account is
    /// read again a minute after that read started.
    /// </summary>
    [Fact]
    public async Task A_change_while_a_read_is_under_way_is_not_lost()
    {
        await using var bed = await Bed.StartAsync();
        var under = new ManualResetEventSlim();
        var go = new ManualResetEventSlim();
        bed.Events.Answer((_, _) =>
        {
            under.Set();
            go.Wait(TimeSpan.FromSeconds(30));
            return FakeEventsInvoker.Failure("events_unauthorized", FailureClass.Permanent);
        });
        Assert.Equal(1, await bed.HandOverAsync());
        Assert.True(under.Wait(TimeSpan.FromSeconds(30), Ct), "The read never started.");
        var reading = bed.Events.Requests[0].PluginId;
        Assert.Equal(Mail, reading);

        bed.Clock.Advance(TimeSpan.FromSeconds(1));
        await bed.SetAsync("right");
        go.Set();
        await bed.IdleAsync();
        await bed.ScanAsync();

        Assert.Equal("events_unauthorized", (await bed.SourceAsync(Mail)).LastCode);
        bed.Clock.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(1, await bed.ScanAsync());
        Assert.Null((await bed.SourceAsync(Mail)).LastCode);
    }

    /// <summary>
    /// A read handed over with the settings of one snapshot and begun after a change of them: it is dated from the moment it was
    /// handed over, so the change's signal is later than its start and brings the next read forward.
    /// </summary>
    [Fact]
    public async Task A_read_is_dated_from_when_its_settings_were_taken()
    {
        using var harness = EventsBed.Create();
        harness.Events.Answer(FakeEventsInvoker.Failure("events_unauthorized", FailureClass.Permanent));
        Assert.Equal(1, await harness.EventScanAsync(Ct));
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        await using (var db = harness.Open())
        {
            var now = harness.Clock.GetUtcNow().UtcDateTime;
            await db.EventSources.ExecuteUpdateAsync(set => set.SetProperty(source => source.SignalAt, now), Ct);
        }

        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        await harness.Reader.ReadNextAsync(Ct);

        Assert.Equal(EventsBed.Noon, (await EventsBed.SourceOfAsync(harness, "a")).ReadStartedAt);
        harness.Clock.Advance(TimeSpan.FromSeconds(58));
        Assert.Equal(1, await harness.EventScanAsync(Ct));
    }

    /// <summary>Two loads of one package are equal by value though their lists and dictionaries are not one object, and each part that counts is told apart.</summary>
    [Fact]
    public void A_plugin_is_compared_by_what_it_holds_and_not_by_reference()
    {
        static LoadedPlugin Load(string password = "p", string host = "a.example", string digest = "sha256:0", PluginStatus status = PluginStatus.Valid) =>
            TestPlugins.Loaded(Mail, events: [1], status: status) with
            {
                Digest = digest,
                Config = new Dictionary<string, string> { ["password"] = password }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
                Grants = new ResolvedGrants(["curl"], [host], ["MAIL_TOKEN"], [])
                {
                    Api = ["read"],
                    Files = ["/out"],
                    FileDirectories = [new FileDirectoryGrant("/out", "/out")],
                    Subscriptions = ["contacts_paused"],
                },
            };

        static PluginSnapshot Snapshot(params LoadedPlugin[] plugins) => new("snp_1", Noon.UtcDateTime, SnapshotSource.Reload, plugins);

        static IReadOnlyList<string> Changed(params LoadedPlugin[] after) => PluginChanges.Between(Snapshot(Load()), Snapshot(after));

        Assert.False(Load().Config.Equals(Load().Config), "Two loads share one dictionary, so this holds nothing.");
        Assert.NotEqual(Load(), Load());
        Assert.Empty(Changed(Load()));
        Assert.Equal([Mail], Changed(Load(password: "P")));
        Assert.Equal([Mail], Changed(Load() with { Config = FrozenDictionary<string, string>.Empty }));
        Assert.Equal([Mail], Changed(Load(host: "b.example")));
        Assert.Equal([Mail], Changed(Load(digest: "sha256:1")));
        Assert.Equal([Mail], Changed(Load(status: PluginStatus.Unavailable)));
        foreach (var grants in new[]
        {
            Load().Grants with { Exec = [] },
            Load().Grants with { Env = [] },
            Load().Grants with { Api = [] },
            Load().Grants with { Subscriptions = [] },
            Load().Grants with { Files = [] },
            Load().Grants with { FileDirectories = [new FileDirectoryGrant("/out", "/elsewhere")] },
        })
        {
            Assert.Equal([Mail], Changed(Load() with { Grants = grants }));
        }

        Assert.Equal([Other], PluginChanges.Between(Snapshot(Load()), Snapshot(Load(), TestPlugins.Loaded(Other))));
        Assert.Empty(PluginChanges.Between(Snapshot(Load()), Snapshot()));
    }

    private static readonly object Marta = new { type = "human", id = "marta" };

    /// <summary>A runtime with two mail packages, each routed with no binding, and the dispatcher's own loop off: a test runs the step.</summary>
    private sealed class Bed(RuntimeApiFixture api, FixedClock clock, FakeEventsInvoker events) : IAsyncDisposable
    {
        public RuntimeApiFixture Api => api;

        public FixedClock Clock => clock;

        public FakeEventsInvoker Events => events;

        public static async Task<Bed> StartAsync(SignalWrites? writes = null)
        {
            var clock = new FixedClock(Noon);
            var events = new FakeEventsInvoker();
            var api = await RuntimeApiFixture.StartAsync(
                Ct,
                prepare: paths =>
                {
                    foreach (var id in new[] { Mail, Other })
                    {
                        TestPlugins.Write(paths, id, Manifest(id), PluginConfigWriteTests.NoCode);
                    }

                    File.WriteAllText(
                        paths.UserSettingsFile,
                        new JsonObject
                        {
                            ["Dispatcher"] = new JsonObject { ["Enabled"] = false },
                            ["Plugins"] = new JsonObject { ["Config"] = new JsonObject { [Mail] = new JsonObject { ["region"] = "eu" } } },
                            ["Routes"] = new JsonObject
                            {
                                ["Default"] = new JsonObject { ["Plugin"] = Mail },
                                ["Operations"] = new JsonObject { ["campaign.get"] = new JsonObject { ["Plugin"] = Other } },
                            },
                        }.ToJsonString(),
                        new UTF8Encoding(false));
                },
                clock: clock,
                configureServices: services =>
                {
                    services.AddSingleton<IEventsInvoker>(events);
                    if (writes is not null)
                    {
                        services.ConfigureDbContext<JasonDbContext>(options => options.AddInterceptors(writes));
                    }
                });
            api.Resolve<DispatcherStatus>().State = DispatcherState.Running;
            return new Bed(api, clock, events);
        }

        public JasonDbContext Open() => new(JasonDbContext.CreateOptions(api.Paths.DatabaseFile));

        /// <summary>The runtime's own log, as its files hold it.</summary>
        public string Log() =>
            string.Concat(Directory.GetFiles(api.Paths.LogsDirectory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared));

        public LoadedPlugin Plugin() => api.Resolve<PluginRegistry>().Snapshot.Find(Mail)!;

        public Task<PluginRegistryDto> SetAsync(string password) =>
            api.PostOkAsync<PluginRegistryDto>(Operations.PluginSetConfig, new { plugin_id = Mail, key = "password", value = password, actor = Marta }, Ct);

        public Task<PluginRegistryDto> GrantAsync() =>
            api.PostOkAsync<PluginRegistryDto>(Operations.PluginGrant, new { plugin_id = Mail, capability = "env", entry = "MAIL_TOKEN", actor = Marta }, Ct);

        public Task<PluginRegistryDto> ReloadAsync() => api.PostOkAsync<PluginRegistryDto>(Operations.PluginReload, new { }, Ct);

        /// <summary>The events step once, and the read it handed over, if any, read to its end by the reader's own loop.</summary>
        public async Task<int> ScanAsync()
        {
            var handed = await HandOverAsync();
            await IdleAsync();
            return handed;
        }

        public async Task<int> HandOverAsync()
        {
            await using var scope = api.Runtime.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<EventScan>().ScanAsync(scope.ServiceProvider.GetRequiredService<JasonDbContext>(), Ct);
        }

        public async Task IdleAsync() =>
            Assert.True(await DispatchHarness.EventuallyAsync(() => api.Resolve<EventReader>().Idle, Ct, 30_000), "The read never ended.");

        public static EventSource Source(string plugin, string binding, DateTimeOffset started) => new()
        {
            PublicId = PublicId.New("evs"),
            PluginId = plugin,
            BindingIdentity = binding,
            CreatedAt = Noon.UtcDateTime.AddDays(-1),
            ReadStartedAt = started.UtcDateTime,
            ReadEndedAt = started.UtcDateTime,
        };

        public async Task SourcesAsync(DateTimeOffset started)
        {
            await using var db = Open();
            db.EventSources.AddRange(Source(Mail, EventSource.NoBinding, started), Source(Other, EventSource.NoBinding, started));
            await db.SaveChangesAsync(Ct);
        }

        public async Task<EventSource> SourceAsync(string plugin)
        {
            await using var db = Open();
            return await db.EventSources.AsNoTracking().SingleAsync(source => source.PluginId == plugin && source.BindingIdentity == EventSource.NoBinding, Ct);
        }

        public async Task<(DateTime? Mail, DateTime? Other)> SignalsAsync() =>
            ((await SourceAsync(Mail)).SignalAt, (await SourceAsync(Other)).SignalAt);

        public ValueTask DisposeAsync() => api.DisposeAsync();

        private static string Manifest(string id) =>
            TestPlugins.Manifest(id, operations: "[campaign.get, message.send]", extra: """
                capabilities:
                  env:
                    variables: [MAIL_TOKEN]
                config:
                  - key: password
                    label: Password
                    secret: true
                  - key: region
                    label: Region
                """).Replace("  operations: [1]\n", "  operations: [1]\n  events: [1]\n", StringComparison.Ordinal);
    }

    /// <summary>What happens just before an account's signal is written: a look at what is in force then, or a write that fails.</summary>
    private sealed class SignalWrites : DbCommandInterceptor
    {
        public Action? Before { get; set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("\"signal_at\" =", StringComparison.Ordinal))
            {
                Before?.Invoke();
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
