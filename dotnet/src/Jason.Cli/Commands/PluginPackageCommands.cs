using System.CommandLine;
using System.Security;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Jason.Cli.Doctor;
using Jason.Cli.Files;
using Jason.Cli.Human;
using Jason.Cli.Moving;
using Jason.Cli.Plugins;
using Jason.Cli.Skills;
using Jason.Cli.Update;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Contracts.Update;

namespace Jason.Cli.Commands;

/// <summary>
/// What <c>jason plugin remove</c> prints: the package's directory, whether it was removed, and what the runtime answered the
/// reload without it. A refused reload carries the runtime's refusal under <c>error</c>, the routes it names that still
/// name the plugin under <c>routes</c>, and the packages it names under <c>refused_packages</c>. A package removed names,
/// under <c>settings_kept</c>, the grants, the configuration and the notification channel the settings file still holds for
/// its id, by their keys and never their values, and the file under <c>settings_file</c>. <c>left_at</c> is where the
/// package now is when it is neither deleted nor back in its place: removed and not deleted, or refused and not put back.
/// </summary>
public sealed record PluginRemoveResponse(
    string Id,
    string Directory,
    bool Removed,
    PluginLoad Load,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ErrorBody? Error = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Routes { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? SettingsKept { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SettingsFile { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? RefusedPackages { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LeftAt { get; init; }
}

/// <summary>What became of one package <c>jason plugin update</c> looked at.</summary>
public enum PluginUpdateState
{
    /// <summary>An earlier version the release's record holds, replaced by the release's.</summary>
    Updated,

    /// <summary>The release's own already, by its digest: left as it is.</summary>
    Current,

    /// <summary>Not a version the update replaces: edited or built here, older than the record, later, or unreadable. Left as it is.</summary>
    Left,

    /// <summary>To be replaced, and the release's package could not be fetched, checked or moved in: left as it was.</summary>
    Failed,
}

/// <summary>One package <c>jason plugin update</c> looked at: the version installed, where the record knows it, the release's, and what became of it.</summary>
public sealed record PluginUpdated(string Id, string? Installed, string Published, PluginUpdateState State, string? Reason);

/// <summary>
/// What <c>jason plugin update</c> prints: the release it read, each package it looked at, and, where one was replaced, what
/// the runtime answered the reload, with its refusal under <c>error</c> when it refused.
/// </summary>
public sealed record PluginUpdateResponse(string Release, IReadOnlyList<PluginUpdated> Plugins)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PluginLoad? Load { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ErrorBody? Error { get; init; }
}

/// <summary>
/// <c>plugin remove</c> and <c>plugin update</c>: the two verbs besides <c>install</c> that change the plugins directory, and
/// with it two more of the declared exceptions of the verb map. The runtime reads its plugins from disk and is never asked to
/// place or take away a package, so no operation stands behind either; of the runtime each asks the reload
/// <c>plugin reload</c> asks, and <c>remove</c>, when that reload is refused, asks <c>plugin.list</c> whether the plugins in
/// force hold the package. Neither reads the plugin catalog or a package that is not the release's, nor writes a setting;
/// <c>remove</c> reads the settings file only to name, by key and never by value, the grants, configuration and
/// notification channel it leaves.
/// </summary>
internal static class PluginPackageCommands
{
    /// <summary>Nothing is placed as the id named.</summary>
    internal const string NotPlaced = "plugin_not_placed";

    /// <summary>The release this build is publishes no package of the id named.</summary>
    internal const string NotPublished = "plugin_not_published";

    /// <summary>No release of this build could be read: a development build, a manifest that would not come, or another release's.</summary>
    internal const string ReleaseUnavailable = "plugin_release_unavailable";

    /// <summary>The package could not be moved aside, so nothing was removed.</summary>
    internal const string RemoveRefused = "plugin_remove_refused";

    /// <summary>
    /// Called with the directory a removed package was moved aside to, just before it is deleted, and refusing the delete by
    /// throwing: a test's only way to show what is said of a package left there, since what refuses a delete for real (a
    /// file a plugin child still holds on Windows) cannot be made on every platform.
    /// </summary>
    internal static AsyncLocal<Action<string>?> BeforeDelete { get; } = new();

    public static Command Remove(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "remove",
            "Take a placed plugin package off: plugins/<id> is moved aside, the runtime is asked to reload without it, and the "
            + "package is deleted once the runtime has loaded its plugins without it. A runtime that refuses that reload keeps "
            + "the plugins it had, and the package is put back as it was: nothing is removed, and the verb exits 1 with load: "
            + "rejected in its body, the runtime's refusal under error, under routes each route that still names the plugin, "
            + "and under refused_packages each package the refusal names, which says so in words when it is another package; "
            + "jason route unset takes a route away. A package the plugins in force do not hold is removed whatever the reload "
            + "answers, since taking it off changes nothing they run: after a refused reload the runtime is asked plugin list, "
            + "and the verb exits 1 with removed: true, so two broken packages never keep each other in. With no runtime answering nothing is removed and the verb exits 3, since only "
            + "the runtime can say whether a route still names the plugin, and a route that names a plugin no package is placed "
            + "for keeps the runtime's next start from loading any plugin; no runtime is started. A runtime that takes the reload "
            + "and does not answer it in time is request_timed_out: the package is put back and the verb exits 1, and jason "
            + "plugin list says what the runtime loaded. Any package placed as <id> is removed, the release's or one of your "
            + "own. Its grants and configuration under Plugins:Grants:<id> and Plugins:Config:<id>, a notification channel "
            + "under Notifications:Plugins:<id>, its routes and the data are never touched, and other packages are not; the body "
            + "names those the settings file still holds for the id under settings_kept, by their keys and never their values, "
            + "the one reason the settings file is read, and a channel left there stops delivering until a package of the id is "
            + "placed again. A package taken off that could not be deleted, or refused and not put back, is named under left_at. "
            + "A remove "
            + "stopped between the move and the runtime's answer (its console closed, say) can leave the package as "
            + "plugins/.old-<id>-<n> with nothing at plugins/<id>: move it back as plugins/<id>, and run this again if it is to go.");
        var id = new Argument<string>("id") { Description = "The plugin's id: its directory's name in the plugins directory." };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(reason);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            var by = ActorOption.Default(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env.AccountName);
            return RemoveAsync(env, WellFormed(parseResult.GetValue(id)!), parseResult.GetValue(reason), by, parseResult.GetValue(human), cancellationToken);
        });
        return command;
    }

    public static Command Update(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "update",
            "Bring the plugin packages placed here that this release publishes to the version it publishes, from the release "
            + "jason plugin install reads, each fetched and checked as jason plugin install checks it. A package at an earlier "
            + "version the release's record holds is replaced whole. A package already at the published digest is left, and "
            + "said so. One the record does not know (built or edited on this machine, or older than the record), a later one "
            + "and one that cannot be read are left as they are, and jason plugin install <id> --replace swaps one. With no id "
            + "every package placed here that the release publishes is looked at, and the body says what became of each; with "
            + "an id, an id the release does not publish is refused, saying why, and so is one not placed here. Packages the "
            + "release does not publish, settings, grants, routes and data are never touched, and the plugin catalog is not "
            + "read. No runtime is started: where a package was replaced, one that answers is asked once to reload, and "
            + "otherwise the packages load at the runtime's next start. A runtime that answers and refuses the reload leaves "
            + "the packages placed, and the verb exits 1 with load: rejected in its body and the runtime's refusal under error; "
            + "one that takes the reload and does not answer it in time leaves them placed too, and the verb exits 1 with "
            + "request_timed_out under error; a package that could not be replaced exits 1 too, left as it was.");
        var id = new Argument<string?>("id")
        {
            Description = "The plugin's id, as the release's manifest names it. None looks at every package the release publishes.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        var feed = new Option<string?>("--feed")
        {
            Description = "Read a different release: the https address of its manifest.json, or http on this machine. Default: the public release feed.",
        };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(feed);
        command.Options.Add(reason);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            var by = ActorOption.Default(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env.AccountName);
            var named = parseResult.GetValue(id) is { } given ? WellFormed(given) : null;
            return UpdateAsync(env, named, parseResult.GetValue(feed), parseResult.GetValue(reason), by, parseResult.GetValue(human), cancellationToken);
        });
        return command;
    }

    private static string WellFormed(string named) => PluginIds.IsWellFormed(named)
        ? named
        : throw new UsageException($"'{named}' is not a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");

    private static async Task<int> RemoveAsync(CliEnvironment env, string id, string? reason, JsonObject? actor, bool human, CancellationToken cancellationToken)
    {
        var target = env.Paths.PluginPackageDirectory(id);
        if (!Path.Exists(target))
        {
            Refuse(env, human, NotPlaced, $"Nothing is placed as '{id}' in {env.Paths.PluginsDirectory}, so nothing was removed. {Placed(env, id)}");
            return ExitCodes.ApiError;
        }

        // The package goes aside under a dot name, which no reload reads as a package, so the reload is asked of the plugins
        // without it while it can still be put back whole: deleting first would leave nothing to put back when the runtime
        // refuses, and a route that names a plugin no package is placed for keeps the next start from loading any plugin.
        var moves = PluginInstaller.MovesFor(env, cancellationToken);
        var aside = PluginInstaller.Aside(target);
        try
        {
            moves.Move(target, aside);
        }
        catch (PluginInstallException refused)
        {
            Refuse(env, human, RemoveRefused, $"{id} could not be moved aside, so nothing was removed: {refused.Message}");
            return ExitCodes.ApiError;
        }

        PluginReloadAnswer answer;
        try
        {
            answer = await PluginReload.AskAsync(env, reason, actor, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Interrupted before the runtime said anything: what was moved aside goes back where it was.
            moves.MoveBack(aside, target);
            throw;
        }

        if (answer.Load == PluginLoad.Activated)
        {
            var removed = Removed(env, id, target, aside, PluginLoad.Activated);
            env.Out.WriteLine(human ? RemovedSaid(removed, null) : JsonSerializer.Serialize(removed, JasonJson.Options));
            return ExitCodes.Success;
        }

        var refusedPackages = answer.Load == PluginLoad.Rejected ? RefusedPackages(answer.Refusal) : null;
        var routes = answer.Load == PluginLoad.Rejected ? Routes(answer.Refusal) : null;
        bool inForce;
        try
        {
            inForce = answer.Load != PluginLoad.Rejected || await InForceAsync(env, id, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            moves.MoveBack(aside, target);
            throw;
        }

        if (!inForce)
        {
            // The plugins in force do not hold it, so taking it off changes nothing they run: a package refused by the load
            // that started this runtime, or one placed since. Putting it back would let two broken packages keep each other in.
            env.Error.WriteLine(
                $"{id} was removed although the runtime refused to reload: the plugins in force did not hold it, so taking it off changes nothing they run. "
                + $"The runtime still refuses to reload{(refusedPackages is { Count: > 0 } ? $", for {And(refusedPackages)}" : string.Empty)}: {answer.RefusalText}");
            var removed = Removed(env, id, target, aside, PluginLoad.Rejected) with { Error = answer.Refusal };
            removed = removed with { Routes = routes, RefusedPackages = refusedPackages };
            env.Out.WriteLine(human ? RemovedSaid(removed, answer.RefusalText) : JsonSerializer.Serialize(removed, JasonJson.Options));
            return ExitCodes.ApiError;
        }

        // Put back before anything is said: the runtime kept the plugins it had, this one among them.
        var stuck = moves.MoveBack(aside, target);
        if (stuck is not null)
        {
            env.Error.WriteLine($"{id} could not be put back: {stuck} It is in {aside}; move it back to {target} to use it again.");
        }

        var back = Back(id, target, aside, stuck);
        if (answer.Load == PluginLoad.Rejected)
        {
            var others = Others(refusedPackages, id);
            env.Error.WriteLine(others.Count > 0
                ? $"Nothing was removed: the reload was refused for another package: {And(others)}, not for {id}, {back}: {answer.RefusalText}"
                : $"Nothing was removed: the runtime refused to reload without {id}, {back}: {answer.RefusalText}");
            var refused = new PluginRemoveResponse(id, target, Removed: false, PluginLoad.Rejected, answer.Refusal)
            {
                Routes = routes,
                RefusedPackages = refusedPackages,
                LeftAt = stuck is null ? null : aside,
            };
            env.Out.WriteLine(human ? RefusedSaid(refused, answer.RefusalText) : JsonSerializer.Serialize(refused, JasonJson.Options));
            return ExitCodes.ApiError;
        }

        var unreached = answer.Unreached;
        if (answer.TimedOut)
        {
            CliErrors.Print(
                env.Out,
                human,
                ExitCodes.ApiError,
                CliErrors.Serialize(
                    CliErrors.RequestTimedOut,
                    $"Nothing was removed: the runtime took the reload and did not answer it in time, {back}. "
                    + $"It may have reloaded without it: jason plugin list says what it loaded, and jason plugin reload loads {id} again."
                    + (unreached?.Message is { Length: > 0 } timedOut ? $" ({timedOut})" : string.Empty),
                    retryable: false));
            return ExitCodes.ApiError;
        }

        var why = answer.TokenRefused
            ? "the runtime at the descriptor's address refused the descriptor's capability token"
            : "no runtime answered";
        CliErrors.Print(
            env.Out,
            human,
            ExitCodes.RuntimeUnavailable,
            CliErrors.Serialize(
                unreached?.Code ?? CliErrors.RuntimeUnreachable,
                $"Nothing was removed: {why}{(stuck is null ? string.Empty : $", {back}")}. A package is taken off only once the runtime has reloaded without it, since only the "
                + $"runtime can say whether a route still names {id}, and a route that names a plugin no package is placed for "
                + "keeps the runtime's next start from loading any plugin. Start it with jason runtime start and run this again."
                + (unreached?.Message is { Length: > 0 } said ? $" ({said})" : string.Empty),
                unreached?.Retryable ?? true));
        return ExitCodes.RuntimeUnavailable;
    }

    private static async Task<int> UpdateAsync(CliEnvironment env, string? id, string? feed, string? reason, JsonObject? actor, bool human, CancellationToken cancellationToken)
    {
        var built = SkillsSource.BuildVersion(env);
        if (!SemanticVersion.TryParse(built, out var version))
        {
            Refuse(env, human, ReleaseUnavailable, $"This build reports its version as '{built}', which is not a version, so it has no release to update a plugin package to. Nothing was changed.");
            return ExitCodes.ApiError;
        }

        // No development build is ever published, so the public feed is not asked for one, as plugin install does not ask it.
        if (feed is null && version.IsDevelopment)
        {
            Refuse(env, human, ReleaseUnavailable, $"This build, {built}, is not a release, so no plugin package is published for it to update to. Name a release that carries one with --feed. Nothing was changed.");
            return ExitCodes.ApiError;
        }

        var release = UpdateFeed.PinnedFor(UpdateCommands.Address(feed), version);
        if (!UpdateFeed.IsAllowed(release))
        {
            Refuse(env, human, ReleaseUnavailable, $"'{release}' is not a feed this program reads: an https address, or http on this machine. Nothing was changed.");
            return ExitCodes.ApiError;
        }

        UpdateManifest manifest;
        try
        {
            manifest = await PluginInstaller.ManifestAsync(env, release, version, cancellationToken).ConfigureAwait(false);
        }
        catch (PluginInstallException unread)
        {
            Refuse(env, human, ReleaseUnavailable, unread.Message);
            return ExitCodes.ApiError;
        }

        var plan = PluginUpdates.Plan(manifest, env.Paths);
        if (id is not null)
        {
            if (!manifest.Plugins.ContainsKey(id))
            {
                // Said on the release's word alone: the catalog is not read, and nothing but the release's own is updated.
                Refuse(env, human, NotPublished,
                    $"{PluginInstaller.NotPublished(manifest, version, id, "update")} jason plugin update updates only a package the release publishes, "
                    + "to the version it publishes; a package of your own is updated by copying its directory in again and running jason plugin reload. Nothing was changed.");
                return ExitCodes.ApiError;
            }

            plan = [.. plan.Where(plugin => plugin.Id == id)];
            if (plan[0].State == PluginPlanState.NotInstalled)
            {
                Refuse(env, human, NotPlaced, $"Nothing is placed as '{id}' in {env.Paths.PluginsDirectory}, so there is nothing to update: jason plugin install {id} places the release's {id} {plan[0].Package.Version}. Nothing was changed.");
                return ExitCodes.ApiError;
            }
        }

        var looked = new List<PluginUpdated>();
        foreach (var plugin in plan.Where(plugin => plugin.State != PluginPlanState.NotInstalled))
        {
            looked.Add(await UpdatedAsync(env, release, plugin, cancellationToken).ConfigureAwait(false));
        }

        var response = new PluginUpdateResponse(version.ToString(), looked);
        var exit = looked.Any(plugin => plugin.State == PluginUpdateState.Failed) ? ExitCodes.ApiError : ExitCodes.Success;
        PluginReloadAnswer? answer = null;
        if (looked.Any(plugin => plugin.State == PluginUpdateState.Updated))
        {
            answer = await PluginReload.AskAsync(env, reason, actor, cancellationToken).ConfigureAwait(false);
            response = answer.TimedOut
                ? response with { Error = answer.Unreached }
                : response with { Load = answer.Load, Error = answer.Refusal is { } refusal && answer.Load == PluginLoad.Rejected ? refusal : null };
            if (answer.Load == PluginLoad.Rejected)
            {
                env.Error.WriteLine($"The packages are placed, and the runtime refused to reload: {answer.RefusalText}");
                exit = ExitCodes.ApiError;
            }
            else if (answer.TimedOut)
            {
                env.Error.WriteLine($"The packages are placed, and the runtime took the reload and did not answer it in time; it may still load them. jason plugin list says what it loaded. ({answer.Unreached?.Message})");
                exit = ExitCodes.ApiError;
            }
        }

        env.Out.WriteLine(human ? UpdatedSaid(response, answer) : JsonSerializer.Serialize(response, JasonJson.Options));
        return exit;
    }

    /// <summary>One package of the plan: replaced when it is behind, through the installer, and otherwise said as it is.</summary>
    private static async Task<PluginUpdated> UpdatedAsync(CliEnvironment env, Uri release, PluginPlan plugin, CancellationToken cancellationToken)
    {
        var published = plugin.Package.Version.ToString();
        var installed = plugin.Installed?.ToString();
        switch (plugin.State)
        {
            case PluginPlanState.Current:
                return new PluginUpdated(plugin.Id, installed, published, PluginUpdateState.Current, null);
            case PluginPlanState.Differs:
                return new PluginUpdated(plugin.Id, null, published, PluginUpdateState.Left,
                    $"{plugin.Id} differs from every package the release's record knows: built or edited on this machine, or older than the record. It was left as it is; jason plugin install {plugin.Id} --replace swaps it for the release's {published}.");
            case PluginPlanState.Later:
                return new PluginUpdated(plugin.Id, installed, published, PluginUpdateState.Left,
                    $"{plugin.Id} {installed} is later than the {published} this release publishes, so it was left as it is.");
            case PluginPlanState.Unreadable:
                return new PluginUpdated(plugin.Id, null, published, PluginUpdateState.Left,
                    $"{plugin.Id} could not be read as a package, so it was left as it is; jason plugin install {plugin.Id} --replace swaps it for the release's {published}.");
        }

        try
        {
            // What is in place must still be the package the plan read, by its digest, when the swap is made.
            await PluginInstaller.PlaceAsync(env, release, plugin.Id, plugin.Package, PluginInPlace.Digest(plugin.InstalledDigest!), keepDirectory: null, cancellationToken).ConfigureAwait(false);
            return new PluginUpdated(plugin.Id, installed, published, PluginUpdateState.Updated, null);
        }
        catch (PluginInstallException refused)
        {
            env.Error.WriteLine(refused.Message);
            return new PluginUpdated(plugin.Id, installed, published, PluginUpdateState.Failed, $"{plugin.Id} {installed} was not replaced: {refused.Message}");
        }
    }

    /// <summary>
    /// The package taken off: deleted where it can be, and otherwise named where it was left, with what the settings file
    /// keeps for its id. A delete refused (a file a plugin child still holds on Windows, say) changes nothing the runtime
    /// runs, since a name that starts with a dot is no package a load reads.
    /// </summary>
    private static PluginRemoveResponse Removed(CliEnvironment env, string id, string target, string aside, PluginLoad load)
    {
        string? why = null;
        try
        {
            BeforeDelete.Value?.Invoke(aside);
            DirectoryTrees.Delete(aside);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            why = left.Message;
        }

        var leftAt = Path.Exists(aside) ? aside : null;
        if (leftAt is not null)
        {
            env.Error.WriteLine($"{id} is taken off, and {aside} could not be deleted{(why is null ? string.Empty : $" ({why})")}: no load reads it, and it can be deleted once nothing holds its files.");
        }

        var (kept, unread) = SettingsKept(env, id);
        if (unread is not null)
        {
            env.Error.WriteLine($"The settings file at {env.Paths.UserSettingsFile} could not be read ({unread}), so whether it still holds grants, configuration or a notification channel for {id} is not said.");
        }

        return new PluginRemoveResponse(id, target, Removed: true, load)
        {
            SettingsKept = kept,
            SettingsFile = env.Paths.UserSettingsFile,
            LeftAt = leftAt,
        };
    }

    /// <summary>
    /// Whether the plugins in force hold <paramref name="id"/>, by the runtime's <c>plugin.list</c>; any answer that does not
    /// say it plainly is taken as yes, which keeps the safe order: the package is put back.
    /// </summary>
    private static async Task<bool> InForceAsync(CliEnvironment env, string id, CancellationToken cancellationToken)
    {
        using var unasked = new StringWriter();
        var (_, response) = await OperationRunner.SendAsync(env with { Out = unasked }, Operations.PluginList, RequestBody.Empty(), cancellationToken).ConfigureAwait(false);
        if (response is not { IsSuccess: true })
        {
            return true;
        }

        try
        {
            return JsonNode.Parse(response.Body)?["plugins"] is not JsonArray plugins
                || plugins.Any(plugin => plugin is JsonObject named && named["id"] is JsonValue value && value.TryGetValue<string>(out var held) && held == id);
        }
        catch (JsonException)
        {
            return true;
        }
    }

    /// <summary>The routes a refused reload names as naming a plugin no package is placed for.</summary>
    private static List<string> Routes(ErrorBody? refusal) =>
        [.. (refusal?.Details ?? [])
            .Where(detail => detail.Code == "route_plugin_unknown")
            .Select(detail => detail.Field)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The packages a refused reload names, by the directory each problem's field starts with
    /// (<c>&lt;directory&gt;/plugin.yaml#&lt;path&gt;</c>), in order.
    /// </summary>
    private static List<string> RefusedPackages(ErrorBody? refusal) =>
        [.. (refusal?.Details ?? [])
            .Select(detail => detail.Field)
            .OfType<string>()
            .Select(field => field.IndexOf("/plugin.yaml", StringComparison.Ordinal) is var at and > 0 ? field[..at] : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static List<string> Others(IReadOnlyList<string>? packages, string id) =>
        [.. (packages ?? []).Where(package => package != id)];

    /// <summary>What became of the package moved aside, as a sentence goes on after a comma.</summary>
    private static string Back(string id, string target, string aside, string? stuck) => stuck is null
        ? $"so {id} was put back in {target}"
        : $"and {id} could not be put back: it is in {aside}; move it back to {target} to use it again";

    /// <summary>
    /// The keys under which the settings file still holds a grant, a configuration or a notification channel for
    /// <paramref name="id"/>, read as the configuration reads the file — keys in any case, comments allowed — and never a
    /// value; or why it could not be read. A notification plugin is reached through <c>Notifications:Plugins:&lt;id&gt;</c>
    /// and never a route, so no reload refuses its removal, and this is where the person learns the channel is left.
    /// </summary>
    internal static (IReadOnlyList<string> Kept, string? Unread) SettingsKept(CliEnvironment env, string id)
    {
        string? text;
        try
        {
            text = File.Exists(env.Paths.UserSettingsFile) ? File.ReadAllText(env.Paths.UserSettingsFile) : null;
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException or SecurityException)
        {
            return ([], unreadable.Message);
        }

        if (text is null)
        {
            return ([], null);
        }

        try
        {
            using var document = JsonDocument.Parse(text, InstallationPlaces.Reading);
            var plugins = Child(document.RootElement, "Plugins");
            var notifications = Child(document.RootElement, "Notifications") is { } section ? Child(section, "Plugins") : null;
            return ([
                .. new[] { "Grants", "Config" }
                    .Where(section => plugins is { } found && Child(found, section) is { } named && Child(named, id) is not null)
                    .Select(section => $"Plugins:{section}:{id}"),
                .. notifications is { } channels && Child(channels, id) is not null ? [Channel(id)] : Array.Empty<string>(),
            ], null);
        }
        catch (JsonException notJson)
        {
            return ([], "it is not JSON the configuration reads: " + notJson.Message);
        }
    }

    private static string Channel(string id) => $"Notifications:Plugins:{id}";

    private static JsonElement? Child(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    /// <summary>The packages placed here, as a refusal names them.</summary>
    private static string Placed(CliEnvironment env, string id)
    {
        var ids = InstalledPlugins.Ids(env.Paths).Order(StringComparer.Ordinal).ToList();
        return ids.Count == 0
            ? "No plugin package is placed there."
            : $"The packages placed there: {string.Join(", ", ids)}. If the runtime still lists {id}, jason plugin reload drops it.";
    }

    private static void Refuse(CliEnvironment env, bool human, string code, string message) =>
        CliErrors.Print(env.Out, human, ExitCodes.ApiError, CliErrors.Serialize(code, message, retryable: false));

    private static string And(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}",
    };

    private static string RemovedSaid(PluginRemoveResponse removed, string? refusal)
    {
        var lines = new List<string>
        {
            removed.Load == PluginLoad.Activated
                ? $"Removed {removed.Id} from {removed.Directory}; the runtime has loaded its plugins without it."
                : $"Removed {removed.Id} from {removed.Directory}: the plugins in force did not hold it, so it was taken off whatever the reload answered.",
        };
        if (removed.LeftAt is { } left)
        {
            lines.Add($"{left} could not be deleted: no load reads it, and it can be deleted once nothing holds its files.");
        }

        if (removed.SettingsKept is { Count: > 0 } kept)
        {
            lines.Add(
                $"{And(kept)} {(kept.Count == 1 ? "stays" : "stay")} in {removed.SettingsFile} as {(kept.Count == 1 ? "it was" : "they were")}: "
                + $"nothing is granted, configured or delivered by {(kept.Count == 1 ? "it" : "them")} while no package of that id is placed, "
                + $"and a package placed again as {removed.Id} is.");
            if (kept.Contains(Channel(removed.Id)))
            {
                lines.Add(
                    $"The notification channel {Channel(removed.Id)} names stops delivering: no package of that id is placed to deliver it, "
                    + "so every notification says that channel was not attempted until one is placed again or the entry is taken out of the settings file.");
            }
        }

        if (removed.Load == PluginLoad.Rejected)
        {
            lines.Add(removed.RefusedPackages is { Count: > 0 } packages
                ? $"The runtime still refuses to reload: it was refused for another package: {And(packages)}. jason plugin validate checks a package's folder, and jason plugin remove takes one off."
                : "The runtime still refuses to reload.");
            if (removed.Routes is { Count: > 0 } routes)
            {
                lines.Add($"A route still names {removed.Id}: {string.Join(", ", routes)}. jason route unset takes one away.");
            }

            if (refusal is not null)
            {
                lines.Add(CliErrors.Sentence(refusal, ExitCodes.ApiError));
            }
        }

        return RenderText.Lines(lines);
    }

    private static string RefusedSaid(PluginRemoveResponse refused, string? refusal)
    {
        var others = Others(refused.RefusedPackages, refused.Id);
        var back = refused.LeftAt is { } left
            ? $"and {refused.Id} could not be put back: it is in {left}; move it back to {refused.Directory} to use it again."
            : $"so {refused.Directory} was put back as it was.";
        var lines = new List<string>
        {
            others.Count > 0
                ? $"Nothing was removed: the runtime refused to reload for another package: {And(others)}, not for {refused.Id}, and kept the plugins it had, {back}"
                : $"Nothing was removed: the runtime refused to reload without {refused.Id} and kept the plugins it had, {back}",
        };
        if (others.Count > 0)
        {
            lines.Add($"jason plugin validate checks {(others.Count == 1 ? "that package's folder" : "each of those packages' folders")}; mend {(others.Count == 1 ? "it" : "them")}, or take {(others.Count == 1 ? "it" : "them")} off with jason plugin remove, then run this again.");
        }

        if (refused.Routes is { Count: > 0 } routes)
        {
            lines.Add($"A route still names {refused.Id}: {string.Join(", ", routes)}. jason route unset takes one away; then run this again.");
        }

        if (refusal is not null)
        {
            lines.Add(CliErrors.Sentence(refusal, ExitCodes.ApiError));
        }

        return RenderText.Lines(lines);
    }

    private static string UpdatedSaid(PluginUpdateResponse response, PluginReloadAnswer? answer)
    {
        var lines = new List<string>();
        if (response.Plugins.Count == 0)
        {
            lines.Add($"No plugin package the release {response.Release} publishes is placed here; jason plugin install <id> places one.");
        }

        lines.AddRange(response.Plugins.Select(plugin => plugin.State switch
        {
            PluginUpdateState.Updated => $"{plugin.Id} {plugin.Installed} -> {plugin.Published}",
            PluginUpdateState.Current => $"{plugin.Id} {plugin.Published} is the version this release publishes; left as it is.",
            _ => plugin.Reason!,
        }));

        if (answer is not null)
        {
            lines.Add(answer.Load switch
            {
                PluginLoad.Activated => "The runtime has loaded them.",
                PluginLoad.Rejected => CliErrors.Sentence(answer.RefusalText ?? string.Empty, ExitCodes.ApiError),
                _ when answer.TimedOut => "The runtime took the reload and did not answer it in time; jason plugin list says what it loaded.",
                _ when answer.TokenRefused => "The runtime at the descriptor's address refused the descriptor's capability token, so they load at the runtime's next start.",
                _ => "No runtime answered, so they load at the runtime's next start.",
            });
        }

        return RenderText.Lines(lines);
    }
}
