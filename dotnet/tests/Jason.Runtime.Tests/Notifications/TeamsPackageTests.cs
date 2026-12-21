using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Notifications;
using Jason.Contracts.Plugins;
using Jason.Runtime.Notifications;
using Jason.Runtime.Notifications.Plugins;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Documentation;
using Jason.Runtime.Tests.Plugins;
using Jason.Runtime.Tests.Plugins.Invocation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Tests.Notifications;

/// <summary>
/// The Microsoft Teams plugin, through the real plugin host, against a stand-in for a Teams Workflows flow's webhook on
/// the loopback interface. The flow's host is the person's tenant's, so the manifest says <c>any_granted_host</c> and the
/// stand-in's host is granted, as the README tells a person to grant theirs; the one line of <c>main.js</c> that names the
/// scheme is rewritten to <c>http://</c>, since the stand-in speaks no TLS, which makes the copy a package of a different
/// identity; the digest test and the scheme's own refusal read the shipped files. Every exchange is shaped from
/// Microsoft's published pages, each named below; no exchange was recorded from the real service. The workflow id and the
/// signature are made up.
/// </summary>
public sealed class TeamsPackageTests
{
    private const string Id = "teams";
    private const string UrlVariable = "TEAMS_WEBHOOK_URL";

    // The pages every exchange below is shaped from.
    private const string AddIncomingWebhook = "https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/add-incoming-webhook";
    private const string ConnectorsUsing = "https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/connectors-using";
    private const string RequestTrigger = "https://learn.microsoft.com/en-us/azure/logic-apps/logic-apps-http-endpoint";

    /// <summary>
    /// The path of a Request trigger's URL, <c>/workflows/{workflow-id}/triggers/{trigger-name}/paths/invoke</c>
    /// (<see cref="RequestTrigger"/>, "Generate the endpoint URL"). The workflow id is an identifier and stands in the logged
    /// path; the signature in the query is the credential.
    /// </summary>
    private const string WorkflowPath = "/workflows/0b1c2d3e4f5a6b7c8d9e0f1a2b3c4d5e/triggers/manual/paths/invoke";

    // Made up, and long enough to be found if it leaked anywhere.
    private const string Sig = "MadeUpSig_0123456789abcdefghijklmnopqrstuvwxyzAB";
    private const string OtherSig = "MadeUpOtherSig_9876543210ZYXWVUTSRQPONMLKJIHGFE";
    private const string EnvSig = "MadeUpEnvSig_5647382910qwertyuiopasdfghjklzxcv";

    /// <summary>The query a Request trigger's URL carries, in the order the page shows it (<see cref="RequestTrigger"/>).</summary>
    private static string Query(string sig) => $"api-version=2016-10-01&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig={sig}";

    private static readonly NotificationMessage Message = NotificationComposer.Compose(3, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Shipped => Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id);

    private static string UrlOf(LoopbackNtfy flow, string sig = Sig) => $"http://{flow.HostKey}{WorkflowPath}?{Query(sig)}";

    /// <summary>
    /// The package copied into a data directory, granted the host given and the URL variable, and given the configuration
    /// given under <c>Plugins:Config:teams</c>. Unless <paramref name="shipped"/> says otherwise, the scheme line is rewritten
    /// to the stand-in's <c>http://</c>.
    /// </summary>
    private static void Install(JasonPaths paths, string? host, IReadOnlyDictionary<string, string>? config, bool shipped)
    {
        var root = paths.PluginPackageDirectory(Id);
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(Shipped))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        if (!shipped)
        {
            var main = Path.Combine(root, "main.js");
            var text = File.ReadAllText(main);
            var edited = text.Replace(SchemeLine, "const SCHEME = \"http://\";", StringComparison.Ordinal);
            Assert.NotEqual(text, edited);
            File.WriteAllText(main, edited);
        }

        if (host is not null)
        {
            TestPlugins.Grant(paths, Id, http: [host], env: [UrlVariable]);
        }

