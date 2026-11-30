using Jason.Cli;

namespace Jason.App.Tests.Uninstall;

/// <summary>
/// The deployment the uninstall round trip removes, typed here rather than beside the round trip: that file reaches the real
/// executable, and by the pair rule no file both names a verb that registers Claude Code's plugin and reaches the real
/// environment (<c>NothingHereRegistersClaudeCodesPluginTests</c>). This one is handed the round trip's own environment, with
/// no program of Claude Code's in it, and a harness root of its own named with <c>--root</c>.
/// </summary>
internal static class RoundTripDeployment
{
    public static Task<int> InstallSkillsAsync(CliEnvironment machine, string source, string harness, CancellationToken cancellationToken) =>
        CliApp.RunAsync(["skills", "install", "--source", source, "--root", harness], machine, cancellationToken);
}
