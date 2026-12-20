using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Discovery;
using Jason.Cli.Http;
using Jason.Cli.Human;
using Jason.Cli.Plugins;
using Jason.Contracts.Api;
using Jason.Contracts.Execution;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;

namespace Jason.Cli.Commands;

/// <summary>One entry of <c>jason plugin search</c>, brief: what an agent reads to know what the catalog holds.</summary>
public sealed record PluginSearchEntry(string Id, string Name, PluginCatalogState State, string Kind, IReadOnlyList<string> Tags);

/// <summary>
/// What <c>jason plugin search</c> prints: the catalog it read, when the store built it, the entries that match, and how many
/// entries of the file were no entry this Jason reads and were left out.
/// </summary>
public sealed record PluginSearchResponse(string Catalog, string? GeneratedAt, IReadOnlyList<PluginSearchEntry> Plugins, int Skipped);

/// <summary>
/// What <c>jason plugin info</c> prints: one entry of the catalog, its state, and the line that installs it where this
/// release does. On an entry that is not ready a package's fields (version, digest, licence, stars) are null whatever the
/// file says, and on a ready one of Jason's own the stars are, Official standing in their place.
/// </summary>
public sealed record PluginInfoResponse(
    string Catalog,
    string Id,
    string Name,
    string Description,
    PluginCatalogState State,
    string Kind,
    string? Author,
    string? SourceType,
    string? Category,
    IReadOnlyList<string> Tags,
    string? Version,
    string? Digest,
    string? License,
    int? Stars,
    string? Repo,
    string? Path,
    string? Url,
    IReadOnlyList<string> Operations,
    PluginCatalogCapabilities? Capabilities,
    string? InstallCommand);

/// <summary>
/// <c>plugin search</c> and <c>plugin info</c>: the plugin store's catalog, read from the address this CLI was built with or
/// the one <c>--catalog</c> names, as <c>plugin install</c> reads the release feed. Two of the declared exceptions of the
/// verb map: no operation stands behind either, since the catalog is a file on the web and not the runtime's to know.
/// They read no settings and change nothing. <c>search</c> asks the runtime nothing, and neither does <c>info</c> in JSON;
/// under <c>--human</c> <c>info</c> asks only <c>plugin.list</c>, so a person is told a plugin is placed here rather than
/// offered its install.
/// </summary>
internal static class PluginCatalogCommands
{
    private static string Contract(string runtime) =>
        $"It reads one file, the plugin store's catalog, from {PluginCatalog.Default} or the address --catalog names: it reads "
        + $"no settings and changes nothing. {runtime} Offline, it says so and exits 1; a catalog written in a newer version of "
        + "its format is refused, and a newer Jason reads it.";

