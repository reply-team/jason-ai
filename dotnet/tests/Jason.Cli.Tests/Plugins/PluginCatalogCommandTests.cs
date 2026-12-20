using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Cli.Plugins;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Plugins;

/// <summary>
/// <c>jason plugin search</c> and <c>jason plugin info</c>: the plugin catalog, one file read from the address compiled into
/// this CLI or the one <c>--catalog</c> names, filtered on this machine. Every test reads a fixture: the catalog as the
/// store published it when these verbs were written, its own repository's address put out of the way, through a handler
/// that stands where the network would be, or through a server on the loopback interface.
/// </summary>
public sealed partial class PluginCatalogCommandTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TempPaths _paths = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    /// <summary>Every request the handler was sent, as it was sent.</summary>
    private readonly List<HttpRequestMessage> _requests = [];

    /// <summary>The headers of each request, read while the request was alive.</summary>
    private readonly List<string> _headers = [];

    public void Dispose() => _paths.Dispose();

    private static string Fixture() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Plugins", "Catalog", "catalog.json"));

    private FakeHandler Serving(string body, HttpStatusCode status = HttpStatusCode.OK) => new(request =>
    {
        _requests.Add(request);
        _headers.Add(string.Join("\n", request.Headers.Select(header => header.Key + ": " + string.Join(",", header.Value))));
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    });

    private Task<int> RunAsync(HttpMessageHandler handler, params string[] args) =>
        RunAsync(handler, variables: null, args);

    private Task<int> RunAsync(HttpMessageHandler handler, IReadOnlyDictionary<string, string>? variables, params string[] args) =>
        CliApp.RunAsync(args, new CliEnvironment(_out, _error, _paths.Paths, HttpHandler: handler, Variables: variables ?? new Dictionary<string, string>()), Ct);

    /// <summary>The verb with no handler standing in for the network: the CLI's own client, as a person's machine runs it.</summary>
    private Task<int> RunRealAsync(string[] args) =>
        CliApp.RunAsync(args, new CliEnvironment(_out, _error, _paths.Paths, Variables: new Dictionary<string, string>()), Ct);

    private JsonNode Printed() => JsonNode.Parse(_out.ToString())!;

    [Fact]
    public async Task Search_with_no_words_lists_every_entry_in_the_brief_form()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "search");

        Assert.Equal(ExitCodes.Success, exit);
        var printed = Printed();
        Assert.Equal("https://plugins.jasonharness.ai/catalog.json", (string?)printed["catalog"]);
        var plugins = printed["plugins"]!.AsArray();
        Assert.Equal(30, plugins.Count);
        Assert.All(plugins, entry => Assert.Equal(["id", "name", "state", "kind", "tags"], entry!.AsObject().Select(member => member.Key)));

        var forwarder = plugins.Single(entry => (string?)entry!["id"] == "journal-forwarder")!;
        Assert.Equal("Journal forwarder", (string?)forwarder["name"]);
        Assert.Equal("ready", (string?)forwarder["state"]);
        Assert.Equal("subscriber", (string?)forwarder["kind"]);
        Assert.Equal(["webhook", "logging"], forwarder["tags"]!.AsArray().Select(tag => (string?)tag));

        var apollo = plugins.Single(entry => (string?)entry!["id"] == "apollo")!;
        Assert.Equal("coming_soon", (string?)apollo["state"]);
        Assert.Equal(5, plugins.Count(entry => (string?)entry!["state"] == "ready"));
        Assert.Equal(25, plugins.Count(entry => (string?)entry!["state"] == "coming_soon"));

        var request = Assert.Single(_requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://plugins.jasonharness.ai/catalog.json", request.RequestUri!.AbsoluteUri);
    }

    /// <summary>
    /// The brief form is what an agent reads to know what the catalog holds, so it stays small: under two thousand tokens
    /// for the catalog as it is. Counted without a tokenizer and on the high side: every run of letters, every run of digits
    /// and every other character that is not a space is one token, where a model's tokenizer joins most of them.
    /// </summary>
    [Fact]
    public async Task The_brief_form_of_the_present_catalog_is_under_two_thousand_tokens()
    {
        await RunAsync(Serving(Fixture()), "plugin", "search");

        var brief = _out.ToString().Trim();
        var tokens = Tokens().Count(brief);
        TestContext.Current.TestOutputHelper?.WriteLine($"The brief form: {Encoding.UTF8.GetByteCount(brief)} bytes, {tokens} tokens counted on the high side.");
        Assert.InRange(tokens, 1, 1999);
    }

    [GeneratedRegex(@"[A-Za-z]+|[0-9]+|[^A-Za-z0-9\s]")]
    private static partial Regex Tokens();

    /// <summary>
    /// The person's words filter the catalog after it arrived and never travel: the one request is the catalog's own
    /// address, with no query, no body and no header that carries a word.
    /// </summary>
    [Fact]
    public async Task Words_filter_the_catalog_on_this_machine_and_never_reach_the_request()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "search", "CRM", "repl");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(["hubspot", "pipedrive", "salesforce"], Printed()["plugins"]!.AsArray().Select(entry => (string?)entry!["id"]));

        var request = Assert.Single(_requests);
        Assert.Equal("https://plugins.jasonharness.ai/catalog.json", request.RequestUri!.AbsoluteUri);
        Assert.Equal(string.Empty, request.RequestUri.Query);
        Assert.Null(request.Content);
        Assert.DoesNotContain("crm", _headers.Single(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("repl", _headers.Single(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("slack", new[] { "slack" })]
    [InlineData("LinkedIn", new[] { "heyreach", "lemlist", "reply" })]
    [InlineData("notifications", new[] { "discord", "matrix", "ntfy", "pushover", "resend-email", "slack", "teams", "telegram" })]
    [InlineData("nothing-of-the-kind", new string[0])]
    public async Task A_word_matches_an_entry_s_id_name_description_kind_category_or_tags_in_any_case(string word, string[] expected)
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "search", word);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(expected, Printed()["plugins"]!.AsArray().Select(entry => (string?)entry!["id"]));
    }

    /// <summary>Through a real socket: a catalog named by <c>--catalog</c> on this machine is the one file asked for.</summary>
    [Fact]
    public async Task A_catalog_named_by_its_option_is_read_from_there_and_nowhere_else()
    {
        using var store = new TempPaths();
        var directory = Path.Combine(store.Paths.Root, "store");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "catalog.json"), Fixture(), Ct);
        using var server = new LoopbackReleases(directory);

        var exit = await CliApp.RunAsync(
            ["plugin", "search", "telegram", "--catalog", server.Server + "/store/catalog.json"],
            new CliEnvironment(_out, _error, _paths.Paths, Variables: new Dictionary<string, string>()),
            Ct);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(["telegram"], Printed()["plugins"]!.AsArray().Select(entry => (string?)entry!["id"]));
        Assert.Equal(server.Server + "/store/catalog.json", (string?)Printed()["catalog"]);
        Assert.Equal(["GET /store/catalog.json"], server.Asked);
    }

    [Fact]
    public async Task Search_for_a_person_names_each_entry_with_its_state()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "search", "notifications", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var text = _out.ToString();
        Assert.Contains("8 of the 30 plugins in the catalog at https://plugins.jasonharness.ai/catalog.json match.", text, StringComparison.Ordinal);
        Assert.Contains("telegram  Telegram  notification, ready  (chat, mobile)", text, StringComparison.Ordinal);
        Assert.Contains("discord  Discord  notification, coming soon  (", text, StringComparison.Ordinal);
        Assert.Contains("jason plugin info <id>", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// For a person the list stands in the card's order: ready entries first, then Coming soon, then the rest, each group in
    /// the catalog's own order. The JSON keeps the catalog's order.
    /// </summary>
    [Fact]
    public async Task Search_for_a_person_lists_in_the_card_s_order_and_the_json_in_the_catalog_s()
    {
        var catalog = JsonNode.Parse(Fixture())!["plugins"]!.AsArray();
        var inCatalog = catalog.Select(entry => (Id: (string)entry!["id"]!, Availability: (string)entry["availability"]!)).ToList();
        var expected = inCatalog.Where(entry => entry.Availability == "installable")
            .Concat(inCatalog.Where(entry => entry.Availability == "coming-soon"))
            .Concat(inCatalog.Where(entry => entry.Availability is not "installable" and not "coming-soon"))
            .Select(entry => entry.Id)
            .ToList();
        Assert.NotEqual(expected, inCatalog.Select(entry => entry.Id));

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Fixture()), "plugin", "search", "--human"));
        var listed = _out.ToString().Split('\n')
            .Where(line => line.StartsWith("  ", StringComparison.Ordinal))
            .Select(line => line.Trim().Split("  ")[0])
            .ToList();
        Assert.Equal(expected, listed);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Fixture()), "plugin", "search"));
        Assert.Equal(inCatalog.Select(entry => entry.Id), Printed()["plugins"]!.AsArray().Select(entry => (string?)entry!["id"]));
    }

    [Fact]
    public async Task Info_on_a_ready_entry_says_how_it_is_installed()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "info", "journal-forwarder");

        Assert.Equal(ExitCodes.Success, exit);
        var printed = Printed();
        Assert.Equal("journal-forwarder", (string?)printed["id"]);
        Assert.Equal("ready", (string?)printed["state"]);
        Assert.Equal("1.9.0", (string?)printed["version"]);
        Assert.Equal("sha256:51db65380756347c600f018304c558c3b81152b415df51da10424cec46708a01", (string?)printed["digest"]);
        Assert.Equal("official", (string?)printed["source_type"]);
        Assert.Equal("jason plugin install journal-forwarder", (string?)printed["install_command"]);
        Assert.True((bool?)printed["capabilities"]!["http_any_granted_host"]);
        Assert.Equal(["JOURNAL_FORWARDER_URL", "JOURNAL_FORWARDER_TOKEN", "JOURNAL_FORWARDER_FILE"], printed["capabilities"]!["env"]!.AsArray().Select(name => (string?)name));
        Assert.Equal("https://plugins.jasonharness.ai/catalog.json", (string?)printed["catalog"]);
    }

    [Fact]
    public async Task Info_on_a_coming_soon_entry_names_it_as_planned_and_not_installable()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "info", "apollo");

        Assert.Equal(ExitCodes.Success, exit);
        var printed = Printed();
        Assert.Equal("coming_soon", (string?)printed["state"]);
        Assert.Equal("Builds an audience from Apollo's people search: preview the count, run the search, land the people in Jason.", (string?)printed["description"]);
        Assert.Null(printed["version"]);
        Assert.Null(printed["digest"]);
        Assert.Null(printed["install_command"]);
        Assert.Null(printed["capabilities"]);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Fixture()), "plugin", "info", "apollo", "--human"));
        Assert.Contains("Apollo (apollo) is coming soon: the Reply team plans it, and it cannot be installed yet.", _out.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A Coming soon entry has no package, so whatever the file says of one (a version, a digest, a licence, stars) is
    /// given neither in JSON nor to a person, as the catalog card does.
    /// </summary>
    [Fact]
    public async Task Info_on_a_coming_soon_entry_gives_no_package_field_whatever_the_file_says()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        var apollo = catalog["plugins"]!.AsArray().Single(entry => (string?)entry!["id"] == "apollo")!;
        apollo["version"] = "9.9.9";
        apollo["digest"] = "sha256:" + new string('a', 64);
        apollo["license"] = "MIT";
        apollo["stars"] = 4200;

        var exit = await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "apollo");

        Assert.Equal(ExitCodes.Success, exit);
        var printed = Printed();
        Assert.Equal("coming_soon", (string?)printed["state"]);
        Assert.Null(printed["version"]);
        Assert.Null(printed["digest"]);
        Assert.Null(printed["license"]);
        Assert.Null(printed["stars"]);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "apollo", "--human"));
        Assert.DoesNotContain("9.9.9", _out.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("MIT", _out.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Official in place of stars: a ready entry of Jason's own gives none; an outside author's gives the repository's.</summary>
    [Fact]
    public async Task Info_gives_no_stars_on_an_official_entry_and_an_outside_author_s_stars_on_theirs()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        var plugins = catalog["plugins"]!.AsArray();
        plugins.Single(entry => (string?)entry!["id"] == "journal-forwarder")!["stars"] = 4200;
        var slack = plugins.Single(entry => (string?)entry!["id"] == "slack")!;
        slack["sourceType"] = "community";
        slack["stars"] = 17;

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "journal-forwarder"));
        Assert.Equal("official", (string?)Printed()["source_type"]);
        Assert.Null(Printed()["stars"]);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "slack"));
        Assert.Equal(17, (int?)Printed()["stars"]);
    }

    [Fact]
    public async Task Info_for_a_person_on_a_ready_entry_names_the_install_line_and_what_it_asks_for()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "info", "telegram", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var text = _out.ToString();
        Assert.Contains("Telegram (telegram) is ready: jason plugin install telegram places it", text, StringComparison.Ordinal);
        Assert.Contains("Version ", text, StringComparison.Ordinal);
        Assert.Contains("It asks for: ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Info_on_an_id_the_catalog_does_not_list_is_refused_naming_search()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "info", "carrier-pigeon");

        Assert.Equal(ExitCodes.ApiError, exit);
        var error = Printed()["error"]!;
        Assert.Equal("plugin_not_in_catalog", (string?)error["code"]);
        Assert.False((bool?)error["retryable"]);
        Assert.Contains("carrier-pigeon", (string?)error["message"], StringComparison.Ordinal);
        Assert.Contains("jason plugin search", (string?)error["message"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("search")]
    [InlineData("info")]
    public async Task A_newer_schema_is_refused_in_plain_words(string verb)
    {
        var newer = Fixture().Replace("\"schemaVersion\": 2", "\"schemaVersion\": 3", StringComparison.Ordinal);

        var exit = await RunAsync(Serving(newer), verb == "info" ? ["plugin", "info", "slack"] : ["plugin", "search"]);

        Assert.Equal(ExitCodes.ApiError, exit);
        var error = Printed()["error"]!;
        Assert.Equal("plugin_catalog_newer", (string?)error["code"]);
        Assert.Equal(
            "The plugin catalog at https://plugins.jasonharness.ai/catalog.json is written in version 3 of its format, and this Jason reads version 2: a newer Jason reads it, and jason update check says whether one is out.",
            (string?)error["message"]);
    }

    [Theory]
    [InlineData("search")]
    [InlineData("info")]
    public async Task Offline_is_said_plainly(string verb)
    {
        var offline = new FakeHandler(_ => throw new HttpRequestException("No such host is known."));

        var exit = await RunAsync(offline, verb == "info" ? ["plugin", "info", "slack", "--human"] : ["plugin", "search", "--human"]);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(
            "Refused (plugin_catalog_unreachable): The plugin catalog at https://plugins.jasonharness.ai/catalog.json could not be reached: this machine may be offline. Nothing else needs the catalog: every other verb works as before. It can be tried again.",
            _out.ToString().Trim());
    }

    /// <summary>
    /// Through a real socket: a certificate this machine cannot trust is no machine offline. The refusal says what
    /// happened, in the same code as one that could not be reached, and names both places such a certificate comes from:
    /// the site, or a network between that intercepts secure connections.
    /// </summary>
    [Theory]
    [InlineData("search")]
    [InlineData("info")]
    public async Task A_certificate_that_cannot_be_trusted_is_said_as_such_and_not_as_offline(string verb)
    {
        using var server = new LoopbackTls(LoopbackTls.Answer.UntrustedCertificate);
        Assert.SkipWhen(HttpClient.DefaultProxy.GetProxy(server.Address) is not null, "A proxy in this environment takes loopback too, so the socket this row serves is never reached.");

        var exit = await RunRealAsync(verb == "info"
            ? ["plugin", "info", "slack", "--catalog", server.Address.ToString()]
            : ["plugin", "search", "--catalog", server.Address.ToString()]);

        Assert.Equal(ExitCodes.ApiError, exit);
        var error = Printed()["error"]!;
        Assert.Equal(PluginCatalogException.Unreachable, (string?)error["code"]);
        Assert.Equal(
            $"The plugin catalog at {server.Address} could not be read: it was answered with a certificate this machine does not trust, so nothing that came was read. Such a certificate comes from the site, or from a network between that intercepts secure connections, such as a public Wi-Fi's sign-in page. Nothing else needs the catalog: every other verb works as before.",
            (string?)error["message"]);
        Assert.DoesNotContain("offline", _out.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Through a real socket: a handshake the network closed, and an answer in plain text where a secure one was asked
    /// (a captive portal's page, say), are no certificate. They are said as a catalog that could not be reached, which
    /// sends the person to their own network, where the fault is.
    /// </summary>
    [Theory]
    [InlineData(LoopbackTls.Answer.PlainText)]
    [InlineData(LoopbackTls.Answer.Closed)]
    public async Task A_handshake_that_was_closed_or_answered_in_plain_text_is_said_as_not_reached(LoopbackTls.Answer answer)
    {
        using var server = new LoopbackTls(answer);
        Assert.SkipWhen(HttpClient.DefaultProxy.GetProxy(server.Address) is not null, "A proxy in this environment takes loopback too, so the socket this row serves is never reached.");

        var exit = await RunRealAsync(["plugin", "search", "--catalog", server.Address.ToString()]);

        Assert.Equal(ExitCodes.ApiError, exit);
        var error = Printed()["error"]!;
        Assert.Equal(PluginCatalogException.Unreachable, (string?)error["code"]);
        Assert.Equal(
            $"The plugin catalog at {server.Address} could not be reached: this machine may be offline. Nothing else needs the catalog: every other verb works as before.",
            (string?)error["message"]);
    }

    /// <summary>
    /// A secure connection that failed for a reason the handshake's own judgement of the certificate did not give — the
    /// transport closed under it, or a frame that was no TLS — is said as not reached, whatever the exception's shape.
    /// </summary>
    [Theory]
    [InlineData("io")]
    [InlineData("frame")]
    public async Task A_secure_connection_that_failed_without_a_certificate_judged_is_said_as_not_reached(string inner)
    {
        Exception cause = inner == "io"
            ? new IOException("Received an unexpected EOF or 0 bytes from the transport stream.")
            : new System.Security.Authentication.AuthenticationException("Cannot determine the frame size or a corrupted frame was received.");
        var failing = new FakeHandler(_ => throw new HttpRequestException(
            HttpRequestError.SecureConnectionError,
            "The SSL connection could not be established, see inner exception.",
            cause));

        var exit = await RunAsync(failing, "plugin", "search", "--human");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(
            "Refused (plugin_catalog_unreachable): The plugin catalog at https://plugins.jasonharness.ai/catalog.json could not be reached: this machine may be offline. Nothing else needs the catalog: every other verb works as before. It can be tried again.",
            _out.ToString().Trim());
    }

    [Fact]
    public async Task A_catalog_that_answers_an_error_status_is_unreachable()
    {
        var exit = await RunAsync(Serving("gone", HttpStatusCode.NotFound), "plugin", "search");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_unreachable", (string?)Printed()["error"]!["code"]);
        Assert.Contains("answered 404", (string?)Printed()["error"]!["message"], StringComparison.Ordinal);
        Assert.False((bool?)Printed()["error"]!["retryable"]);
    }

    [Fact]
    public async Task A_catalog_that_answers_a_server_error_may_be_asked_again()
    {
        var exit = await RunAsync(Serving("oops", HttpStatusCode.InternalServerError), "plugin", "search");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.True((bool?)Printed()["error"]!["retryable"]);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{\"schemaVersion\": 2}")]
    [InlineData("{\"schemaVersion\": 1, \"plugins\": []}")]
    [InlineData("{\"schemaVersion\": \"2\", \"plugins\": []}")]
    [InlineData("{\"schemaVersion\": 2, \"plugins\": {}}")]
    [InlineData("{\"schemaVersion\": 2, \"generatedAt\": 5, \"plugins\": []}")]
    [InlineData("{\"schemaVersion\": 2, \"plugins\": [], \"links\": {\"submit\": 5}}")]
    [InlineData("{\"schemaVersion\": 2, \"plugins\": [], \"links\": \"none\"}")]
    public async Task A_file_that_is_not_a_catalog_this_Jason_reads_is_refused(string body)
    {
        var exit = await RunAsync(Serving(body), "plugin", "search");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_invalid", (string?)Printed()["error"]!["code"]);
    }

    [Fact]
    public async Task A_catalog_longer_than_a_catalog_may_be_is_refused_rather_than_read()
    {
        var huge = "{\"schemaVersion\": 2, \"plugins\": [], \"padding\": \"" + new string('x', (int)PluginCatalog.MaxBytes) + "\"}";

        var exit = await RunAsync(Serving(huge), "plugin", "search");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_invalid", (string?)Printed()["error"]!["code"]);
    }

    /// <summary>An entry of an availability this Jason does not know is no Coming soon entry, and no ready one either.</summary>
    [Fact]
    public async Task An_availability_this_Jason_does_not_know_is_not_installable()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        catalog["plugins"]!.AsArray().Single(entry => (string?)entry!["id"] == "slack")!["availability"] = "retired";

        var exit = await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "slack");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal("not_installable", (string?)Printed()["state"]);
        Assert.Null(Printed()["install_command"]);
    }

    /// <summary>
    /// An outside author's ready entry is not placed by a command of this release: <c>plugin install</c> places only the
    /// packages the release publishes, so no install line is offered for it.
    /// </summary>
    [Fact]
    public async Task A_ready_entry_of_an_outside_author_offers_no_install_line()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        catalog["plugins"]!.AsArray().Single(entry => (string?)entry!["id"] == "slack")!["sourceType"] = "community";

        var exit = await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "slack");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal("ready", (string?)Printed()["state"]);
        Assert.Null(Printed()["install_command"]);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "slack", "--human"));
        Assert.Contains("is not one of Jason's own", _out.ToString(), StringComparison.Ordinal);
    }

    /// <summary>One entry the store's builder let through that is no entry is skipped and counted, and the rest answers.</summary>
    [Fact]
    public async Task A_malformed_entry_is_skipped_and_counted_and_the_rest_answers()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        var plugins = catalog["plugins"]!.AsArray();
        plugins.Add(JsonNode.Parse("{\"id\": \"Not An Id\", \"name\": \"X\", \"description\": \"d\", \"kind\": \"provider\", \"availability\": \"installable\", \"tags\": []}"));
        plugins.Add(JsonNode.Parse("{\"id\": \"nameless\"}"));
        plugins.Add(null);

        var exit = await RunAsync(Serving(catalog.ToJsonString()), "plugin", "search");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(30, Printed()["plugins"]!.AsArray().Count);
        Assert.Equal(3, (int?)Printed()["skipped"]);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "search", "--human"));
        Assert.Contains("3 entries it lists could not be read and were skipped", _out.ToString(), StringComparison.Ordinal);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "slack"));
    }

    /// <summary>
    /// A value of the wrong type in one entry, a null in one of its lists, or an element that is no object leaves that entry
    /// out, counted, and the rest answers: only the document's own fields refuse the whole file. An entry left out is no
    /// entry, so <c>plugin info</c> on it says the catalog does not list it, in either form, rather than failing.
    /// </summary>
    [Theory]
    [InlineData("stars", "\"12\"")]
    [InlineData("tags", "\"crm\"")]
    [InlineData("tags", "[null]")]
    [InlineData("operations", "[null]")]
    [InlineData("capabilities", "{\"http\": [null]}")]
    [InlineData("capabilities", "{\"env\": [\"TOKEN\", null]}")]
    [InlineData("capabilities", "{\"httpAnyGrantedHost\": null}")]
    [InlineData("capabilities", "{\"files\": \"yes\"}")]
    [InlineData("name", "7")]
    public async Task One_entry_with_a_value_it_cannot_hold_is_left_out_and_the_rest_answers(string field, string value)
    {
        var catalog = JsonNode.Parse(Fixture())!;
        catalog["plugins"]!.AsArray().Single(entry => (string?)entry!["id"] == "slack")![field] = JsonNode.Parse(value);

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "search"));
        Assert.Equal(29, Printed()["plugins"]!.AsArray().Count);
        Assert.Equal(1, (int?)Printed()["skipped"]);
        Assert.DoesNotContain(Printed()["plugins"]!.AsArray(), entry => (string?)entry!["id"] == "slack");

        foreach (var form in new[] { "--json", "--human" })
        {
            _out.GetStringBuilder().Clear();
            _error.GetStringBuilder().Clear();
            var args = form == "--human" ? new[] { "plugin", "info", "slack", "--human" } : ["plugin", "info", "slack"];
            Assert.Equal(ExitCodes.ApiError, await RunAsync(Serving(catalog.ToJsonString()), args));
            Assert.Contains("plugin_not_in_catalog", _out.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("cannot be null", _out.ToString() + _error.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>An element of the list that is no entry at all, a string or a number, is left out as a malformed entry is.</summary>
    [Fact]
    public async Task An_element_that_is_no_object_is_left_out_and_the_rest_answers()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        catalog["plugins"]!.AsArray().Add("slack");
        catalog["plugins"]!.AsArray().Add(12);

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "search"));
        Assert.Equal(30, Printed()["plugins"]!.AsArray().Count);
        Assert.Equal(2, (int?)Printed()["skipped"]);
    }

    /// <summary>
    /// An id listed twice cannot say which of the two entries is the plugin, so both are left out and counted, and every other
    /// entry answers; the file is not refused whole for it.
    /// </summary>
    [Fact]
    public async Task An_id_listed_twice_leaves_out_both_entries_and_the_rest_answers()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        var plugins = catalog["plugins"]!.AsArray();
        plugins.Add(plugins.Single(entry => (string?)entry!["id"] == "slack")!.DeepClone());

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "search"));
        Assert.Equal(29, Printed()["plugins"]!.AsArray().Count);
        Assert.Equal(2, (int?)Printed()["skipped"]);
        Assert.DoesNotContain(Printed()["plugins"]!.AsArray(), entry => (string?)entry!["id"] == "slack");
    }

    [Fact]
    public async Task A_catalog_with_no_malformed_entry_says_none_were_skipped()
    {
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Fixture()), "plugin", "search"));
        Assert.Equal(0, (int?)Printed()["skipped"]);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Fixture()), "plugin", "search", "--human"));
        Assert.DoesNotContain("skipped", _out.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The header counts every entry once: an availability this Jason does not know has its own count.</summary>
    [Fact]
    public async Task The_human_header_counts_an_entry_of_an_unknown_availability()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        catalog["plugins"]!.AsArray().Single(entry => (string?)entry!["id"] == "slack")!["availability"] = "retired";

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "search", "--human"));

        var header = _out.ToString().Split('\n')[0];
        Assert.Equal(
            "The catalog at https://plugins.jasonharness.ai/catalog.json lists 30 plugins: 4 ready, 25 coming soon, 1 not installable.",
            header.Trim());
    }

    /// <summary>
    /// The catalog is text from the web, and a human view prints it by the one rule it holds for a person's text
    /// (<see cref="Jason.Cli.Human.RenderText.Shown"/>): a control character in a name, a description, a tag, a link or what a
    /// package asks for, a right-to-left override and a line or paragraph separator reach a terminal as a mark that can be
    /// seen, never as themselves, or a line could be rewritten, reordered or split.
    /// </summary>
    [Fact]
    public async Task Catalog_text_is_shown_by_the_one_rule_for_a_person_s_text_in_human_form()
    {
        var catalog = JsonNode.Parse(Fixture())!;
        var slack = catalog["plugins"]!.AsArray().Single(entry => (string?)entry!["id"] == "slack")!;
        slack["name"] = "Sl\u001b[2Kack";
        slack["description"] = "Line one.\u001b[1A\u001b[2Kcoming soon \u202Ecod.exe\u2028second line";
        slack["author"] = "A\u001b]0;title\u0007";
        slack["category"] = "cat\u001bc";
        slack["tags"] = new JsonArray("t\u001b[31mag", "rtl\u202Egat");
        slack["url"] = "https://example.test/\u001b[8m";
        slack["version"] = "1.0.0\u001b[2J";
        slack["capabilities"]!["env"] = new JsonArray("TOKEN\u001b[0m");

        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "info", "slack", "--human"));
        var info = _out.ToString();
        Assert.All(new[] { '\u001b', '\u0007', '\u202E', '\u2028' }, character => Assert.DoesNotContain(character, info));
        Assert.Contains("Sl\uFFFD[2Kack", info, StringComparison.Ordinal);
        Assert.Contains("Line one.\uFFFD[1A\uFFFD[2Kcoming soon \uFFFDcod.exe\uFFFDsecond line", info, StringComparison.Ordinal);
        Assert.Contains("TOKEN\uFFFD[0m", info, StringComparison.Ordinal);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(catalog.ToJsonString()), "plugin", "search", "--human"));
        var listed = _out.ToString();
        Assert.All(new[] { '\u001b', '\u202E', '\u2028' }, character => Assert.DoesNotContain(character, listed));
        Assert.Contains("Sl\uFFFD[2Kack", listed, StringComparison.Ordinal);
        Assert.Contains("rtl\uFFFDgat", listed, StringComparison.Ordinal);
    }

    /// <summary>
    /// The catalog runs ahead of releases: an entry the store marks ready may be a package this release does not publish, so
    /// the install line says where it applies.
    /// </summary>
    [Fact]
    public async Task The_install_line_says_it_applies_where_this_release_publishes_the_plugin()
    {
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Fixture()), "plugin", "info", "telegram", "--human"));

        var text = Regex.Replace(_out.ToString(), @"\s+", " ");
        Assert.Contains("jason plugin install telegram places it where this release publishes it", text, StringComparison.Ordinal);
        Assert.Contains("jason update check says whether a newer release does", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://example.test/catalog.json")]
    [InlineData("ftp://example.test/catalog.json")]
    public async Task A_catalog_address_that_is_not_https_is_refused_before_any_request(string address)
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "search", "--catalog", address);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_insecure", (string?)Printed()["error"]!["code"]);
        Assert.Empty(_requests);
    }

    /// <summary>
    /// A chat of Jason Desktop runs these verbs without a card, so there they read only the address compiled in: an address
    /// a chat's agent chose would be a request to anywhere carrying whatever it put in the address.
    /// </summary>
    [Theory]
    [InlineData("JASON_CONFINED", "search")]
    [InlineData("JASON_CHAT_TURN", "search")]
    [InlineData("JASON_ATTEMPT_ID", "search")]
    [InlineData("JASON_CONFINED", "info")]
    [InlineData("JASON_CHAT_TURN", "info")]
    [InlineData("JASON_ATTEMPT_ID", "info")]
    public async Task In_a_chat_or_a_run_another_catalog_address_is_refused_before_any_request(string variable, string verb)
    {
        var chat = new Dictionary<string, string> { [variable] = variable == "JASON_ATTEMPT_ID" ? "att_01JBZ3X7Q9K2M4N6P8R0S2T4V6" : "1" };
        string[] args = verb == "search" ? ["plugin", "search"] : ["plugin", "info", "slack"];

        var exit = await RunAsync(Serving(Fixture()), chat, [.. args, "--catalog", "https://example.test/catalog.json"]);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal("plugin_catalog_option_refused", (string?)Printed()["error"]!["code"]);
        Assert.Contains(variable, (string?)Printed()["error"]!["message"], StringComparison.Ordinal);
        Assert.Empty(_requests);

        _out.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, await RunAsync(Serving(Fixture()), chat, args));
        Assert.Single(_requests);
    }

    [Fact]
    public async Task An_id_that_is_not_a_plugin_s_id_is_a_usage_error()
    {
        var exit = await RunAsync(Serving(Fixture()), "plugin", "info", "../slack");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Empty(_requests);
    }

    /// <summary>Each verb's help is its contract: where it reads from, that the words stay here, and what it never does.</summary>
    [Theory]
    [InlineData("search")]
    [InlineData("info")]
    public async Task Each_verb_s_help_says_where_it_reads_and_what_it_never_does(string verb)
    {
        await CliApp.RunAsync(["plugin", verb, "--help"], new CliEnvironment(_out, _error, _paths.Paths), Ct);

        var help = Regex.Replace(_out.ToString(), @"\s+", " ");
        Assert.Contains("https://plugins.jasonharness.ai/catalog.json", help, StringComparison.Ordinal);
        Assert.Contains("reads no settings", help, StringComparison.Ordinal);
        if (verb == "search")
        {
            Assert.Contains("asks the runtime nothing", help, StringComparison.Ordinal);
            Assert.Contains("never sent", help, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("In JSON it asks the runtime nothing; under --human it asks only plugin list", help, StringComparison.Ordinal);
            Assert.Contains("waits at most five seconds for it", help, StringComparison.Ordinal);
        }
    }

    /// <summary>The catalog's file is JSON a test can read: the fixture is the present catalog, thirty entries, five of them ready.</summary>
    [Fact]
    public void The_fixture_is_the_present_catalog()
    {
        using var document = JsonDocument.Parse(Fixture());
        Assert.Equal(2, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(30, document.RootElement.GetProperty("plugins").GetArrayLength());
    }

    // jason plugin info --human on a plugin that is placed here: it says so, with the version placed, and offers no
    // install; it names jason plugin update where the catalog lists a newer version than the one placed. What is placed
    // is what the runtime's plugin.list answers, asked under --human alone: the JSON keeps its shape and asks the
    // runtime nothing.
    private static readonly RuntimeDescriptor Live = new("v1", "0.52.4", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch);

    /// <summary>The operations the runtime was asked, in order.</summary>
    private readonly List<string> _asked = [];

    /// <summary>The catalog at its address, and a runtime at the descriptor's that lists <paramref name="placed"/> as loaded.</summary>
    private FakeHandler CatalogAndRuntime(params (string Id, string Version)[] placed) => new(request =>
    {
        if (request.RequestUri!.Host == "127.0.0.1")
        {
            _asked.Add(request.RequestUri.AbsolutePath);
            var plugins = new JsonArray([.. placed.Select(each => (JsonNode)new JsonObject
            {
                ["id"] = each.Id,
                ["version"] = each.Version,
                ["kind"] = "notification",
                ["status"] = "valid",
            })]);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new JsonObject { ["plugins"] = plugins }.ToJsonString(), Encoding.UTF8, "application/json"),
            };
        }

        _requests.Add(request);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Fixture(), Encoding.UTF8, "application/json") };
    });

    private string Said() => Regex.Replace(_out.ToString(), @"\s+", " ");

    [Fact]
    public async Task Info_for_a_person_on_a_placed_plugin_says_it_is_placed_with_its_version_and_offers_no_install()
    {
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(CatalogAndRuntime(("telegram", "1.0.0")), "plugin", "info", "telegram", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var text = Said();
        Assert.Contains("Telegram (telegram) is ready, and it is placed here: 1.0.0.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("jason plugin install", text, StringComparison.Ordinal);
        Assert.DoesNotContain("jason plugin update", text, StringComparison.Ordinal);
        Assert.Equal(["/v1/" + Operations.PluginList], _asked);
    }

    [Fact]
    public async Task Info_for_a_person_on_a_placed_plugin_older_than_the_catalog_s_names_the_update_line()
    {
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(CatalogAndRuntime(("journal-forwarder", "1.8.2")), "plugin", "info", "journal-forwarder", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var text = Said();
        Assert.Contains("Journal forwarder (journal-forwarder) is ready, and it is placed here: 1.8.2.", text, StringComparison.Ordinal);
        Assert.Contains(
            "The catalog lists 1.9.0: jason plugin update journal-forwarder brings it to what this release publishes, and jason update check says whether a newer release publishes more.",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("jason plugin install", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Info_for_a_person_on_a_plugin_that_is_not_placed_still_names_the_install_line()
    {
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(CatalogAndRuntime(("slack", "1.0.0")), "plugin", "info", "telegram", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var text = Said();
        Assert.Contains("Telegram (telegram) is ready: jason plugin install telegram places it where this release publishes it", text, StringComparison.Ordinal);
        Assert.Contains("It is not placed here.", text, StringComparison.Ordinal);
    }

    /// <summary>With no runtime to ask, what is placed is not known: the line says so, and the install line stays.</summary>
    [Fact]
    public async Task Info_for_a_person_with_no_runtime_says_what_is_placed_was_not_read_and_still_exits_0()
    {
        var exit = await RunAsync(CatalogAndRuntime(), "plugin", "info", "telegram", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var text = Said();
        Assert.Contains("jason plugin install telegram places it", text, StringComparison.Ordinal);
        Assert.Contains("Whether it is placed here was not read: no runtime answered; jason plugin list says it once one runs.", text, StringComparison.Ordinal);
        Assert.Empty(_asked);
    }

    /// <summary>The catalog at its address, and at the descriptor's a runtime that answers <paramref name="runtime"/>.</summary>
    private sealed class CatalogAnd(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> runtime) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.RequestUri!.Host == "127.0.0.1"
                ? runtime(request, cancellationToken)
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Fixture(), Encoding.UTF8, "application/json") });
    }

    private static Task<HttpResponseMessage> Answer(HttpStatusCode status, string body) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    /// <summary>A runtime that refused the descriptor's token is said as that, not as no runtime; the install line stays.</summary>
    [Fact]
    public async Task Info_for_a_person_says_a_refused_token_apart_from_no_runtime()
    {
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(new CatalogAnd((_, _) => Answer(HttpStatusCode.Unauthorized, "{}")), "plugin", "info", "telegram", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        var text = Said();
        Assert.Contains(
            "Whether it is placed here was not read: the runtime refused this installation's token; jason status checks the installation.",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("no runtime answered", text, StringComparison.Ordinal);
        Assert.Contains("jason plugin install telegram places it", text, StringComparison.Ordinal);
    }

    /// <summary>A descriptor this account may not read is said as that, and nothing is asked.</summary>
    [Fact]
    public async Task Info_for_a_person_says_a_descriptor_this_account_may_not_read_apart_from_no_runtime()
    {
        _paths.WriteDescriptor(Live);
        var file = _paths.Paths.DescriptorFile;
        var asked = 0;
        Deny(file, deny: true);
        try
        {
            var exit = await RunAsync(new CatalogAnd((_, _) => { asked++; return Answer(HttpStatusCode.OK, "{\"plugins\":[]}"); }), "plugin", "info", "telegram", "--human");

            Assert.Equal(ExitCodes.Success, exit);
            Assert.Contains(
                "Whether it is placed here was not read: the runtime's descriptor is there, but this account may not read it; jason status checks the installation.",
                Said(),
                StringComparison.Ordinal);
            Assert.Equal(0, asked);
        }
        finally
        {
            Deny(file, deny: false);
        }
    }

    private static void Deny(string file, bool deny)
    {
        if (OperatingSystem.IsWindows())
        {
            var info = new FileInfo(file);
            var security = info.GetAccessControl();
            var rule = new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                System.Security.AccessControl.FileSystemRights.ReadData,
                System.Security.AccessControl.AccessControlType.Deny);
            if (deny)
            {
                security.AddAccessRule(rule);
            }
            else
            {
                security.RemoveAccessRule(rule);
            }

            info.SetAccessControl(security);
        }
        else
        {
            File.SetUnixFileMode(file, deny ? UnixFileMode.None : UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>
    /// A runtime that took the request and holds it is waited for a few seconds, never the thirty an ordinary request is,
    /// and said as one that did not answer in time; the verb still answers what the catalog says.
    /// </summary>
    [Fact]
    public async Task Info_for_a_person_waits_a_held_runtime_a_few_seconds_and_says_it_did_not_answer_in_time()
    {
        _paths.WriteDescriptor(Live);
        var clock = new Doctor.PassingClock();

        var exit = await CliApp.RunAsync(
            ["plugin", "info", "telegram", "--human"],
            new CliEnvironment(_out, _error, _paths.Paths, HttpHandler: new CatalogAnd(async (_, held) =>
            {
                await Task.Delay(Timeout.Infinite, held);
                throw new InvalidOperationException("never answered");
            }), Variables: new Dictionary<string, string>(), Clock: clock),
            Ct);

        Assert.Equal(ExitCodes.Success, exit);
        var text = Said();
        Assert.Contains(
            "Whether it is placed here was not read: the runtime did not answer within 5 seconds; jason plugin list says it once it does.",
            text,
            StringComparison.Ordinal);
        Assert.Contains("jason plugin install telegram places it", text, StringComparison.Ordinal);
        Assert.Contains(TimeSpan.FromSeconds(5), clock.Waits);
    }

    /// <summary>A body that is JSON and no object, another server's on a stale descriptor's port say, is said as unreadable and never throws.</summary>
    [Theory]
    [InlineData("[1,2]")]
    [InlineData("\"plugins\"")]
    [InlineData("null")]
    [InlineData("not json")]
    [InlineData("{\"plugins\":7}")]
    public async Task Info_for_a_person_says_an_answer_it_cannot_read_and_still_exits_0(string body)
    {
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(new CatalogAnd((_, _) => Answer(HttpStatusCode.OK, body)), "plugin", "info", "telegram", "--human");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains(
            "Whether it is placed here was not read: the answer at the runtime's address could not be read; jason plugin list says why.",
            Said(),
            StringComparison.Ordinal);
    }

    /// <summary>The JSON keeps its shape, and asks the runtime nothing: what is placed is <c>plugin list</c>'s to answer.</summary>
    [Fact]
    public async Task Info_in_json_keeps_its_shape_and_asks_the_runtime_nothing()
    {
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(CatalogAndRuntime(("telegram", "1.0.0")), "plugin", "info", "telegram");

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Empty(_asked);
        Assert.Equal(
            [
                "catalog", "id", "name", "description", "state", "kind", "author", "source_type", "category", "tags", "version",
                "digest", "license", "stars", "repo", "path", "url", "operations", "capabilities", "install_command",
            ],
            Printed().AsObject().Select(member => member.Key));
        Assert.Equal("jason plugin install telegram", (string?)Printed()["install_command"]);
    }
}
