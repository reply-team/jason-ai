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
        foreach (var (kind, @case) in Kinds)
        {
            Assert.Empty((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, @case, new { kind }, Ct)).Items);
        }

        // A person put on the do-not-contact list: the chain writes a note on the contact HubSpot holds for the address.
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = Email, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Assert.Single(hubspot.Notes);
        var written = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-written", new { }, Ct);
        Assert.All(written.Items, each => Assert.Equal(0, each.Lag));
        var run = Assert.Single((await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-written", new { kind = Suppression }, Ct)).Items);
        Assert.Equal(SubscriptionRunStatus.Succeeded, run.Status);
        Assert.Equal("written", run.Envelope!["hubspot"]!["outcome"]!.GetValue<string>());

        // A phone number put on the list: HubSpot is written for an email address alone, so the run succeeds and writes nothing.
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "phone", value = Phone, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Assert.Single(hubspot.Notes);
        await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-skipped", new { }, Ct);
        var skipped = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-skipped", new { kind = Suppression }, Ct);
        Assert.Equal([SubscriptionRunStatus.Succeeded, SubscriptionRunStatus.Succeeded], skipped.Items.Select(each => each.Status));
        Assert.Equal("skipped", skipped.Items[0].Envelope!["hubspot"]!["outcome"]!.GetValue<string>());

        // HubSpot refuses the token: the next line's chain ends at the plugin, permanent, and the kind moves on.
        hubspot.Override = _ => FakeHubSpot.Error(401, "INVALID_AUTHENTICATION", "Authentication credentials not found.");
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = Other, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Assert.Single(hubspot.Notes);
        var failed = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-failed", new { }, Ct);
        Assert.All(failed.Items, each => Assert.Equal(0, each.Lag));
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
