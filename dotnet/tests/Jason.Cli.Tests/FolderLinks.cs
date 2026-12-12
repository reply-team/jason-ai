namespace Jason.Cli.Tests;

/// <summary>
/// A link to a folder, for a test that needs one. It stands in a file of its own, apart from any test that names the
/// session verb: a file that starts a process and holds that verb's word is refused by <c>NoTestClicksALinkTests</c>.
/// </summary>
internal static class FolderLinks
{
    /// <summary>A link to a folder: a junction on Windows, which asks for no privilege, and a symbolic link elsewhere.</summary>
    public static async Task<string> MakeAsync(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return link;
        }

        using var make = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe") { ArgumentList = { "/d", "/c", "mklink", "/J", link, target }, RedirectStandardOutput = true })!;
        await make.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, make.ExitCode);
        return link;
    }
}
