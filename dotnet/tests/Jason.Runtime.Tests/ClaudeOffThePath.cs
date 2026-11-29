using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Jason.Contracts.Api;
using Jason.Contracts.Hosts;
using Jason.Contracts.Programs;

namespace Jason.Runtime.Tests;

/// <summary>
/// Before any test of this assembly runs, every folder of the process's search path that holds Claude Code's program is
/// taken off it. A verb's body run in the test's own process looks the program up on that path, and every child a test
/// starts inherits it, the helpers that compose a child's search path composing theirs from it: so neither can find a
/// real <c>claude</c>, whatever verb a test types, and no test can register Jason's plugin in the Claude Code of whoever
/// runs the suite. The rule is held by the reach, not by a spelling.
/// </summary>
/// <remarks>
/// This file is linked into every test project that can reach the real environment (<c>Jason.Cli.Tests</c>,
/// <c>Jason.App.Tests</c> and this one), so the initializer runs in each assembly as it loads, and each holds the row
/// below in its own critical tier. A folder is dropped where the lookup the product uses finds the program in it, or where
/// it holds any file named for it, whatever its extension.
/// </remarks>
internal static class ClaudeOffThePath
{
    /// <summary>The word Claude Code's program is found by: the command word of its row in the table of hosts.</summary>
    public static string Word => AgentHosts.Of(AgentHostKind.ClaudeCode).CommandWord;

    /// <summary>Whether this assembly's search path was cleaned as it loaded, before any of its tests ran.</summary>
    public static bool Ran { get; private set; }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "A test assembly's own search path is cleaned before any of its tests can look a program up on it.")]
    internal static void TakeItOff()
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(path))
        {
            Environment.SetEnvironmentVariable("PATH", Cleaned(path, Environment.GetEnvironmentVariable("PATHEXT")));
        }

        Ran = true;
    }

    /// <summary><paramref name="path"/> with every folder that holds Claude Code's program taken out, in its order.</summary>
    public static string Cleaned(string path, string? pathExtensions) =>
        string.Join(Path.PathSeparator, path.Split(Path.PathSeparator).Where(folder => !Holds(folder, pathExtensions)));

    /// <summary>Whether a folder holds Claude Code's program: the product's lookup finds it there, or a file is named for it.</summary>
    public static bool Holds(string folder, string? pathExtensions)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        try
        {
            var one = new ProgramSearchPath(folder, OperatingSystem.IsWindows() ? pathExtensions : null);
            if (ProgramLookup.Find(Word, one, one).Outcome != ProgramLookupOutcome.NotFound)
            {
                return true;
            }

            return Directory.Exists(folder)
                && Directory.EnumerateFiles(folder, Word + "*").Any(file =>
                    string.Equals(Path.GetFileName(file), Word, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileNameWithoutExtension(file), Word, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}

/// <summary>The row each test assembly that links <see cref="ClaudeOffThePath"/> holds in its critical tier.</summary>
public sealed class ClaudeOffThePathTests
{
    [Fact]
    [Critical(Family.B9, "the suite can find no program of Claude Code's, so no test can register Jason's plugin with it")]
    public void The_lookup_the_product_uses_finds_no_program_of_Claude_Codes_on_this_process_search_path()
    {
        var path = new ProgramSearchPath(Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("PATHEXT") : null);

        var found = ProgramLookup.Find(ClaudeOffThePath.Word, path, path);

        Assert.True(ClaudeOffThePath.Ran, "This assembly's search path was not cleaned as it loaded: its module initializer did not run.");
        Assert.True(
            found.Outcome == ProgramLookupOutcome.NotFound,
            $"This test process's search path still finds Claude Code's program ({found.Outcome}: {found.File}), so a test could register Jason's plugin with it.");
    }

    /// <summary>The cleaning itself: a folder holding a file of the program's name goes, its neighbours stay, in their order.</summary>
    [Fact]
    public void A_folder_holding_the_program_is_taken_off_and_the_others_stay()
    {
        using var tree = new TempTree();
        var holding = Directory.CreateDirectory(Path.Combine(tree.Root, "holding")).FullName;
        File.WriteAllBytes(Path.Combine(holding, OperatingSystem.IsWindows() ? "claude.exe" : "claude"), [0]);
        var before = Directory.CreateDirectory(Path.Combine(tree.Root, "before")).FullName;
        var after = Directory.CreateDirectory(Path.Combine(tree.Root, "after")).FullName;

        var cleaned = ClaudeOffThePath.Cleaned(string.Join(Path.PathSeparator, before, holding, after), ".COM;.EXE;.BAT;.CMD");

        Assert.Equal(string.Join(Path.PathSeparator, before, after), cleaned);
    }
}
