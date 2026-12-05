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
    /// Whether <paramref name="commandLine"/> is a server of the cards' command line: one the installer's test
    /// (<see cref="CommandLine"/>) passes and that holds no line break. Null, a command line that could not be read, is
    /// not. The installer's test reads only how a command line begins, so it passes a carriage return or a line feed
    /// inside the executable's path or among the arguments; the verb refuses either wherever it stands, which can only keep
    /// a refusal: a server Claude Code starts is given the executable's path, <c>mcp-server</c> and the data directory's
    /// path, and no path on Windows holds either character.
    /// </summary>
    public static bool IsCommandLine(string? commandLine) =>
        commandLine is not null && !commandLine.AsSpan().ContainsAny('\r', '\n') && CommandLine().IsMatch(commandLine);

    /// <summary>
    /// The installer's test of a server of the cards' command line, written as it writes it and matched as its
    /// <c>-cmatch</c> matches it, case kept: the first word after the executable is <c>mcp-server</c>, as the C runtime
    /// splits a command line and the executable routes it, in the plain form only - the executable written whole in quotes,
    /// or with no quote and no blank in it; then spaces or tabs; <c>mcp-server</c>; then a space, a tab or the end. Its
    /// start and its end are those of the command line, never of a line in it. Culture is named only so that none is read;
    /// with case kept it changes nothing.
    /// </summary>
    [GeneratedRegex(@"^(?:\x22[^\x22]*\x22|[^\x22 \t]+)[ \t]+mcp-server(?:[ \t]|\z)", RegexOptions.CultureInvariant)]
    internal static partial Regex CommandLine();
}
