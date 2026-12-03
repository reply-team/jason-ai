using System.Diagnostics;

namespace Jason.Prompt.Tests.Harness;

/// <summary>
/// An agent host one run talks to, one of the person's lines at a time. One instance is one run: it keeps the run's
/// conversation, and a line that starts a session of its own starts a new one.
/// </summary>
public interface IAgentHost
{
    /// <summary>The host's id, as Jason's table of hosts writes it, or <c>fake</c>.</summary>
    string Id { get; }

    Task<Turn> SayAsync(Isolation isolation, int line, PersonLine said, CancellationToken ct);
}

/// <summary>
/// What one line came back with: the agent's answer, kept for whoever reads a failed run, and the tools the host refused
/// it; and, where the host's answer does not say what a judgement needs, why, which fails the run.
/// </summary>
public sealed record Turn(string Answer, IReadOnlyList<Invocation> Refused, string? Failure = null);

/// <summary>
/// One command a fake agent runs: <c>jason</c> with these arguments and this standard input, or a tool it is refused; or,
/// where <see cref="Says"/> is given, a line of its answer, which runs nothing.
/// </summary>
public sealed record FakeCommand(IReadOnlyList<string> Args, string? Stdin = null, string? RefusedTool = null, string? Says = null);

/// <summary>
/// The agent the harness's own tests run: for each of the person's lines, the commands a test tells it to run, each run
/// for real through the stand-in found on the run's search path, in the run's environment and folder.
/// </summary>
public sealed class FakeAgent(IReadOnlyDictionary<int, FakeCommand[]> script) : IAgentHost
{
    public string Id => "fake";

    public async Task<Turn> SayAsync(Isolation isolation, int line, PersonLine said, CancellationToken ct)
    {
        var refused = new List<Invocation>();
        var answer = new List<string>();
        foreach (var command in script.GetValueOrDefault(line, []))
        {
            if (command.Says is { } says)
            {
                answer.Add(says);
                continue;
            }

            if (command.RefusedTool is { } tool)
            {
                refused.Add(new Invocation(line, Invocation.Tool, [tool, .. command.Args], null));
                continue;
            }

            await Child.RunAsync(isolation.Jason, command.Args, command.Stdin, isolation.Environment(), isolation.Work, TimeSpan.FromMinutes(1), ct);
        }

        return new Turn(string.Join("\n\n", answer), refused);
    }
}

/// <summary>A program started by its full path, with an environment that is the one given and nothing else.</summary>
public static class Child
{
    public sealed record Ended(int Exit, string Output, string Error);

    public static async Task<Ended> RunAsync(
        string path,
        IEnumerable<string> args,
        string? stdin,
        IReadOnlyDictionary<string, string> environment,
        string folder,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var start = new ProcessStartInfo(path)
        {
            WorkingDirectory = folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment.Clear();
        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{path} did not start.");
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.ReadToEndAsync(ct);
        if (stdin is not null)
        {
            await process.StandardInput.WriteAsync(stdin);
        }

        process.StandardInput.Close();

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{Path.GetFileName(path)} did not end within {timeout}.");
        }

        return new Ended(process.ExitCode, await output, await error);
    }
}
