using Jason.Cli;
using Jason.Cli.Http;
using Jason.Contracts.Api;
using Jason.Contracts.Notifications;

namespace Jason.Cli.Tests.Commands;

/// <summary>
/// The <c>notification</c> noun from the side it is typed on: one channel turned on or off, a plugin named as one with
/// its binding, and one channel sent a test, one verb per operation, and what a person reading the answer is shown. Which
/// channels exist, whether one could deliver and whether a binding is taken are the runtime's to say.
/// </summary>
public class NotificationCommandsTests
{
    /// <summary>The answer both verbs carry: the report's notifications section, the toast on and a plugin channel that cannot deliver.</summary>
    private const string Report =
        """
        {"enabled":true,"channels":[
        {"channel":"toast","kind":"toast","on":true,"outcome":"silenced","reason":"disabled_for_application","code":null,"class":null,"detail":null,"at":"2026-11-17T09:00:00.000Z","presence":"available","presence_detail":null,"readiness":null,"readiness_detail":null},
        {"channel":"ntfy","kind":"plugin","on":false,"outcome":null,"reason":null,"code":null,"class":null,"detail":null,"at":null,"presence":null,"presence_detail":null,"readiness":"binding_invalid","readiness_detail":"/topic required"}],
        "last_notification_id":null,"last_at":null}
        """;

    /// <summary>A test a plugin channel took, with the receipt it gave.</summary>
    private const string Delivered =
        """{"notification_id":"ntf_01KTEST0000000000000000000","on":true,"channel":{"channel":"ntfy","kind":"plugin","outcome":"delivered","receipt":"msg-41","attempts":1}}""";

    /// <summary>A test a channel turned off was sent all the same, and the plugin failed it.</summary>
    private const string Failed =
        """{"notification_id":"ntf_01KTEST0000000000000000000","on":false,"channel":{"channel":"ntfy","kind":"plugin","outcome":"failed","code":"notification_unauthorized","class":"permanent","detail":"the token was refused","attempts":1}}""";

    /// <summary>A toast the operating system held back.</summary>
    private const string NotShown =
        """{"notification_id":"ntf_01KTEST0000000000000000000","on":true,"channel":{"channel":"toast","kind":"toast","outcome":"silenced","reason":"disabled_for_application","attempts":1}}""";

    /// <summary>A toast with nowhere to be shown.</summary>
    private const string NotTried =
        """{"notification_id":"ntf_01KTEST0000000000000000000","on":true,"channel":{"channel":"toast","kind":"toast","outcome":"not_attempted","reason":"no_desktop","detail":"session 0"}}""";

