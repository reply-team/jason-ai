using System.Text.RegularExpressions;

namespace Jason.Cli.Process;

/// <summary>
/// A server of Jason's cards seen from outside, as another process tells it apart: the carried executable, by its exact
/// path, started in the mode <c>mcp-server</c>, which Claude Code runs for each session open with Jason's plugin and which
/// holds no work. One definition, the Windows installer's (<c>desktop/installer/uninstall.nsh</c>, <c>JASON_CARRIED</c> and
/// <c>JASON_CARDS_MODE</c>): the installer ends such a server before it replaces the carried file, so
/// <c>jason update apply</c> does not refuse for one. The path is the caller's to compare, by the file the process runs;
/// this is the command line's half.
/// </summary>
public static partial class CardsServerProcess
{
    /// <summary>
    /// The command line of a server of the cards, matched case kept: the first word after the executable is
    /// <c>mcp-server</c>, as the C runtime splits a command line and the executable routes it, in the plain form only - the
    /// executable written whole in quotes, or with no quote and no blank in it; then spaces or tabs; <c>mcp-server</c>;
    /// then a space, a tab or the end. A command line written any other way is no server's, and neither is one that could
    /// not be read.
    /// </summary>
    public const string CommandLinePattern = @"^(?:\x22[^\x22]*\x22|[^\x22 \t]+)[ \t]+mcp-server(?:[ \t]|\z)";

    /// <summary>
    /// What <see cref="CommandLinePattern"/> is matched with: nothing that changes a match, as the installer's
    /// <c>-cmatch</c> matches it, case kept. Culture is named only so that no culture is read; with case kept it changes
    /// nothing.
    /// </summary>
    public const RegexOptions CommandLineOptions = RegexOptions.CultureInvariant;

    /// <summary>
    /// Whether <paramref name="commandLine"/> is a server of the cards' command line; null, a command line that could not
    /// be read, is not.
    /// </summary>
    public static bool IsCommandLine(string? commandLine) => commandLine is not null && CommandLine().IsMatch(commandLine);

    [GeneratedRegex(CommandLinePattern, CommandLineOptions)]
    private static partial Regex CommandLine();
}
