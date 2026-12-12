using Jason.Runtime.Execution.Hosts;

namespace Jason.Runtime.Tests.Execution;

/// <summary>
/// Which file Codex itself is, from the file that starts it: the file, through every link to it, or where the npm
/// package's script starts it, the executable that script starts; and none where what it comes to is no executable
/// image, which is what a shell script, or a link to a package manager, comes to.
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

    /// <summary>
    /// A global install by npm, laid out as the packages of 0.177.1 make it: the script in <c>@openai/codex</c>
    /// (<c>bin/codex.js</c>, the package's only file but its readme and manifest), the executable in the platform package
    /// that npm places in that package's own <c>node_modules</c> (<c>@openai/codex-linux-x64</c>, whose files are all
    /// under <c>vendor/x86_64-unknown-linux-musl/</c>, the executable at <c>bin/codex</c> beside its <c>codex-resources</c>),
    /// and the command a person names, <c>&lt;prefix&gt;/bin/codex</c>, a link to the script. It is found, not refused.
    /// </summary>
    [Fact]
    public void An_npm_global_install_is_found_from_the_link_npm_puts_on_the_path()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A link is made without a right of its own off Windows alone.");
        var package = Path.Combine("lib", "node_modules", "@openai");
        File(package, "codex", "bin", "codex.js");
        var executable = File(
            package, "codex", "node_modules", "@openai", "codex-linux-x64", "vendor", "x86_64-unknown-linux-musl", "bin", "codex");
        File(
            package, "codex", "node_modules", "@openai", "codex-linux-x64", "vendor", "x86_64-unknown-linux-musl", "codex-resources", "bwrap");
        Directory.CreateDirectory(Path.Combine(_tree.Root, "bin"));
        var link = Path.Combine(_tree.Root, "bin", "codex");
        System.IO.File.CreateSymbolicLink(link, Path.Combine("..", "lib", "node_modules", "@openai", "codex", "bin", "codex.js"));

        Assert.Equal(Real(executable), CodexExecutable.Of(link, arm: false));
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

    /// <summary>
    /// The <c>codex</c> that pnpm and asdf place is a shell script: it is not Codex's own file, which a sandbox could read
    /// to start a command, so none is named.
    /// </summary>
    [Fact]
    public void A_file_that_is_no_executable_image_is_none()
    {
        var script = File("shims", "codex");
        System.IO.File.WriteAllText(script, "#!/bin/sh\n");

        Assert.Null(CodexExecutable.Of(script, arm: false));
    }

    /// <summary>
    /// Volta's <c>codex</c> is a link to <c>volta-shim</c> and mise's a link to <c>mise</c>, each an executable image of the
    /// manager and not Codex's own file, which the sandbox starts again by the path the system knows it by: neither is named,
    /// so the launch is refused before a child exists. Only an image whose file is named <c>codex</c> is Codex's own. This
    /// is the image alone; the link to it is the next test.
    /// </summary>
    [Theory]
    [Critical(Family.S6, "the image of a package manager is not taken for Codex's own, whose sandbox would start none")]
    [InlineData("volta-shim", ".volta", "bin")]
    [InlineData("mise", "mise", "bin")]
    public void The_image_of_a_manager_is_none(string manager, params string[] folder)
    {
        Assert.Null(CodexExecutable.Of(File([.. folder, manager]), arm: false));
    }

    /// <summary>The same through the link a manager places as <c>codex</c>, which is the form a person meets it in.</summary>
    [Theory]
    [Critical(Family.S6, "the link a package manager places as codex is not taken for Codex's own")]
    [InlineData("volta-shim", ".volta", "bin")]
    [InlineData("mise", "mise", "bin")]
    public void A_link_to_the_image_of_a_manager_is_none(string manager, params string[] folder)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A link is made without a right of its own off Windows alone.");
        var image = File([.. folder, manager]);
        var shims = Path.Combine(_tree.Root, "shims");
        Directory.CreateDirectory(shims);
        var link = Path.Combine(shims, "codex");
        System.IO.File.CreateSymbolicLink(link, image);

        Assert.Null(CodexExecutable.Of(link, arm: false));
    }

    /// <summary>
    /// A file whose name begins with <c>codex-</c> is Codex's own, as one named <c>codex</c> is: the two names Codex's own
    /// release gives its Linux executable, <c>codex-x86_64-unknown-linux-musl</c> and <c>codex-aarch64-unknown-linux-musl</c>,
    /// which its README sends a person to, and a versioned copy of it (<c>codex-0.177.1</c>), are found, not refused.
    /// </summary>
    [Theory]
    [InlineData("codex-x86_64-unknown-linux-musl")]
    [InlineData("codex-aarch64-unknown-linux-musl")]
    [InlineData("codex-0.177.1")]
    public void An_executable_whose_name_begins_with_codex_and_a_hyphen_is_found(string name)
    {
        var program = File("downloads", name);

        Assert.EndsWith(Path.Combine("downloads", name), CodexExecutable.Of(program, arm: false), StringComparison.Ordinal);
    }

    /// <summary>
    /// A name that is neither <c>codex</c> nor begins with <c>codex-</c> is not taken: a package manager's image, whose name
    /// is its own, and a file that only holds the word.
    /// </summary>
    [Theory]
    [InlineData("volta-shim")]
    [InlineData("mise")]
    [InlineData("codex.bak")]
    [InlineData("codexx")]
    [InlineData("my-codex")]
    public void An_executable_under_any_other_name_is_none(string name) =>
        Assert.Null(CodexExecutable.Of(File("downloads", name), arm: false));

    /// <summary>The file a program comes to is where its links lead, and the npm package's script comes to the executable it starts.</summary>
    [Fact]
    public void The_file_a_program_comes_to_is_named_whatever_it_is()
    {
        var versioned = File("downloads", "something-else");
        var script = File("codex", "bin", "codex.js");

        Assert.EndsWith(Path.Combine("downloads", "something-else"), CodexExecutable.CameTo(versioned, arm: false), StringComparison.Ordinal);
        Assert.EndsWith(Path.Combine("codex", "bin", "codex.js"), CodexExecutable.CameTo(script, arm: false), StringComparison.Ordinal);
        Assert.Null(CodexExecutable.CameTo(Path.Combine(_tree.Root, "nothing"), arm: false));
    }

    /// <summary>The same through a link: the file is the one the link leads to, and its name is what is judged, not the link's.</summary>
    [Fact]
    [Critical(Family.S6, "a link named codex is judged by the file it leads to, and the file is named")]
    public void A_link_named_codex_is_judged_by_the_file_it_leads_to()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A link is made without a right of its own off Windows alone.");
        var versioned = File("downloads", "codex-0.177.1");
        var other = File("downloads", "something-else");
        Directory.CreateDirectory(Path.Combine(_tree.Root, "bin"));
        var toVersioned = Path.Combine(_tree.Root, "bin", "codex");
        System.IO.File.CreateSymbolicLink(toVersioned, versioned);
        var toOther = Path.Combine(_tree.Root, "bin", "codex-link");
        System.IO.File.CreateSymbolicLink(toOther, other);

        Assert.EndsWith(Path.Combine("downloads", "codex-0.177.1"), CodexExecutable.Of(toVersioned, arm: false), StringComparison.Ordinal);
        Assert.Null(CodexExecutable.Of(toOther, arm: false));
        Assert.EndsWith(Path.Combine("downloads", "something-else"), CodexExecutable.CameTo(toOther, arm: false), StringComparison.Ordinal);
    }

    /// <summary>
    /// The standalone installer's layout: <c>~/.local/bin/codex</c> is a link to
    /// <c>~/.codex/packages/standalone/current/bin/codex</c>, where <c>current</c> is itself a link to a folder of
    /// <c>releases</c>, so the file is reached through a link on the way and is found, not refused.
    /// </summary>
    [Fact]
    [Critical(Family.S6, "the standalone installer's layout is found through its links, not refused")]
    public void The_standalone_installers_layout_is_found_through_a_linked_folder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A link is made without a right of its own off Windows alone.");
        var standalone = Path.Combine(".codex", "packages", "standalone");
        var executable = File(standalone, "releases", "0.177.1-x86_64-unknown-linux-musl", "bin", "codex");
        File(standalone, "releases", "0.177.1-x86_64-unknown-linux-musl", "codex-resources", "bwrap");
        Directory.CreateSymbolicLink(
            Path.Combine(_tree.Root, standalone, "current"), "releases" + Path.DirectorySeparatorChar + "0.177.1-x86_64-unknown-linux-musl");
        Directory.CreateDirectory(Path.Combine(_tree.Root, ".local", "bin"));
        var link = Path.Combine(_tree.Root, ".local", "bin", "codex");
        System.IO.File.CreateSymbolicLink(link, Path.Combine(_tree.Root, standalone, "current", "bin", "codex"));

        Assert.Equal(Real(executable), CodexExecutable.Of(link, arm: false));
        Assert.EndsWith(Path.Combine("0.177.1-x86_64-unknown-linux-musl", "bin", "codex"), CodexExecutable.Of(link, arm: false), StringComparison.Ordinal);
    }

    /// <summary>A file the npm package's script starts is held to the same rule as any other.</summary>
    [Fact]
    public void A_script_whose_executable_is_no_image_is_none()
    {
        var script = File("codex", "bin", "codex.js");
        System.IO.File.WriteAllText(File("codex", "vendor", "x86_64-unknown-linux-musl", "bin", "codex"), "#!/bin/sh\n");

        Assert.Null(CodexExecutable.Of(script, arm: false));
    }

    /// <summary>A link that leads to itself, or round a circle, has no end; past a bound of links there is none to name.</summary>
    [Fact]
    public void A_chain_of_links_with_no_end_is_none()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A link is made without a right of its own off Windows alone.");
        var one = Path.Combine(_tree.Root, "one");
        var two = Path.Combine(_tree.Root, "two");
        System.IO.File.CreateSymbolicLink(one, "two");
        System.IO.File.CreateSymbolicLink(two, "one");

        Assert.Null(CodexExecutable.Of(one, arm: false));
    }

    /// <summary>A chain of links as long as a system follows is followed.</summary>
    [Fact]
    public void A_chain_of_a_few_links_is_followed_to_its_file()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A link is made without a right of its own off Windows alone.");
        var file = File("codex", "bin", "codex");
        var previous = file;
        for (var at = 0; at < 10; at++)
        {
            var link = Path.Combine(_tree.Root, $"link{at}");
            System.IO.File.CreateSymbolicLink(link, previous);
            previous = link;
        }

        Assert.Equal(Real(file), CodexExecutable.Of(previous, arm: false));
    }

    /// <summary>The path with the temporary folder's own links followed: on macOS it is reached through one.</summary>
    private static string Real(string path) => CodexExecutable.Of(path, arm: false)!;

    /// <summary>What an executable image of a Linux system begins with.</summary>
    private static readonly byte[] Image = [0x7F, (byte)'E', (byte)'L', (byte)'F'];

    private string File(params string[] parts)
    {
        var path = Path.Combine([_tree.Root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, Image);
        return path;
    }
}
