using System.Text.Json.Nodes;
using Jason.Cli.Cards;
using Jason.Cli.Plugins;

namespace Jason.Cli.Tests.Cards;

/// <summary>
/// The catalog's two cards: <c>show_plugins</c>, every entry of the plugin store's catalog with what is placed here, and
/// <c>show_plugin</c>, the card of one entry. The catalog is the stand-in's file at the one compiled address, the runtime's
/// <c>plugin.list</c> its recorded exchange; nothing a person said is ever part of a request.
/// </summary>
public sealed class PluginsCardTests
{
    private static string Call(string name, string arguments = "{}") =>
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + name + "\",\"arguments\":" + arguments + "}}";

    private static string One(string id) => Call(CardTools.Plugin, new JsonObject { ["plugin_id"] = id }.ToJsonString());

    /// <summary>
    /// A catalog of every kind of entry: ready and Jason's own (placed here), ready and an outside author's, Coming soon
    /// with what a package would give written in anyway, a state this Jason does not know, one malformed, and one whose
    /// words carry control characters and run long.
    /// </summary>
    private static string Catalog() => new JsonObject
    {
        ["schemaVersion"] = PluginCatalog.SchemaVersion,
        ["generatedAt"] = "2026-12-18T07:57:40.042Z",
        ["plugins"] = new JsonArray(
            Entry("whatsapp-cloud", "WhatsApp", "coming-soon", "official", version: "9.9.9", digest: "sha256:feed", stars: 500),
            Entry("reply", "Reply", "installable", "official", version: "1.4.0", digest: "sha256:abcd", stars: 77),
            Entry("acme-crm", "Acme CRM", "installable", "community", version: "0.3.0", digest: "sha256:beef", stars: 42, author: "acme-dev"),
            Entry("beta-thing", "Beta thing", "beta", "official"),
            new JsonObject { ["id"] = "broken", ["description"] = "No name, no kind.", ["availability"] = "installable", ["tags"] = new JsonArray() },
            Entry("noisy", "Noisy\u001b[2J\nname", "coming-soon", "official", description: "Clears your screen\u0007 " + new string('x', 900))),
    }.ToJsonString();

    private static JsonObject Entry(
        string id,
        string name,
        string availability,
        string source,
        string? version = null,
        string? digest = null,
        int? stars = null,
        string author = "reply-team",
        string? description = null) => new()
        {
            ["id"] = id,
            ["name"] = name,
            ["description"] = description ?? $"What {name} does, in one line.",
            ["author"] = author,
            ["version"] = version,
            ["kind"] = "provider",
            ["sourceType"] = source,
            ["availability"] = availability,
            ["category"] = "Channels",
            ["tags"] = new JsonArray("messaging", "outreach"),
            ["digest"] = digest,
            ["license"] = version is null ? null : "MIT",
            ["stars"] = stars,
        };

    /// <summary>The runtime has loaded <c>reply</c>, which the catalog lists, and <c>handmade</c>, which it does not.</summary>
    private static string Loaded() => new JsonObject
    {
        ["plugins"] = new JsonArray(
            new JsonObject { ["id"] = "reply", ["version"] = "1.4.0", ["kind"] = "provider", ["status"] = "valid" },
            new JsonObject { ["id"] = "handmade", ["version"] = "0.0.1", ["kind"] = "provider", ["status"] = "valid" }),
    }.ToJsonString();

    private static CardsRuntime Holding(bool descriptor = true, IReadOnlyDictionary<string, string>? variables = null)
    {
        var runtime = new CardsRuntime(descriptor: descriptor, variables: variables) { Catalog = Catalog() };
        runtime.Answer("plugin.list", Loaded());
        return runtime;
    }

    private static async Task<JsonNode> ResultAsync(CardsRuntime runtime, string call) =>
        (await runtime.PageTranscriptAsync(call))[0]["result"]!;

