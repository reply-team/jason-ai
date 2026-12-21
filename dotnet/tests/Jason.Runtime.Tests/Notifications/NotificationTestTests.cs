using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Notifications;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Journal;
using Jason.Runtime.Notifications;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Dispatch;
using Jason.Runtime.Tests.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Notifications;

/// <summary>
/// <c>notification.test</c>: one test notification sent on one channel, now, as a person's own check of it. It is tried
/// once, inside the request and off the scan, whether the channel is turned on or not, with no quiet time, no floor and no
/// second try, and recorded in a <c>notification_tested</c> line of its own: no reader of <c>notification_sent</c> — the
/// notifier's watermark, the report's last outcomes, a subscriber — ever sees a test, so a test reaches nobody's count.
/// </summary>
public class NotificationTestTests
{
    private const string Ready = "pager";

    private const string Chat = "chat-room";

    private const string Other = "crm";

    private const string Original = "{\n    \"Dispatcher\": { \"Enabled\": false }\n}\n";

    private const string WithPlugins =
        "{\n" +
        "    \"Dispatcher\": { \"Enabled\": false },\n" +
        "    \"Notifications\": { \"Plugins\": { \"pager\": { \"Binding\": { \"topic\": \"jason\" } }, \"chat-room\": {}, \"gone\": {} } }\n" +
        "}\n";

    private const string PagerOff =
        "{\n" +
        "    \"Dispatcher\": { \"Enabled\": false },\n" +
        "    \"Notifications\": { \"Toast\": false, \"Plugins\": { \"pager\": { \"Enabled\": false, \"Binding\": { \"topic\": \"jason\" } } } }\n" +
        "}\n";

    private const string Text = "A test notification from Jason: this channel works. Nothing is waiting for you.";

    private static readonly object Ada = new { type = "human", id = "ada" };

