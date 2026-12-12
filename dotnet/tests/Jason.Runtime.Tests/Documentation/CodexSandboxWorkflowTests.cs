using YamlDotNet.RepresentationModel;
using static Jason.Runtime.Tests.Documentation.Workflows;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// <c>codex-sandbox.yml</c>, which runs the proof of the Codex host with the Codex CLI itself: when it runs, decided by a
/// step run here over git repositories these tests build, and that it holds a token that only reads and no secret.
/// </summary>
public sealed class CodexSandboxWorkflowTests
{
    internal static readonly string[] Workflow = [".github", "workflows", "codex-sandbox.yml"];

    private const string Deciding = "Decide whether the Codex host is proven";

    private const string Ours = "acme/jason";

    [Theory]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "docs/plugins.md", false)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/Hosts/CodexHost.cs", true)]
    [InlineData("pull_request", "feature/another", "feature/the-change", Ours, "dotnet/tests/Jason.App.Tests/EndToEnd/CodexProofRun.cs", true)]
    [InlineData("pull_request", "main", "feature/the-change", Ours, ".github/workflows/codex-sandbox.yml", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Cli/Http/RuntimeClient.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Cli/Skills/HarnessLocator.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Contracts/Discovery/ExtractedLibraries.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/Hosts/LaunchEnvironment.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/Hosts/TomlText.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/Hosts/ProgramResolver.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Dispatch/AgentLaunchPlanner.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Contracts/Discovery/SelfExecutable.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/AiRoleCommand.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/AttemptTrace.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Contracts/Discovery/JasonPaths.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/tests/Jason.App.Tests/EndToEnd/RecordingProxy.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/OutputPump.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Runtime/Execution/TokenRedactor.cs", true)]
    [InlineData("pull_request", "release/0.15", "feature/the-change", Ours, "dotnet/src/Jason.Contracts/Plugins/Redactor.cs", true)]
    [InlineData("pull_request", "main", "release/0.15", Ours, "docs/plugins.md", true)]
    [InlineData("pull_request", "main", "release/0.15", "someone/jason", "docs/plugins.md", false)]
    [InlineData("pull_request", "main", "feature/the-change", Ours, "docs/plugins.md", false)]
    [InlineData("pull_request", "feature/another", "release/0.15", Ours, "docs/plugins.md", false)]
    [InlineData("workflow_dispatch", "", "", "", "docs/plugins.md", true)]
    public void It_runs_by_hand_on_a_change_of_the_host_or_its_proof_and_on_every_release(string @event, string into, string from, string repository, string path, bool runs) =>
        Assert.Equal(runs ? "run=true" : "run=false", Decide(@event, into, from, repository, path));

    /// <summary>The list the step reads names files the tree holds, so a file moved from under it is named here.</summary>
    [Fact]
    public void Every_file_whose_change_runs_it_is_in_the_tree()
    {
        var list = Step().Split("$proven = @(")[1].Split(")")[0].Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        Assert.NotEmpty(list);
        Assert.All(list, path => Assert.True(File.Exists(Path.Combine(RepositoryRoot(), path.Trim('\''))), $"{path} is not in the tree"));
    }

    /// <summary>
    /// The systems the page says the proof ran on are the images its matrix names, not labels that move: the page's "Proven
    /// with" sentence names Ubuntu and macOS by their versions, so those are the images' versions, and Windows, which it
    /// names as Windows 11 on Arm, is the image of that name, and the Windows without the sandbox, which the page does not name, is the floating label.
    /// </summary>
    [Fact]
    public void The_matrix_names_the_images_the_page_names()
    {
        var page = System.Text.RegularExpressions.Regex.Replace(Read(["docs", "execution-profiles.md"]), @"\s+", " ");
        var proven = System.Text.RegularExpressions.Regex.Match(page, @"Proven with Codex [\d.]+, the CLI itself running a role, in the run of December 2026, on Ubuntu (\d+\.\d+) \([^)]*\), macOS (\d+) \([^)]*\) and Windows (\d+) \w+ \(Arm\)\.");
        Assert.True(proven.Success, "The page's \"Proven with\" sentence is not of the shape this test reads.");
        var matrix = Mapping(Mapping(Mapping(Mapping(Parse(Read(Workflow)), "jobs"), "proof"), "strategy"), "matrix");
        var systems = Assert.IsType<YamlSequenceNode>(Node(matrix, "include")).Children.Cast<YamlMappingNode>()
            .ToDictionary(row => Scalar(row, "system")!, row => Scalar(row, "os")!, StringComparer.Ordinal);

        Assert.Equal($"ubuntu-{proven.Groups[1].Value}", systems["Linux"]);
        Assert.Equal($"macos-{proven.Groups[2].Value}", systems["macOS"]);
        Assert.Equal($"windows-{proven.Groups[3].Value}-arm", systems["Windows"]);
        Assert.Equal("windows-latest", systems["a Windows without the sandbox"]);
    }

    /// <summary>
    /// The two further passes of the proof, one with Windows PowerShell 5.1 the only shell on the search path and one with
    /// Codex installed by npm, are steps of the Windows leg alone, run against the build the first step made, and neither
    /// leg of another system or of the Windows without the sandbox runs them.
    /// </summary>
    [Fact]
    public void The_windows_leg_alone_runs_the_proof_again_with_powershell_5_1_and_with_codex_from_npm()
    {
        var steps = Steps(Mapping(Mapping(Parse(Read(Workflow)), "jobs"), "proof")).ToList();
        var passes = steps.Where(step => Scalar(step, "run")?.Contains("Test-CodexHost.ps1", StringComparison.Ordinal) == true).ToList();

        Assert.Equal(3, passes.Count);
        Assert.Null(Scalar(passes[0], "if"));
        foreach (var (pass, switchName) in new[] { (passes[1], "-WindowsPowerShellOnly"), (passes[2], "-Npm") })
        {
            Assert.Equal("matrix.system == 'Windows'", Scalar(pass, "if"));
            Assert.Contains($" {switchName}", Scalar(pass, "run"), StringComparison.Ordinal);
            Assert.Contains("-Jason $jason", Scalar(pass, "run"), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void It_holds_a_token_that_only_reads_and_no_secret_and_keeps_no_credential()
    {
        var text = Read(Workflow);
        var workflow = Parse(text);

        Assert.Equal(["pull_request", "workflow_dispatch"], Mapping(workflow, "on").Children.Keys.Select(key => key.ToString()));
        var jobs = Mapping(workflow, "jobs").Children.Values.Cast<YamlMappingNode>().ToList();
        Assert.All(jobs.Prepend(workflow), node =>
        {
            var grant = Assert.Single(Mapping(node, "permissions").Children);
            Assert.Equal("contents: read", $"{grant.Key}: {grant.Value}");
        });
        Assert.DoesNotContain("secrets.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("github.token", text, StringComparison.Ordinal);
        var checkouts = jobs.SelectMany(job => Steps(job)).Where(step => Scalar(step, "uses")?.StartsWith("actions/checkout@", StringComparison.Ordinal) == true).ToList();
        Assert.Equal(jobs.Count, checkouts.Count);
        Assert.All(checkouts, step => Assert.Equal("false", Scalar(Mapping(step, "with"), "persist-credentials")));
    }

    private static string Decide(string @event, string into, string from, string repository, string path)
    {
        using var tree = new GitTrees();
        var root = tree.NewDirectory("change");
        Git(root, "init", "--quiet");
        foreach (var file in new[] { "README.md", path })
        {
            GitTrees.Write(root, file, "changed\n");
            Git(root, "add", "-A");
            Git(root, "commit", "--quiet", "-m", "A change");
        }

        var output = Path.Combine(tree.Root, "output");
        var step = Path.Combine(tree.Root, "step.ps1");
        File.WriteAllText(step, $"Set-Location -LiteralPath '{root}'\n{Step()}");
        var (exit, stdout, stderr) = Script(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["EVENT"] = @event, ["BASE"] = into, ["HEAD"] = from, ["HEAD_REPOSITORY"] = repository, ["REPOSITORY"] = Ours,
                ["GITHUB_OUTPUT"] = output,
            },
            step);
        Assert.True(exit == 0, stdout + stderr);
        return File.ReadAllText(output).Trim();
    }

    private static string Step() =>
        Scalar(Assert.Single(Steps(Mapping(Mapping(Parse(Read(Workflow)), "jobs"), "decide")), step => Scalar(step, "name") == Deciding), "run")!;

    private static IEnumerable<YamlMappingNode> Steps(YamlMappingNode job) =>
        Assert.IsType<YamlSequenceNode>(Node(job, "steps")).Children.Cast<YamlMappingNode>();
}
