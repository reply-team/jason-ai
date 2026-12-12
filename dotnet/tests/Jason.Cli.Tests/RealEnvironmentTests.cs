using Jason.Cli;
using Jason.Contracts.Api;
using Jason.Contracts.Hosts;

namespace Jason.Cli.Tests;

/// <summary>
/// What the environment this program really runs with names, read member by member: building it starts nothing and writes
/// nothing. In a file of its own, which types no verb, by the pair rule that no file both names a verb that registers
/// something and reaches this environment (<see cref="CardsPlugin.NothingHereRegistersClaudeCodesPluginTests"/>).
/// </summary>
public class RealEnvironmentTests
{
    /// <summary>
    /// It names no version of its own, so a release compares its skills with itself and with nothing a caller handed in.
    /// The seam is for tests, which run at a development stamp and still have to say what a release does.
    /// </summary>
    [Fact]
    public void The_environment_this_program_really_runs_with_takes_its_version_from_the_build()
    {
        Assert.Null(CliEnvironment.Default().BuildVersion);

        using var dir = new TempPaths();
        Assert.Null(new CliEnvironment(new StringWriter(), new StringWriter(), dir.Paths).BuildVersion);
    }

    /// <summary>
    /// It names a remover. Without this, the uninstall seam's fail-closed default would be the answer every operator got,
    /// and the verb would refuse on every machine while every test passed.
    /// </summary>
    [Fact]
    public void The_environment_this_program_really_runs_with_names_a_remover() =>
        Assert.NotNull(CliEnvironment.Default().Removes);

    /// <summary>
    /// And a terminal starter, and on Windows a clipboard: without them a session link and the toast's Copy prompt button
    /// would refuse on every machine while every test passed.
    /// </summary>
    [Fact]
    public void The_environment_this_program_really_runs_with_names_a_terminal_starter_and_on_windows_a_clipboard()
    {
        var real = CliEnvironment.Default();

        Assert.NotNull(real.Terminals);
        if (OperatingSystem.IsWindows())
        {
            Assert.NotNull(real.Clipboard);
        }
    }

    /// <summary>
    /// And what the claim asks of a host before it starts one, by the same function: without it <c>jason status</c> would
    /// find nothing wrong on a machine where every role's work is refused, while every test passed.
    /// </summary>
    [Fact]
    public void The_environment_this_program_really_runs_with_asks_of_a_host_what_the_claim_asks() =>
        Assert.Equal((Func<AgentHostKind, string?>)HostSandbox.Problem, CliEnvironment.Default().HostProblem);
}
