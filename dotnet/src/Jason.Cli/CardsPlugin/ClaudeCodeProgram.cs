using System.Text;
using Jason.Cli.Process;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Hosts;
using Jason.Contracts.Programs;
using OperatingSystemProcess = System.Diagnostics.Process;

namespace Jason.Cli.CardsPlugin;

/// <summary>Claude Code's own program as the search path answers for it: what is started, and what goes before the words.</summary>
/// <param name="Program">The file started, by its full path: the program itself, or for npm's shim the interpreter it names.</param>
/// <param name="Launch">What goes on the command line before Jason's words: empty for a program; for a shim the entry script, after the one node option it may carry.</param>
/// <param name="File">The file the name resolved to on the search path, as a person finds it in a listing.</param>
public sealed record ClaudeCodeFound(string Program, IReadOnlyList<string> Launch, string File);

/// <summary>
/// Claude Code's own program, the one way Jason writes into a host's configuration: Jason edits no file of Claude Code's,
/// it asks the program, and what the program writes, and where, is the program's.
/// </summary>
/// <remarks>
/// A seam, and one more whose null default is a refusal rather than the real thing (<see cref="CliEnvironment"/>): the
/// program writes the account's real configuration whatever home a test names, so a deployment in a test that found it
/// for itself would register Jason's plugin in the Claude Code of whoever ran the suite, where every session of theirs
/// loads it at its next start. Null registers nothing and says so; only <see cref="CliEnvironment.Default()"/> names this
/// machine's.
/// </remarks>
public interface IClaudeCodeProgram
{
    /// <summary>
    /// The program, looked up on <paramref name="searchPath"/> (this process's own where null) as Jason looks every program it
    /// starts by name up; or why none may be started: the second member is then the sentence that says so.
    /// </summary>
    (ClaudeCodeFound? Found, string? NotFound) Find(string? searchPath);

    /// <summary>One line of the program, its standard input closed, bounded by <paramref name="timeout"/>.</summary>
    Task<ProgramResult> RunAsync(ClaudeCodeFound program, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>The Claude Code programs this build knows how to make.</summary>
public static class ClaudeCodePrograms
{
    /// <summary>This machine's: the <c>claude</c> its search path gives, started through the one door every child goes through.</summary>
    public static IClaudeCodeProgram ForThisMachine() => MachineProgram.Instance;

    /// <summary>The word the program is found by: the command word of Claude Code's row in the table of hosts.</summary>
    public static string Word => AgentHosts.Of(AgentHostKind.ClaudeCode).CommandWord;

    /// <summary>
    /// The program found on <paramref name="searchPath"/> under <paramref name="pathExtensions"/>, by the lookup every program
    /// Jason starts by name is found by: an <c>.exe</c> or a <c>.com</c> on Windows first, else npm's shim read for the
    /// interpreter and the script it names; never a script through a shell.
    /// </summary>
    internal static (ClaudeCodeFound? Found, string? NotFound) Find(string? searchPath, string? pathExtensions)
    {
        var onPath = new ProgramSearchPath(searchPath, pathExtensions);
        var found = ProgramLookup.Find(Word, onPath, onPath);
        return found switch
        {
            { Outcome: ProgramLookupOutcome.Program or ProgramLookupOutcome.NpmShim, Path: { } path } => (new ClaudeCodeFound(path, found.Launch, found.File ?? path), null),
            { Outcome: ProgramLookupOutcome.ShellOnly, File: { } file } =>
                (null, $"Claude Code's program, {Word}, resolves only to {file}, {ProgramLookup.ShellScript}, so it was not run: {ProgramLookup.ProgramsNotShells}."),
            { Outcome: ProgramLookupOutcome.RefusedShim, File: { } file } =>
                (null, $"Claude Code's program, {Word}, resolves only to {file}, which {found.Refusal}, so it was not run."),
            _ => (null, $"Claude Code's program, {Word}, was not found on the search path."),
        };
    }

    /// <summary>
    /// One line of a program found: through the one door every child goes through, by its full path, with no window and no
    /// shell, its input closed at once and its wait bounded, its tree stopped past the bound.
    /// </summary>
    internal static async Task<ProgramResult> RunFoundAsync(ClaudeCodeFound program, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(arguments);

        // Its three streams UTF-8: the program prints a path as UTF-8 bytes, a letter outside ASCII unescaped, and a folder
        // read in the console's code page would never be this installation's. Its input closed at once: a set-up the Windows
        // installer runs silently must never wait on a question of another program's, and a closed input answers every
        // question with its end.
        var startInfo = ChildProcess.StartInfo(program.Program, ChildKind.SpeaksToJason);
        foreach (var argument in program.Launch.Concat(arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new OperatingSystemProcess { StartInfo = startInfo };
        try
        {
            ChildProcess.Start(process);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return new ProgramResult(-1, string.Empty, exception.Message, false, NotStarted: true);
        }

        try
        {
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // It ended before its input was closed, which closes it as well.
        }

        var output = new StringBuilder();
        var error = new StringBuilder();
        process.OutputDataReceived += (_, line) => Append(output, line.Data);
        process.ErrorDataReceived += (_, line) => Append(error, line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bound.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await ProgramRunners.StopAsync(() => process.Kill(entireProcessTree: true), process.WaitForExitAsync, ProgramRunners.StopGrace).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new ProgramResult(-1, output.ToString(), error.ToString(), true);
        }

        return new ProgramResult(process.ExitCode, output.ToString(), error.ToString(), false);
    }

    private static void Append(StringBuilder text, string? line)
    {
        if (line is not null)
        {
            text.AppendLine(line);
        }
    }

    private sealed class MachineProgram : IClaudeCodeProgram
    {
        public static MachineProgram Instance { get; } = new();

        public (ClaudeCodeFound? Found, string? NotFound) Find(string? searchPath) =>
            ClaudeCodePrograms.Find(
                searchPath ?? Environment.GetEnvironmentVariable("PATH"),
                OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("PATHEXT") : null);

        public Task<ProgramResult> RunAsync(ClaudeCodeFound program, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
            RunFoundAsync(program, arguments, timeout, cancellationToken);
    }
}
