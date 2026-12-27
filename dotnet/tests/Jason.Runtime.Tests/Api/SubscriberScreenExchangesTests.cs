using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Runtime.Notifications;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Plugins.Subscriptions;
using Jason.Runtime.Tests.Notifications;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Plugins.Subscriptions;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// What the console's Plugins page reads while a person sets up two shipped plugins from it, recorded as one story (the
/// "subscriber-" exchanges). HubSpot, a subscriber, has its token already given, is granted nothing yet, and is pointed at
/// <see cref="FakeHubSpot"/> on the loopback interface; Microsoft Teams, a notification plugin whose host is the person's
/// own (<c>any_granted_host</c>), is named as a channel with nothing set or granted, and its scheme is rewritten to the
/// <c>http://</c> of a stand-in flow on the loopback, which refuses every post. The page reads the plugins, the runtime's
/// report, the channels' tests (none) and the subscribed kinds (none); the person allows HubSpot the stand-in's host, the
/// read family and every kind, and the page reads the kinds again after each grant, and each kind's runs (none). A
/// person is then put on the do-not-contact list and the kind's chain writes a note on the contact the stand-in holds; a
/// phone number put on the list is skipped, since HubSpot is written for an email address alone; last the stand-in refuses
/// the token and a second address's run fails; the kinds and that kind's runs are read after each. Then the person saves
/// Teams' Workflow URL, is refused a whole URL typed where a host goes, allows its host, the host of that URL, and sends
/// a test, which the flow refuses; the tests are read again, and last the plugins and the report as they stand. The
/// runtime's dispatcher is off, so a chain runs only when the test hands the kind its next line.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class SubscriberScreenExchangesTests
{
    private const string Id = "hubspot";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Token = "pat-na1-jason-subscriber-page-0123456789";

    private const string Email = "ada.okafor@kavali.example";
    private const string Other = "tomas.berg@kavali.example";
    private const string Suppression = "suppression_added";
    private const string Phone = "+13125550118";
    private const string Teams = "teams";

    /// <summary>
    /// A Workflows flow's URL as the person pastes it, shaped from Microsoft's Request trigger page
    /// (https://learn.microsoft.com/en-us/azure/logic-apps/logic-apps-http-endpoint); the workflow id and the signature are
    /// made up, and the host is the stand-in's.
    /// </summary>
    private static string FlowUrl(string host) =>
        $"http://{host}/workflows/0b1c2d3e4f5a6b7c8d9e0f1a2b3c4d5e/triggers/manual/paths/invoke?api-version=2016-10-01&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig=MadeUpSig_0123456789abcdefghijklmnop";

    /// <summary>The paired person the console puts on every write, as the UI's fake client does.</summary>
    private static readonly object Ada = new { type = "human", id = "ada" };

    private static readonly DateTimeOffset Nine = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Each kind the package declares, in its manifest's order, with the case its runs are recorded as.</summary>
    private static readonly (string Kind, string Case)[] Kinds =
    [
        ("message_sent_observed", "subscriber-sent"),
        ("provider_send_observed", "subscriber-provider-sent"),
        ("message_bounce_observed", "subscriber-bounce"),
        ("inbound_reply_observed", "subscriber-reply"),
        ("reply_classified", "subscriber-verdict"),
        (Suppression, "subscriber-suppression"),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_page_of_a_shipped_subscriber_reads_its_kinds_after_each_grant_and_the_runs_that_wrote_a_note_and_that_failed()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        hubspot.AddContact(Other);
        var host = hubspot.HostKey;
        using var flow = new LoopbackNtfy { Status = 401, Body = "{}" };
        await using var api = await RuntimeApiFixture.StartAsync(
            Ct,
            clock: new FixedClock(Nine),
            prepare: paths =>
            {
                var settings = new JsonObject
                {
                    ["Dispatcher"] = new JsonObject { ["Enabled"] = false },
                    ["Plugins"] = new JsonObject { ["Config"] = new JsonObject { [Id] = new JsonObject { ["token"] = Token } } },
                    ["Notifications"] = new JsonObject { ["Plugins"] = new JsonObject { [Teams] = new JsonObject { ["Enabled"] = true } } },
                };
                File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
                HubSpotPackageTests.Place(paths, host);
                PlaceTeams(paths);
            },
            configureServices: services =>
            {
                services.AddSingleton<IPluginHostLocator>(new JasonDllLocator());
                services.AddSingleton(TestPlugins.SearchPath);
                services.AddSingleton(_ => ReleasedPlugins.Of());
                services.PostConfigure<NotificationsOptions>(notifications => notifications.Enabled = true);
            });
        api.ScrubDurations = true;

        var before = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "subscriber-before", new { }, Ct);
        Assert.Equal([Id, Teams], before.Plugins.Select(each => each.Id));
        Assert.All(before.Plugins, each => Assert.Equal(PluginStatus.Valid, each.Status));
        var listed = before.Plugins[0];
        Assert.Empty(listed.Capabilities.Http!.Granted);
        Assert.Empty(listed.Capabilities.Subscriptions!.Granted);
        Assert.Empty(before.Plugins[1].Capabilities.Http!.Granted);
        await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "subscriber", new { }, Ct);
        Assert.Empty((await api.RecordAsync<Page<JsonObject>>(Operations.JournalList, "subscriber-untested", new { kind = "notification_tested", limit = 50 }, Ct)).Items);
        Assert.Empty((await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-before", new { }, Ct)).Items);

        // The three grants the page's Allow buttons send, the kinds read again after each.
        (string Case, string Capability, string Entry)[] grants = [("subscriber-host", "http", host), ("subscriber-read", "api", "read"), ("subscriber-kinds", "subscriptions", "*")];
        foreach (var (@case, capability, entry) in grants)
        {
            var granted = await api.RecordAsync<PluginRegistryDto>(Operations.PluginGrant, @case, new { plugin_id = Id, capability, entry, actor = Ada }, Ct);
            Assert.True(granted.LastReload!.Activated);
            await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, @case, new { }, Ct);
        }

        var admitted = await api.PostOkAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, new { }, Ct);
        Assert.Equal(Kinds.Select(each => each.Kind).Order(StringComparer.Ordinal), admitted.Items.Select(each => each.Kind));
        Assert.All(admitted.Items, each => Assert.Equal([Id], each.Chain));
        // The page and the list read only the newest run of each kind, and an earlier one only where it does not decide.
        foreach (var (kind, @case) in Kinds)
        {
            Assert.Empty((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, @case, new { kind, limit = 1 }, Ct)).Items);
        }

        // A person put on the do-not-contact list: the chain writes a note on the contact HubSpot holds for the address.
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = Email, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Assert.Single(hubspot.Notes);
        var written = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-written", new { }, Ct);
        Assert.All(written.Items, each => Assert.Equal(0, each.Lag));
        Assert.Null((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-written-latest", new { kind = Suppression, limit = 1 }, Ct)).NextCursor);
        var run = Assert.Single((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-written", new { kind = Suppression }, Ct)).Items);
        Assert.Equal(SubscriptionRunStatus.Succeeded, run.Status);
        Assert.Equal("written", run.Envelope!["hubspot"]!["outcome"]!.GetValue<string>());

        // A phone number put on the list: HubSpot is written for an email address alone, so the run succeeds and writes nothing.
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "phone", value = Phone, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Assert.Single(hubspot.Notes);
        await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-skipped", new { }, Ct);
        // The newest run skipped the number, which decides nothing, so the page reads the one before it too.
        var newest = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-skipped-latest", new { kind = Suppression, limit = 1 }, Ct);
        Assert.NotNull(newest.NextCursor);
        var earlier = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-skipped-earlier", new { kind = Suppression, limit = 1, cursor = newest.NextCursor }, Ct);
        Assert.Equal(run.Id, Assert.Single(earlier.Items).Id);
        var skipped = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-skipped", new { kind = Suppression }, Ct);
        Assert.Equal([SubscriptionRunStatus.Succeeded, SubscriptionRunStatus.Succeeded], skipped.Items.Select(each => each.Status));
        Assert.Equal("skipped", skipped.Items[0].Envelope!["hubspot"]!["outcome"]!.GetValue<string>());

        // HubSpot refuses the token: the plugin fails the next line for good, and the kind moves on.
        hubspot.Override = _ => FakeHubSpot.Error(401, "INVALID_AUTHENTICATION", "Authentication credentials not found.");
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = Other, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Assert.Single(hubspot.Notes);
        var failed = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-failed", new { }, Ct);
        Assert.All(failed.Items, each => Assert.Equal(0, each.Lag));
        Assert.Equal(SubscriptionRunStatus.Failed, Assert.Single((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-failed-latest", new { kind = Suppression, limit = 1 }, Ct)).Items).Status);
        var runs = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-failed", new { kind = Suppression }, Ct);
        Assert.Equal([SubscriptionRunStatus.Failed, SubscriptionRunStatus.Succeeded, SubscriptionRunStatus.Succeeded], runs.Items.Select(each => each.Status));
        Assert.Equal(new SubscriptionFailureDto(Id, "permanent", "hubspot_unauthorized"), runs.Items[0].Failure);

        // Teams: the person saves the flow's URL, allows the URL's own host, which the manifest does not name, and tests it.
        var url = await api.RecordAsync<PluginRegistryDto>(Operations.PluginSetConfig, "subscriber-teams-url", new { plugin_id = Teams, key = "url", value = FlowUrl(flow.HostKey), actor = Ada }, Ct);
        Assert.DoesNotContain("MadeUpSig", JsonSerializer.Serialize(url, JasonJson.Options), StringComparison.Ordinal);
        // A whole URL typed where the host goes: the verb refuses it, and the page says the refusal as it came.
        var refused = await api.RecordErrorAsync(Operations.PluginGrant, "subscriber-teams-bad-host", new { plugin_id = Teams, capability = "http", entry = "https://not a host/", actor = Ada }, HttpStatusCode.Conflict, Ct);
        Assert.Contains("is not a host name", refused.Message, StringComparison.Ordinal);
        var own = await api.RecordAsync<PluginRegistryDto>(Operations.PluginGrant, "subscriber-teams-host", new { plugin_id = Teams, capability = "http", entry = flow.HostKey, actor = Ada }, Ct);
        Assert.Equal([flow.HostKey], own.Plugins.Single(each => each.Id == Teams).Capabilities.Http!.Granted);
        var tested = await api.RecordAsync<NotificationTestResponse>(Operations.NotificationTest, "subscriber-teams", new { channel = Teams, actor = Ada }, Ct);
        Assert.Equal("failed", tested.Channel.Outcome);
        Assert.Single(flow.Requests);
        Assert.Single((await api.RecordAsync<Page<JsonObject>>(Operations.JournalList, "subscriber-tested", new { kind = "notification_tested", limit = 50 }, Ct)).Items);

        var after = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "subscriber-granted", new { }, Ct);
        Assert.Equal([host], after.Plugins.Single(each => each.Id == Id).Capabilities.Http!.Granted);
        await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "subscriber-granted", new { }, Ct);
    }

    /// <summary>
    /// The page of a subscriber told about every kind, recorded beside the first story (the "subscriber-every-kind"
    /// exchanges): the shipped journal forwarder granted every kind by the star and no host, beside the shipped ntfy,
    /// granted nothing. The page reads the plugins, the report, the channels' tests (none), the kinds, every one the
    /// forwarder's manifest declares, and the newest run of one of them (none), which stands for each; then the person
    /// reloads the plugins.
    /// </summary>
    [Fact]
    public async Task The_page_of_a_subscriber_told_about_every_kind_reads_the_kinds_and_the_newest_run_of_each()
    {
        await using var api = await RuntimeApiFixture.StartAsync(
            Ct,
            clock: new FixedClock(Nine),
            prepare: paths =>
            {
                var settings = new JsonObject
                {
                    ["Dispatcher"] = new JsonObject { ["Enabled"] = false },
                    ["Plugins"] = new JsonObject { ["Grants"] = new JsonObject { [Forwarder] = new JsonObject { ["Subscriptions"] = new JsonArray("*") } } },
                };
                File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
                PlaceShipped(paths, Forwarder);
                PlaceShipped(paths, "ntfy");
            },
            configureServices: services =>
            {
                services.AddSingleton<IPluginHostLocator>(new JasonDllLocator());
                services.AddSingleton(TestPlugins.SearchPath);
                services.AddSingleton(_ => ReleasedPlugins.Of());
            });

        var listed = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "subscriber-every-kind", new { }, Ct);
        Assert.Equal([Forwarder, "ntfy"], listed.Plugins.Select(each => each.Id));
        Assert.All(listed.Plugins, each => Assert.Empty(each.Capabilities.Http!.Granted));
        await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "subscriber-every-kind", new { }, Ct);
        var kinds = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-every-kind", new { }, Ct);
        var declared = listed.Plugins[0].Capabilities.Subscriptions!.Requested;
        Assert.True(declared.Count > 80, $"The forwarder declares {declared.Count} kinds.");
        Assert.Equal(declared.Order(StringComparer.Ordinal), kinds.Items.Select(each => each.Kind));
        Assert.Empty((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-every-kind", new { kind = kinds.Items[0].Kind, limit = 1 }, Ct)).Items);
        // The page's Reload, which answers the plugins as they stand: nothing moved.
        Assert.True((await api.RecordAsync<PluginRegistryDto>(Operations.PluginReload, "subscriber-every-kind", new { actor = Ada }, Ct)).LastReload!.Activated);
    }

    /// <summary>
    /// Two subscribers told one kind, recorded beside the first story (the "shared-chain" exchanges): the shipped HubSpot,
    /// set up, and after it in the chain the shipped journal forwarder, set up to write a file alone, in a folder granted to
    /// it, with no host. The person then gives the forwarder an address too and allows its host. A person is put on the
    /// do-not-contact list: HubSpot's handler succeeds and the receiver answers 503, so the run waits to be tried again for
    /// the forwarder; tried again, the receiver answers 400, and the run fails in the forwarder. Last the receiver takes
    /// posts again, the person sends the kind's earlier lines again, and the run succeeds; then one more run waits for the
    /// forwarder, and the person removes it.
    /// </summary>
    [Fact]
    public async Task The_pages_of_two_subscribers_told_one_kind_read_whose_handler_failed_and_the_run_a_rewind_made()
    {
        using var hubspot = new FakeHubSpot();
        hubspot.AddContact(Email);
        hubspot.AddContact(Other);
        using var receiver = new LoopbackNtfy { Status = 503, Body = "{}" };
        var clock = new FixedClock(Nine);
        await using var api = await RuntimeApiFixture.StartAsync(
            Ct,
            clock: clock,
            prepare: paths =>
            {
                var folder = Path.Combine(TempDataDir.HomeOf(paths.Root), "jason-lines");
                var settings = new JsonObject
                {
                    ["Dispatcher"] = new JsonObject { ["Enabled"] = false },
                    ["Plugins"] = new JsonObject
                    {
                        ["Config"] = new JsonObject
                        {
                            [Id] = new JsonObject { ["token"] = Token },
                            [Forwarder] = new JsonObject { ["file"] = Path.Combine(folder, "journal.jsonl") },
                        },
                        ["Grants"] = new JsonObject
                        {
                            [Id] = new JsonObject { ["Http"] = new JsonArray(hubspot.HostKey), ["Api"] = new JsonArray("read"), ["Subscriptions"] = new JsonArray(Suppression) },
                            [Forwarder] = new JsonObject { ["Files"] = new JsonArray(folder), ["Subscriptions"] = new JsonArray(Suppression) },
                        },
                    },
                };
                File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
                HubSpotPackageTests.Place(paths, hubspot.HostKey);
                PlaceShipped(paths, Forwarder);
            },
            configureServices: services =>
            {
                services.AddSingleton<IPluginHostLocator>(new JasonDllLocator());
                services.AddSingleton(TestPlugins.SearchPath);
                services.AddSingleton(_ => ReleasedPlugins.Of());
            });
        api.ScrubDurations = true;

        // The forwarder writes a file: a folder and the file are its own, and no host is granted.
        var listed = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "shared-chain", new { }, Ct);
        Assert.Equal([Id, Forwarder], listed.Plugins.Select(each => each.Id));
        Assert.All(listed.Plugins, each => Assert.Equal(PluginStatus.Valid, each.Status));
        Assert.Empty(listed.Plugins[1].Capabilities.Http!.Granted);
        Assert.Single(listed.Plugins[1].Capabilities.Files!.Granted);
        await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "shared-chain", new { }, Ct);
        var kind = Assert.Single((await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "shared-chain", new { }, Ct)).Items);
        Assert.Equal([Id, Forwarder], kind.Chain);
        Assert.Empty((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "shared-chain", new { kind = Suppression, limit = 1 }, Ct)).Items);

        // An address beside the file, and then its host.
        await api.RecordAsync<PluginRegistryDto>(Operations.PluginSetConfig, "shared-chain-url", new { plugin_id = Forwarder, key = "url", value = $"{receiver.Server}/jason", actor = Ada }, Ct);
        await api.RecordAsync<PluginRegistryDto>(Operations.PluginGrant, "shared-chain-host", new { plugin_id = Forwarder, capability = "http", entry = receiver.HostKey, actor = Ada }, Ct);
        await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "shared-chain-granted", new { }, Ct);

        // HubSpot's handler succeeds, the receiver is away for now: the run waits to be tried again, for the forwarder.
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = Email, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        var waiting = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "shared-chain-retrying", new { }, Ct);
        Assert.NotNull(Assert.Single(waiting.Items).InFlight!.RetryAt);
        await RecordRunsAsync("shared-chain-retrying", SubscriptionRunStatus.Running);

        // Tried again, the receiver refuses the line: the run ends failed, in the forwarder.
        receiver.Status = 400;
        clock.Advance(TimeSpan.FromSeconds(30));
        // The runner's own loop wakes when the backoff ends and may take the turn first, so the run is waited for.
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        for (var tries = 0; tries < 400 && await InFlightAsync(); tries++)
        {
            await Task.Delay(25, Ct);
        }

        await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "shared-chain-failed", new { }, Ct);
        var failed = await RecordRunsAsync("shared-chain-failed", SubscriptionRunStatus.Failed);
        Assert.Equal(new SubscriptionFailureDto(Forwarder, "permanent", "forwarder_refused"), failed.Failure);
        Assert.Equal("written", failed.Envelope![Id]!["outcome"]!.GetValue<string>());
        Assert.Equal([(Id, "succeeded"), (Forwarder, "transient"), (Forwarder, "permanent")], failed.Handlers.Select(each => (each!["plugin_id"]!.GetValue<string>(), each["outcome"]!.GetValue<string>())));

        // The receiver takes posts again, and the kind's lines are sent again: the cursor stands where it stood once they are.
        receiver.Status = 200;
        clock.Advance(TimeSpan.FromSeconds(30));
        var again = await api.RecordAsync<SubscriptionKindDto>(Operations.SubscriptionRewind, "shared-chain", new { kind = Suppression, since = "2026-10-01T00:00:00Z", actor = Ada }, Ct);
        Assert.Equal(1, again.Lag);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        var settled = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "shared-chain-sent", new { }, Ct);
        Assert.Equal(0, Assert.Single(settled.Items).Lag);
        await RecordRunsAsync("shared-chain-sent", SubscriptionRunStatus.Succeeded);

        // Another line fails in the forwarder for now, and the person removes the forwarder while its run waits to be tried
        // again: the kind's chain holds HubSpot alone, and the run still says whose handler failed.
        receiver.Status = 503;
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = Other, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Directory.Delete(api.Paths.PluginPackageDirectory(Forwarder), recursive: true);
        Assert.True((await api.PostOkAsync<PluginRegistryDto>(Operations.PluginReload, new { actor = Ada }, Ct)).LastReload!.Activated);
        Assert.Equal([Id], (await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "shared-chain-removed", new { }, Ct)).Plugins.Select(each => each.Id));
        var left = Assert.Single((await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "shared-chain-removed", new { }, Ct)).Items);
        Assert.Equal([Id], left.Chain);
        Assert.NotNull(left.InFlight!.RetryAt);
        // The waiting run decides nothing, so the page reads the one before it too.
        var paused = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "shared-chain-removed-latest", new { kind = Suppression, limit = 1 }, Ct);
        Assert.Equal(Forwarder, Assert.Single(paused.Items).Handlers[^1]!["plugin_id"]!.GetValue<string>());
        await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "shared-chain-removed-earlier", new { kind = Suppression, limit = 1, cursor = paused.NextCursor }, Ct);

        async Task<bool> InFlightAsync() =>
            Assert.Single((await api.PostOkAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, new { }, Ct)).Items).InFlight is not null;

        // The kind's newest run, as the list and a plugin's page read it, and its runs whole, as History does.
        async Task<SubscriptionRunDto> RecordRunsAsync(string @case, SubscriptionRunStatus status)
        {
            var newest = Assert.Single((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, $"{@case}-latest", new { kind = Suppression, limit = 1 }, Ct)).Items);
            Assert.Equal(status, newest.Status);
            await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, @case, new { kind = Suppression }, Ct);
            return newest;
        }
    }

    private const string Forwarder = "journal-forwarder";

    /// <summary>A package the release ships, as it ships.</summary>
    private static void PlaceShipped(JasonPaths paths, string id)
    {
        var root = paths.PluginPackageDirectory(id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", id)))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }
    }

    /// <summary>The shipped Teams package, its one scheme line rewritten to the stand-in flow's <c>http://</c>.</summary>
    private static void PlaceTeams(JasonPaths paths)
    {
        var root = paths.PluginPackageDirectory(Teams);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Teams)))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        var main = Path.Combine(root, "main.js");
        var text = File.ReadAllText(main);
        var edited = text.Replace("const SCHEME = \"https://\";", "const SCHEME = \"http://\";", StringComparison.Ordinal);
        Assert.NotEqual(text, edited);
        File.WriteAllText(main, edited);
    }
}
