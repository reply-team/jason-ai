using Jason.Cli.CardsPlugin;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// Claude Code's program prints a folder's path as UTF-8, letters outside ASCII unescaped (a reading of the real program saw
/// the two bytes of a Cyrillic letter as they are), so its output is read as UTF-8: a path read in the console's code page
/// would never be this installation's folder. The row runs with this process's console on a legacy page, where a stream
/// read in the console's page shows, and the child prints a file's bytes as they are through the same door the program's
/// lines go through: <c>type</c> on Windows, <c>cat</c> elsewhere.
/// </summary>
[Collection(LegacyConsolePageCollection.Name)]
public sealed class ClaudeCodeProgramUtf8Tests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task What_the_program_prints_is_read_as_UTF8()
    {
        using var dir = new TempPaths();
        var line = "{\"readFromFolder\":\"C:\\\\data\\\\" + LegacyConsolePage.Text + "\\\\claude-code\\\\jason\"}";
        var file = Path.Combine(dir.Paths.Root, "answer.json");
        File.WriteAllBytes(file, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(line + "\n"));
        var (printer, arguments) = OperatingSystem.IsWindows()
            ? (Path.Combine(Environment.SystemDirectory, "cmd.exe"), new[] { "/d", "/c", "type", file })
            : ("/bin/cat", new[] { file });
        Assert.SkipUnless(File.Exists(printer), $"{printer} is not on this machine.");

        var result = await ClaudeCodePrograms.RunFoundAsync(new ClaudeCodeFound(printer, [], printer), arguments, TimeSpan.FromSeconds(20), Ct);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(line, result.StandardOutput.Trim());
    }
}
