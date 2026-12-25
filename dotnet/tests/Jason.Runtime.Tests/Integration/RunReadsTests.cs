using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Contracts.Api;
using Jason.Contracts.Execution;
using Jason.Contracts.Json;
using Jason.Runtime.Domain;
using Jason.Runtime.Execution;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Integration;

/// <summary>
/// What a run reads of a conversation, end to end: in the envelope a real child is launched with, and from the runtime by
/// the real command line with the environment a launched run has. The same command typed outside a run reads what is stored.
/// </summary>
public class RunReadsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A role that waited on a conversation read is launched again, as a child process, once the read has ended: the
    /// envelope on the child's standard input names the messages by their moments and holds the plain addresses alone.
    /// </summary>
    [Fact]
    public async Task A_run_launched_after_the_read_it_waited_on_is_handed_it_in_the_plain_form()
    {
        await using var host = await FakeHostRuntime.StartAsync(Ct, Dispatch.StartlessTriggers.Into(FakeHostRuntime.Settings));
        var campaign = await host.CampaignAsync(Ct);
        await host.RoleAsync("reader", Ct, "echo-envelope");
        string id;
        using (var scope = host.Fixture.Resolve<IServiceScopeFactory>().CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
            var row = await db.Campaigns.SingleAsync(c => c.PublicId == campaign, Ct);
            var read = WorkItemFactory.NewProviderOp(row, "conversation.get", FakeHostRuntime.Noon);
            (read.Status, read.Result, read.FinishedAt) = (WorkItemStatus.Succeeded, RunAnswersWorld.Thread, FakeHostRuntime.Noon);
            var waits = WorkItemFactory.NewAiRole(row, "reader", FakeHostRuntime.Noon, item => item.Status = WorkItemStatus.Processing);
            var attempt = WorkItemFactory.NewAttempt(waits, 1, AttemptStatus.Running, FakeHostRuntime.Noon);
            db.WorkItems.AddRange(read, waits);
            await db.SaveChangesAsync(Ct);
            scope.ServiceProvider.GetRequiredService<AttemptOutcomes>().Wait(db, waits, attempt, [read], WaitMode.All, null, Actors.ForAttempt(attempt));
            await db.SaveChangesAsync(Ct);
            id = waits.PublicId;
        }

        host.Track(id);
        Assert.Equal(1, (await host.ScanAsync(Ct)).Claimed);
        var ran = await host.WaitAsync(id, w => w.Attempts!.Any(a => a.Number == 2 && a.Launch?.ExitCode is not null), Ct, "a recorded launch of its second attempt");

        var second = ran.Attempts!.Single(a => a.Number == 2);
        var echoed = await File.ReadAllTextAsync(Path.Combine(host.Paths.AttemptWorkDirectory(id, second.Id), "stdout.log"), Ct);
        var carried = Assert.Single(JsonSerializer.Deserialize<LaunchEnvelope>(echoed, JasonJson.Options)!.Resumption!.Items);
        Assert.Equal(("conversation.get", WorkItemStatus.Succeeded, false), (carried.Operation, carried.Status, carried.ResultOmitted));
        Assert.Equal(RunAnswersWorld.ThreadInARun.ToJsonString(), carried.Result!.ToJsonString());
        Assert.DoesNotContain(RunAnswersWorld.Mark, echoed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The commands a role reads a conversation, the register and the journal with, typed in a run's environment and outside one.</summary>
    [Fact]
    [Critical(Family.R2, "the command line in a run's environment")]
    public async Task The_command_line_reads_the_plain_form_in_a_run_s_environment_and_what_is_stored_outside_one()
    {
        await using var world = await RunAnswersWorld.StartAsync();
        string[][] commands =
        [
            ["workitem", "get", world.Read],
            ["workitem", "get", world.Refused, "--snapshots"],
            ["suppression", "list"],
            ["journal", "list", "--limit", "100"],
            ["contact", "get", world.Ingrid],
        ];

        foreach (var command in commands)
        {
            var inside = await TypedAsync(world, command, world.Attempt);
            var outside = await TypedAsync(world, command, attempt: null);

            Assert.DoesNotContain(RunAnswersWorld.Mark, inside, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(RunAnswersWorld.Mark, outside, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual(outside, inside);
        }

        var read = JsonNode.Parse(await TypedAsync(world, commands[0], world.Attempt))!;
        Assert.Equal(RunAnswersWorld.ThreadInARun.ToJsonString(), read["result"]!.ToJsonString());
    }

    private static async Task<string> TypedAsync(RunAnswersWorld world, string[] command, string? attempt)
    {
        var (output, error) = (new StringWriter(), new StringWriter());
        var variables = attempt is null ? new Dictionary<string, string>() : new Dictionary<string, string> { [ExecutionEnvironment.AttemptIdVariable] = attempt };
        var exit = await CliApp.RunAsync(command, new CliEnvironment(output, error, world.Api.Paths, Variables: variables), Ct);
        Assert.True(exit == ExitCodes.Success, $"jason {string.Join(' ', command)} ended {exit}: {output}{error}");
        return output.ToString();
    }
}
