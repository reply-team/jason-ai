using Jason.Cli;
using Jason.Contracts.Api;
using Jason.Runtime.Execution;

namespace Jason.Runtime.Tests.Integration;

/// <summary>
/// What a host said before it ended without a report, followed from the child's own output to where a person reads it and
/// everywhere it must not be: a host's words may quote a web page or an email, so they stay on the attempt.
/// </summary>
public class HostWordsTests
{
    private const string Words = "host-words-canary-6e2f the sandbox refused the call";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Critical(Family.B3, "a host's words stay on the attempt")]
    public async Task What_a_host_said_before_it_exited_0_is_the_attempts_trace_and_nothing_elses()
    {
        var host = await FakeHostRuntime.StartAsync(Ct);
        try
        {
            var token = host.Fixture.Runtime.Token;
            var campaign = await host.CampaignAsync(Ct);
            await host.RoleAsync("fake-say", Ct, "say", "--stdout", Words.Replace(' ', '+'), "--stderr", "token=" + token, "--exit", "0");
            var created = await host.CreateAsync(new { campaign_id = campaign, kind = "ai_role", role = "fake-say", max_attempts = 1 }, Ct);

            await host.ScanAsync(Ct);
            var item = await host.WaitForStatusAsync(created.Id, WorkItemStatus.Failed, Ct);

            // Where it is read: the attempt's trace, with the runtime's own secret taken out of it.
            var attempt = Assert.Single(item.Attempts!);
            Assert.Equal(0, attempt.Launch!.ExitCode);
            Assert.Equal(AttemptErrors.ExecutorExited, attempt.Error!.Code);
            Assert.StartsWith(AttemptTrace.Notice + Environment.NewLine + Environment.NewLine + Words + Environment.NewLine, attempt.Error.Trace!, StringComparison.Ordinal);
            Assert.EndsWith("token=" + TokenRedactor.Mask, attempt.Error.Trace!, StringComparison.Ordinal);
            Assert.DoesNotContain(token, attempt.Error.Trace!, StringComparison.Ordinal);

            // And what a person types, as the message says it.
            var verb = $"jason workitem get {item.Id} --human";
            Assert.EndsWith(verb, attempt.Error.Message, StringComparison.Ordinal);
            var output = new StringWriter();
            var exit = await CliApp.RunAsync(
                verb.Split(' ')[1..],
                new CliEnvironment(output, TextWriter.Null, host.Paths, Variables: new Dictionary<string, string>()),
                Ct);
            Assert.Equal(ExitCodes.Success, exit);
            Assert.Contains("  | " + Words, output.ToString(), StringComparison.Ordinal);

            // Never the item's own error, nor a line of the chronicle about the item.
            Assert.Null(item.LastError!.Trace);
            Assert.Equal(attempt.Error.Message, item.LastError.Message);
            var lines = await host.Fixture.PostOkAsync<Page<JournalEntryDto>>(Operations.JournalList, new { work_item_id = item.Id, limit = 50 }, Ct);
            var failed = Assert.Single(lines.Items, line => line.Kind == "workitem_failed");
            Assert.Equal(item.LastError.Message, (string?)failed.New!["message"]);
            Assert.DoesNotContain(lines.Items, line => System.Text.Json.JsonSerializer.Serialize(line).Contains("host-words-canary", StringComparison.Ordinal));

            // Stopping flushes and closes the rolling file sink, so what is on disk now is everything there is.
            await host.Fixture.Runtime.StopAsync();
            var logs = string.Concat(Directory.GetFiles(host.Paths.LogsDirectory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared));
            Assert.Contains(attempt.Id, logs, StringComparison.Ordinal);
            Assert.DoesNotContain("host-words-canary", logs, StringComparison.Ordinal);
            Assert.DoesNotContain(token, logs, StringComparison.Ordinal);
        }
        finally
        {
            await host.DisposeAsync();
        }
    }
}
