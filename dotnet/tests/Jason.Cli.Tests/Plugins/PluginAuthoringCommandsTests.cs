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
/// submit</c>, which asks what <c>validate</c> asks and then opens, or prints, the catalog's submission form, sending nothing.
/// </summary>
public class PluginAuthoringCommandsTests
{
    private const string Form = "https://github.com/reply-team/jason-plugins/issues/new?template=submit-plugin.yml";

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

    [Fact]
    public async Task New_refuses_a_folder_that_is_there_and_changes_nothing_in_it()
    {
        using var cli = new CliRun();
        var folder = cli.Environment.Paths.PluginPackageDirectory("acme-crm");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "plugin.yaml"), "mine");

        var exit = await cli.RunAsync("plugin", "new", "acme-crm");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Contains("is there already", cli.Error.ToString(), StringComparison.Ordinal);
        Assert.Equal(["plugin.yaml"], Directory.GetFiles(folder).Select(Path.GetFileName));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(folder, "plugin.yaml")));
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

    [Fact]
    public async Task Submit_validates_then_prints_the_form_s_address_and_opens_nothing_without_an_opener()
    {
        using var cli = new CliRun(Validated("acme-crm"));
        var folder = Path.Combine(Path.GetTempPath(), "acme-crm");

        var exit = await cli.RunAsync("plugin", "submit", folder);

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(Operations.PluginValidate, JsonSerializer.Serialize(new { path = folder }));
        Assert.Equal(1, cli.Requests);
        var answer = JsonNode.Parse(cli.Text)!;
        Assert.Equal(Form, (string?)answer["address"]);
        Assert.False((bool)answer["opened"]!);
        Assert.Equal("acme-crm", (string?)answer["id"]);
        Assert.Equal("sha256:" + new string('a', 64), (string?)answer["digest"]);
        Assert.Contains(Form, cli.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Submit_hands_the_address_to_the_opener_and_with_no_open_does_not()
    {
        var opener = new Link.HandingOpener();
        using (var cli = new CliRun(Validated("acme-crm"), opener: opener))
        {
            Assert.Equal(ExitCodes.Success, await cli.RunAsync("plugin", "submit", Path.GetTempPath()));
            Assert.True((bool)JsonNode.Parse(cli.Text)!["opened"]!);
        }

        Assert.Equal([Form], opener.Urls);

        var unopened = new Link.HandingOpener();
        using var quiet = new CliRun(Validated("acme-crm"), opener: unopened);
        Assert.Equal(ExitCodes.Success, await quiet.RunAsync("plugin", "submit", Path.GetTempPath(), "--no-open"));
        Assert.Empty(unopened.Urls);
        Assert.Contains(Form, quiet.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Submit_opens_nothing_for_a_package_a_reload_would_refuse()
    {
        var opener = new Link.HandingOpener();
        using var cli = new CliRun(Invalid, status: HttpStatusCode.Conflict, opener: opener);

        var exit = await cli.RunAsync("plugin", "submit", Path.GetTempPath());

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Empty(opener.Urls);
        Assert.DoesNotContain(Form, cli.Text + cli.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Submit_says_the_runtime_could_not_be_asked_and_opens_nothing()
    {
        var opener = new Link.HandingOpener();
        using var cli = new CliRun(descriptor: false, opener: opener);

        var exit = await cli.RunAsync("plugin", "submit", Path.GetTempPath());

        Assert.Equal(ExitCodes.RuntimeUnavailable, exit);
        Assert.Empty(opener.Urls);
    }

    private const string Invalid =
        """{"error":{"code":"plugin_invalid","message":"A reload would refuse this package: 1 problem(s). Nothing was loaded.","retryable":false,"details":[{"field":"acme-crm/plugin.yaml#colour","code":"unknown_field","message":"colour is not a field."}]}}""";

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
