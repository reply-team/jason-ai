using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Plugins.Subscriptions;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Plugins.Subscriptions;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// What a subscriber's own page on the console's Plugins page reads while a person sets up a shipped subscriber, recorded
/// as one story (the "subscriber-" exchanges): the HubSpot package, its token already given, granted nothing yet, and
/// pointed at <see cref="FakeHubSpot"/> on the loopback interface. The page reads the plugins, the runtime's report and the
/// subscribed kinds (none); the person allows the stand-in's host, the read family and every kind the package asks for,
/// and the page reads the kinds again after each grant, and each kind's runs (none). A person is then put on the
/// do-not-contact list, the kind's chain writes a note on the contact the stand-in holds, and the kinds and that kind's
/// runs are read again; last the stand-in refuses the token, a second address put on the list ends its run failed, and
/// they are read once more, with the plugins as they stand. The runtime's dispatcher is off, so a chain runs only when the
/// test hands the kind its next line.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class SubscriberPageExchangesTests
{
    private const string Id = "hubspot";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Token = "pat-na1-jason-subscriber-page-0123456789";

    private const string Email = "ada.okafor@kavali.example";
    private const string Other = "tomas.berg@kavali.example";
    private const string Suppression = "suppression_added";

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
        await using var api = await RuntimeApiFixture.StartAsync(
            Ct,
            clock: new FixedClock(Nine),
            prepare: paths =>
            {
                var settings = new JsonObject
                {
                    ["Dispatcher"] = new JsonObject { ["Enabled"] = false },
                    ["Plugins"] = new JsonObject { ["Config"] = new JsonObject { [Id] = new JsonObject { ["token"] = Token } } },
                };
                File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
                HubSpotPackageTests.Place(paths, host);
            },
            configureServices: services =>
            {
                services.AddSingleton<IPluginHostLocator>(new JasonDllLocator());
                services.AddSingleton(TestPlugins.SearchPath);
                services.AddSingleton(_ => ReleasedPlugins.Of());
            });
        api.ScrubDurations = true;

        var before = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "subscriber-before", new { }, Ct);
        var listed = Assert.Single(before.Plugins);
        Assert.Equal((Id, PluginStatus.Valid), (listed.Id, listed.Status));
        Assert.Empty(listed.Capabilities.Http!.Granted);
        Assert.Empty(listed.Capabilities.Subscriptions!.Granted);
        await api.RecordAsync<SystemInfoResponse>(Operations.SystemInfo, "subscriber", new { }, Ct);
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

        // HubSpot refuses the token: the next line's chain ends at the plugin, permanent, and the kind moves on.
        hubspot.Override = _ => FakeHubSpot.Error(401, "INVALID_AUTHENTICATION", "Authentication credentials not found.");
        await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { channel = "email", value = Other, actor = Ada }, Ct);
        await api.Resolve<SubscriptionRunner>().RunNextAsync(Suppression, Ct);
        Assert.Single(hubspot.Notes);
        var failed = await api.RecordAsync<Page<SubscriptionKindDto>>(Operations.SubscriptionList, "subscriber-failed", new { }, Ct);
        Assert.All(failed.Items, each => Assert.Equal(0, each.Lag));
        var runs = await api.RecordAsync<Page<SubscriptionRunDto>>(Operations.SubscriptionRuns, "subscriber-failed", new { kind = Suppression }, Ct);
        Assert.Equal([SubscriptionRunStatus.Failed, SubscriptionRunStatus.Succeeded], runs.Items.Select(each => each.Status));
        Assert.Equal(new SubscriptionFailureDto(Id, "permanent", "hubspot_unauthorized"), runs.Items[0].Failure);

        var after = await api.RecordAsync<PluginRegistryDto>(Operations.PluginList, "subscriber-granted", new { }, Ct);
        Assert.Equal([host], Assert.Single(after.Plugins).Capabilities.Http!.Granted);
    }
}