    private static readonly DateTime Start = new(2026, 10, 1, 9, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_named_plugin_channel_is_sent_one_test_and_its_own_line_says_what_it_did()
    {
        await using var api = await StartAsync(WithPlugins);

        var answer = await api.PostOkAsync<NotificationTestResponse>(Operations.NotificationTest, new { channel = Ready, actor = Ada, reason = "a new phone" }, Ct);

        Assert.StartsWith("ntf_", answer.NotificationId, StringComparison.Ordinal);
        Assert.True(answer.On);
        Assert.Equal(new ChannelOutcomeDto(Ready, ChannelKinds.Plugin, ChannelResults.Delivered, Receipt: "seen", Attempts: 1), answer.Channel);

        var line = Assert.Single((await LinesAsync(api, JournalKinds.NotificationTested)).Items);
        Assert.Equal(Ready, line.Key);
        Assert.Null(line.Old);
        Assert.Equal(answer.NotificationId, line.New!["notification_id"]!.GetValue<string>());
        Assert.Equal("""{"channel":"pager","kind":"plugin","outcome":"delivered","receipt":"seen","attempts":1}""", line.New["channel"]!.ToJsonString());
        Assert.Equal(("human", "ada"), (line.Actor.Type.ToString().ToLowerInvariant(), line.Actor.Id));
        Assert.Equal("a new phone", line.Reason);
        Assert.Null(line.CampaignId);
        Assert.Empty((await LinesAsync(api, JournalKinds.NotificationSent)).Items);
    }

    /// <summary>A person checks a channel before turning it on: one turned off is tried all the same, and the answer says it is off.</summary>
    [Fact]
    public async Task A_channel_turned_off_is_still_tried_and_the_answer_says_it_is_off()
    {
        await using var api = await StartAsync(PagerOff);

        var answer = await api.PostOkAsync<NotificationTestResponse>(Operations.NotificationTest, new { channel = Ready, actor = Ada }, Ct);

        Assert.False(answer.On);
        Assert.Equal(ChannelResults.Delivered, answer.Channel.Outcome);
    }

    /// <summary>The toast is tried through its own channel, on or off, with the one fixed message a test says, which counts nothing.</summary>
    [Theory]
    [InlineData(Original, true)]
    [InlineData(PagerOff, false)]
    public async Task The_toast_is_tried_with_the_test_s_fixed_message_whether_it_is_on_or_not(string settings, bool on)
    {
        var toast = FakeChannel.Delivering();
        await using var api = await StartAsync(settings, toast);

        var answer = await api.PostOkAsync<NotificationTestResponse>(Operations.NotificationTest, new { channel = "toast", actor = Ada }, Ct);

        Assert.Equal(on, answer.On);
        Assert.Equal(new ChannelOutcomeDto("toast", ChannelKinds.Toast, ChannelResults.Delivered, Attempts: 1), answer.Channel);
        var message = Assert.Single(toast.Messages);
        Assert.Equal("Jason", message.Title);
        Assert.Equal(Text, message.Text);
        Assert.Equal((0, 0, 0, 0, 0, 0, 0, 0), (message.Approvals, message.Decisions, message.ProtectiveFailures, message.EventGaps, message.Blocks, message.Held, message.Bounces, message.Replies));
        Assert.Null(message.Item);
    }

    /// <summary>
    /// A failure is the answer a test asks for: it is said, never tried again, however transient it is — not before the
    /// answer, and not once the runtime's clock has passed the wait after which a notification is tried once more.
    /// </summary>
    [Fact]
    public async Task A_failure_is_answered_after_one_try_and_never_tried_again()
    {
        var clock = new FixedClock(Start);
        var pager = FakeChannel.Failing("notification_unreachable", FailureClass.Transient, name: Ready, detail: "no route to the server");
        await using var api = await StartAsync(WithPlugins, pager, clock: clock);

        var answer = await api.PostOkAsync<NotificationTestResponse>(Operations.NotificationTest, new { channel = Ready, actor = Ada }, Ct);
        clock.Advance(NotificationSender.RetryDelay + TimeSpan.FromSeconds(1));

        Assert.Equal(1, pager.Calls);
        Assert.Equal(new ChannelOutcomeDto(Ready, ChannelKinds.Plugin, ChannelResults.Failed, "notification_unreachable", "transient", Detail: "no route to the server", Attempts: 1), answer.Channel);
        var line = Assert.Single((await LinesAsync(api, JournalKinds.NotificationTested)).Items);
        Assert.Equal(1, line.New!["channel"]!["attempts"]!.GetValue<int>());
    }

    /// <summary>A channel that throws is a defect in that channel: recorded as its fault, which may have reached the person.</summary>
    [Fact]
    public async Task A_channel_that_throws_is_answered_as_its_fault()
    {
        var pager = new FakeChannel(Ready, ChannelKinds.Plugin) { Throws = true };
        await using var api = await StartAsync(WithPlugins, pager);

        var answer = await api.PostOkAsync<NotificationTestResponse>(Operations.NotificationTest, new { channel = Ready, actor = Ada }, Ct);

        Assert.Equal(new ChannelOutcomeDto(Ready, ChannelKinds.Plugin, ChannelResults.Failed, "notification_channel_fault", "ambiguous", Detail: "InvalidOperationException", Attempts: 1), answer.Channel);
    }

    /// <summary>
    /// A person who gives up on a slow test cannot take back what the channel may already have shown: once the channel is
    /// handed the test, it is tried to its end within its own time limit, whatever becomes of the request, and the line says
    /// what it did. Breaks if a test that may have reached the person leaves no line.
    /// </summary>
    [Fact]
    public async Task A_test_whose_request_ends_during_the_delivery_is_tried_to_its_end_and_its_line_is_written()
    {
        using var harness = new DispatchHarness(Start);
        harness.NotificationsOn();
        var toast = new FakeChannel("toast", ChannelKinds.Toast, ChannelOutcome.Delivered("toast", ChannelKinds.Toast))
        {
            Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        using var request = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var test = TestAsync(harness, toast, request.Token);
        await toast.Entered.WaitAsync(Ct);
        await request.CancelAsync();
        toast.Gate.SetResult();
        var answer = await test;

        Assert.Equal(ChannelResults.Delivered, answer.Channel.Outcome);
        await using var db = harness.Open();
        var line = Assert.Single(db.Journal.Where(entry => entry.Kind == JournalKinds.NotificationTested).ToList());
        Assert.Equal(answer.NotificationId, line.New!["notification_id"]!.GetValue<string>());
    }

    /// <summary>
    /// A test counts toward nothing: the notifier's state is not moved, so the floor between two notifications still counts
    /// from the last one that reached anybody, and the report's last outcomes are the last real notification's.
    /// </summary>
    [Fact]
    public async Task A_test_that_reached_the_person_moves_no_state_and_no_report()
    {
        await using var api = await StartAsync(Original, FakeChannel.Delivering());
        var state = api.Resolve<NotifierState>();

        await api.PostOkAsync<NotificationTestResponse>(Operations.NotificationTest, new { channel = "toast", actor = Ada }, Ct);

        Assert.Null(state.LastDeliveredAt);
        Assert.Null(state.Pending);
        Assert.Null(state.CursorPublicId);
        Assert.False(state.Started);
        var status = api.Resolve<NotificationStatus>().Snapshot();
        Assert.Null(status.LastNotificationId);
        Assert.Empty(status.Channels);
        var info = await api.PostOkAsync<SystemInfoResponse>(Operations.SystemInfo, new { }, Ct);
        Assert.Null(info.Notifications!.LastNotificationId);
        Assert.Null(info.Notifications.Channels.Single(channel => channel.Channel == "toast").Outcome);
    }

    /// <summary>
    /// A test written between a notification and a restart moves no watermark: a start reads the last
    /// <c>notification_sent</c> line, so it continues from what that notification covered and counts its floor from that
    /// notification's delivery, exactly as with no test at all.
    /// </summary>
    [Fact]
    public async Task A_test_between_a_notification_and_a_restart_moves_no_watermark()
    {
        using var harness = new DispatchHarness(Start);
        harness.NotificationsOn();
        await harness.WriteLineAsync(JournalKinds.ApprovalRequested, Ct);
        var covered = await harness.WriteLineAsync(JournalKinds.WorkItemCreated, Ct);
        var sent = new NotificationLine("ntf_earlier", 1, 0, covered.PublicId, [ChannelOutcome.Delivered("ntfy", ChannelKinds.Plugin)], Start.AddMinutes(-10));
        await harness.WriteLineAsync(JournalKinds.NotificationSent, Ct, sent.ToJson());
        harness.Clock.Advance(TimeSpan.FromMinutes(1));

        var test = await TestAsync(harness, FakeChannel.Delivering());
        await harness.WriteLineAsync(JournalKinds.DecisionRaised, Ct);
        var state = new NotifierState();
        await harness.NotifyAsync(state, Ct);

        Assert.Equal(ChannelResults.Delivered, test.Channel.Outcome);
        Assert.Equal(Start.AddMinutes(-10), state.LastDeliveredAt);
        Assert.Equal(1, state.Pending!.Lines);
        var status = harness.NotificationStatus.Snapshot();
        Assert.Equal("ntf_earlier", status.LastNotificationId);
        Assert.Equal(["ntfy"], status.Channels.Select(channel => channel.Outcome.Channel));
        await using var db = harness.Open();
        Assert.Equal(
            [JournalKinds.NotificationSent, JournalKinds.NotificationTested],
            db.Journal.Where(entry => entry.Kind.StartsWith("notification_")).OrderBy(entry => entry.Id).Select(entry => entry.Kind).ToList());
    }

    /// <summary>Off means nothing is sent, a test included: the refusal names the one line to change.</summary>
    [Fact]
    public async Task While_notifications_are_off_as_a_whole_nothing_is_tested()
    {
        await using var api = await StartAsync(WithPlugins, allOn: false);

        var error = await api.PostErrorAsync(Operations.NotificationTest, new { channel = Ready, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("notifications_off", error.Code);
        Assert.Equal(
            "Every notification is off: Notifications:Enabled is false in the settings file, and nothing is sent while it is, a test included. Take that line out of the settings file to turn notifications back on as a whole.",
            error.Message);
        Assert.Empty((await LinesAsync(api, JournalKinds.NotificationTested)).Items);
    }

    /// <summary>A plugin nothing names has no binding to deliver with: it cannot be tested, and the refusal names the verb that names it.</summary>
    [Fact]
    public async Task An_installed_plugin_nobody_named_cannot_be_tested()
    {
        await using var api = await StartAsync(Original);

        var error = await api.PostErrorAsync(Operations.NotificationTest, new { channel = Ready, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("notification_channel_not_configured", error.Code);
        Assert.Equal(
            "The plugin pager is a notification plugin, but nothing names it under Notifications:Plugins:pager in the settings file with the binding that says where it delivers, so it cannot be tested. Name it with jason notification name pager --binding <json>, then try again.",
            error.Message);
        Assert.Equal(("channel", "not_named"), (error.Details![0].Field, error.Details[0].Code));
    }

    /// <summary>A named channel a notification would not be tried on cannot be tested either, and says what is missing, as the switch does.</summary>
    [Theory]
    [InlineData(Chat, NotAttemptedReasons.BindingInvalid, "The notification channel chat-room cannot be tested: its binding does not satisfy the plugin's own schema (", "). Name it again with jason notification name chat-room --binding <json>, then try again.")]
    [InlineData("gone", NotAttemptedReasons.Unavailable, "The notification channel gone cannot be tested: its plugin is not loaded, or cannot run on this machine (not loaded). No setting of the channel changes that:", "once it is, try again.")]
    public async Task A_named_channel_that_could_not_deliver_cannot_be_tested(string channel, string reason, string message, string end)
    {
        await using var api = await StartAsync(WithPlugins);

        var error = await api.PostErrorAsync(Operations.NotificationTest, new { channel, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("notification_channel_not_configured", error.Code);
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
        Assert.EndsWith(end, error.Message, StringComparison.Ordinal);
        Assert.Equal(("channel", reason), (error.Details![0].Field, error.Details[0].Code));
        Assert.Empty((await LinesAsync(api, JournalKinds.NotificationTested)).Items);
    }

    [Fact]
    public async Task A_plugin_that_is_no_notification_plugin_cannot_be_tested()
    {
        await using var api = await StartAsync(Original);

        var error = await api.PostErrorAsync(Operations.NotificationTest, new { channel = Other, actor = Ada }, HttpStatusCode.Conflict, Ct);

        Assert.Equal(("channel", NotAttemptedReasons.NotDeclared), (error.Details![0].Field, error.Details[0].Code));
    }

    [Fact]
    public async Task A_name_that_is_no_channel_is_not_found()
    {
        await using var api = await StartAsync(Original);

        var error = await api.PostErrorAsync(Operations.NotificationTest, new { channel = "nobody-installed-this", actor = Ada }, HttpStatusCode.NotFound, Ct);

        Assert.Equal("notification_channel_not_found", error.Code);
    }

    [Theory]
    [InlineData(null, "required")]
    [InlineData("Not A Channel", "invalid")]
    public async Task A_missing_or_misshapen_channel_is_refused_on_the_field(string? channel, string code)
    {
        await using var api = await StartAsync(Original);

        var error = await api.PostErrorAsync(Operations.NotificationTest, new { channel }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal(("channel", code), (error.Details![0].Field, error.Details[0].Code));
    }

    /// <summary>A test reaches the person, so it is the person's own word: from inside a run it is refused by the header, and nothing is sent.</summary>
    [Fact]
    public async Task From_inside_a_run_it_is_refused_and_nothing_is_sent()
    {
        var toast = FakeChannel.Delivering();
        await using var api = await StartAsync(Original, toast);
        var inside = new Dictionary<string, string> { ["Jason-Attempt"] = "att_01K7QN0000000000000000000R" };

        var (status, text) = await api.PostAsync(Operations.NotificationTest, new { channel = "toast", actor = Ada }, inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"answered {(int)status}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error;
        Assert.Equal("decided_inside_a_run", error.Code);
        Assert.Equal(
            "This request comes from inside attempt `att_01K7QN0000000000000000000R`. A test notification is a person's own check of a channel, given outside any run, and it reaches the person: a role leaves it to the person, or raises it as a decision.",
            error.Message);
        Assert.Equal(0, toast.Calls);
        Assert.Empty((await LinesAsync(api, JournalKinds.NotificationTested)).Items);
    }

    [Fact]
    public async Task The_exchanges_are_recorded()
    {
        await using (var api = await StartAsync(WithPlugins))
        {
            await api.RecordAsync<NotificationTestResponse>(Operations.NotificationTest, "plugin", new { channel = Ready, reason = "a new phone" }, Ct);
            await api.RecordErrorAsync(Operations.NotificationTest, "binding-invalid", new { channel = Chat }, HttpStatusCode.Conflict, Ct);
        }

        await using (var failing = await StartAsync(WithPlugins, FakeChannel.Failing("notification_unauthorized", FailureClass.Permanent, name: Ready, detail: "the token was refused")))
        {
            await failing.RecordAsync<NotificationTestResponse>(Operations.NotificationTest, "failed", new { channel = Ready }, Ct);
        }

        await using (var unnamed = await StartAsync(Original))
        {
            await unnamed.RecordErrorAsync(Operations.NotificationTest, "not-named", new { channel = Ready }, HttpStatusCode.Conflict, Ct);
        }

        await using var off = await StartAsync(Original, allOn: false);
        await off.RecordErrorAsync(Operations.NotificationTest, "notifications-off", new { channel = "toast" }, HttpStatusCode.Conflict, Ct);
    }

    /// <summary>The runtime's own tester run once in the harness, on the toast, with the channel the test hands it.</summary>
    private static async Task<NotificationTestResponse> TestAsync(DispatchHarness harness, INotificationChannel toast, CancellationToken? request = null)
    {
        await using var scope = harness.Scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tester = new NotificationTester(
            services.GetRequiredService<JasonDbContext>(),
            services.GetRequiredService<JournalWriter>(),
            services.GetRequiredService<LiveSettings<NotificationsOptions>>(),
            services.GetRequiredService<PluginRegistry>(),
            services.GetRequiredService<JasonPaths>(),
            new FakeChannels(toast));
        return await tester.TestAsync(new NotificationTestRequest("toast", new ActorRef(ActorType.Human, "ada"), null), request ?? Ct);
    }

    private static Task<Page<JournalEntryDto>> LinesAsync(RuntimeApiFixture api, string kind) =>
        api.PostOkAsync<Page<JournalEntryDto>>(Operations.JournalList, new { Kind = kind }, Ct);

    /// <summary>
    /// A runtime with notification plugins and a provider installed, and <paramref name="settings"/> as its file, every
    /// notification held as <paramref name="allOn"/> says. Given a channel, the runtime resolves that channel in place of the
    /// ones its settings name, so no test reaches a real toast; given none, a named plugin is the real one, run in the
    /// plugin host. Nothing else is sent: the dispatcher is off, so no scan runs.
    /// </summary>
    private static Task<RuntimeApiFixture> StartAsync(string settings, INotificationChannel? channel = null, bool allOn = true, TimeProvider? clock = null) =>
        RuntimeApiFixture.StartAsync(
            Ct,
            clock: clock,
            prepare: paths =>
            {
                File.WriteAllText(paths.UserSettingsFile, settings, new UTF8Encoding(false));
                TestPlugins.Write(paths, Other, TestPlugins.Manifest(Other), Delivers);
                TestPlugins.Write(paths, Ready, Notifier(Ready, string.Empty), Delivers);
                TestPlugins.Write(
                    paths,
                    Chat,
                    Notifier(Chat, "binding:\n  type: object\n  properties:\n    chat:\n      type: string\n  required: [chat]\n  additionalProperties: false\n"),
                    Delivers);
            },
            configureServices: services =>
            {
                services.PostConfigure<NotificationsOptions>(notifications => notifications.Enabled = allOn);
                services.AddSingleton<IPluginHostLocator>(new JasonDllLocator());
                if (channel is not null)
                {
                    services.AddSingleton<INotificationChannels>(new FakeChannels(channel));
                }
            });

    private const string Delivers = "export function invoke(operation, input, context) { return { result: { receipt: 'seen' } }; }";

    private static string Notifier(string id, string extra) =>
        $"""
        manifest_version: 1
        id: {id}
        version: 1.0.0
        kind: notification
        contracts:
          protocol: [1]
          operations: [1]
        {extra}
        """;
}
