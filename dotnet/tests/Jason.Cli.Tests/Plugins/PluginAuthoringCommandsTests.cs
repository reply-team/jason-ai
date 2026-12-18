using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Tests.Commands;
using Jason.Cli.Plugins;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;

namespace Jason.Cli.Tests.Plugins;

/// <summary>
/// The three verbs an author uses: <c>plugin validate</c>, which sends <c>plugin.validate</c> for a folder, full; <c>plugin
/// new</c>, which writes a skeleton as a new folder in the plugins directory and asks the runtime nothing; and <c>plugin
/// submit</c>, which asks what <c>validate</c> asks and then opens, or prints, a form the catalog publishes, sending
/// nothing: <see cref="PluginSubmitCommandTests"/> holds it.
/// </summary>
public class PluginAuthoringCommandsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Validate_sends_the_folder_as_a_full_path()
    {
        using var cli = new CliRun(Validated("acme-crm"));
        var folder = Path.Combine(Path.GetTempPath(), "acme-crm");

        var exit = await cli.RunAsync("plugin", "validate", folder);

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.PluginValidate, JsonSerializer.Serialize(new { path = folder }));
    }

    [Fact]
    public async Task Validate_resolves_a_relative_folder_against_the_folder_it_runs_in()
    {
        using var cli = new CliRun(Validated("acme-crm"));
        var start = Path.Combine(Path.GetTempPath(), "work");

        var exit = await CliApp.RunAsync(["plugin", "validate", "acme-crm"], cli.Environment with { WorkingDirectory = start }, Ct);

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.PluginValidate, JsonSerializer.Serialize(new { path = Path.Combine(start, "acme-crm") }));
    }

    [Fact]
    public async Task Validate_prints_the_answer_and_human_mode_says_what_a_reload_would_load()
    {
        using var cli = new CliRun(Validated("acme-crm"));

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("plugin", "validate", Path.GetTempPath(), "--human"));

        Assert.Contains("acme-crm 0.1.0 (provider) passes the checks a reload makes: valid.", cli.Text, StringComparison.Ordinal);
        Assert.Contains("Digest: sha256:" + new string('a', 64), cli.Text, StringComparison.Ordinal);
        Assert.Contains("Nothing was loaded.", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Validate_exits_1_on_the_runtime_s_refusal()
    {
        using var cli = new CliRun(Invalid, status: HttpStatusCode.Conflict);

        var exit = await cli.RunAsync("plugin", "validate", Path.GetTempPath());

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Contains("plugin_invalid", cli.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task New_writes_the_skeleton_as_a_new_folder_in_the_plugins_directory_and_asks_the_runtime_nothing()
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("plugin", "new", "acme-crm");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(0, cli.Requests);
        var folder = cli.Environment.Paths.PluginPackageDirectory("acme-crm");
        var answer = JsonNode.Parse(cli.Text)!;
        Assert.Equal("acme-crm", (string?)answer["id"]);
        Assert.Equal(PluginTemplates.DefaultKind, (string?)answer["kind"]);
        Assert.Equal(folder, (string?)answer["directory"]);
        var written = answer["files"]!.AsArray().Select(file => (string)file!).ToArray();
        Assert.Contains("plugin.yaml", written);
        Assert.Contains("main.js", written);
        Assert.All(written, file => Assert.True(File.Exists(Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar))), file));
        var manifest = File.ReadAllText(Path.Combine(folder, "plugin.yaml"));
        Assert.Contains("id: acme-crm ", manifest, StringComparison.Ordinal);
        Assert.Contains("kind: provider", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain("yourname-", string.Concat(written.Select(file => File.ReadAllText(Path.Combine(folder, file)))), StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(cli.Environment.Paths.PluginsDirectory, ".staging-*"));
    }

    [Theory]
    [InlineData("notification")]
    [InlineData("subscriber")]
    [InlineData("provider")]
    public async Task New_writes_the_kind_named(string kind)
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("plugin", "new", "acme-" + kind, "--kind", kind));

        var manifest = File.ReadAllText(Path.Combine(cli.Environment.Paths.PluginPackageDirectory("acme-" + kind), "plugin.yaml"));
        Assert.Contains($"kind: {kind}", manifest, StringComparison.Ordinal);
    }

    /// <summary>
    /// A skeleton's homepage is the public repository the catalog's own templates name, a placeholder on github.com that
    /// <c>plugin submit</c> reads as the package's repository once the author puts their own name in it.
    /// </summary>
    [Theory]
    [InlineData("notification")]
    [InlineData("subscriber")]
    [InlineData("provider")]
    public void Each_skeleton_names_its_repository_on_github_as_its_homepage(string kind)
    {
        var manifest = PluginTemplates.Files(kind, "acme-" + kind).Single(file => file.Path == "plugin.yaml").Text;
        var homepage = System.Text.RegularExpressions.Regex.Match(manifest, @"(?m)^homepage: (?<url>\S+)").Groups["url"].Value;

        Assert.Equal($"https://github.com/yourname/jason-plugin-{kind}", Jason.Cli.Commands.PluginCommands.Repository(homepage));
    }

    /// <summary>
    /// What <c>plugin new</c> names by the id is the folder and the manifest's <c>id</c>, and its help says so; the name, the
    /// description, the homepage and the README stay the skeleton's placeholders, and the help says they are to be replaced.
    /// </summary>
    [Fact]
    public void New_s_help_says_what_the_id_names_and_what_is_a_placeholder()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var help = root.Subcommands.Single(command => command.Name == "plugin").Subcommands.Single(command => command.Name == "new").Description!;

        Assert.DoesNotContain("named by the id,", help, StringComparison.Ordinal);
        Assert.Contains("The id names the folder and the manifest's id", help, StringComparison.Ordinal);
        Assert.Contains("its name, description and homepage in plugin.yaml, and its README, are placeholders to replace with your own", help, StringComparison.Ordinal);
    }

    /// <summary>
    /// A skeleton written for an id keeps the placeholder name and README of its kind, so its README says, under its title,
    /// which parts carry the id and which are placeholders to replace before the package is submitted.
    /// </summary>
    [Theory]
    [InlineData("notification")]
    [InlineData("subscriber")]
    [InlineData("provider")]
    public void Each_skeleton_s_readme_says_its_name_homepage_and_readme_are_placeholders(string kind)
    {
        var readme = PluginTemplates.Files(kind, "acme-" + kind).Single(file => file.Path == "README.md").Text;
        var lines = readme.ReplaceLineEndings("\n").Split('\n');

        Assert.StartsWith("# ", lines[0], StringComparison.Ordinal);
        Assert.Equal(
            "The folder and the manifest's `id` carry this plugin's id, `acme-" + kind + "`. The name, the description and the "
            + "`homepage` in `plugin.yaml`, and this README, are placeholders: replace them with your own before you submit the plugin.",
            lines[2]);
    }

    [Fact]
    public async Task New_refuses_a_folder_that_is_there_and_changes_nothing_in_it()
    {
        using var cli = new CliRun();
        var folder = cli.Environment.Paths.PluginPackageDirectory("acme-crm");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "plugin.yaml"), "mine");

        var exit = await cli.RunAsync("plugin", "new", "acme-crm");

        Assert.Equal(ExitCodes.ApiError, exit);
        var error = JsonNode.Parse(cli.Text)!["error"]!;
        Assert.Equal("plugin_folder_exists", (string?)error["code"]);
        Assert.False((bool?)error["retryable"]);
        Assert.Contains("is there already", (string?)error["message"], StringComparison.Ordinal);
        Assert.Equal(["plugin.yaml"], Directory.GetFiles(folder).Select(Path.GetFileName));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(folder, "plugin.yaml")));
        Assert.Equal(0, cli.Requests);
    }

    /// <summary>
    /// The lines <c>plugin new</c> prints for a person to copy name the folder in double quotes, so a data directory under a
    /// home with a space in its name is still one argument when the line is pasted.
    /// </summary>
    [Fact]
    public async Task New_in_human_form_quotes_the_folder_in_the_line_it_suggests()
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("plugin", "new", "acme-crm", "--human"));

        var folder = cli.Environment.Paths.PluginPackageDirectory("acme-crm");
        Assert.Contains($"`jason plugin validate \"{folder}\"`", cli.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A link at the package's place whose target is gone is there all the same: it is refused as a folder that is there
    /// is, exit 1, and the link and the plugins directory are left as they were.
    /// </summary>
    [Fact]
    public async Task New_refuses_a_link_there_whose_target_is_gone_and_leaves_it()
    {
        using var cli = new CliRun();
        var folder = cli.Environment.Paths.PluginPackageDirectory("acme-crm");
        Directory.CreateDirectory(cli.Environment.Paths.PluginsDirectory);
        var gone = Path.Combine(cli.Environment.Paths.Root, "gone");
        Directory.CreateDirectory(gone);
        await FolderLinks.MakeAsync(folder, gone);
        Directory.Delete(gone);

        var exit = await cli.RunAsync("plugin", "new", "acme-crm");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_folder_exists", (string?)JsonNode.Parse(cli.Text)!["error"]!["code"]);
        Assert.NotNull(new DirectoryInfo(folder).LinkTarget);
        Assert.Equal([folder], Directory.EnumerateFileSystemEntries(cli.Environment.Paths.PluginsDirectory));
        Assert.Equal(0, cli.Requests);
    }

    [Theory]
    [InlineData("Acme")]
    [InlineData("acme_crm")]
    [InlineData("../acme")]
    public async Task New_refuses_an_id_no_manifest_could_carry(string id)
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("plugin", "new", id));
        Assert.False(Directory.Exists(cli.Environment.Paths.PluginsDirectory) && Directory.EnumerateFileSystemEntries(cli.Environment.Paths.PluginsDirectory).Any());
    }

    [Fact]
    public async Task New_refuses_a_kind_with_no_skeleton()
    {
        using var cli = new CliRun();

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("plugin", "new", "acme-crm", "--kind", "adapter"));
    }

    private const string Invalid =
        """{"error":{"code":"plugin_invalid","message":"The validation refuses this package: 1 problem(s), each one a reload gives it or one of the validation's own (a link, more than 1024 folders, a plugin.yaml over 1 MiB, an entry module under a hidden name). Nothing was loaded.","retryable":false,"details":[{"field":"acme-crm/plugin.yaml#colour","code":"unknown_field","message":"colour is not a field."}]}}""";

    private static string Validated(string id) => JsonSerializer.Serialize(
        new PluginDto(
            id,
            "0.1.0",
            PluginKind.Provider,
            "My provider",
            null,
            null,
            Path.Combine(Path.GetTempPath(), id),
            "sha256:" + new string('a', 64),
            new PluginContractsDto([1], [1], []),
            ["sender.list"],
            new PluginEntry("main.js", "invoke"),
            new PluginCapabilitiesDto(null, new ListCapabilityDto(["api.example.com"], []), null),
            new PluginLimitsDto(20000, 64),
            null,
            PluginStatus.Valid,
            []),
        JasonJson.Options);
}
