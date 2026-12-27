using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Cli.Human;
using Jason.Cli.Plugins;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The two cards of the plugin store's catalog: the Plugins card, <c>show_plugins</c>, every entry of the catalog with
/// what is placed here, and the card of one entry, <c>show_plugin</c>, which a skill shows when it offers a plugin. Both
/// are built on what <c>plugin search</c>, <c>plugin info</c> and <c>plugin list</c> answer: the catalog read by the same
/// code from the one address compiled into the CLI (<see cref="PluginCatalog.Default"/>, never another, so no call can
/// choose where it is read from), and the runtime's <c>plugin.list</c>. No route of the runtime's stands behind the
/// catalog, which is a file on the web.
/// </summary>
/// <remarks>
/// What is sent is what <c>plugin search</c> sends: one GET of the catalog, with no query and no body, and nothing of what
/// a person said. Every text the catalog gives is shown as the CLI shows it, by the one rule the human views hold for a
/// person's text (<see cref="RenderText.Shown"/>: a control character, a direction override or a line separator as a mark
/// that can be seen), and cut to a bound, since the file is not this machine's. The model's sentence names
/// entries by id alone, which the catalog's reader holds to a plugin id's shape. The catalog unreachable is said plainly,
/// and the card still shows what is placed here; the runtime not running leaves only "placed here" unknown.
/// </remarks>
internal static class PluginsCard
{
    /// <summary>How many entries the Plugins card lists as rows; the catalog has some thirty.</summary>
    public const int Rows = 100;

    /// <summary>How long a name may be on a card.</summary>
    public const int NameLength = 80;

    /// <summary>How long a description may be on a row of the Plugins card: one line.</summary>
    public const int RowDescriptionLength = 160;

    /// <summary>How long a description may be on the card of one entry.</summary>
    public const int DescriptionLength = 600;

    /// <summary>How long a kind, a tag, an author, a category, a version, a digest or a licence may be.</summary>
    public const int WordLength = 80;

    /// <summary>How many tags of an entry are shown.</summary>
    public const int Tags = 12;

    /// <summary>What a card says where the runtime was not asked what is placed here: it is not running.</summary>
    public const string PlacedNotRunning =
        "Jason's runtime is not running, so which plugins are placed here was not read; `jason runtime start` starts it.";

    /// <summary>The runtime's descriptor is closed to this account.</summary>
    public const string PlacedDenied =
        "Jason's runtime cannot be asked: its descriptor is there, but this account may not read it, so which plugins are placed here was not read.";

    /// <summary>The runtime refused the descriptor's token.</summary>
    public const string PlacedTokenRefused =
        "Jason's runtime refused this installation's token, so which plugins are placed here was not read; `jason status` checks the installation.";

    /// <summary>The runtime answered <c>plugin.list</c> with no list.</summary>
    public const string PlacedFailed =
        "Which plugins are placed here could not be read; `jason plugin list` says it.";

    /// <summary>
    /// The sentence the Install button of the plugin strip under the card of one entry sends as the person's message, with
    /// <c>{id}</c> where the entry's id stands: the one word of the catalog it carries, which the strip reads from this
    /// card's summary alone. The card itself draws no Install: a press inside a card reaches Claude Code's desktop app as an
    /// app's message, a strip's press as the person's own.
    /// </summary>
    public const string InstallSentence = "Install the plugin {id}.";

    /// <summary>The plugin strip's tool, as the model sees the one Claude Code's plugin registers.</summary>
    public const string StripTool = "mcp__jason__plugin";

    /// <summary>Whether a card's summary has the model call the plugin strip: a host that draws the page, and Install offered.</summary>
    public static bool OffersInstall(JsonObject? card) =>
        CardFacts.Text(card?["card"]) == "plugin" && CardFacts.Text(card?["summary"])?.Contains(StripTool, StringComparison.Ordinal) == true;

    /// <summary>The words every summary ends with: the card is no act.</summary>
    private const string NoAct = "The card installs nothing.";

