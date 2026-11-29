using Jason.Cli.CardsPlugin;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// How Claude Code's program is found and run: by the lookup every program Jason starts by name goes through, started by
/// its full path, its input closed and its wait bounded. Nothing here runs Claude Code: a lookup reads a folder of the
/// test's own, and a line is run by a system program that reads its input to its end.
/// </summary>
public class ClaudeCodeProgramTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Claude_Codes_program_is_named_by_the_full_path_the_search_path_gives()
    {
        using var dir = new TempPaths();
        var folder = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "bin")).FullName;
        var program = Path.Combine(folder, OperatingSystem.IsWindows() ? "claude.exe" : "claude");
        File.WriteAllBytes(program, [0]);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var (found, notFound) = ClaudeCodePrograms.Find(folder, ".COM;.EXE;.CMD");

        Assert.Null(notFound);
        Assert.NotNull(found);
        Assert.True(Path.IsPathFullyQualified(found.Program));
        Assert.Equal(program, found.Program);
        Assert.Empty(found.Launch);
    }

    [Fact]
    public void A_program_that_is_not_on_the_search_path_is_said_and_a_script_only_a_shell_could_start_is_refused()
    {
        using var dir = new TempPaths();
        var empty = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "empty")).FullName;
        var scripts = Directory.CreateDirectory(Path.Combine(dir.Paths.Root, "scripts")).FullName;
        File.WriteAllText(Path.Combine(scripts, "claude.bat"), "@echo off\n");

        var (none, notFound) = ClaudeCodePrograms.Find(empty, ".COM;.EXE;.BAT;.CMD");

        Assert.Null(none);
        Assert.Equal("Claude Code's program, claude, was not found on the search path.", notFound);
        if (OperatingSystem.IsWindows())
        {
            var (shell, refused) = ClaudeCodePrograms.Find(scripts, ".COM;.EXE;.BAT;.CMD");
            Assert.Null(shell);
            Assert.Contains("Jason starts programs, never shells", refused, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The set-up the Windows installer runs silently must never wait on a question of another program's: a program that
    /// reads its input to its end ends at once, since that input is closed as soon as it starts.
    /// </summary>
    [Fact]
    public async Task A_line_runs_with_its_input_closed_so_a_program_that_reads_it_ends()
    {
        var reader = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "sort.exe") : "/bin/cat";
        Assert.SkipUnless(File.Exists(reader), $"{reader} is not on this machine.");

        var result = await ClaudeCodePrograms.RunFoundAsync(new ClaudeCodeFound(reader, [], reader), [], TimeSpan.FromSeconds(20), Ct);

        Assert.False(result.TimedOut, "the program waited on an input that was never closed");
        Assert.False(result.NotStarted, result.StandardError);
        Assert.Equal(0, result.ExitCode);
    }

    /// <summary>
    /// A line that never ends is stopped at its bound, its tree with it, and answered as timed out, which the delivery calls
    /// refused: the set-up the Windows installer runs silently waits on another program no longer than the bound. The program
    /// here is a system one that waits on its own clock for ten minutes and reaches no network but the machine's own.
    /// </summary>
    [Fact]
    public async Task A_line_that_never_ends_is_stopped_at_its_bound()
    {
        var (waits, arguments) = OperatingSystem.IsWindows()
            ? (Path.Combine(Environment.SystemDirectory, "ping.exe"), new[] { "-n", "600", "127.0.0.1" })
            : ("/bin/sleep", new[] { "600" });
        Assert.SkipUnless(File.Exists(waits), $"{waits} is not on this machine.");
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = await ClaudeCodePrograms.RunFoundAsync(new ClaudeCodeFound(waits, [], waits), arguments, TimeSpan.FromSeconds(2), Ct);

        Assert.True(result.TimedOut, $"the line ended by itself: exit {result.ExitCode}");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"the wait lasted {watch.Elapsed}, past its bound");
    }
}
