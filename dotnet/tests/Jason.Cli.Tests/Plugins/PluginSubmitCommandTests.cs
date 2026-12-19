using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Commands;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Contracts.Discovery;

namespace Jason.Cli.Tests.Plugins;

/// <summary>
/// <c>jason plugin submit</c>: what <c>plugin validate</c> asks, then the plugin store's catalog read as <c>plugin
/// search</c> reads it, and the form the catalog publishes handed to the browser or printed — the update form where the
/// catalog lists the package's id from the package's own repository, the submission form otherwise. Every test reads the
/// catalog fixture <c>plugin search</c> is tested on, whose forms are on <c>example.test</c>, through a handler that stands
/// where the runtime and the network would be; no test opens a browser.
/// </summary>
public sealed class PluginSubmitCommandTests : IDisposable
{
    private const string SubmitForm = "https://github.com/example-owner/jason-plugins/issues/new?template=submit-plugin.yml";
    private const string UpdateForm = "https://github.com/example-owner/jason-plugins/issues/new?template=update-plugin.yml";
    private const string Catalog = "https://plugins.jasonharness.ai/catalog.json";

    private static readonly RuntimeDescriptor Live = new("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TempPaths _paths = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    /// <summary>Every request sent, in order: the method and the address.</summary>
    private readonly List<string> _requests = [];

    public PluginSubmitCommandTests() => _paths.WriteDescriptor(Live);

    public void Dispose() => _paths.Dispose();

    private static string Fixture() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Plugins", "Catalog", "catalog.json"));

    /// <summary>The runtime answers <paramref name="validated"/>; any other address answers <paramref name="catalog"/>.</summary>
    private FakeHandler Serving(string validated, HttpStatusCode runtimeStatus = HttpStatusCode.OK, string? catalog = null, HttpStatusCode catalogStatus = HttpStatusCode.OK) => new(request =>
    {
        _requests.Add($"{request.Method} {request.RequestUri!.AbsoluteUri}");
        return request.RequestUri.Host == "127.0.0.1"
            ? new HttpResponseMessage(runtimeStatus) { Content = new StringContent(validated, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(catalogStatus) { Content = new StringContent(catalog ?? Fixture(), Encoding.UTF8, "application/json") };
    });

    private Task<int> RunAsync(HttpMessageHandler handler, params string[] args) => RunAsync(handler, null, null, args);

    private Task<int> RunAsync(HttpMessageHandler handler, Jason.Cli.Process.IUrlOpener? opener, IReadOnlyDictionary<string, string>? variables, params string[] args) =>
        CliApp.RunAsync(args, new CliEnvironment(_out, _error, _paths.Paths, HttpHandler: handler, Opener: opener, Variables: variables ?? new Dictionary<string, string>()), Ct);

    private JsonNode Printed() => JsonNode.Parse(_out.ToString())!;

    private static string Folder(string id) => Path.Combine(Path.GetTempPath(), id);

    [Fact]
    public async Task A_package_the_catalog_does_not_list_gets_the_submission_form_printed_and_nothing_is_opened()
    {
        var exit = await RunAsync(Serving(Validated("acme-crm")), "plugin", "submit", Folder("acme-crm"));

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(["POST http://127.0.0.1:5000/v1/" + Operations.PluginValidate, "GET " + Catalog], _requests);
        var printed = Printed();
        Assert.Equal("acme-crm", (string?)printed["id"]);
        Assert.Equal("sha256:" + new string('a', 64), (string?)printed["digest"]);
        Assert.Equal(Catalog, (string?)printed["catalog"]);
        Assert.Equal("submit", (string?)printed["form"]);
        Assert.Equal(SubmitForm, (string?)printed["address"]);
        Assert.False((bool)printed["opened"]!);
        Assert.Contains("Open the catalog's submission form in your browser: " + SubmitForm, _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://github.com/reply-team/jason-ai")]
    [InlineData("https://github.com/Reply-Team/jason-ai.git")]
    [InlineData("https://github.com/reply-team/jason-ai/")]
    public async Task A_listed_id_from_its_own_repository_gets_the_update_form_and_the_homepage_names_the_repository(string homepage)
    {
        var exit = await RunAsync(Serving(Validated("journal-forwarder", homepage)), "plugin", "submit", Folder("journal-forwarder"));

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal("update", (string?)Printed()["form"]);
        Assert.Equal(UpdateForm, (string?)Printed()["address"]);
        Assert.Contains("update form", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repo_names_the_repository_over_the_homepage()
    {
        var exit = await RunAsync(
            Serving(Validated("journal-forwarder", "https://example.com/docs")),
            "plugin", "submit", Folder("journal-forwarder"), "--repo", "https://github.com/reply-team/jason-ai");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(UpdateForm, (string?)Printed()["address"]);
    }

    [Fact]
    public async Task A_listed_id_from_another_repository_gets_the_submission_form_and_is_told_why()
    {
        var exit = await RunAsync(Serving(Validated("journal-forwarder", "https://github.com/someone/journal-forwarder")), "plugin", "submit", Folder("journal-forwarder"));

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(SubmitForm, (string?)Printed()["address"]);
        var error = _error.ToString();
        Assert.Contains("The catalog already lists 'journal-forwarder' from https://github.com/reply-team/jason-ai", error, StringComparison.Ordinal);
        Assert.Contains("this package is published in https://github.com/someone/journal-forwarder", error, StringComparison.Ordinal);
    }

    /// <summary>
    /// Where the catalog already lists the id and neither --repo nor the homepage names a repository, neither form is one the
    /// catalog would take: a submission of a listed id is refused there, and an update is only from the listing's own
    /// repository. So the verb hands out no form, opens nothing and exits 1 with a code of its own, saying to pass --repo.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("https://example.com/docs")]
    public async Task A_listed_id_with_no_repository_known_is_refused_and_opens_nothing(string? homepage)
    {
        var opener = new Link.HandingOpener();

        var exit = await RunAsync(Serving(Validated("journal-forwarder", homepage)), opener, null, "plugin", "submit", Folder("journal-forwarder"));

        Assert.Equal(ExitCodes.ApiError, exit);
        var error = Printed()["error"]!;
        Assert.Equal(PluginCommands.RepositoryUnknown, (string?)error["code"]);
        Assert.Equal("plugin_repository_unknown", PluginCommands.RepositoryUnknown);
        Assert.False((bool)error["retryable"]!);
        var message = (string?)error["message"];
        Assert.Contains("The catalog already lists 'journal-forwarder' from https://github.com/reply-team/jason-ai", message, StringComparison.Ordinal);
        Assert.Contains("--repo", message, StringComparison.Ordinal);
        Assert.DoesNotContain(SubmitForm, _out.ToString() + _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(UpdateForm, _out.ToString() + _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(opener.Urls);
    }

    /// <summary>
    /// The repository the catalog names is catalog text, said to the person as every other catalog text is, with a control
    /// character shown as the replacement character: in the refusal under --human, and in the warning on standard error.
    /// </summary>
    [Fact]
    public async Task The_repository_a_catalog_names_is_shown_with_no_control_character_in_the_refusal_and_the_warning()
    {
        var catalog = Fixture().Replace("\"repo\": \"https://github.com/reply-team/jason-ai\"", "\"repo\": \"https://github.com/reply-team/jason-ai\\u001b[31m\"", StringComparison.Ordinal);
        Assert.Contains("\\u001b[31m", catalog, StringComparison.Ordinal);

        var refused = await RunAsync(Serving(Validated("journal-forwarder"), catalog: catalog), "plugin", "submit", Folder("journal-forwarder"), "--human");

        Assert.Equal(ExitCodes.ApiError, refused);
        Assert.Contains("from https://github.com/reply-team/jason-ai\uFFFD[31m,", _out.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', _out.ToString() + _error.ToString());

        _out.GetStringBuilder().Clear();
        _error.GetStringBuilder().Clear();
        var warned = await RunAsync(Serving(Validated("journal-forwarder", "https://github.com/someone/journal-forwarder"), catalog: catalog), "plugin", "submit", Folder("journal-forwarder"));

        Assert.Equal(ExitCodes.Success, warned);
        Assert.Contains("from https://github.com/reply-team/jason-ai\uFFFD[31m,", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', _out.ToString() + _error.ToString());
    }

    /// <summary>
    /// A homepage that points into a repository's tree, as the manifests Jason's release publishes do
    /// (<c>https://github.com/&lt;owner&gt;/&lt;repo&gt;/tree/&lt;ref&gt;/&lt;path&gt;</c>), names that repository: such a package listed
    /// from it gets the update form.
    /// </summary>
    [Fact]
    public async Task A_homepage_in_a_repository_s_tree_names_the_repository_and_gets_the_update_form()
    {
        var exit = await RunAsync(
            Serving(Validated("journal-forwarder", "https://github.com/reply-team/jason-ai/tree/main/plugins/journal-forwarder")),
            "plugin", "submit", Folder("journal-forwarder"));

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal("update", (string?)Printed()["form"]);
        Assert.Equal(UpdateForm, (string?)Printed()["address"]);
    }

    [Fact]
    public async Task The_form_is_handed_to_the_opener_and_with_no_open_it_is_not()
    {
        var opener = new Link.HandingOpener();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Validated("acme-crm")), opener, null, "plugin", "submit", Folder("acme-crm")));
        Assert.Equal([SubmitForm], opener.Urls);
        Assert.True((bool)Printed()["opened"]!);

        _out.GetStringBuilder().Clear();
        var unopened = new Link.HandingOpener();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Validated("acme-crm")), unopened, null, "plugin", "submit", Folder("acme-crm"), "--no-open"));
        Assert.Empty(unopened.Urls);
        Assert.False((bool)Printed()["opened"]!);
    }

    [Fact]
    public async Task Human_mode_says_the_check_passed_which_form_and_that_nothing_was_sent()
    {
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Validated("acme-crm")), "plugin", "submit", Folder("acme-crm"), "--human"));

        var text = _out.ToString();
        Assert.Contains("acme-crm 0.1.0 passes the checks a reload makes.", text, StringComparison.Ordinal);
        Assert.Contains("Open the submission form: " + SubmitForm, text, StringComparison.Ordinal);
        Assert.Contains("nothing has been sent", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Under --human the form's address is said once, in the human text on standard output; the line on standard error that
    /// names it beside the JSON document is not written, whether the form was opened or only printed.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Human_mode_says_the_address_once(bool open)
    {
        var opener = new Link.HandingOpener();
        string[] args = open
            ? ["plugin", "submit", Folder("acme-crm"), "--human"]
            : ["plugin", "submit", Folder("acme-crm"), "--human", "--no-open"];

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Validated("acme-crm")), opener, null, args));

        var said = _out.ToString() + _error.ToString();
        Assert.Equal(1, said.Split(SubmitForm).Length - 1);
        Assert.Contains((open ? "Opened" : "Open") + " the submission form: " + SubmitForm, _out.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, _error.ToString());
    }

    [Fact]
    public async Task A_package_a_reload_would_refuse_opens_nothing_and_reads_no_catalog()
    {
        var opener = new Link.HandingOpener();

        var exit = await RunAsync(Serving(Invalid, HttpStatusCode.Conflict), opener, null, "plugin", "submit", Folder("acme-crm"));

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_invalid", (string?)Printed()["error"]!["code"]);
        Assert.Single(_requests);
        Assert.Empty(opener.Urls);
    }

    [Fact]
    public async Task A_runtime_that_cannot_be_asked_exits_3_and_reads_no_catalog()
    {
        File.Delete(_paths.Paths.DescriptorFile);
        var opener = new Link.HandingOpener();

        var exit = await RunAsync(Serving(Validated("acme-crm")), opener, null, "plugin", "submit", Folder("acme-crm"));

        Assert.Equal(ExitCodes.RuntimeUnavailable, exit);
        Assert.DoesNotContain(_requests, request => request.Contains(Catalog, StringComparison.Ordinal));
        Assert.Empty(opener.Urls);
    }

    [Fact]
    public async Task A_catalog_that_cannot_be_read_exits_1_and_opens_nothing()
    {
        var opener = new Link.HandingOpener();

        var exit = await RunAsync(Serving(Validated("acme-crm"), catalogStatus: HttpStatusCode.ServiceUnavailable), opener, null, "plugin", "submit", Folder("acme-crm"));

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_unreachable", (string?)Printed()["error"]!["code"]);
        Assert.Empty(opener.Urls);
    }

    [Theory]
    [InlineData("submit", "acme-crm", null)]
    [InlineData("update", "journal-forwarder", "https://github.com/reply-team/jason-ai")]
    public async Task A_catalog_that_publishes_no_https_form_exits_1_and_opens_nothing(string link, string id, string? homepage)
    {
        var catalog = JsonNode.Parse(Fixture())!;
        catalog["links"]![link] = "http://example.test/form";
        var opener = new Link.HandingOpener();

        var exit = await RunAsync(Serving(Validated(id, homepage), catalog: catalog.ToJsonString()), opener, null, "plugin", "submit", Folder(id));

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_invalid", (string?)Printed()["error"]!["code"]);
        Assert.Empty(opener.Urls);
    }

    [Fact]
    public async Task Catalog_names_the_catalog_it_reads()
    {
        var exit = await RunAsync(Serving(Validated("acme-crm")), "plugin", "submit", Folder("acme-crm"), "--catalog", "https://example.test/catalog.json");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal("GET https://example.test/catalog.json", _requests[^1]);
        Assert.Equal("https://example.test/catalog.json", (string?)Printed()["catalog"]);
    }

    /// <summary>
    /// As for <c>plugin search</c>: in a chat of Jason Desktop only the compiled catalog is read, and another is refused
    /// before any request. Inside a run the verb is refused whole (InsideARunTests).
    /// </summary>
    [Theory]
    [InlineData("JASON_CHAT_TURN")]
    public async Task In_a_chat_another_catalog_address_is_refused_before_any_request(string variable)
    {
        var chat = new Dictionary<string, string> { [variable] = variable == "JASON_ATTEMPT_ID" ? "att_01JBZ3X7Q9K2M4N6P8R0S2T4V6" : "1" };

        var exit = await RunAsync(Serving(Validated("acme-crm")), null, chat, "plugin", "submit", Folder("acme-crm"), "--catalog", "https://example.test/catalog.json");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_option_refused", (string?)Printed()["error"]!["code"]);
        Assert.Empty(_requests);
    }

    /// <summary>
    /// A turn that can only read and propose opens no page in the person's browser: under <c>JASON_CONFINED</c> the verb is
    /// refused as <c>ui</c> and <c>session</c> are, before the check, the catalog or the browser.
    /// </summary>
    [Fact]
    public async Task Confined_submit_is_refused_before_any_request_and_opens_nothing()
    {
        var opener = new Link.HandingOpener();

        var exit = await RunAsync(Serving(Validated("acme-crm")), opener, new Dictionary<string, string> { ["JASON_CONFINED"] = "1" }, "plugin", "submit", Folder("acme-crm"));

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(ConfinedVerbs.Sentence + Environment.NewLine, _error.ToString());
        Assert.Empty(_requests);
        Assert.Empty(opener.Urls);
    }

    /// <summary>
    /// Whatever a catalog says, the browser is handed only a repository's new-issue form on github.com,
    /// <c>https://github.com/&lt;owner&gt;/&lt;repository&gt;/issues/new</c> with its query, over https, on its own port and with no
    /// user in the address: any other page there (an app's consent page, a repository's settings) is no form this Jason
    /// opens or prints, and the verb exits 1.
    /// </summary>
    [Theory]
    [InlineData("https://github.com/login/oauth/authorize?client_id=an-app&scope=repo")]
    [InlineData("https://github.com/example-owner/jason-plugins/settings")]
    [InlineData("https://github.com/example-owner/jason-plugins/issues")]
    [InlineData("https://github.com/example-owner/jason-plugins/issues/new/choose")]
    [InlineData("https://github.com/example-owner/issues/new")]
    [InlineData("https://github.com/example-owner/jason-plugins/pulls/new?template=x")]
    [InlineData("https://github.com/example-owner/jason-plugins/issues/new#fragment")]
    [InlineData("https://github.com/example-owner/jason-plugins/issues/new/../../settings")]
    [InlineData("https://github.com/example%2Fowner/jason-plugins/issues/new")]
    [InlineData("https://github.com@evil.example/jason-plugins/issues/new")]
    [InlineData("https://someone@github.com/example-owner/jason-plugins/issues/new")]
    [InlineData("https://evil.example/jason-plugins/issues/new")]
    [InlineData("https://github.com.evil.example/jason-plugins/issues/new")]
    [InlineData("https://github.com:8443/example-owner/jason-plugins/issues/new")]
    [InlineData("https://gist.github.com/example-owner/form")]
    public async Task A_form_anywhere_but_github_com_is_neither_opened_nor_printed(string form)
    {
        var catalog = JsonNode.Parse(Fixture())!;
        catalog["links"]!["submit"] = form;
        var opener = new Link.HandingOpener();

        var exit = await RunAsync(Serving(Validated("acme-crm"), catalog: catalog.ToJsonString()), opener, null, "plugin", "submit", Folder("acme-crm"));

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_invalid", (string?)Printed()["error"]!["code"]);
        Assert.Empty(opener.Urls);
        Assert.DoesNotContain("evil.example", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://github.com/reply-team/jason-ai", "https://github.com/reply-team/jason-ai")]
    [InlineData("https://GitHub.com/Reply-Team/Jason-AI.git", "https://github.com/reply-team/jason-ai")]
    [InlineData(" https://github.com/reply-team/jason-ai/ ", "https://github.com/reply-team/jason-ai")]
    [InlineData("http://github.com/reply-team/jason-ai", null)]
    [InlineData("https://gitlab.com/reply-team/jason-ai", null)]
    [InlineData("https://github.com/reply-team", null)]
    [InlineData("https://github.com/reply-team/jason-ai/tree/main/plugins/x", "https://github.com/reply-team/jason-ai")]
    [InlineData("https://github.com/Reply-Team/Jason-AI/tree/v0.52.4/plugins/telegram/", "https://github.com/reply-team/jason-ai")]
    [InlineData("https://github.com/reply-team/jason-ai/tree/main", "https://github.com/reply-team/jason-ai")]
    [InlineData("https://github.com/reply-team/jason-ai/tree", null)]
    [InlineData("https://github.com/reply-team/jason-ai/tree//plugins/x", null)]
    [InlineData("https://github.com/reply-team/jason-ai/blob/main/README.md", null)]
    [InlineData("https://github.com/reply-team/jason-ai/issues/1", null)]
    [InlineData("https://github.com/reply-team/.git", null)]
    [InlineData("not an address", null)]
    [InlineData(null, null)]
    public void A_repository_is_compared_as_the_store_compares_it(string? named, string? compared) =>
        Assert.Equal(compared, PluginCommands.Repository(named));

    private const string Invalid =
        """{"error":{"code":"plugin_invalid","message":"The validation refuses this package: 1 problem(s), each one a reload gives it or one of the validation's own (a link, more than 1024 folders, a plugin.yaml over 1 MiB, an entry module under a hidden name). Nothing was loaded.","retryable":false,"details":[{"field":"acme-crm/plugin.yaml#colour","code":"unknown_field","message":"colour is not a field."}]}}""";

    private static string Validated(string id, string? homepage = null) => JsonSerializer.Serialize(
        new PluginDto(
            id,
            "0.1.0",
            PluginKind.Provider,
            "My provider",
            null,
            homepage,
            Folder(id),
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