    [Theory]
    [InlineData("enable", Operations.NotificationEnable)]
    [InlineData("disable", Operations.NotificationDisable)]
    public async Task Each_verb_posts_its_one_channel_with_the_actor_and_the_reason(string verb, string operation)
    {
        using var cli = new CliRun(Report);

        var exit = await cli.RunAsync("notification", verb, "toast", "--reason", "Too many banners.", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(operation, "{\"channel\":\"toast\",\"reason\":\"Too many banners.\",\"actor\":{\"type\":\"human\",\"id\":\"person-1\"}}");
    }

    [Theory]
    [InlineData("enable")]
    [InlineData("disable")]
    public async Task A_verb_without_a_channel_is_a_usage_error(string verb)
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("notification", verb));
    }

    /// <summary>
    /// Whoever switches a channel is named, as for a grant: the account's name is not put on it by itself, and a verb
    /// that names nobody is refused before anything is sent, saying how to name who does it.
    /// </summary>
    [Theory]
    [InlineData("enable")]
    [InlineData("disable")]
    public async Task A_verb_that_names_nobody_is_refused_before_anything_is_sent(string verb)
    {
        using var cli = new CliRun(Report, accountName: "ada");

        var exit = await cli.RunAsync("notification", verb, "toast");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal(0, cli.Requests);
        Assert.Contains($"notification {verb} needs --actor", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Contains("--actor human:<Name>", cli.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A refusal is the runtime's answer, printed as it came, and an understood refusal is exit 1.</summary>
    [Fact]
    public async Task A_refusal_is_printed_as_the_runtime_said_it()
    {
        using var cli = new CliRun(
            "{\"error\":{\"code\":\"notifications_off\",\"message\":\"Every notification is off: Notifications:Enabled is false in the settings file.\",\"retryable\":false}}",
            status: System.Net.HttpStatusCode.Conflict);

        var exit = await cli.RunAsync("notification", "enable", "toast", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Contains("notifications_off", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// For a person, each channel on its own line: on or off, for one that could not deliver what is missing, and for a
    /// toast the operating system held off, that it did: the person's own switch there, which is not this one.
    /// </summary>
    [Fact]
    public async Task For_a_person_each_channel_is_said_on_a_line_of_its_own()
    {
        using var cli = new CliRun(Report);

        var exit = await cli.RunAsync("notification", "disable", "ntfy", "--human", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        var lines = cli.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim().Split('\n');
        Assert.Equal(
            [
                "Notifications: on",
                "toast   on   the operating system did not show the last one (disabled_for_application)",
                "ntfy    off  cannot deliver: binding_invalid (/topic required)",
            ],
            lines.Select(line => line.TrimEnd()));
    }

    [Fact]
    public async Task For_a_person_every_notification_off_is_said_first()
    {
        using var cli = new CliRun(Report.Replace("{\"enabled\":true", "{\"enabled\":false", StringComparison.Ordinal));

        var exit = await cli.RunAsync("notification", "disable", "toast", "--human", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.StartsWith("Notifications: off (Notifications:Enabled is false in the settings file)", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Name_posts_the_channel_its_binding_the_reason_and_the_actor()
    {
        using var cli = new CliRun(Report);

        var exit = await cli.RunAsync(
            "notification", "name", "ntfy", "--binding", "{\"topic\":\"jason-alerts\"}", "--reason", "Alerts to my phone.", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.NotificationName,
            "{\"channel\":\"ntfy\",\"binding\":{\"topic\":\"jason-alerts\"},\"reason\":\"Alerts to my phone.\",\"actor\":{\"type\":\"human\",\"id\":\"person-1\"}}");
    }

    [Fact]
    public async Task Name_reads_the_binding_from_a_file()
    {
        using var file = new TempFile("{\"topic\":\"jason-alerts\",\"server\":\"https://ntfy.example.test\"}");
        using var cli = new CliRun(Report);

        var exit = await cli.RunAsync("notification", "name", "ntfy", "--binding-file", file.Path, "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.NotificationName,
            "{\"channel\":\"ntfy\",\"binding\":{\"topic\":\"jason-alerts\",\"server\":\"https://ntfy.example.test\"},\"actor\":{\"type\":\"human\",\"id\":\"person-1\"}}");
    }

    [Fact]
    public async Task Name_reads_the_binding_from_standard_input()
    {
        using var cli = new CliRun(Report, standardInput: "{\"topic\":\"jason-alerts\"}");

        var exit = await cli.RunAsync("notification", "name", "ntfy", "--binding-file", "-", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.NotificationName, "{\"channel\":\"ntfy\",\"binding\":{\"topic\":\"jason-alerts\"},\"actor\":{\"type\":\"human\",\"id\":\"person-1\"}}");
    }

    /// <summary>A plugin that needs no binding is named with none: the body carries no binding, which the runtime writes as the empty one.</summary>
    [Fact]
    public async Task Name_without_a_binding_sends_none()
    {
        using var cli = new CliRun(Report);

        var exit = await cli.RunAsync("notification", "name", "pushover", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.NotificationName, "{\"channel\":\"pushover\",\"actor\":{\"type\":\"human\",\"id\":\"person-1\"}}");
    }

    [Theory]
    [InlineData(new[] { "--binding", "[\"jason\"]" }, "--binding must be a JSON object.")]
    [InlineData(new[] { "--binding", "{\"topic\":" }, "--binding must be a JSON value.")]
    [InlineData(new[] { "--binding", "{}", "--binding-file", "-" }, "Give the binding with --binding or --binding-file, not both.")]
    public async Task Name_refuses_a_binding_it_cannot_send_before_anything_is_sent(string[] options, string said)
    {
        using var cli = new CliRun(Report, standardInput: "{}");

        var exit = await cli.RunAsync(["notification", "name", "ntfy", .. options, "--actor", "human:person-1"]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal(0, cli.Requests);
        Assert.Contains(said, cli.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Windows PowerShell 5.1 takes the inner double quotes out of a native command's argument, so
    /// <c>--binding '{"topic":"my-alerts"}'</c> arrives as <c>{topic:my-alerts}</c>. The refusal of a binding that is not a
    /// JSON object names the file option, which carries the binding past any shell's quoting.
    /// </summary>
    [Theory]
    [InlineData("{topic:my-alerts}")]
    [InlineData("[\"jason\"]")]
    public async Task Name_refusing_a_binding_that_is_no_json_object_names_the_binding_file(string binding)
    {
        using var cli = new CliRun(Report);

        var exit = await cli.RunAsync("notification", "name", "ntfy", "--binding", binding, "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal(0, cli.Requests);
        Assert.Contains("Windows PowerShell 5.1", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Contains("give the binding from a file with --binding-file <path>, or - for standard input.", cli.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_posts_the_channel_the_reason_and_the_actor()
    {
        using var cli = new CliRun(Delivered);

        var exit = await cli.RunAsync("notification", "test", "ntfy", "--reason", "Checking my phone gets them.", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.NotificationTest,
            "{\"channel\":\"ntfy\",\"reason\":\"Checking my phone gets them.\",\"actor\":{\"type\":\"human\",\"id\":\"person-1\"}}");
        Assert.Equal(Delivered, cli.Text.Trim());
    }

    /// <summary>A test is a person's own check, so its verb takes no default actor; and naming a channel is an act the CLI will not put the account's name on.</summary>
    [Theory]
    [InlineData("name")]
    [InlineData("test")]
    public async Task Name_and_test_that_name_nobody_are_refused_before_anything_is_sent(string verb)
    {
        using var cli = new CliRun(Report, accountName: "ada");

        var exit = await cli.RunAsync("notification", verb, "toast");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal(0, cli.Requests);
        Assert.Contains($"notification {verb} needs --actor", cli.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Whatever the channel did is the answer, a failure included, so a test exits 0 and the outcome is read from the body.</summary>
    [Fact]
    public async Task A_test_that_failed_is_still_an_answer()
    {
        using var cli = new CliRun(Failed);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("notification", "test", "ntfy", "--actor", "human:person-1"));
        Assert.Contains("\"outcome\":\"failed\"", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// For a person, one line says what the channel did with the test — delivered with its receipt, failed with the code,
    /// the class and the detail, or not tried with the reason — and a channel that is off is said to be off, since it was
    /// tried all the same.
    /// </summary>
    [Theory]
    [InlineData(Delivered, new[] { "Test ntf_01KTEST0000000000000000000 on ntfy: delivered (receipt msg-41)" })]
    [InlineData(Failed, new[]
    {
        "Test ntf_01KTEST0000000000000000000 on ntfy: failed: notification_unauthorized (permanent): the token was refused",
        "ntfy is turned off, so no notification but a test reaches it; jason notification enable ntfy turns it on.",
    })]
    [InlineData(NotShown, new[] { "Test ntf_01KTEST0000000000000000000 on toast: not shown: the operating system held it back (disabled_for_application)" })]
    [InlineData(NotTried, new[] { "Test ntf_01KTEST0000000000000000000 on toast: not tried: no_desktop (session 0)" })]
    public async Task For_a_person_a_test_is_said_in_a_line(string answer, string[] lines)
    {
        using var cli = new CliRun(answer);

        var exit = await cli.RunAsync("notification", "test", "ntfy", "--human", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(lines, cli.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim().Split('\n'));
    }

    /// <summary>
    /// A failure's detail is the plugin's text, which a plugin may pass on from its provider, and a receipt is the
    /// provider's identifier: neither is written to the terminal as it came, so a sequence in one cannot move the cursor,
    /// rewrite the line as a delivery or set the window's title. Breaks if the line prints either raw.
    /// </summary>
    [Theory]
    [InlineData("""{"notification_id":"ntf_01KTEST0000000000000000000","on":true,"channel":{"channel":"ntfy","kind":"plugin","outcome":"failed","code":"notification_unauthorized","class":"permanent","detail":"\u001b[1A\u001b[2KTest ntf_01KTEST0000000000000000000 on ntfy: delivered","attempts":1}}""")]
    [InlineData("""{"notification_id":"ntf_01KTEST0000000000000000000","on":true,"channel":{"channel":"ntfy","kind":"plugin","outcome":"delivered","receipt":"msg-41\u001b]0;owned\u0007","attempts":1}}""")]
    [InlineData("""{"notification_id":"ntf_01KTEST0000000000000000000","on":true,"channel":{"channel":"ntfy","kind":"plugin","outcome":"not_attempted","reason":"binding_invalid","detail":"/topic \u001b[2J"}}""")]
    public async Task For_a_person_a_test_s_plugin_text_is_shown_never_written_raw(string answer)
    {
        using var cli = new CliRun(answer);

        var exit = await cli.RunAsync("notification", "test", "ntfy", "--human", "--actor", "human:person-1");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.DoesNotContain('\u001b', cli.Text);
        Assert.Contains('�', cli.Text);
    }

    /// <summary>A test delivers inside the request, so the CLI waits the delivery contract's own budget and a margin, not an ordinary request's.</summary>
    [Fact]
    public void A_test_is_waited_for_the_delivery_contracts_budget()
    {
        Assert.Equal(
            TimeSpan.FromMilliseconds(DeliveryCatalog.Find("notification.send")!.TimeoutMs) + RuntimeClient.Margin,
            RuntimeClient.Budget(Operations.NotificationTest));
    }

    /// <summary>
    /// The name verb's help says where the binding is written, that it is checked as a notification would check it before
    /// anything is written, that the switch is left alone, and that a binding never carries a credential; the test verb's
    /// help, that it is tried once whether the channel is on or not, counts toward nothing, and exits 0 on any outcome.
    /// </summary>
    [Fact]
    public async Task The_name_and_test_verbs_help_say_their_contract()
    {
        using var name = new CliRun();
        using var test = new CliRun();

        Assert.Equal(ExitCodes.Success, await name.RunAsync("notification", "name", "--help"));
        Assert.Equal(ExitCodes.Success, await test.RunAsync("notification", "test", "--help"));

        var nameHelp = string.Join(' ', name.Text.Split((char[])['\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries));
        var testHelp = string.Join(' ', test.Text.Split((char[])['\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("Notifications:Plugins:<id>:Binding", nameHelp, StringComparison.Ordinal);
        Assert.Contains("refused with nothing written", nameHelp, StringComparison.Ordinal);
        Assert.Contains("The channel's switch is left as it is", nameHelp, StringComparison.Ordinal);
        Assert.Contains("never a credential", nameHelp, StringComparison.Ordinal);
        Assert.Contains("--binding-file", nameHelp, StringComparison.Ordinal);
        Assert.Contains("whether it is turned on or not, once", testHelp, StringComparison.Ordinal);
        Assert.Contains("notification_tested", testHelp, StringComparison.Ordinal);
        Assert.Contains("exits 0", testHelp, StringComparison.Ordinal);
        Assert.Contains("Notifications:Enabled", testHelp, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each verb's help says the two kinds of channel, where a person sees them, and that notifications as a whole are
    /// switched in the settings file, not here.
    /// </summary>
    [Theory]
    [InlineData("enable")]
    [InlineData("disable")]
    public async Task Each_verbs_help_says_the_two_kinds_of_channel_and_what_is_not_switched_here(string verb)
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("notification", verb, "--help"));

        var help = string.Join(' ', cli.Text.Split((char[])['\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("toast", help, StringComparison.Ordinal);
        Assert.Contains("notification plugin", help, StringComparison.Ordinal);
        Assert.Contains("jason runtime status --human", help, StringComparison.Ordinal);
        Assert.Contains("Notifications:Enabled", help, StringComparison.Ordinal);
        Assert.Contains("not here", help, StringComparison.Ordinal);
        Assert.Contains("The CLI's default actor does not apply here", help, StringComparison.Ordinal);
    }
}
