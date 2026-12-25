using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Ui;
using Jason.Runtime.Api;
using Jason.Runtime.Campaigns;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Hosting;
using Jason.Runtime.Persistence;
using Jason.Runtime.Ui;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// The page for a program of your own that calls the runtime, held to the runtime it describes: every operation it names
/// is one the runtime has and every one the runtime has is listed, every path it names is in the tree, what it says a UI
/// build is matches what the runtime serves, and what it quotes of the descriptor and of a refusal is what a running
/// runtime writes.
/// </summary>
[Pages]
public partial class RuntimeApiDocTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] FileExtensions = ["json", "md", "html", "yaml", "js", "txt", "zip"];

    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Every_operation_the_page_names_is_one_the_runtime_has()
    {
        var unknown = Named(Page()).Except(Published(), StringComparer.Ordinal).ToList();

        Assert.True(unknown.Count == 0, $"docs/runtime-api.md names operations the runtime does not have: {string.Join(", ", unknown)}");
    }

    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_lists_every_operation_the_runtime_has()
    {
        var listed = Named(Section(Page(), "## What `/v1/` holds")).ToHashSet(StringComparer.Ordinal);
        var missing = Published().Where(operation => !listed.Contains(operation)).ToList();

        Assert.True(missing.Count == 0, $"docs/runtime-api.md does not list: {string.Join(", ", missing)}");
    }

    /// <summary>
    /// The register's section says how far one entry reaches, so a caller who holds a company's domain knows the register
    /// does not take it for its addresses.
    /// </summary>
    [Fact]
    public void The_page_says_one_entry_of_the_register_stops_one_value()
    {
        var section = System.Text.RegularExpressions.Regex.Replace(Section(Page(), "### `suppression`"), @"\s+", " ");

        Assert.Contains("One entry stops one value of one channel: one email address, one phone number, one profile. A whole domain is not something the register holds", section, StringComparison.Ordinal);
        Assert.Contains("A channel that is none of `email`, `phone`, `whatsapp` and `linkedin`, and that no contact here has, is refused at `channel` with the code `unknown`, since an entry there would stop nobody; a pair the register already holds is still answered.", section, StringComparison.Ordinal);
    }

    /// <summary>
    /// Every reason a read names no reply is on the page by the code the runtime refuses it with, so a caller who is refused
    /// finds what to do about it there.
    /// </summary>
    [Fact]
    public void The_page_names_each_code_a_read_that_names_no_reply_is_refused_with()
    {
        var section = Flat(Section(Page(), "### `reply`"));

        string[] codes =
        [
            DomainErrors.ReadNotAConversation().Code,
            DomainErrors.ReadNotSucceeded("wi_1", WorkItemStatus.Failed).Code,
            DomainErrors.ReadNotWhole("wi_1").Code,
            DomainErrors.ReadNamesNoReply("wi_1").Code,
        ];
        Assert.All(codes, code => Assert.Contains($"`{code}`,", section, StringComparison.Ordinal));
        Assert.Contains("[conversation.get](contracts/operations/conversation.get.md)", section, StringComparison.Ordinal);
    }

    /// <summary>
    /// What takes a read for an address, and what takes an entry's id, is on the page with the code each is refused with, and
    /// the page says of what stands in place of a channel and a value that it stands there alone.
    /// </summary>
    [Fact]
    public void The_page_says_where_a_read_names_an_address_and_an_id_an_entry_and_the_codes_they_are_refused_with()
    {
        var contacts = Flat(Section(Page(), "### `contact`"));
        var register = Flat(Section(Page(), "### `suppression`"));

        Assert.Contains($"One whose reply came from no address of its channel is a 400 `{DomainErrors.ReadNamesNoAddress("wi_1").Code}`", contacts, StringComparison.Ordinal);
        Assert.Contains("one whose reply has a moment that makes no name, at `read` (`too_long`, `invalid`)", contacts, StringComparison.Ordinal);
        Assert.Contains("the provider gives the writer by no address the channel's rule takes, but by a name, by another text or not at all", contacts, StringComparison.Ordinal);
        Assert.Contains("gives the writer by no address the channel's rule takes, but by a name, by another text or not at all", DomainErrors.ReadNamesNoAddress("wi_1").Message, StringComparison.Ordinal);
        Assert.Contains("its own answer says whether the address can be stopped", contacts, StringComparison.Ordinal);
        Assert.Contains("`read` beside `channel`, `value` or `query` is a 400 at `read` (`conflict`)", contacts, StringComparison.Ordinal);
        Assert.Contains("A blank `read`, or an explicit null, is a 400 at `read` too (`invalid`)", contacts, StringComparison.Ordinal);
        Assert.Contains("on `email` a text the rule refuses is taken as it stands where a contact here holds exactly that", register, StringComparison.Ordinal);
        Assert.Contains("as `contact.list` (above) takes it and refused with the same codes", register, StringComparison.Ordinal);
        Assert.Contains("`read` beside `channel` or `value` is a 400 at `read` (`conflict`)", register, StringComparison.Ordinal);
        Assert.Contains($"An id no entry has is a 404 `{DomainErrors.SuppressionNotFound("sup_1").Code}`", register, StringComparison.Ordinal);
        Assert.Contains("`entry_id` beside either of the two is a 400 at `entry_id` (`conflict`)", register, StringComparison.Ordinal);
    }

    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Every_path_the_page_names_is_in_the_tree()
    {
        var root = RepositoryTree.Root();
        var docs = Path.Combine(root, "docs");
        var page = Page();

        var linked = Link().Matches(page).Select(match => match.Groups["target"].Value)
            .Where(target => !target.Contains("://", StringComparison.Ordinal) && !target.StartsWith('#'))
            .Select(target => Path.GetFullPath(Path.Combine(docs, target.Split('#')[0])));
        var named = TreePath().Matches(page).Select(match => Path.GetFullPath(Path.Combine(root, match.Groups["path"].Value)));

        var absent = linked.Concat(named).Where(path => !File.Exists(path) && !Directory.Exists(path)).Select(path => Path.GetRelativePath(root, path)).ToList();

        Assert.True(absent.Count == 0, $"docs/runtime-api.md names paths that are not in the tree: {string.Join(", ", absent)}");
    }

    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_prints_the_numbers_and_names_from_the_code()
    {
        var page = Flat(Page());

        Assert.Contains($"port `{RuntimeOptions.DefaultPort.ToString(CultureInfo.InvariantCulture)}` by default", page, StringComparison.Ordinal);
        Assert.Contains($"`limit` is 1 to {Paging.MaxLimit.ToString(CultureInfo.InvariantCulture)} and {Paging.DefaultLimit.ToString(CultureInfo.InvariantCulture)} when absent", page, StringComparison.Ordinal);
        Assert.Contains($"at most {ErrorResults.MaxDetails.ToString(CultureInfo.InvariantCulture)}.", page, StringComparison.Ordinal);
        Assert.Contains($"at most {CampaignService.MaxReasonLength.ToString(CultureInfo.InvariantCulture)} characters", page, StringComparison.Ordinal);
        Assert.Contains($"`Content-Security-Policy: {UiFiles.ContentSecurityPolicy}`", page, StringComparison.Ordinal);
        Assert.Contains($"`POST {UiPaths.Door}`", page, StringComparison.Ordinal);

        var lifetime = $"{UiTickets.Lifetime.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds";
        var said = Regex.Matches(page, @"good for (?<span>\S+ \S+?)[ ,.]").Select(match => match.Groups["span"].Value).ToList();
        Assert.NotEmpty(said);
        Assert.All(said, span => Assert.Equal(lifetime, span));

        // A hand-over is read by name by the agent that gives it to the person, so the page names every member and value.
        var feedback = Flat(Section(Page(), "### `feedback`"));
        var handOver = typeof(FeedbackHandOverDto).GetProperties().Select(property => $"\"{JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name)}\"");
        Assert.Contains($"`hand_over` is `{{{string.Join(", ", handOver)}}}`", feedback, StringComparison.Ordinal);
        Assert.All(Enum.GetValues<FeedbackHandOverReason>(), reason => Assert.Contains($"`{SnakeCaseEnumConverter<FeedbackHandOverReason>.Format(reason)}`", feedback, StringComparison.Ordinal));
        Assert.Contains($"`{FeedbackHandOver.ProblemFormPlace}` for a problem", feedback, StringComparison.Ordinal);
        Assert.Contains($"`{FeedbackHandOver.DiscussionsPlace}` for an idea or a question", feedback, StringComparison.Ordinal);
        Assert.Contains("`public`, always `true`", feedback, StringComparison.Ordinal);
    }

    /// <summary>
    /// The journal's stream as the code has it: its route and its two subprotocols, the parameter it starts from, how
    /// often it looks and how much it takes, how long a frame may wait on its reader, the codes it is refused and closed with,
    /// and the verb that is it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_describes_the_journal_stream_as_the_runtime_serves_it()
    {
        var page = Flat(Page());
        var section = Flat(Section(Page(), "## Following the journal as it is written"));

        Assert.Contains($"`GET {Streams.JournalRoute}`", Flat(Section(Page(), "## The request form")), StringComparison.Ordinal);
        Assert.Contains($"`GET {Streams.JournalRoute}`", Flat(Section(Page(), "## What `/v1/` holds")), StringComparison.Ordinal);
        Assert.Contains($"`GET {Streams.JournalRoute}`: the one route under `/{ApiVersion.Current}/` that is not a `POST`", section, StringComparison.Ordinal);
        Assert.Contains($"`{Streams.JournalSubProtocol}`", section, StringComparison.Ordinal);
        Assert.Contains($"`{Streams.BearerSubProtocolPrefix}<token>`", section, StringComparison.Ordinal);
        Assert.Contains($"`{Streams.AfterParameter}=<id>`", section, StringComparison.Ordinal);
        Assert.Contains("drops a line whose `id` it already has", section, StringComparison.Ordinal);
        Assert.Contains("never takes `journal.list`'s cursor", section, StringComparison.Ordinal);
        Assert.Contains("`jason journal watch`", section, StringComparison.Ordinal);
        Assert.Contains("`websocket_required`", section, StringComparison.Ordinal);
        Assert.Contains("`validation_failed`", section, StringComparison.Ordinal);
        Assert.Contains("refused before it becomes a WebSocket: `401` with no token, or an unknown or revoked one", section, StringComparison.Ordinal);
        Assert.Contains("`403` with the code `operation_not_granted` with a plugin handler's capability in the header", section, StringComparison.Ordinal);

        Assert.Equal(TimeSpan.FromSeconds(1), Jason.Runtime.Journal.JournalStream.PollInterval);
        Assert.Contains("every second", section, StringComparison.Ordinal);
        Assert.Contains($"up to {Jason.Runtime.Journal.JournalStream.BatchSize.ToString(CultureInfo.InvariantCulture)} at a time", section, StringComparison.Ordinal);

        Assert.Contains($"answers `{(int)System.Net.WebSockets.WebSocketCloseStatus.NormalClosure}`", section, StringComparison.Ordinal);
        Assert.Contains($"`{(int)System.Net.WebSockets.WebSocketCloseStatus.PolicyViolation}` and the reason `{Jason.Runtime.Journal.JournalStream.RevokedReason}` when the UI token", section, StringComparison.Ordinal);
        Assert.Contains($"`{(int)System.Net.WebSockets.WebSocketCloseStatus.EndpointUnavailable}` when the runtime stops", section, StringComparison.Ordinal);
        Assert.Contains($"a reader that has stopped taking frames is cut without a close, at the stop or once a frame has waited {Jason.Runtime.Journal.JournalStream.SendWait.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds for it, so an open stream never holds a stop", section, StringComparison.Ordinal);
        Assert.DoesNotContain("journal.stream", Named(page));
    }

    /// <summary>
    /// What a build is: a manifest of exactly the members <see cref="UiManifest"/> reads, and files of exactly the kinds
    /// <see cref="UiFiles"/> serves, no kind left out and none added.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_names_the_manifest_members_and_every_kind_of_file_a_build_is_served()
    {
        var section = Section(Page(), "## Where a program's own pages can live");

        var members = typeof(UiManifest).GetProperties().Select(property => $"`{JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name)}`");
        Assert.Contains($"`manifest.json` that holds exactly {string.Join(" and ", members)}", Flat(section), StringComparison.Ordinal);

        var served = ((IEnumerable<KeyValuePair<string, string>>)typeof(UiFiles).GetField("ContentTypes", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!)
            .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList();
        var named = Regex.Matches(section, @"`(?<kind>\.[a-z0-9]+)`").Select(match => match.Groups["kind"].Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(served, named);
    }

    /// <summary>
    /// A real runtime read back against what the page prints: the descriptor's path, every field of it in its table and
    /// its example, the token's size, the two UI directories, and three refusals — a token that is not the runtime's and
    /// no token at all (status, header and body), and a foreign <c>Origin</c> before any token is read (status and code).
    /// That the token is made fresh at every start is not held here.
    /// </summary>
    [Fact]
    public async Task The_descriptor_the_token_size_the_ui_directories_and_three_refusals_are_what_a_runtime_has()
    {
        using var dir = new TempDataDir();
        await using var runtime = await RuntimeHost.StartAsync(dir.Paths, TestRuntimeOptions.Quiet, Ct);
        var page = Page();
        var flat = Flat(page);

        var relative = Path.GetRelativePath(dir.Paths.Root, dir.Paths.DescriptorFile).Replace('\\', '/');
        Assert.Contains($"`~/.jason/{relative}`", page, StringComparison.Ordinal);

        var written = JsonNode.Parse(await File.ReadAllTextAsync(dir.Paths.DescriptorFile, Ct))!.AsObject();
        var fields = written.Select(field => field.Key).ToList();
        var tabled = Regex.Matches(Section(page, "## How a program finds the runtime"), @"(?m)^\| `(?<field>[a-z_]+)` \|").Select(match => match.Groups["field"].Value).ToList();
        Assert.Equal(fields.Order(StringComparer.Ordinal), tabled.Order(StringComparer.Ordinal));

        var example = JsonNode.Parse(Fenced(Section(page, "## How a program finds the runtime"), "json"))!.AsObject();
        Assert.Equal(fields, example.Select(field => field.Key).ToList());

        var token = (string)written["token"]!;
        var bits = Base64Url.DecodeFromChars(token).Length * 8;
        Assert.Contains($"The token is {bits.ToString(CultureInfo.InvariantCulture)} random bits, made fresh at every start.", flat, StringComparison.Ordinal);

        var directories = new[] { dir.Paths.UiCustomDirectory, dir.Paths.UiDefaultDirectory }
            .Select(directory => Path.GetRelativePath(dir.Paths.Root, directory).Replace('\\', '/') + "/").Order(StringComparer.Ordinal);
        var named = Regex.Matches(page, @"`(?<directory>ui/[^`/]+/)`").Select(match => match.Groups["directory"].Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        Assert.Equal(directories, named);

        var printed = JsonNode.Parse(Fenced(Section(page, "## How a program authorises"), "json"));
        Assert.Contains("answered `401`, with `WWW-Authenticate: Bearer`", flat, StringComparison.Ordinal);
        using var http = new HttpClient { BaseAddress = runtime.BaseUrl };

        using var wrong = new HttpRequestMessage(HttpMethod.Post, Operations.Route(Operations.SystemInfo)) { Content = new StringContent("{}") };
        wrong.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not" + token);
        using var wrongAnswer = await http.SendAsync(wrong, Ct);
        await AssertUnauthorized(wrongAnswer, printed);

        using var none = await http.PostAsync(Operations.Route(Operations.SystemInfo), new StringContent("{}"), Ct);
        await AssertUnauthorized(none, printed);

        using var foreign = new HttpRequestMessage(HttpMethod.Post, Operations.Route(Operations.SystemInfo)) { Content = new StringContent("{}") };
        foreign.Headers.Add("Origin", "http://example.com");
        using var foreignAnswer = await http.SendAsync(foreign, Ct);
        var code = (string?)JsonNode.Parse(await foreignAnswer.Content.ReadAsStringAsync(Ct))?["error"]?["code"];
        Assert.Contains($"answered `{(int)foreignAnswer.StatusCode}` with the code `{code}` before its token is read", flat, StringComparison.Ordinal);
    }

    private static async Task AssertUnauthorized(HttpResponseMessage answer, JsonNode? printed)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        Assert.Equal("Bearer", answer.Headers.WwwAuthenticate.ToString());
        var body = JsonNode.Parse(await answer.Content.ReadAsStringAsync(Ct));
        Assert.True(JsonNode.DeepEquals(body, printed), $"The runtime answers {body?.ToJsonString()}; the page prints {printed?.ToJsonString()}.");
    }

    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_says_the_runtime_api_is_open_and_links_the_page()
    {
        var readme = Flat(File.ReadAllText(Path.Combine(RepositoryTree.Root(), "docs", "handbook.md")));

        Assert.Contains(
            "The Runtime API is documented and open as well, so a plugin of your own — a program that reads and writes the runtime — can be built over it: [docs/runtime-api.md](runtime-api.md).",
            readme,
            StringComparison.Ordinal);
    }

    /// <summary>The operations, with no command or contract document standing in for them.</summary>
    private static List<string> Published() =>
        [.. typeof(Operations).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!)];

    /// <summary>Every inline code span shaped like an operation, a file name aside.</summary>
    private static IEnumerable<string> Named(string text) =>
        OperationShaped().Matches(text).Select(match => match.Groups["name"].Value)
            .Where(name => !FileExtensions.Contains(name[(name.LastIndexOf('.') + 1)..], StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal);

    private static string Page() => File.ReadAllText(Path.Combine(RepositoryTree.Root(), "docs", "runtime-api.md")).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Flat(string text) => Regex.Replace(text, @"\s+", " ");

    /// <summary>From a heading to the next heading of the same level.</summary>
    private static string Section(string page, string heading)
    {
        var start = page.IndexOf(heading + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"docs/runtime-api.md has no heading '{heading}'.");
        var next = page.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return next < 0 ? page[start..] : page[start..next];
    }

    /// <summary>The first fenced block of a language in the text.</summary>
    private static string Fenced(string text, string language)
    {
        var match = Regex.Match(text, $@"(?ms)^\s*```{language}\n(?<body>.*?)\n\s*```");
        Assert.True(match.Success, $"No fenced {language} block.");
        return match.Groups["body"].Value;
    }

    [GeneratedRegex(@"`(?<name>[a-z]+\.[a-z_]+)`")]
    private static partial Regex OperationShaped();

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"`(?<path>(?:docs|skills|plugins|examples|install)/[^`\s]*)`")]
    private static partial Regex TreePath();
}
