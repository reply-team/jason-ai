using System.Text.Json;
using Jason.Cli;
using Jason.Cli.Commands;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Commands;

public class SuppressionCommandsTests
{
    private static readonly DateTimeOffset Moment = new(2026, 9, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Add_sends_the_channel_the_value_and_the_reason()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("suppression", "add", "--channel", "email", "--value", "ada@example.com", "--reason", "they replied stop");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.SuppressionAdd,
            "{\"channel\":\"email\",\"value\":\"ada@example.com\",\"reason\":\"they replied stop\"}");
    }

    /// <summary>
    /// The help says how far one entry reaches. Without it, somebody puts a company's domain on the register, sees it
    /// listed, and believes the company is out of reach while every address at it still is not.
    /// </summary>
    [Fact]
    public void The_help_of_add_says_one_entry_stops_one_value_and_never_a_domain()
    {
        using var cli = new CliRun(descriptor: false);
        var suppression = Jason.Cli.Commands.SuppressionCommands.Build(cli.Environment, ActorOption.Create());
        var add = suppression.Subcommands.Single(each => each.Name == "add");

        Assert.Contains("One entry stops one value of one channel: one email address, one phone number, one profile.", add.Description, StringComparison.Ordinal);
        Assert.Contains("A whole domain is not something the register holds.", add.Description, StringComparison.Ordinal);
        Assert.Equal(
            "The channel the value belongs to: email, phone, whatsapp or linkedin, or one that a contact here has. Any other is refused, unless the register already holds this very entry. Required without --read.",
            add.Options.Single(each => each.Name == "--channel").Description);
    }

    [Fact]
    public async Task Add_without_a_value_is_a_usage_error()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("suppression", "add", "--channel", "email");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("--value", cli.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A read names the channel and the address itself, so the stop is sent with the read and neither of them.</summary>
    [Fact]
    public async Task Add_by_a_read_sends_the_read_in_place_of_the_channel_and_the_value()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("suppression", "add", "--read", "wi_A", "--reason", "they replied stop");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.SuppressionAdd, "{\"read\":\"wi_A\",\"reason\":\"they replied stop\"}");
    }

    /// <summary>An entry's id names it alone; who lifts it and why are asked as for one named by its channel and its value.</summary>
    [Fact]
    public async Task Remove_by_an_entry_sends_its_id_in_place_of_the_channel_and_the_value()
    {
        using var cli = new CliRun();
        using var unnamed = new CliRun();

        var exit = await cli.RunAsync("suppression", "remove", "--entry", "sup_A", "--reason", "they asked to hear from us again", "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.SuppressionRemove,
            "{\"entry_id\":\"sup_A\",\"reason\":\"they asked to hear from us again\",\"actor\":{\"type\":\"human\",\"id\":\"ada\"}}");
        Assert.Equal(ExitCodes.Usage, await unnamed.RunAsync("suppression", "remove", "--entry", "sup_A", "--reason", "they asked to hear from us again"));
        Assert.Contains("--actor", unnamed.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, unnamed.Requests);
    }

    /// <summary>
    /// A runtime that does not know a read or an entry's id skips it and asks for the channel and the value it stands in
    /// place of, which one that knows it never does. So the command ends with the code a list by a read ends with there, and
    /// says what to do, and the two are not typed as the fix. Asked the same of a command that names neither, or refusing
    /// something else, the runtime's own answer is printed.
    /// </summary>
    [Theory]
    [InlineData("add --read wi_A", "channel value", "--read")]
    [InlineData("add --read wi_A --reason stop", "channel value", "--read")]
    [InlineData("remove --entry sup_A --reason again --actor human:ada", "channel value", "--entry")]
    [InlineData("add --read wi_A", "read", null)]
    [InlineData("remove --entry sup_A --reason again --actor human:ada", "reason", null)]
    [InlineData("add --channel email --value ada@example.com", "channel value", null)]
    [InlineData("remove --channel email --value ada@example.com --reason again --actor human:ada", "channel value", null)]
    public async Task An_older_runtime_is_said_to_be_one_where_a_read_or_an_entry_is_named(string command, string asked, string? option)
    {
        var refusal = RefusalAsking(asked.Split(' '));
        using var cli = new CliRun(refusal, status: System.Net.HttpStatusCode.BadRequest);

        var exit = await cli.RunAsync(["suppression", .. command.Split(' ')]);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(option is null ? refusal : TooOldFor(option), cli.Text.Trim());
        Assert.Equal(string.Empty, cli.Error.ToString());
        Assert.Equal(1, cli.Requests);
    }

    /// <summary>What to do is said so that it holds inside a run too, where the restart is the person's.</summary>
    [Fact]
    public void What_to_do_about_an_older_runtime_holds_inside_a_run() =>
        Assert.Equal("Restart Jason if it was updated without a restart, or update it. Inside a run, ask the person to do it.", OlderRuntime.WhatToDo);

    /// <summary>The refusal of a runtime that finds these fields missing.</summary>
    internal static string RefusalAsking(params string[] fields) =>
        JsonSerializer.Serialize(
            new ErrorResponse(new ErrorBody("validation_failed", "The request is not valid.", false, [.. fields.Select(field => new ErrorDetail(field, "required", $"{field} is required."))])),
            JasonJson.Options);

    /// <summary>What a write that names the option prints where the running runtime does not know it.</summary>
    internal static string TooOldFor(string option) =>
        CliErrors.Serialize("runtime_too_old", $"The runtime that is running does not know {option}: it asked for what {option} stands in place of, so nothing was written. {OlderRuntime.WhatToDo}", retryable: false);

    /// <summary>What names the same thing twice is refused before anything is sent, in one sentence that repeats no value.</summary>
    [Theory]
    [InlineData("add --read wi_A", "--channel", "email", "--read names the channel and the value itself: give it, or --channel and --value, not both.")]
    [InlineData("add --read wi_A", "--value", "ada@example.com", "--read names the channel and the value itself: give it, or --channel and --value, not both.")]
    [InlineData("remove --entry sup_A --reason again --actor human:ada", "--channel", "email", "--entry names the entry alone: give it, or --channel and --value, not both.")]
    [InlineData("remove --entry sup_A --reason again --actor human:ada", "--value", "ada@example.com", "--entry names the entry alone: give it, or --channel and --value, not both.")]
    public async Task A_read_or_an_entry_beside_the_channel_or_the_value_is_a_usage_error_and_nothing_is_sent(string command, string option, string value, string refusal)
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync(["suppression", .. command.Split(' '), option, value]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal([refusal, "Run 'jason --help' for usage."], Lines(cli.Error));
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>
    /// With no read and no entry each command asks for what it always did, every missing option at once and in the same words;
    /// beside an entry's id the reason is still asked for, and alone.
    /// </summary>
    [Theory]
    [InlineData("add", "--channel --value")]
    [InlineData("add --value ada@example.com", "--channel")]
    [InlineData("remove", "--channel --value --reason")]
    [InlineData("remove --channel email", "--value --reason")]
    [InlineData("remove --entry sup_A", "--reason")]
    public async Task What_is_missing_is_named_at_once_in_the_same_words(string command, string missing)
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync(["suppression", .. command.Split(' ')]);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Equal([.. missing.Split(' ').Select(option => $"Option '{option}' is required."), "Run 'jason --help' for usage."], Lines(cli.Error));
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>
    /// The help says there are two ways to name whom to stop, and two to name what to lift, and which options each takes:
    /// what only one way needs is not marked as always required, and says when it is.
    /// </summary>
    [Fact]
    public async Task The_help_says_how_a_stop_and_an_entry_are_named_either_way()
    {
        using var add = new CliRun();
        using var remove = new CliRun();

        Assert.Equal(ExitCodes.Success, await add.RunAsync("suppression", "add", "--help"));
        Assert.Equal(ExitCodes.Success, await remove.RunAsync("suppression", "remove", "--help"));

        var (adds, removes) = (Flat(add.Text), Flat(remove.Text));
        Assert.Contains("--read <read> The read Jason made of a conversation, a conversation.get work item that succeeded, as wi_....", adds, StringComparison.Ordinal);
        Assert.Contains("--entry <entry> The entry to lift, by its id, as sup_... in suppression list.", removes, StringComparison.Ordinal);
        Assert.Equal([], Always(adds));
        Assert.Equal(["--reason"], Always(removes));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(adds, "Required without --read").Count);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(removes, "Required without --entry").Count);
        Assert.Equal(0, add.Requests + remove.Requests);
    }

    private static string Flat(string help) => System.Text.RegularExpressions.Regex.Replace(help, @"\s+", " ");

    /// <summary>The options a help marks as needed by every call.</summary>
    private static IEnumerable<string> Always(string help) =>
        System.Text.RegularExpressions.Regex.Matches(help, @"(--[a-z-]+) <[^>]+> \(REQUIRED\)").Select(match => match.Groups[1].Value);

    private static string[] Lines(StringWriter error) =>
        error.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [Fact]
    [Critical(Family.S1, "lifting a do-not-contact entry needs a reason")]
    public async Task Remove_without_a_reason_is_a_usage_error()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("--actor", "human:ada", "suppression", "remove", "--channel", "email", "--value", "ada@example.com");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("--reason", cli.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_sends_the_entry_the_reason_and_the_actor()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync(
            "suppression",
            "remove",
            "--channel",
            "email",
            "--value",
            "ada@example.com",
            "--reason",
            "they asked to hear from us again",
            "--actor",
            "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.SuppressionRemove,
            "{\"channel\":\"email\",\"value\":\"ada@example.com\",\"reason\":\"they asked to hear from us again\",\"actor\":{\"type\":\"human\",\"id\":\"ada\"}}");
    }

    [Fact]
    public async Task List_passes_the_filters()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("suppression", "list", "--channel", "email", "--value", "ada@example.com", "--limit", "5", "--cursor", "c3VwX0E");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.SuppressionList,
            "{\"channel\":\"email\",\"value\":\"ada@example.com\",\"limit\":5,\"cursor\":\"c3VwX0E\"}");
    }

    [Fact]
    public async Task Human_mode_renders_one_entry()
    {
        var suppression = JsonSerializer.Serialize(
            new SuppressionDto("sup_A", "email", "ada@example.com", "they replied stop", Moment),
            JasonJson.Options);
        using var cli = new CliRun(suppression);

        var exit = await cli.RunAsync("suppression", "add", "--channel", "email", "--value", "ada@example.com", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("sup_A", cli.Text, StringComparison.Ordinal);
        Assert.Contains("ada@example.com", cli.Text, StringComparison.Ordinal);
        Assert.Contains("they replied stop", cli.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("{", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_says_whether_a_removal_found_anything()
    {
        var removed = JsonSerializer.Serialize(new SuppressionRemovedDto("email", "ada@example.com", false), JasonJson.Options);
        using var cli = new CliRun(removed);

        var exit = await cli.RunAsync("--actor", "human:ada", "suppression", "remove", "--channel", "email", "--value", "ada@example.com", "--reason", "a mistake", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("ada@example.com", cli.Text, StringComparison.Ordinal);
        Assert.Contains("not suppressed", cli.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("{", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Human_mode_renders_a_listing()
    {
        var page = JsonSerializer.Serialize(
            new Page<SuppressionDto>([new SuppressionDto("sup_A", "email", "ada@example.com", null, Moment)], null),
            JasonJson.Options);
        using var cli = new CliRun(page);

        var exit = await cli.RunAsync("suppression", "list", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("CHANNEL", cli.Text, StringComparison.Ordinal);
        Assert.Contains("sup_A", cli.Text, StringComparison.Ordinal);
        Assert.Contains("ada@example.com", cli.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("next cursor", cli.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("{", cli.Text, StringComparison.Ordinal);
    }
}