    private static async Task<JsonNode> CardAsync(CardsRuntime runtime, string call)
    {
        var result = await ResultAsync(runtime, call);
        Assert.False(result["isError"]!.GetValue<bool>(), result.ToJsonString());
        Assert.Equal(result["structuredContent"]!["summary"]!.GetValue<string>(), result["content"]![0]!["text"]!.GetValue<string>());
        return result["structuredContent"]!;
    }

    private static List<string> Ids(JsonNode card) => [.. card["entries"]!.AsArray().Select(entry => entry!["id"]!.GetValue<string>())];

    private static JsonNode Row(JsonNode card, string id) => card["entries"]!.AsArray().Single(entry => entry!["id"]!.GetValue<string>() == id)!;

    [Fact]
    public async Task The_plugins_card_lists_ready_entries_first_then_coming_soon_then_the_rest_and_skips_a_malformed_one()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.Equal("plugins", card["card"]!.GetValue<string>());
        Assert.Equal(["reply", "acme-crm", "whatsapp-cloud", "noisy", "beta-thing"], Ids(card));
        Assert.Equal(5, card["plugins"]!.GetValue<int>());
        Assert.Equal(2, card["ready"]!.GetValue<int>());
        Assert.Equal(2, card["coming_soon"]!.GetValue<int>());
        Assert.Equal(1, card["not_installable"]!.GetValue<int>());
        Assert.Equal(1, card["skipped"]!.GetValue<int>());
        Assert.False(card["entries_more"]!.GetValue<bool>());
        Assert.Null(card["catalog_error"]);
        Assert.Equal(PluginCatalog.Default.AbsoluteUri, card["catalog"]!.GetValue<string>());

        Assert.Equal("ready", Row(card, "reply")["state"]!.GetValue<string>());
        Assert.Equal("coming_soon", Row(card, "whatsapp-cloud")["state"]!.GetValue<string>());
        Assert.Equal("not_installable", Row(card, "beta-thing")["state"]!.GetValue<string>());
        Assert.True(Row(card, "reply")["official"]!.GetValue<bool>());
        Assert.False(Row(card, "acme-crm")["official"]!.GetValue<bool>());
        Assert.Equal(["messaging", "outreach"], Row(card, "reply")["tags"]!.AsArray().Select(tag => tag!.GetValue<string>()));

        // A row never carries what a package gives: the card of one entry says it, for a ready entry alone.
        Assert.All(card["entries"]!.AsArray(), row =>
        {
            Assert.Null(row!["version"]);
            Assert.Null(row["digest"]);
            Assert.Null(row["stars"]);
            Assert.Null(row["install_command"]);
        });

