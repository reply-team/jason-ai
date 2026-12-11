using Jason.Runtime.Execution.Hosts;

namespace Jason.Runtime.Tests.Execution;

/// <summary>
/// Which file Codex itself is, from the file that starts it: the file, through every link to it, or where the npm
/// package's script starts it, the executable that script starts.
/// </summary>
public sealed class CodexExecutableTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    public void A_program_that_is_no_script_is_itself()
    {
        var program = File("codex", "bin", "codex");

        Assert.EndsWith(Path.GetRelativePath(_tree.Root, program), CodexExecutable.Of(program, arm: false), StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_to_the_file_and_one_to_a_folder_above_it_are_followed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A link is made without a right of its own off Windows alone.");
        var program = File("releases", "1", "bin", "codex");
        Directory.CreateSymbolicLink(Path.Combine(_tree.Root, "current"), Path.Combine("releases", "1"));
        var link = Path.Combine(_tree.Root, "codex");
        System.IO.File.CreateSymbolicLink(link, Path.Combine("current", "bin", "codex"));

        Assert.Equal(Real(program), CodexExecutable.Of(link, arm: false));
    }

    /// <summary>The npm package's script starts the executable of the package for this machine, found as Node finds a package.</summary>
    [Theory]
    [InlineData(false, "codex-linux-x64", "x86_64-unknown-linux-musl", "node_modules/@openai/codex/node_modules")]
    [InlineData(false, "codex-linux-x64", "x86_64-unknown-linux-musl", "node_modules")]
    [InlineData(true, "codex-linux-arm64", "aarch64-unknown-linux-musl", "node_modules")]
    public void The_npm_packages_script_is_the_executable_it_starts(bool arm, string package, string target, string under)
    {
        var script = File("node_modules", "@openai", "codex", "bin", "codex.js");
        var executable = File([.. under.Split('/'), "@openai", package, "vendor", target, "bin", "codex"]);

        Assert.Equal(Real(executable), CodexExecutable.Of(script, arm));
    }

    [Fact]
    public void A_script_whose_executable_is_in_its_own_package_is_that_executable()
    {
        var script = File("codex", "bin", "codex.js");
        var executable = File("codex", "vendor", "x86_64-unknown-linux-musl", "bin", "codex");

        Assert.Equal(Real(executable), CodexExecutable.Of(script, arm: false));
    }

    [Fact]
    public void A_script_with_no_executable_and_a_file_that_is_not_there_are_none()
    {
        Assert.Null(CodexExecutable.Of(File("codex", "bin", "codex.js"), arm: false));
        Assert.Null(CodexExecutable.Of(Path.Combine(_tree.Root, "nothing"), arm: false));
    }

    /// <summary>The path with the temporary folder's own links followed: on macOS it is reached through one.</summary>
    private static string Real(string path) => CodexExecutable.Of(path, arm: false)!;

    private string File(params string[] parts)
    {
        var path = Path.Combine([_tree.Root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, "");
        return path;
    }
}