    public static Command Search(CliEnvironment env)
    {
        var command = new Command(
            "search",
            "List the plugins of the plugin store's catalog, or those every one of your words occurs in: in the id, name, "
            + "description, kind, category or a tag, in any case. The words are matched on this machine after the catalog "
            + "arrived and are never sent anywhere. Each entry is printed brief: its id, name, state (ready, or coming_soon: "
            + "planned by the Reply team and not installable) and kind, and its tags; jason plugin info <id> says the rest. "
            + Contract("It asks the runtime nothing."));
        var words = new Argument<string[]>("words")
        {
            Description = "Words to look for. None lists every entry.",
            Arity = ArgumentArity.ZeroOrMore,
        };
        var catalog = CatalogOption();
        var human = VerbOptions.Human();
        command.Arguments.Add(words);
        command.Options.Add(catalog);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) => SearchAsync(
            env,
            parseResult.GetValue(catalog),
            [.. (parseResult.GetValue(words) ?? []).Where(word => !string.IsNullOrWhiteSpace(word))],
            parseResult.GetValue(human),
            cancellationToken));
        return command;
    }

    public static Command Info(CliEnvironment env)
    {
        var command = new Command(
            "info",
            "Say what the plugin store's catalog knows of one plugin: its state in plain words — ready, with the line that "
            + "installs it where it is one of Jason's own, or coming soon, planned by the Reply team and not installable — its "
            + "description, author, version, content digest and licence, and what its package asks for. Under --human it also "
            + "says whether it is placed here, with the version placed: a plugin placed here is not offered for install, and "
            + "where the catalog lists a newer version than the one placed, jason plugin update <id> is named. "
            + Contract("In JSON it asks the runtime nothing; under --human it asks only plugin list, which says what is placed, "
                + "and waits at most five seconds for it: with no runtime answering in time, or one that refuses, it says that "
                + "this was not read and why, still exits 0, and starts none."));
        var id = new Argument<string>("id") { Description = "The plugin's id, as the catalog names it." };
        var catalog = CatalogOption();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(catalog);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            var named = parseResult.GetValue(id)!;
            if (!PluginIds.IsWellFormed(named))
            {
                throw new UsageException($"'{named}' is not a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
            }

            return InfoAsync(env, parseResult.GetValue(catalog), named, parseResult.GetValue(human), cancellationToken);
        });
        return command;
    }

    internal static Option<string?> CatalogOption() => new("--catalog")
    {
        Description = $"Read a different catalog: the https address of its catalog.json, or http on this machine. Default: {PluginCatalog.Default}. "
            + "Refused in a chat of Jason Desktop (JASON_CONFINED or JASON_CHAT_TURN) and inside a run (JASON_ATTEMPT_ID), where only the default is read.",
    };

    private static async Task<int> SearchAsync(CliEnvironment env, string? named, IReadOnlyList<string> words, bool human, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(env, named, human, cancellationToken).ConfigureAwait(false);
        if (read is not { } catalog)
        {
            return ExitCodes.ApiError;
        }

        var matching = PluginCatalog.Matching(catalog.Plugins, words);
        var response = new PluginSearchResponse(
            catalog.Address.AbsoluteUri,
            catalog.GeneratedAt,
            [.. matching.Select(entry => new PluginSearchEntry(entry.Id, entry.Name, entry.State, entry.Kind, entry.Tags))],
            catalog.Skipped);
        env.Out.WriteLine(human ? Listed(catalog, response, words.Count > 0) : JsonSerializer.Serialize(response, JasonJson.Options));
        return ExitCodes.Success;
    }

    private static async Task<int> InfoAsync(CliEnvironment env, string? named, string id, bool human, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(env, named, human, cancellationToken).ConfigureAwait(false);
        if (read is not { } catalog)
        {
            return ExitCodes.ApiError;
        }

        if (catalog.Plugins.FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)) is not { } found)
        {
            Refuse(env, human, new PluginCatalogException(
                PluginCatalogException.NotInCatalog,
                $"The plugin catalog at {catalog.Address.AbsoluteUri} lists no plugin '{id}'"
                + (catalog.Skipped > 0 ? $", among the entries it holds that this Jason can read ({Skipping(catalog.Skipped)})" : string.Empty)
                + ". jason plugin search lists what it holds."));
            return ExitCodes.ApiError;
        }

        found = Given(found);
        var response = new PluginInfoResponse(
            catalog.Address.AbsoluteUri,
            found.Id,
            found.Name,
            found.Description,
            found.State,
            found.Kind,
            found.Author,
            found.SourceType,
            found.Category,
            found.Tags,
            found.Version,
            found.Digest,
            found.License,
            found.Stars,
            found.Repo,
            found.Path,
            found.Url,
            found.Operations,
            found.Capabilities,
            found.InstallCommand);
        env.Out.WriteLine(human
            ? Described(found, await PlacedAsync(env, found.Id, cancellationToken).ConfigureAwait(false))
            : JsonSerializer.Serialize(response, JasonJson.Options));
        return ExitCodes.Success;
    }

    /// <summary>Whether a package of the id is placed here, by the runtime's <c>plugin.list</c>, with the version it gives; or why that was not read.</summary>
    private sealed record Placement(bool? Placed, string? Version, string? Unread);

    /// <summary>How long <c>plugin info --human</c> waits for the runtime's <c>plugin.list</c>: a loopback read answers at once, and a held runtime never holds the verb.</summary>
    internal static readonly TimeSpan PlacedWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// What is placed here, as <c>plugin list</c> answers it: asked under <c>--human</c> alone, so a person is never offered
    /// the install of what is placed, and waited for <see cref="PlacedWait"/> at most. A runtime that cannot be asked, that
    /// refuses, that does not answer in time or that answers what cannot be read leaves it unread, said in one line by its
    /// reason, and the verb still answers what the catalog says; nothing is printed of the read, and no runtime is started.
    /// </summary>
    private static async Task<Placement> PlacedAsync(CliEnvironment env, string id, CancellationToken cancellationToken)
    {
        const string NotRead = "Whether it is placed here was not read: ";
        var look = new DescriptorReader(env.Paths).Look();
        if (look.Descriptor is not { } descriptor)
        {
            return Unread(look.Denied
                ? "the runtime's descriptor is there, but this account may not read it; jason status checks the installation."
                : "no runtime answered; jason plugin list says it once one runs.");
        }

        RuntimeResponse response;
        using var wait = new CancellationTokenSource(PlacedWait, env.Clock ?? TimeProvider.System);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, wait.Token);
        try
        {
            using var client = new RuntimeClient(descriptor, env.AttemptFromEnvironment(), env.Error, env.HttpHandler, env.Clock, confined: env.Confined());
            response = await client.PostAsync(Operations.PluginList, RequestBody.Serialize(RequestBody.Empty()), bounded.Token).ConfigureAwait(false);
        }
        catch (Exception late) when (!cancellationToken.IsCancellationRequested
            && (late is RuntimeTimeoutException || (late is OperationCanceledException && wait.IsCancellationRequested)))
        {
            return Unread(string.Create(
                CultureInfo.InvariantCulture,
                $"the runtime did not answer within {PlacedWait.TotalSeconds:0} seconds; jason plugin list says it once it does."));
        }
        catch (Exception gone) when (!cancellationToken.IsCancellationRequested
            && gone is HttpRequestException or OperationCanceledException or ArgumentException or UriFormatException or InvalidOperationException)
        {
            return Unread("no runtime answered; jason plugin list says it once one runs.");
        }

        if (response.StatusCode == 401)
        {
            return Unread("the runtime refused this installation's token; jason status checks the installation.");
        }

        if (!response.IsSuccess)
        {
            return Unread("the runtime refused plugin list; jason plugin list says why.");
        }

        JsonNode? body;
        try
        {
            body = JsonNode.Parse(response.Body);
        }
        catch (JsonException)
        {
            body = null;
        }

        // Only an object with a list of plugins is the runtime's answer; anything else, another server's on a stale
        // descriptor's port say, is said as unreadable and never thrown.
        if (body is not JsonObject answer || answer["plugins"] is not JsonArray plugins)
        {
            return Unread("the answer at the runtime's address could not be read; jason plugin list says why.");
        }

        var held = plugins.OfType<JsonObject>().FirstOrDefault(plugin => plugin["id"] is JsonValue value && value.TryGetValue<string>(out var named) && named == id);
        return held is null
            ? new Placement(false, null, null)
            : new Placement(true, held["version"] is JsonValue version && version.TryGetValue<string>(out var text) ? text : null, null);

        static Placement Unread(string why) => new(null, null, NotRead + why);
    }

    /// <summary>
    /// The entry as these verbs give it, as the catalog card does: what a package gives (a version, a digest, a licence,
    /// stars) only on a ready entry, whatever the file says of a Coming soon one, and on Jason's own Official in place of
    /// stars.
    /// </summary>
    private static PluginCatalogEntry Given(PluginCatalogEntry entry) => entry.State == PluginCatalogState.Ready
        ? entry with { Stars = entry.SourceType == "official" ? null : entry.Stars }
        : entry with { Version = null, Digest = null, License = null, Stars = null };

    /// <summary>
    /// The catalog, or null after its refusal is printed. In a chat of Jason Desktop, where these verbs run without a card,
    /// and inside a run, where no person reads the command, another address is refused before any request: an address an
    /// agent chose could carry anything to anywhere, and name the form <c>plugin submit</c> hands the person's browser.
    /// </summary>
    internal static async Task<PluginCatalogDocument?> ReadAsync(CliEnvironment env, string? named, bool human, CancellationToken cancellationToken)
    {
        if (RefusesOption(env, named, human))
        {
            return null;
        }

        try
        {
            return await PluginCatalog.ReadAsync(env, PluginCatalog.Address(named), cancellationToken).ConfigureAwait(false);
        }
        catch (PluginCatalogException refused)
        {
            Refuse(env, human, refused);
            return null;
        }
    }

    /// <summary>
    /// Whether <c>--catalog</c> is refused for this call, its refusal printed: where it names an address and the call is a
    /// chat's or a run's (<see cref="KeptToTheDefault"/>). Asked before any request.
    /// </summary>
    internal static bool RefusesOption(CliEnvironment env, string? named, bool human)
    {
        if (named is null || KeptToTheDefault(env) is not { } variable)
        {
            return false;
        }

        Refuse(env, human, new PluginCatalogException(
            PluginCatalogException.OptionRefused,
            $"Under {variable} the plugin catalog is read only from {PluginCatalog.Default}, so --catalog is refused, before any request."));
        return true;
    }

    /// <summary>
    /// The variable that keeps this call to the catalog compiled in: a chat's (<c>JASON_CONFINED</c>, <c>JASON_CHAT_TURN</c>),
    /// else <c>JASON_ATTEMPT_ID</c> where it names a run, the marker the CLI's other run refusals read; or null.
    /// </summary>
    private static string? KeptToTheDefault(CliEnvironment env) =>
        env.FileHalfVariable()
        ?? (Confinement.Confines(env.AttemptFromEnvironment()) ? ExecutionEnvironment.AttemptIdVariable : null);

    internal static void Refuse(CliEnvironment env, bool human, PluginCatalogException refused) =>
        CliErrors.Print(env.Out, human, ExitCodes.ApiError, CliErrors.Serialize(refused.Code, refused.Message, refused.Retryable));

    private static string Said(PluginCatalogState state) => state switch
    {
        PluginCatalogState.Ready => "ready",
        PluginCatalogState.ComingSoon => "coming soon",
        _ => "not installable",
    };

    /// <summary>Where a state stands in the Plugins card's order, which <c>search --human</c> lists in; the sort is stable, so each group keeps the catalog's order.</summary>
    private static int InCardOrder(PluginCatalogState state) => state switch
    {
        PluginCatalogState.Ready => 0,
        PluginCatalogState.ComingSoon => 1,
        _ => 2,
    };

    private static string Skipping(int skipped) =>
        $"{skipped} {(skipped == 1 ? "entry it lists" : "entries it lists")} could not be read and {(skipped == 1 ? "was" : "were")} skipped";

    /// <summary>
    /// Text the file gave, as a terminal may be handed it: by the one rule the human views hold for a person's text
    /// (<see cref="RenderText.Shown"/>), so a control character, a direction override or a line separator is a mark that can
    /// be seen.
    /// </summary>
    private static string Shown(string text) => RenderText.Shown(text)!;

    private static string Listed(PluginCatalogDocument catalog, PluginSearchResponse response, bool filtered)
    {
        var total = catalog.Plugins.Count;
        var address = Shown(response.Catalog);
        var unknown = catalog.Plugins.Count(entry => entry.State == PluginCatalogState.NotInstallable);
        var head = filtered
            ? response.Plugins.Count == 0
                ? $"None of the {total} plugins in the catalog at {address} matches."
                : $"{response.Plugins.Count} of the {total} plugins in the catalog at {address} match."
            : $"The catalog at {address} lists {total} plugins: {catalog.Plugins.Count(entry => entry.State == PluginCatalogState.Ready)} ready, "
              + $"{catalog.Plugins.Count(entry => entry.State == PluginCatalogState.ComingSoon)} coming soon"
              + (unknown > 0 ? $", {unknown} not installable." : ".");
        var lines = new List<string> { head };
        if (response.Skipped > 0)
        {
            lines.Add($"{Skipping(response.Skipped)}.");
        }

        // In the card's order: ready entries first, then Coming soon, then the rest, each group as the catalog lists it.
        lines.AddRange(response.Plugins.OrderBy(entry => InCardOrder(entry.State)).Select(entry => $"  {Shown(entry.Id)}  {Shown(entry.Name)}  {Shown(entry.Kind)}, {Said(entry.State)}  ({string.Join(", ", entry.Tags.Select(Shown))})"));
        if (response.Plugins.Count > 0)
        {
            lines.Add("jason plugin info <id> says more of one; a coming soon plugin is planned and cannot be installed yet.");
        }

        return RenderText.Lines(lines);
    }

    /// <summary>
    /// One entry for a person. A ready plugin of Jason's own that is placed here is said as placed, with the version placed,
    /// and never offered for install; where the catalog lists a newer version, the line that updates it is named instead.
    /// </summary>
    private static string Described(PluginCatalogEntry entry, Placement placement)
    {
        var placedVersion = placement.Version is { } given ? Shown(given) : null;
        var own = placement.Placed == true && entry.InstallCommand is not null;
        var state = entry.State switch
        {
            PluginCatalogState.Ready when own => $"{Shown(entry.Name)} ({entry.Id}) is ready, and it is placed here{(placedVersion is null ? string.Empty : $": {placedVersion}")}.",
            PluginCatalogState.Ready when entry.InstallCommand is { } line => $"{Shown(entry.Name)} ({entry.Id}) is ready: {line} places it where this release publishes it; jason update check says whether a newer release does.",
            PluginCatalogState.Ready => $"{Shown(entry.Name)} ({entry.Id}) is ready in the catalog, and is not one of Jason's own: this release places only the packages it publishes, so no command here installs it.",
            PluginCatalogState.ComingSoon => $"{Shown(entry.Name)} ({entry.Id}) is coming soon: the Reply team plans it, and it cannot be installed yet.",
            _ => $"{Shown(entry.Name)} ({entry.Id}) cannot be installed: the catalog says it is '{Shown(entry.Availability)}'.",
        };
        var lines = new List<string> { state };
        if (own)
        {
            if (entry.UpdateCommand(placement.Version) is { } update)
            {
                lines.Add($"The catalog lists {Shown(entry.Version!)}: {update} brings it to what this release publishes, and jason update check says whether a newer release publishes more.");
            }
        }
        else
        {
            lines.Add(placement.Placed switch
            {
                true => $"It is placed here{(placedVersion is null ? string.Empty : $": {placedVersion}")}.",
                false => "It is not placed here.",
                null => placement.Unread!,
            });
        }

        lines.Add(Shown(entry.Description));
        lines.Add(
            $"A {Shown(entry.Kind)} plugin{(entry.Author is { } author ? $" by {Shown(author)}" : string.Empty)}{(entry.SourceType == "official" ? ", official" : string.Empty)}."
            + (entry.Category is { } category ? $" Category: {Shown(category)}." : string.Empty)
            + $" Tags: {string.Join(", ", entry.Tags.Select(Shown))}.");
        if (entry.Version is { } version)
        {
            lines.Add($"Version {Shown(version)}{(entry.Digest is { } digest ? $", {Shown(digest)}" : string.Empty)}{(entry.License is { } license ? $", licence {Shown(license)}" : string.Empty)}.");
        }

        if (entry.Capabilities is { } asks)
        {
            lines.Add("It asks for: " + Asked(asks) + ".");
        }

        if (entry.Url is { } url)
        {
            lines.Add($"Source: {Shown(url)}");
        }

        return RenderText.Lines(lines);
    }

    private static string Asked(PluginCatalogCapabilities asks)
    {
        var parts = new List<string>();
        if (asks.Http.Count > 0 || asks.HttpAnyGrantedHost)
        {
            parts.Add((asks.Http.Count > 0 ? $"hosts {string.Join(", ", asks.Http.Select(Shown))}" : "no host by name") + (asks.HttpAnyGrantedHost ? ", or any host granted" : string.Empty));
        }

        if (asks.Exec.Count > 0)
        {
            parts.Add($"programs {string.Join(", ", asks.Exec.Select(Shown))}");
        }

        if (asks.Env.Count > 0)
        {
            parts.Add($"variables {string.Join(", ", asks.Env.Select(Shown))}");
        }

        if (asks.Api.Count > 0)
        {
            parts.Add($"API families {string.Join(", ", asks.Api.Select(Shown))}");
        }

        if (asks.Files)
        {
            parts.Add("a folder to write in");
        }

        if (asks.Subscriptions.Count > 0)
        {
            parts.Add($"{asks.Subscriptions.Count} journal kind(s)");
        }

        return parts.Count == 0 ? "nothing" : string.Join("; ", parts);
    }
}