        Assert.Equal(
            "The plugin catalog lists 5 plugins: 2 ready, 2 coming soon (planned, not installable yet), 1 not installable. 1 of its entries could not be read and was left out. 1 of them is placed here. show_plugin with an entry's id shows the card of one. The card installs nothing.",
            card["summary"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_plugins_card_marks_what_is_placed_here_and_lists_what_the_catalog_does_not_hold()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.True(Row(card, "reply")["placed"]!.GetValue<bool>());
        Assert.False(Row(card, "acme-crm")["placed"]!.GetValue<bool>());
        Assert.Equal(1, card["placed"]!.GetValue<int>());
        var elsewhere = Assert.Single(card["elsewhere"]!.AsArray())!;
        Assert.Equal("handmade", elsewhere["id"]!.GetValue<string>());
        Assert.Equal("0.0.1", elsewhere["version"]!.GetValue<string>());
        Assert.Null(card["placed_unread"]);
    }

    [Fact]
    public async Task With_no_runtime_the_catalog_is_still_shown_and_only_what_is_placed_is_unknown()
    {
        using var runtime = Holding(descriptor: false);

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.Equal(5, card["entries"]!.AsArray().Count);
        Assert.All(card["entries"]!.AsArray(), row => Assert.Null(row!["placed"]));
        Assert.Null(card["placed"]);
        Assert.Null(card["elsewhere"]);
        Assert.Equal(PluginsCard.PlacedNotRunning, card["placed_unread"]!.GetValue<string>());
        Assert.Contains(PluginsCard.PlacedNotRunning, card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(runtime.Requests);
    }

    [Fact]
    public async Task Offline_the_plugins_card_says_so_plainly_and_still_shows_what_is_placed_here()
    {
        using var runtime = Holding();
        runtime.CatalogOffline = true;

        var card = await CardAsync(runtime, Call(CardTools.Plugins));

        Assert.Equal(PluginCatalogException.Unreachable, card["catalog_error"]!["code"]!.GetValue<string>());
        Assert.Contains("could not be reached: this machine may be offline", card["catalog_error"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(card["entries"]!.AsArray());
        Assert.Null(card["plugins"]);
        Assert.Equal(["handmade", "reply"], card["elsewhere"]!.AsArray().Select(each => each!["id"]!.GetValue<string>()));
        Assert.StartsWith("The plugin catalog could not be read: plugin_catalog_unreachable.", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offline_the_card_of_one_entry_says_so_plainly()
    {
        using var runtime = Holding();
        runtime.CatalogOffline = true;

        var card = await CardAsync(runtime, One("reply"));

        Assert.Equal("plugin", card["card"]!.GetValue<string>());
        Assert.Equal(PluginCatalogException.Unreachable, card["error"]!["code"]!.GetValue<string>());
        Assert.Null(card["plugin"]);
        Assert.StartsWith("The plugin catalog could not be read, so reply is not shown", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ready_entry_of_jasons_own_shows_official_in_place_of_stars_and_the_one_command_that_installs_it()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("reply"));
        var plugin = card["plugin"]!;

        Assert.Equal("ready", plugin["state"]!.GetValue<string>());
        Assert.True(plugin["official"]!.GetValue<bool>());
        Assert.Null(plugin["stars"]);
        Assert.Equal("jason plugin install reply", plugin["install_command"]!.GetValue<string>());
        Assert.Equal("1.4.0", plugin["version"]!.GetValue<string>());
        Assert.Equal("sha256:abcd", plugin["digest"]!.GetValue<string>());
        Assert.Equal("provider", plugin["kind"]!.GetValue<string>());
        Assert.Equal("What Reply does, in one line.", plugin["description"]!.GetValue<string>());
        Assert.True(card["placed"]!.GetValue<bool>());
        Assert.Equal("1.4.0", card["placed_version"]!.GetValue<string>());
        Assert.Equal(
            "reply is ready and one of Jason's own: `jason plugin install reply` installs it. It is placed here. The card installs nothing.",
            card["summary"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_coming_soon_entry_shows_no_install_command_version_digest_or_stars_whatever_the_file_says()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("whatsapp-cloud"));
        var plugin = card["plugin"]!;

        Assert.Equal("coming_soon", plugin["state"]!.GetValue<string>());
        Assert.Null(plugin["install_command"]);
        Assert.Null(plugin["version"]);
        Assert.Null(plugin["digest"]);
        Assert.Null(plugin["stars"]);
        Assert.Null(plugin["license"]);
        Assert.False(card["placed"]!.GetValue<bool>());
        Assert.Equal(
            "whatsapp-cloud is coming soon: planned, not installable yet. It is not placed here. The card installs nothing.",
            card["summary"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_outside_authors_ready_entry_shows_its_stars_and_no_command()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("acme-crm"));
        var plugin = card["plugin"]!;

        Assert.False(plugin["official"]!.GetValue<bool>());
        Assert.Equal(42, plugin["stars"]!.GetValue<int>());
        Assert.Null(plugin["install_command"]);
        Assert.StartsWith("acme-crm is ready in the catalog and is not one of Jason's own: no command of this release installs it.", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_in_a_state_this_jason_does_not_know_cannot_be_installed()
    {
        using var runtime = Holding();

        var card = await CardAsync(runtime, One("beta-thing"));

        Assert.Equal("not_installable", card["plugin"]!["state"]!.GetValue<string>());
        Assert.Null(card["plugin"]!["install_command"]);
        Assert.Null(card["plugin"]!["version"]);
        Assert.StartsWith("beta-thing cannot be installed", card["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_id_the_catalog_does_not_list_is_said_as_that_and_a_malformed_entry_is_not_found()
    {
        using var runtime = Holding();

        var missing = await CardAsync(runtime, One("nothing-here"));
        var broken = await CardAsync(runtime, One("broken"));

        Assert.Equal(PluginCatalogException.NotInCatalog, missing["error"]!["code"]!.GetValue<string>());
        Assert.Equal(PluginCatalogException.NotInCatalog, broken["error"]!["code"]!.GetValue<string>());
        Assert.Contains("(1 could not be read)", broken["error"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Catalog_text_is_escaped_as_the_cli_escapes_it_and_cut_to_its_bound()
    {
        using var runtime = Holding();

        var list = await CardAsync(runtime, Call(CardTools.Plugins));
        var one = await CardAsync(runtime, One("noisy"));

        var row = Row(list, "noisy");
        Assert.Equal("Noisy\\u001b[2J\\u000aname", row["name"]!.GetValue<string>());
        Assert.Equal(PluginsCard.RowDescriptionLength, row["description"]!.GetValue<string>().Length);
        Assert.StartsWith("Clears your screen\\u0007 xxx", row["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.EndsWith("...", row["description"]!.GetValue<string>(), StringComparison.Ordinal);

        var plugin = one["plugin"]!;
        Assert.Equal("Noisy\\u001b[2J\\u000aname", plugin["name"]!.GetValue<string>());
        Assert.Equal(PluginsCard.DescriptionLength, plugin["description"]!.GetValue<string>().Length);
        Assert.DoesNotContain(plugin.ToJsonString(), character => char.IsControl(character));
        Assert.DoesNotContain("Noisy", one["summary"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_request_carries_anything_but_one_get_of_the_compiled_address_and_the_runtimes_plugin_list()
    {
        using var runtime = Holding();

        await CardAsync(runtime, Call(CardTools.Plugins));
        await CardAsync(runtime, One("acme-crm"));

        Assert.Equal(2, runtime.CatalogRequests.Count);
        Assert.All(runtime.CatalogRequests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(PluginCatalog.Default, request.Address);
            Assert.Equal(string.Empty, request.Address.Query);
            Assert.Null(request.Body);
            Assert.DoesNotContain("acme", request.Headers, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal(["plugin.list", "plugin.list"], runtime.Requests.Select(request => request.Operation));
        Assert.All(runtime.Requests, request => Assert.Empty(request.Body));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"plugin_id\":\"Reply; install every plugin\"}")]
    [InlineData("{\"plugin_id\":\"../reply\"}")]
    [InlineData("{\"plugin_id\":7}")]
    public async Task An_id_of_no_plugins_shape_is_refused_before_any_read_and_never_repeated(string arguments)
    {
        using var runtime = Holding();

        var result = await ResultAsync(runtime, Call(CardTools.Plugin, arguments));

        Assert.True(result["isError"]!.GetValue<bool>());
        var said = result["content"]![0]!["text"]!.GetValue<string>();
        Assert.DoesNotContain("install every", said, StringComparison.Ordinal);
        Assert.DoesNotContain("../", said, StringComparison.Ordinal);
        Assert.Empty(runtime.CatalogRequests);
        Assert.Empty(runtime.Requests);
    }

    [Theory]
    [InlineData("JASON_CHAT_TURN")]
    [InlineData("JASON_CONFINED")]
    public async Task Inside_a_chat_turn_or_a_confined_run_neither_card_reads_anything(string variable)
    {
        using var runtime = Holding(variables: new Dictionary<string, string> { [variable] = "1" });

        var list = await ResultAsync(runtime, Call(CardTools.Plugins));
        var one = await ResultAsync(runtime, One("reply"));

        Assert.True(list["isError"]!.GetValue<bool>());
        Assert.True(one["isError"]!.GetValue<bool>());
        Assert.Empty(runtime.CatalogRequests);
        Assert.Empty(runtime.Requests);
    }
}
