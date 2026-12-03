using System.Globalization;
using System.Text;
using Jason.Contracts.Api;
using Jason.Prompt.Tests.Harness;

namespace Jason.Prompt.Tests;

/// <summary>
/// The feedback scenarios on a real agent host, several runs each, which pass when enough of them do: an agent's answer
/// varies from run to run, and one run proves little either way. Each run costs what the host charges, so it starts only
/// when a person asks (<see cref="PromptGate"/>), and it skips naming what is missing otherwise. Each scenario's report —
/// every run's commands, why a run failed, and what the agent answered — is written to a file of its own, and its path
/// and the runs' cost are printed.
/// </summary>
[Trait(PromptGate.Trait, PromptGate.Category)]
public sealed class RealRunTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Names => [.. Scenarios.Of("feedback").Select(scenario => scenario.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Each_feedback_scenario_passes_often_enough_on_a_real_agent(string name)
    {
        var gate = PromptGate.ForThisRun();
        Assert.SkipUnless(gate.Open, gate.Why);

        var runs = Setting(PromptGate.RunsKey, PromptGate.DefaultRuns);
        var pass = Setting(PromptGate.PassKey, PromptGate.DefaultPass);
        var hosts = new List<ClaudeCodeHost>();
        var result = await PromptRun.RunAsync(
            Scenarios.Named("feedback", name),
            _ =>
            {
                var host = ClaudeCodeHost.From(gate, Environment.GetEnvironmentVariable);
                hosts.Add(host);
                return host;
            },
            runs,
            AgentHostKind.ClaudeCode,
            Ct);

        var cost = hosts.Sum(host => host.Cost);
        var report = new StringBuilder(result.Report());
        report.AppendLine(CultureInfo.InvariantCulture, $"cost: {cost:0.0000} USD");
        foreach (var run in result.Runs)
        {
            for (var line = 0; line < run.Answers.Count; line++)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"run {run.Number}, line {line + 1} answered:\n{run.Answers[line]}\n");
            }
        }

        var folder = Environment.GetEnvironmentVariable(PromptGate.ResultsKey) is { Length: > 0 } named
            ? named
            : Path.Combine(Path.GetTempPath(), "jason-prompt-results");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{name}.txt");
        await File.WriteAllTextAsync(file, report.ToString(), Ct);
        TestContext.Current.SendDiagnosticMessage($"{name}: {result.Rate:P0} of {runs} runs passed, {cost:0.0000} USD; the report is {file}");

        Assert.True(result.Rate >= pass, $"{result.Report()}\nThe whole report, with what the agent answered: {file}");
    }

    private static int Setting(string key, int unset) =>
        int.TryParse(Environment.GetEnvironmentVariable(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : unset;

    private static double Setting(string key, double unset) =>
        double.TryParse(Environment.GetEnvironmentVariable(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 1 ? value : unset;
}
