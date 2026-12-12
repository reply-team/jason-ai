using System.Diagnostics;
using Jason.Contracts.Discovery;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// A command run where the person's home cannot be looked at, as in the sandbox an agent host runs a role's commands in,
/// with the data directory named in its environment: it asks the runtime, as anywhere else.
/// </summary>
public class HomeOutOfSightTests
{
    [Fact]
    public async Task A_command_whose_home_cannot_be_seen_still_asks_the_runtime()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not read the home from the environment.");
        using var tree = new TempTree();
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "jason.dll"), "workitem", "get", "wi_none" },
        };
        TestRuntimeEnvironment.Offline(start.Environment, tree.NewDirectory("data"));
        start.Environment["HOME"] = Path.Combine(tree.Root, "nowhere");

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.True(process.ExitCode == 3, $"exit {process.ExitCode}: {await output}{await error}");
    }
}
