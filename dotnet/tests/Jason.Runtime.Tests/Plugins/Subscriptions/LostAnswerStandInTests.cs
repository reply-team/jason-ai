using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Tests.Plugins.Invocation;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// The stand-ins' lost answer is what a real one is to the plugin: no answer, status 0, on every system. The package tests
/// that lose an answer (HubSpot's, Pipedrive's and Notion's) pin the code a plugin makes of status 0. They hold only if the stand-in
/// really gives status 0, so this pins the stand-in itself, through the plugin host a plugin calls. It does not run
/// those packages: it runs a probe whose only act is one <c>host.http</c>, and it hands back what the host said.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class LostAnswerStandInTests
{
    private const string Probe = "lost-answer-probe";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("hubspot")]
    [InlineData("pipedrive")]
    [InlineData("notion")]
    public async Task A_lost_answer_reaches_the_plugin_host_as_status_0(string standIn)
    {
        using var hubspot = new FakeHubSpot { Override = _ => FakeHubSpot.Reply.Lost };
        using var pipedrive = new FakePipedrive { Override = _ => FakePipedrive.Reply.Lost };
        using var notion = new FakeNotion { Override = _ => FakeNotion.Reply.Lost };
        var (host, taken) = standIn switch
        {
            "hubspot" => (hubspot.HostKey, (Func<int>)(() => hubspot.Requests.Count)),
            "pipedrive" => (pipedrive.HostKey, () => pipedrive.Requests.Count),
            _ => (notion.HostKey, () => notion.Requests.Count),
        };
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            TestPlugins.Write(
                paths,
                Probe,
                TestPlugins.Manifest(Probe, extra: $"capabilities:\n  http:\n    hosts: [\"{host}\"]\n"),
                "export function invoke(operation, input) { return { result: host.http({ method: \"GET\", url: input.url }) }; }");
            TestPlugins.Grant(paths, Probe, http: [host]);
        });

        var result = await PluginInvokerTests.InvokeAsync(
            api,
            PluginInvokerTests.Request("echo.run", new JsonObject { ["url"] = $"http://{host}/lost" }, plugin: Probe),
            Ct);

        var seen = Assert.IsType<InvocationOutcome.Succeeded>(result.Outcome).Result!.AsObject();
        Assert.Equal(0, seen["status"]!.GetValue<int>());
        Assert.Equal(string.Empty, seen["body"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(seen["error"]?.GetValue<string>()), JsonSerializer.Serialize(seen));
        Assert.Equal(1, taken());
    }
}