        if (config is not null)
        {
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            var values = new JsonObject();
            foreach (var (key, value) in config)
            {
                values[key] = value;
            }

            settings["Plugins"]!["Config"] = new JsonObject { [Id] = values };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
        }
    }

    private static PluginNotificationChannel Channel(RuntimeApiFixture api, JsonObject? binding) =>
        new(Id, new NotificationPluginEntry { Binding = binding }, api.Resolve<PluginRegistry>(), api.Resolve<IServiceScopeFactory>());

    /// <summary>Everything the invocations wrote in their own directories and every log file the runtime wrote.</summary>
    private static string Written(RuntimeApiFixture api)
    {
        var paths = api.Resolve<JasonPaths>();
        return string.Concat(new[] { paths.PluginWorkDirectory, paths.LogsDirectory }
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            .Select(Jason.Runtime.Tests.Integration.FakeHostRuntime.ReadShared));
    }

    /// <summary>One delivery, the URL variable set (or not) for the length of the call.</summary>
    private static async Task<ChannelOutcome> DeliverAsync(
        LoopbackNtfy flow,
        IReadOnlyDictionary<string, string>? config,
        JsonObject? binding = null,
        string? env = null,
        bool shipped = false,
        string? grant = null,
        Action<RuntimeApiFixture>? inspect = null)
    {
        Environment.SetEnvironmentVariable(UrlVariable, env);
        try
        {
            await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, grant ?? flow.HostKey, config, shipped));
            var outcome = await Channel(api, binding).DeliverAsync(Message, "ntf_01K0test", Ct);
            inspect?.Invoke(api);
            return outcome;
        }
        finally
        {
            Environment.SetEnvironmentVariable(UrlVariable, null);
        }
    }

    private static Dictionary<string, string> Url(string url) => new() { ["url"] = url };

    /// <summary>
    /// A flow with no Response action "responds immediately with 202 Accepted" (<see cref="RequestTrigger"/>, "Test your
    /// workflow"); the body it is sent is the Adaptive Card envelope Teams' Workflows webhooks document
    /// (<see cref="ConnectorsUsing"/>, "Send Adaptive Cards using an Incoming Webhook"; <see cref="AddIncomingWebhook"/>,
    /// "Supported payload formats").
    /// </summary>
    [Fact]
    public async Task It_posts_the_pointer_as_an_adaptive_card_to_the_whole_url_and_a_202_is_delivered()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };

        var outcome = await DeliverAsync(flow, Url(UrlOf(flow)));

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        Assert.Null(outcome.Receipt);
        var request = Assert.Single(flow.Requests);
        Assert.Equal(("POST", WorkflowPath), (request.Method, request.Path));
        // The query reaches the flow as it was copied: the escaped slashes of sp are not unescaped on the way.
        Assert.Equal($"{WorkflowPath}?{Query(Sig)}", request.Target);
        Assert.Equal("application/json", request.Headers["Content-Type"]);
        Assert.False(request.Headers.ContainsKey("Authorization"));
        var card = new JsonObject
        {
            ["type"] = "message",
            ["attachments"] = new JsonArray(new JsonObject
            {
                ["contentType"] = "application/vnd.microsoft.card.adaptive",
                ["contentUrl"] = null,
                ["content"] = new JsonObject
                {
                    ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
                    ["type"] = "AdaptiveCard",
                    ["version"] = "1.2",
                    ["body"] = new JsonArray(new JsonObject { ["type"] = "TextBlock", ["text"] = Message.Text, ["wrap"] = true }),
                },
            }),
        };
        Assert.Equal(card.ToJsonString(), JsonNode.Parse(request.Body)!.ToJsonString());
    }

    /// <summary>
    /// The shape of the URL a Workflows flow gives today, since Microsoft moved these triggers from <c>logic.azure.com</c>
    /// to <c>environment.api.powerplatform.com</c> (Power Platform message center MC1168342, the old endpoints ending on
    /// 2025-11-30): a long environment host with the default port written out, a path under
    /// <c>/powerautomate/automations/direct/workflows/</c>, and an <c>sp</c> parameter whose slashes are escaped. The
    /// environment id, the workflow id and the signature are made up. The shipped package, its scheme line as published,
    /// takes that URL as the whole URL a flow gives: it goes on to the plugin host, which refuses it only for its host,
    /// named without the <c>:443</c>, the way the README tells a person to grant it. The same path and query sent to the
    /// stand-in arrive as they were copied, the escaped slashes included, and the flow's 202 is delivered.
    /// </summary>
    [Fact]
    public async Task The_url_a_flow_gives_today_is_taken_whole_and_its_host_is_granted_without_the_port()
    {
        const string environment = "default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com";
        const string path = "/powerautomate/automations/direct/workflows/9f8e7d6c5b4a39281706f5e4d3c2b1a0/triggers/manual/paths/invoke";
        var query = $"api-version=1&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig={Sig}";
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };

        var shipped = await DeliverAsync(flow, Url($"https://{environment}:443{path}?{query}"), shipped: true);

        Assert.Equal((ChannelResult.Failed, "http_host_not_allowed", (FailureClass?)FailureClass.Permanent), (shipped.Result, shipped.Code, shipped.Class));
        Assert.Contains($"'{environment}'", shipped.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(":443", shipped.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Sig, shipped.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(path, shipped.ToString(), StringComparison.Ordinal);
        Assert.Empty(flow.Requests);

        var outcome = await DeliverAsync(flow, Url($"http://{flow.HostKey}{path}?{query}"));

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        var request = Assert.Single(flow.Requests);
        Assert.Equal(("POST", $"{path}?{query}"), (request.Method, request.Target));
    }

    /// <summary>The parameters are not the plugin's to order: a URL with sig first is sent as it was given.</summary>
    [Fact]
    public async Task A_url_with_its_parameters_in_another_order_is_sent_as_given()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        var query = $"sig={Sig}&sv=1.0&api-version=2016-10-01&sp=%2Ftriggers%2Fmanual%2Frun";

        var outcome = await DeliverAsync(flow, Url($"http://{flow.HostKey}{WorkflowPath}?{query}"));

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        Assert.Equal($"{WorkflowPath}?{query}", Assert.Single(flow.Requests).Target);
    }

    [Theory]
    [InlineData(true, false, EnvSig)]
    [InlineData(false, true, Sig)]
    [InlineData(true, true, Sig)]
    public async Task The_url_comes_from_the_settings_first_and_the_granted_variable_after(bool env, bool configured, string sent)
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };

        var outcome = await DeliverAsync(flow, configured ? Url(UrlOf(flow)) : null, env: env ? UrlOf(flow, EnvSig) : null);

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        Assert.EndsWith($"sig={sent}", Assert.Single(flow.Requests).Target, StringComparison.Ordinal);
    }

    /// <summary>A second Teams channel is a second named value; the binding names which, and holds no part of a URL.</summary>
    [Fact]
    public async Task A_binding_s_destination_names_the_configured_value_it_posts_to()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        var config = new Dictionary<string, string> { ["url"] = UrlOf(flow), ["sales"] = UrlOf(flow, OtherSig) };

        var outcome = await DeliverAsync(flow, config, new JsonObject { ["destination"] = "sales" }, env: UrlOf(flow, EnvSig));

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        Assert.EndsWith($"sig={OtherSig}", Assert.Single(flow.Requests).Target, StringComparison.Ordinal);
    }

    /// <summary>The variable stands in for the default destination only: a named one the settings do not hold is no URL.</summary>
    [Fact]
    public async Task A_named_destination_the_settings_do_not_hold_fails_unauthorized_before_any_request()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };

        var outcome = await DeliverAsync(flow, Url(UrlOf(flow)), new JsonObject { ["destination"] = "sales" }, env: UrlOf(flow, EnvSig));

        Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
        Assert.Contains("the url setting of the destination this channel is named with", outcome.Detail, StringComparison.Ordinal);
        Assert.Empty(flow.Requests);
    }

    /// <summary>
    /// A failure's message names no value of the binding and no key built from one, and a destination's key is its name: the
    /// line that records the failure reaches every subscriber of its kind and a bundle made with <c>--include-journal</c>.
    /// A destination whose URL is not set, or holds what is not one, is "the destination this channel is named with", its
    /// setting is named by the key the manifest declares, and <c>jason plugin list</c> is where its key is read.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("not a url")]
    public async Task A_destination_s_name_never_reaches_the_failure_text(string? value)
    {
        const string Sentinel = "zq-sentinel-destination";
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        var config = Url(UrlOf(flow));
        if (value is not null)
        {
            config[Sentinel] = value;
        }

        var outcome = await DeliverAsync(flow, config, new JsonObject { ["destination"] = Sentinel }, env: UrlOf(flow, EnvSig));

        Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
        Assert.DoesNotContain("sentinel", outcome.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("the url setting of the destination this channel is named with", outcome.Detail, StringComparison.Ordinal);
        if (value is null)
        {
            Assert.Contains("is missing", outcome.Detail, StringComparison.Ordinal);
            Assert.Contains("jason plugin list", outcome.Detail, StringComparison.Ordinal);
        }

        Assert.Empty(flow.Requests);
    }

    [Fact]
    public async Task No_url_from_either_source_fails_unauthorized_before_any_request()
    {
        using var flow = new LoopbackNtfy();

        var outcome = await DeliverAsync(flow, config: null);

        Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
        Assert.Empty(flow.Requests);
    }

    /// <summary>
    /// What is not the whole URL a flow gives is refused before any request, and the refusal repeats no part of it. Each
    /// value carries the made-up signature (where it carries one), so a refusal that quoted it would be seen.
    /// </summary>
    public static TheoryData<string, string> NotAWebhookUrl()
    {
        var path = WorkflowPath;
        return new TheoryData<string, string>
        {
            { "no sig parameter", $"http://{{host}}{path}?api-version=2016-10-01&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0" },
            { "an empty sig", $"http://{{host}}{path}?api-version=2016-10-01&sv=1.0&sig=" },
            { "a sig only inside another parameter's name", $"http://{{host}}{path}?xsig={Sig}&sv=1.0" },
            { "no query", $"http://{{host}}{path}" },
            { "the query alone", Query(Sig) },
            { "the URL cut before the query", $"http://{{host}}{path}?" },
            { "a fragment", $"http://{{host}}{path}?{Query(Sig)}#top" },
            { "a space", $"http://{{host}}{path}?{Query(Sig)} " },
            { "a user before the host", $"http://someone@{{host}}{path}?{Query(Sig)}" },
            { "no path", $"http://{{host}}?{Query(Sig)}" },
            { "another scheme", $"ftp://{{host}}{path}?{Query(Sig)}" },
        };
    }

    [Theory]
    [MemberData(nameof(NotAWebhookUrl))]
    public async Task A_value_that_is_not_a_webhook_url_is_refused_before_any_request_and_never_repeated(string what, string value)
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        var url = value.Replace("{host}", flow.HostKey, StringComparison.Ordinal);
        string written = string.Empty;

        var outcome = await DeliverAsync(flow, Url(url), inspect: api => written = Written(api));

        Assert.True(
            (ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent) == (outcome.Result, outcome.Code, outcome.Class),
            $"{what}: {outcome}");
        Assert.Empty(flow.Requests);
        Assert.DoesNotContain("holds holds", outcome.ToString(), StringComparison.Ordinal);
        if (what is "a fragment" or "a space")
        {
            Assert.Contains("holds has a space or a #", outcome.ToString(), StringComparison.Ordinal);
        }
        Assert.DoesNotContain(Sig, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(WorkflowPath, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(flow.HostKey, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Sig, written, StringComparison.Ordinal);
    }

    /// <summary>
    /// The shipped package, scheme line as published: a URL that is not https is refused by the plugin before the plugin
    /// host is asked, so not even a loopback one goes out.
    /// </summary>
    [Fact]
    public async Task The_shipped_package_refuses_a_url_that_is_not_https_before_any_request()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };

        var outcome = await DeliverAsync(flow, Url(UrlOf(flow)), shipped: true);

        Assert.Equal((ChannelResult.Failed, "notification_unauthorized", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
        Assert.Contains("https", outcome.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(Sig, outcome.ToString(), StringComparison.Ordinal);
        Assert.Empty(flow.Requests);
    }

    /// <summary>
    /// A URL whose host is not the granted one is refused by the plugin host before any request; its refusal names the host
    /// (an address, not the credential) and nothing of the path or the query.
    /// </summary>
    [Fact]
    public async Task A_url_whose_host_is_not_granted_is_refused_before_any_request()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        using var other = new LoopbackNtfy { Status = 202, Body = string.Empty };

        var outcome = await DeliverAsync(flow, Url(UrlOf(other)), grant: flow.HostKey);

        Assert.Equal((ChannelResult.Failed, "http_host_not_allowed", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
        Assert.Empty(flow.Requests);
        Assert.Empty(other.Requests);
        Assert.DoesNotContain(Sig, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(WorkflowPath, outcome.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Right after the install no host is granted at all, and the plugin host refuses the call before any request, under a
    /// code of its own beside <c>http_host_not_allowed</c>.
    /// </summary>
    [Fact]
    public async Task With_no_host_granted_the_call_is_refused_as_not_granted_before_any_request()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null, Url(UrlOf(flow)), shipped: false));

        var outcome = await Channel(api, binding: null).DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal((ChannelResult.Failed, "capability_not_granted", (FailureClass?)FailureClass.Permanent), (outcome.Result, outcome.Code, outcome.Class));
        Assert.Empty(flow.Requests);
        Assert.DoesNotContain(Sig, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(WorkflowPath, outcome.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The binding names a destination and holds no part of a URL: a URL, a sig or a second field there is refused.</summary>
    [Theory]
    [InlineData("destination", "https://default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com:443" + WorkflowPath + "?sig=" + Sig)]
    [InlineData("destination", "sig=" + Sig)]
    [InlineData("destination", "Sales")]
    [InlineData("destination", "")]
    [InlineData("destination", "4q")]
    [InlineData("destination", "-ops")]
    [InlineData("url", "https://default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com:443" + WorkflowPath + "?sig=" + Sig)]
    [InlineData("webhook", WorkflowPath)]
    public async Task A_binding_that_holds_anything_but_a_destination_s_name_is_refused_unrepeated(string field, string value)
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };

        string written = string.Empty;

        var outcome = await DeliverAsync(flow, Url(UrlOf(flow)), new JsonObject { [field] = value }, inspect: api => written = Written(api));

        Assert.Equal((ChannelResult.NotAttempted, NotAttemptedReasons.BindingInvalid), (outcome.Result, outcome.Reason));
        Assert.Empty(flow.Requests);
        // The schema's refusal names the field and the rule it broke, never the value: not in the outcome, which is what the
        // journal line carries, and not in any file the runtime wrote.
        Assert.StartsWith("/" + field, outcome.Detail, StringComparison.Ordinal);
        foreach (var part in new[] { Sig, WorkflowPath, "sig=" })
        {
            Assert.DoesNotContain(part, outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(part, written, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The binding and the URL as a person writes them, in the settings file, read by the runtime's own binder and handed
    /// to the channel the settings name, rather than an object a test makes. A settings value of digits alone is read back
    /// as a number, so a name that is digits alone could never pass a schema of text: a destination begins with a letter.
    /// (Nor could such a name be a key of <c>Plugins:Config:teams</c>: the settings read a key of digits as a list's index,
    /// and the runtime does not start, so the digits' URL here stands under <c>url</c>.)
    /// </summary>
    [Theory]
    [InlineData("sales", "sales", true)]
    [InlineData("2026", "url", false)]
    public async Task The_binding_and_the_url_are_read_from_the_settings_file_as_a_person_writes_them(string destination, string key, bool delivered)
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        var config = new Dictionary<string, string> { [key] = UrlOf(flow) };

        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, flow.HostKey, config, shipped: false);
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Notifications"] = new JsonObject
            {
                ["Plugins"] = new JsonObject { [Id] = new JsonObject { ["Binding"] = new JsonObject { ["destination"] = destination } } },
            };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
        });
        var options = api.Resolve<IOptionsMonitor<NotificationsOptions>>().CurrentValue;
        var channel = Assert.Single(api.Resolve<INotificationChannels>().Resolve(options), candidate => candidate.Name == Id);

        var outcome = await channel.DeliverAsync(Message, "ntf_01K0test", Ct);

        if (delivered)
        {
            Assert.Equal(ChannelResult.Delivered, outcome.Result);
            Assert.EndsWith($"sig={Sig}", Assert.Single(flow.Requests).Target, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal((ChannelResult.NotAttempted, NotAttemptedReasons.BindingInvalid), (outcome.Result, outcome.Reason));
            Assert.Empty(flow.Requests);
        }
    }

    /// <summary>
    /// The README's binding-less entry, <c>{ "Enabled": true }</c>, which <c>docs/notifications.md</c> names as the way
    /// because the settings file drops an empty object, written to a real settings file and read by the runtime's own binder:
    /// the channel it names delivers to the stand-in, under the one <c>url</c>.
    /// </summary>
    [Fact]
    public async Task A_plugin_enabled_alone_in_a_settings_file_as_its_readme_says_delivers()
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };
        var config = new Dictionary<string, string> { ["url"] = UrlOf(flow) };

        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            Install(paths, flow.HostKey, config, shipped: false);
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            settings["Notifications"] = new JsonObject
            {
                ["Plugins"] = new JsonObject { [Id] = new JsonObject { ["Enabled"] = true } },
            };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
        });
        var options = api.Resolve<IOptionsMonitor<NotificationsOptions>>().CurrentValue;
        var channel = Assert.Single(api.Resolve<INotificationChannels>().Resolve(options), candidate => candidate.Name == Id);

        var outcome = await channel.DeliverAsync(Message, "ntf_01K0test", Ct);

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
        Assert.EndsWith($"sig={Sig}", Assert.Single(flow.Requests).Target, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ops")]
    [InlineData("sales-emea")]
    [InlineData("team_2")]
    [InlineData("q4")]
    public async Task A_destination_s_name_is_a_lower_case_letter_then_letters_digits_dashes_and_underscores(string name)
    {
        using var flow = new LoopbackNtfy { Status = 202, Body = string.Empty };

        var outcome = await DeliverAsync(flow, new Dictionary<string, string> { [name] = UrlOf(flow) }, new JsonObject { ["destination"] = name });

        Assert.Equal(ChannelResult.Delivered, outcome.Result);
    }

    /// <summary>
    /// The HTTP status decides; no page documents a body the plugin could read. A 202 is the one answer Microsoft documents:
    /// "If your workflow doesn't include a Response action, the endpoint responds immediately with the 202 Accepted status",
    /// which is the template the README tells a person to keep (<see cref="RequestTrigger"/>, the Logic Apps Request trigger
    /// page, the only page that gives a status for it: the Teams and Power Automate pages for "When a Teams webhook request is
    /// received" give none, so that a real flow's success status is unconfirmed). Any other 2xx from the flow's host is taken
    /// as accepted too: it is the host the URL names and nothing else answers for it, and a flow that took the pointer is not
    /// asked to post it a second time, which retrying a 2xx would do (<c>notification.send.md</c>, "a pointer that may have
    /// arrived is not sent twice"); a flow that is
    /// throttled answers 429 and Microsoft advises retrying with backoff (<see cref="ConnectorsUsing"/>, "Rate limiting for
    /// connectors"); a Response action's timeout is 408, and an endpoint answers 5xx when it cannot run the flow
    /// (<see cref="RequestTrigger"/>). Which status a wrong or regenerated signature or a deleted flow gets is not published,
    /// so 401, 403 and 404 share one code.
    /// </summary>
    [Theory]
    [InlineData(202, ChannelResult.Delivered, null, null)]
    [InlineData(200, ChannelResult.Delivered, null, null)]
    [InlineData(201, ChannelResult.Delivered, null, null)]
    [InlineData(204, ChannelResult.Delivered, null, null)]
    [InlineData(408, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient)]
    [InlineData(429, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient)]
    [InlineData(500, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient)]
    [InlineData(502, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient)]
    [InlineData(503, ChannelResult.Failed, "notification_unreachable", FailureClass.Transient)]
    [InlineData(401, ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent)]
    [InlineData(403, ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent)]
    [InlineData(404, ChannelResult.Failed, "notification_unauthorized", FailureClass.Permanent)]
    [InlineData(400, ChannelResult.Failed, "notification_refused", FailureClass.Permanent)]
    [InlineData(413, ChannelResult.Failed, "notification_refused", FailureClass.Permanent)]
    [InlineData(302, ChannelResult.Failed, "notification_refused", FailureClass.Permanent)]
    public async Task Its_answers_map_to_the_contract(int status, ChannelResult result, string? code, FailureClass? @class)
    {
        using var flow = new LoopbackNtfy
        {
            Status = status,
            Body = status is >= 200 and < 300 ? string.Empty : """{"error":{"code":"MadeUpCode","message":"made up, and never repeated"}}""",
        };

        var outcome = await DeliverAsync(flow, Url(UrlOf(flow)));

        Assert.Equal((result, code, @class), (outcome.Result, outcome.Code, outcome.Class));
        Assert.Single(flow.Requests);
        Assert.DoesNotContain("made up", outcome.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A 429's Retry-After, where it is a number of seconds, is said in the detail; the runtime retries on its own.</summary>
    [Fact]
    public async Task A_429_says_the_seconds_its_retry_after_gives()
    {
        using var flow = new LoopbackNtfy { Status = 429, Body = string.Empty };
        flow.ResponseHeaders["Retry-After"] = "17";

        var outcome = await DeliverAsync(flow, Url(UrlOf(flow)));

        Assert.Equal(("notification_unreachable", (FailureClass?)FailureClass.Transient), (outcome.Code, outcome.Class));
        Assert.Contains("retry after 17 s", outcome.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_flow_that_does_not_answer_is_unreachable()
    {
        using var flow = new LoopbackNtfy();
        var host = $"127.0.0.1:{LoopbackNtfy.FreePort()}";
        string written = string.Empty;

        var outcome = await DeliverAsync(flow, Url($"http://{host}{WorkflowPath}?{Query(Sig)}"), grant: host, inspect: api => written = Written(api));

        Assert.Equal((ChannelResult.Failed, "notification_unreachable", (FailureClass?)FailureClass.Transient), (outcome.Result, outcome.Code, outcome.Class));
        Assert.DoesNotContain(Sig, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(host, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Sig, written, StringComparison.Ordinal);
    }

    /// <summary>
    /// The URL is the credential whole and its signature the part that can post: neither, nor the query, is in any line the
    /// host or the runtime wrote or in any outcome, delivered or failed. The host's line about the call names the path,
    /// workflow id included, which is an identifier.
    /// </summary>
    [Theory]
    [InlineData(202)]
    [InlineData(401)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task No_part_of_the_signature_is_in_any_line_written_or_any_outcome(int status)
    {
        using var flow = new LoopbackNtfy { Status = status, Body = string.Empty };
        var url = UrlOf(flow);
        string written = string.Empty;
        string settings = string.Empty;

        var outcome = await DeliverAsync(flow, Url(url), inspect: api =>
        {
            written = Written(api);
            settings = File.ReadAllText(api.Resolve<JasonPaths>().UserSettingsFile);
        });

        Assert.Single(flow.Requests);
        // The host's whole stderr of the run is among what was read: its line about the call is there.
        Assert.Contains("\"source\":\"host\"", written, StringComparison.Ordinal);
        // The settings hold it, where the person put it, so its absence below is the host's and the runtime's doing.
        Assert.Contains(Sig, settings, StringComparison.Ordinal);
        Assert.Contains($"\"path\":\"{WorkflowPath}\"", written, StringComparison.Ordinal);
        foreach (var part in new[] { Sig, Query(Sig), "sig=", url, Message.Text })
        {
            Assert.DoesNotContain(part, written, StringComparison.Ordinal);
            Assert.DoesNotContain(part, outcome.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_shipped_package_loads_as_a_notification_plugin_declaring_delivery_1()
    {
        await using var api = await PluginInvokerTests.StartAsync(paths => Install(paths, host: null, config: null, shipped: true));

        var plugin = api.Resolve<PluginRegistry>().Snapshot.Find(Id);

        Assert.NotNull(plugin);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(PluginKind.Notification, plugin.Manifest.Kind);
        Assert.Equal("1.1.1", plugin.Manifest.Version);
        Assert.Contains(DeliveryContract.CurrentVersion, plugin.Manifest.Contracts.Operations);
        Assert.True(plugin.Manifest.Capabilities.Http!.AnyGrantedHost);
        Assert.Equal(["default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com"], plugin.Manifest.Capabilities.Http.Hosts);
        Assert.Equal([UrlVariable], plugin.Manifest.Capabilities.Env!.Variables);
    }

    private const string SchemeLine = "const SCHEME = \"https://\";";

    /// <summary>The scheme is one constant on a line of its own, which is what the test copy rewrites.</summary>
    [Fact]
    public void The_scheme_is_one_constant_on_its_own_line()
    {
        var source = File.ReadAllLines(Path.Combine(Shipped, "main.js"));

        Assert.Single(source, line => line.Contains("https://", StringComparison.Ordinal));
        Assert.Contains(SchemeLine, source);
    }

    private const string DigestList = "plugins/teams.digests";

    /// <summary>
    /// A package's version is its content: the digest of the shipped directory has one line on the list beside it for the
    /// version the manifest names, and that line is the last.
    /// </summary>
    [Fact]
    [Critical(Family.R1, "a package's version is its content")]
    public void The_package_is_the_digest_its_version_has_on_the_list()
    {
        var root = RepositoryTree.Root();
        var package = Path.Combine(root, "plugins", Id);
        var version = YamlToJson.Convert(File.ReadAllText(Path.Combine(package, "plugin.yaml")))!["version"]!.GetValue<string>();
        var line = $"{version} {PackageDigest.Compute(package).Digest}";

        var path = Path.Combine(root, DigestList);
        Assert.True(File.Exists(path), $"{DigestList} is missing. Create it with a header comment and this line:{Environment.NewLine}{line}");

        var listed = File.ReadAllLines(path).Where(entry => entry.Length > 0 && !entry.StartsWith('#')).ToList();
        foreach (var entry in listed)
        {
            Assert.True(IsListLine(entry), $"Not a line of {DigestList}: '{entry}'. A line is a bare X.Y.Z, a space and the package's sha256:digest.");
        }

        Assert.True(listed.Count > 0, $"{DigestList} has no line. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
        var versions = listed.Select(entry => entry.Split(' ')[0]).ToList();
        Assert.True(versions.Distinct(StringComparer.Ordinal).Count() == versions.Count, $"{DigestList} names a version twice; a version has one line and a line is never changed.");
        Assert.True(
            listed[^1] == line,
            $"The last line of {DigestList} is the shipped package's, version {version}. Append this line, after the last edit to the package:{Environment.NewLine}{line}");
    }

    private static bool IsListLine(string entry) =>
        Regex.IsMatch(entry, "^((0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)) (sha256:[0-9a-f]{64})$", RegexOptions.CultureInvariant);
}
