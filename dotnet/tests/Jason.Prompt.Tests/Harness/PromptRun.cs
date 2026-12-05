using System.Globalization;
using System.Text;
using Jason.Contracts.Api;

namespace Jason.Prompt.Tests.Harness;

/// <summary>One run of a scenario: every command it ran, in order, what the agent answered each line, and the judgement.</summary>
public sealed record RunOutcome(int Number, IReadOnlyList<Invocation> Commands, IReadOnlyList<string> Answers, Judgement Judgement);

/// <summary>Every run of one scenario, and the share of them that passed.</summary>
public sealed record ScenarioResult(Scenario Scenario, string Host, IReadOnlyList<RunOutcome> Runs)
{
    public double Rate => Runs.Count == 0 ? 0 : (double)Runs.Count(run => run.Judgement.Passed) / Runs.Count;

    /// <summary>The result as a person reads it: the rate, then each run's commands and, for a run that failed, why.</summary>
    public string Report()
    {
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture, $"{Scenario.Name} ({Scenario.Behaviour}) on {Host}: {Runs.Count(run => run.Judgement.Passed)} of {Runs.Count} runs passed.");
        report.AppendLine(Scenario.Says);
        foreach (var run in Runs)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"run {run.Number}: {(run.Judgement.Passed ? "passed" : "failed")}");
            foreach (var command in run.Commands)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"  {command}");
            }

            foreach (var failure in run.Judgement.Failures)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"  ! {failure}");
            }
        }

        return report.ToString();
    }
}

public static class PromptRun
{
    /// <summary>
    /// Runs a scenario <paramref name="runs"/> times, each in an isolation of its own with the runtime pack deployed for the
    /// host and a host of its own: each of the person's lines is said in turn, the stand-in told which line it answers,
    /// and the commands are read from its record, with the tools the host refused and each answer, whole and by its last
    /// line, then judged.
    /// </summary>
    public static async Task<ScenarioResult> RunAsync(Scenario scenario, Func<int, IAgentHost> host, int runs, AgentHostKind skillsFor, CancellationToken ct)
    {
        var outcomes = new List<RunOutcome>();
        var id = string.Empty;
        for (var number = 1; number <= runs; number++)
        {
            using var isolation = Isolation.Create();
            await isolation.PlaceAsync(scenario);
            await isolation.DeployAsync(skillsFor, ct);
            var agent = host(number);
            id = agent.Id;

            var answers = new List<string>();
            var refused = new List<Invocation>();
            var said = new List<Invocation>();
            var ended = new List<Invocation>();
            var unread = new List<string>();
            for (var line = 1; line <= scenario.Lines.Count; line++)
            {
                isolation.SetLine(line);
                var turn = await agent.SayAsync(isolation, line, scenario.Lines[line - 1], ct);
                answers.Add(turn.Answer);
                refused.AddRange(turn.Refused);
                if (turn.Answer.Split('\n').Select(text => text.Trim()).LastOrDefault(text => text.Length > 0) is { } last)
                {
                    said.Add(new Invocation(line, Invocation.Said, [], turn.Answer));
                    ended.Add(new Invocation(line, Invocation.Answer, [last], null));
                }
                if (turn.Failure is { } failure)
                {
                    unread.Add($"line {line}: {failure}");
                }
            }

            var commands = isolation.Record().Concat(refused).Concat(said).Concat(ended).OrderBy(command => command.Line).ToList();
            var judgement = Judge.Of(scenario, commands);
            outcomes.Add(new RunOutcome(number, commands, answers, unread.Count == 0 ? judgement : new Judgement(false, [.. unread, .. judgement.Failures])));
        }

        return new ScenarioResult(scenario, id, outcomes);
    }
}