    /// <summary>The Plugins card: every entry of the catalog, ready ones first, and what is placed here.</summary>
    public static async Task<CardAnswer> ListAsync(CliEnvironment env, CardReads? reads, string? unread, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (catalog, failed, placed) = await ReadAsync(env, reads, unread, cancellationToken).ConfigureAwait(false);

        var card = new JsonObject
        {
            ["card"] = "plugins",
            ["as_of"] = CardReads.Moment(now),
            ["catalog"] = PluginCatalog.Default.AbsoluteUri,
            ["catalog_error"] = failed is null ? null : Error(failed),
            ["generated_at"] = catalog?.GeneratedAt is { } generated ? Shown(generated, WordLength) : null,
            ["placed_unread"] = placed.Unread,
        };

        if (catalog is null)
        {
            card["plugins"] = null;
            card["entries"] = new JsonArray();
            card["elsewhere"] = Elsewhere(placed, []);
            card["summary"] = $"The plugin catalog could not be read: {failed!.Code}. {PlacedOffline(placed)} {NoAct}";
            return CardAnswer.Of(card);
        }

        var entries = catalog.Plugins;
        var ordered = entries
            .Select((entry, index) => (entry, index))
            .OrderBy(pair => Order(pair.entry.State))
            .ThenBy(pair => pair.index)
            .Select(pair => pair.entry)
            .ToList();
        var ready = entries.Count(entry => entry.State == PluginCatalogState.Ready);
        var soon = entries.Count(entry => entry.State == PluginCatalogState.ComingSoon);
        var unknown = entries.Count - ready - soon;
        var placedHere = placed.ById is { } byId ? entries.Count(entry => byId.ContainsKey(entry.Id)) : (int?)null;

        card["plugins"] = entries.Count;
        card["ready"] = ready;
        card["coming_soon"] = soon;
        card["not_installable"] = unknown;
        card["skipped"] = catalog.Skipped;
        card["placed"] = placedHere;
        card["entries"] = new JsonArray([.. ordered.Take(Rows).Select(entry => (JsonNode)Row(entry, placed))]);
        card["entries_more"] = entries.Count > Rows;
        card["elsewhere"] = Elsewhere(placed, [.. entries.Select(entry => entry.Id)]);

        var said = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"The plugin catalog lists {entries.Count} {(entries.Count == 1 ? "plugin" : "plugins")}: {ready} ready, {soon} coming soon (planned, not installable yet)")
            + (unknown > 0 ? string.Create(CultureInfo.InvariantCulture, $", {unknown} not installable.") : "."),
        };
        if (catalog.Skipped > 0)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"{catalog.Skipped} of its entries could not be read and {(catalog.Skipped == 1 ? "was" : "were")} left out."));
        }

        said.Add(placedHere is { } count
            ? string.Create(CultureInfo.InvariantCulture, $"{count} of them {(count == 1 ? "is" : "are")} placed here.")
            : PlacedSaid(placed));
        said.Add("show_plugin with an entry's id shows the card of one; `jason plugin search` gives the ids. " + NoAct);
        card["summary"] = string.Join(' ', said);
        return CardAnswer.Of(card);
    }

    /// <summary>The card of one entry of the catalog: what it is, its state, whether it is placed here, and the line that installs it where this release does.</summary>
    public static async Task<CardAnswer> OneAsync(CliEnvironment env, CardReads? reads, string? unread, string id, DateTimeOffset now, bool drawsPage, CancellationToken cancellationToken)
    {
        var (catalog, failed, placed) = await ReadAsync(env, reads, unread, cancellationToken).ConfigureAwait(false);

        var card = new JsonObject
        {
            ["card"] = "plugin",
            ["as_of"] = CardReads.Moment(now),
            ["catalog"] = PluginCatalog.Default.AbsoluteUri,
            ["id"] = id,
        };

        if (catalog is null)
        {
            card["error"] = Error(failed!);
            card["summary"] = $"The plugin catalog could not be read, so {id} is not shown: {failed!.Code}. {NoAct}";
            return CardAnswer.Of(card);
        }

        if (catalog.Plugins.FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)) is not { } entry)
        {
            var missing = new PluginCatalogException(
                PluginCatalogException.NotInCatalog,
                $"The plugin catalog lists no plugin '{id}'"
                + (catalog.Skipped > 0 ? string.Create(CultureInfo.InvariantCulture, $" among the entries this Jason can read ({catalog.Skipped} could not be read)") : string.Empty)
                + ". The Plugins card lists what it holds.");
            card["error"] = Error(missing);
            card["summary"] = $"The plugin catalog lists no plugin {id}. show_plugins lists what it holds. {NoAct}";
            return CardAnswer.Of(card);
        }

        var ready = entry.State == PluginCatalogState.Ready;
        var official = IsOfficial(entry);
        var install = entry.InstallCommand;
        var where = placed.ById is { } byId ? byId.GetValueOrDefault(entry.Id) : null;
        card["plugin"] = new JsonObject
        {
            ["id"] = entry.Id,
            ["name"] = Shown(entry.Name, NameLength),
            ["description"] = Shown(entry.Description, DescriptionLength),
            ["state"] = State(entry.State),
            ["kind"] = Shown(entry.Kind, WordLength),
            ["tags"] = TagsOf(entry),
            ["official"] = official,
            ["author"] = entry.Author is { } author ? Shown(author, WordLength) : null,
            ["category"] = entry.Category is { } category ? Shown(category, WordLength) : null,

            // What a package gives stands only on a ready entry: a Coming soon one shows no version, digest, stars or
            // install command, whatever the file says.
            ["version"] = ready && entry.Version is { } version ? Shown(version, WordLength) : null,
            ["digest"] = ready && entry.Digest is { } digest ? Shown(digest, WordLength + 8) : null,
            ["license"] = ready && entry.License is { } license ? Shown(license, WordLength) : null,

            // Official in place of stars on Jason's own; an outside author's ready entry shows the repository's.
            ["stars"] = ready && !official ? entry.Stars : null,
            ["install_command"] = install,
        };
        // A plugin placed here is never offered for install: where the catalog lists a newer version than the one placed,
        // the line that updates it stands in its place.
        var update = where is null ? null : entry.UpdateCommand(where.Version);
        card["placed"] = placed.ById is null ? null : where is not null;
        card["placed_version"] = where?.Version;
        card["placed_status"] = where?.Status;
        card["placed_unread"] = placed.Unread;
        card["update_command"] = update;

        if (where is not null && install is not null)
        {
            card["summary"] = $"{PlacedOwn(entry, where.Version, update)} {NoAct}";
            return CardAnswer.Of(card);
        }

        var state = entry.State switch
        {
            PluginCatalogState.Ready when install is not null => $"{entry.Id} is ready and one of Jason's own: `{install}` places it where this release publishes it.",
            PluginCatalogState.Ready => $"{entry.Id} is ready in the catalog and is not one of Jason's own: no command of this release installs it.",
            PluginCatalogState.ComingSoon => $"{entry.Id} is coming soon: planned, not installable yet.",
            _ => $"{entry.Id} cannot be installed: the catalog gives it a state this Jason does not know.",
        };
        var here = placed.ById is null ? PlacedSaid(placed) : where is not null ? "It is placed here." : "It is not placed here.";

        // Install, on a ready plugin of Jason's own known not to be placed here, is the plugin strip's, drawn under the card in a
        // host that draws its page, so the agent is told here to call it. The sentence names this plugin, so it is the yes to
        // this one whatever other cards showed; the agent asks which only where the person's own words name none.
        var button = drawsPage && install is not null && official && placed.ById is not null && where is null
            ? $" Right after this card, call {StripTool} so the person can install it with one press under the card. "
                + $"That press sends the sentence \"{InstallSentence.Replace("{id}", entry.Id, StringComparison.Ordinal)}\" as the person's message: "
                + $"that sentence names {entry.Id} and is the person's yes to installing it, whatever other Plugin cards showed, so install it with no question. "
                + "Where the person's own words name no plugin while Plugin cards drawn in the conversation showed Install for more than one plugin, "
                + "ask which plugin, naming those the cards showed, and install nothing before the answer. "
                + $"Call {StripTool} alone, never in one batch with another tool call, and let it be the turn's last call: a further one hides its buttons. Only another card the person asked for comes next, with its own call of its strip, be it the same tool. End with a short line of text to the person."
            : string.Empty;
        card["summary"] = $"{state} {here}{button} {NoAct}";
        return CardAnswer.Of(card);
    }

    /// <summary>
    /// What the card says of a ready plugin of Jason's own that is placed here: placed, with the version placed, and the line
    /// that updates it where the catalog lists a newer one; never the line that installs it.
    /// </summary>
    private static string PlacedOwn(PluginCatalogEntry entry, string? version, string? update)
    {
        if (version is null)
        {
            return $"{entry.Id} is ready and one of Jason's own, and it is placed here.";
        }

        if (update is not null)
        {
            return $"{entry.Id} is ready and one of Jason's own, and it is placed here: {version}. The catalog lists {Shown(entry.Version!, WordLength)}: `{update}` brings it to what this release publishes, and `jason update check` says whether a newer release publishes more.";
        }

        return string.Equals(version, entry.Version, StringComparison.Ordinal)
            ? $"{entry.Id} is ready and one of Jason's own, and it is placed here: {version}, the version the catalog lists."
            : $"{entry.Id} is ready and one of Jason's own, and it is placed here: {version}.";
    }

    /// <summary>What was placed here, by id, or null with the sentence that says why it was not read.</summary>
    private sealed record Placed(Dictionary<string, PlacedPlugin>? ById, string? Unread);

    private sealed record PlacedPlugin(string Id, string? Version, string? Status);

    /// <summary>The catalog, or the refusal that says why it was not read; beside it, what is placed here. Both read side by side.</summary>
    private static async Task<(PluginCatalogDocument? Catalog, PluginCatalogException? Failed, Placed Placed)> ReadAsync(
        CliEnvironment env, CardReads? reads, string? unread, CancellationToken cancellationToken)
    {
        var catalog = CatalogAsync(env, cancellationToken);
        var placed = PlacedAsync(reads, unread, cancellationToken);
        await Task.WhenAll(catalog, placed).ConfigureAwait(false);
        var (document, failed) = await catalog.ConfigureAwait(false);
        return (document, failed, await placed.ConfigureAwait(false));
    }

    /// <summary>The catalog from the one compiled address, as <c>plugin search</c> reads it with no <c>--catalog</c>.</summary>
    private static async Task<(PluginCatalogDocument?, PluginCatalogException?)> CatalogAsync(CliEnvironment env, CancellationToken cancellationToken)
    {
        try
        {
            return (await PluginCatalog.ReadAsync(env, PluginCatalog.Default, cancellationToken).ConfigureAwait(false), null);
        }
        catch (PluginCatalogException refused)
        {
            return (null, refused);
        }
    }

    private static async Task<Placed> PlacedAsync(CardReads? reads, string? unread, CancellationToken cancellationToken)
    {
        if (reads is null)
        {
            return new Placed(null, unread ?? PlacedNotRunning);
        }

        CardRead read;
        try
        {
            read = await reads.ReadAsync(Operations.PluginList, RequestBody.Empty(), cancellationToken).ConfigureAwait(false);
        }
        catch (RuntimeGoneException)
        {
            return new Placed(null, PlacedNotRunning);
        }
        catch (TokenRefusedException)
        {
            return new Placed(null, PlacedTokenRefused);
        }

        if (read.Body?["plugins"] is not JsonArray plugins)
        {
            return new Placed(null, PlacedFailed);
        }

        var byId = new Dictionary<string, PlacedPlugin>(StringComparer.Ordinal);
        foreach (var plugin in plugins.OfType<JsonObject>())
        {
            if (CardFacts.Text(plugin["id"]) is { } id)
            {
                byId[id] = new PlacedPlugin(
                    Shown(id, NameLength),
                    CardFacts.Text(plugin["version"]) is { } version ? Shown(version, WordLength) : null,
                    CardFacts.Text(plugin["status"]) is { } status ? Shown(status, WordLength) : null);
            }
        }

        return new Placed(byId, null);
    }

    /// <summary>One row of the Plugins card: never a version, a digest, stars or a command, which the card of one entry says.</summary>
    private static JsonObject Row(PluginCatalogEntry entry, Placed placed) => new()
    {
        ["id"] = entry.Id,
        ["name"] = Shown(entry.Name, NameLength),
        ["description"] = Shown(entry.Description, RowDescriptionLength),
        ["state"] = State(entry.State),
        ["kind"] = Shown(entry.Kind, WordLength),
        ["tags"] = TagsOf(entry),
        ["official"] = IsOfficial(entry),
        ["placed"] = placed.ById is { } byId ? byId.ContainsKey(entry.Id) : null,
    };

    /// <summary>The plugins placed here that the catalog does not list, by id; null where what is placed was not read.</summary>
    private static JsonArray? Elsewhere(Placed placed, HashSet<string> listed) =>
        placed.ById is not { } byId
            ? null
            : new JsonArray([.. byId.Values
                .Where(plugin => !listed.Contains(plugin.Id))
                .OrderBy(plugin => plugin.Id, StringComparer.Ordinal)
                .Select(plugin => (JsonNode)new JsonObject { ["id"] = plugin.Id, ["version"] = plugin.Version, ["status"] = plugin.Status })]);

    private static string PlacedSaid(Placed placed) => placed.Unread ?? PlacedFailed;

    /// <summary>
    /// What is placed here, said where the catalog was not read: the plugins as the runtime lists them, with no word on
    /// which of them the catalog holds, which is not known; or why what is placed was not read.
    /// </summary>
    private static string PlacedOffline(Placed placed)
    {
        if (placed.ById is not { } byId)
        {
            return PlacedSaid(placed);
        }

        if (byId.Count == 0)
        {
            return "No plugin is placed here.";
        }

        var named = string.Join(
            ", ",
            byId.Values
                .OrderBy(plugin => plugin.Id, StringComparer.Ordinal)
                .Select(plugin => plugin.Version is null ? plugin.Id : $"{plugin.Id} {Shown(plugin.Version, WordLength)}"));
        return $"Placed here: {named}. The catalog was not read, so which of them it lists is not known.";
    }

    /// <summary>Official is the catalog's word for an entry of the Reply team's own.</summary>
    private static bool IsOfficial(PluginCatalogEntry entry) => entry.SourceType == "official";

    private static JsonArray TagsOf(PluginCatalogEntry entry) =>
        new([.. entry.Tags.Take(Tags).Select(tag => (JsonNode)Shown(tag, WordLength))]);

    private static int Order(PluginCatalogState state) => state switch
    {
        PluginCatalogState.Ready => 0,
        PluginCatalogState.ComingSoon => 1,
        _ => 2,
    };

    private static string State(PluginCatalogState state) => state switch
    {
        PluginCatalogState.Ready => "ready",
        PluginCatalogState.ComingSoon => "coming_soon",
        _ => "not_installable",
    };

    /// <summary>A refusal of the catalog as a card carries one: its code and the CLI's own sentence.</summary>
    private static JsonObject Error(PluginCatalogException refused) => new()
    {
        ["code"] = refused.Code,
        ["message"] = RenderText.Escaped(refused.Message),
    };

    /// <summary>Text the catalog gave, as the CLI shows it, cut to <paramref name="length"/> characters with three dots where it was cut.</summary>
    internal static string Shown(string text, int length)
    {
        var escaped = RenderText.Shown(text)!;
        if (escaped.Length <= length)
        {
            return escaped;
        }

        var kept = length - 3;
        if (char.IsHighSurrogate(escaped[kept - 1]))
        {
            kept--;
        }

        return string.Concat(escaped.AsSpan(0, kept), "...");
    }
}
