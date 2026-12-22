using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Human;
using Jason.Cli.Plugins;
using Jason.Cli.Skills;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Contracts.Update;

namespace Jason.Cli.Commands;

/// <summary>
/// The <c>plugin</c> verb group: what the runtime has loaded, the one explicit act that replaces it, what a person grants a
/// plugin and the settings they give it, an author's check of a package, and seven verbs that are no operation. <c>install</c> places a package the release publishes in the plugins
/// directory and then asks for the same reload <c>reload</c> asks for. <c>search</c> and <c>info</c> read the plugin
/// store's catalog (<see cref="PluginCatalogCommands"/>) and ask the runtime nothing but <c>plugin.list</c> under
/// <c>info --human</c>. <c>new</c> writes a skeleton as a
/// new folder in the plugins directory and asks the runtime nothing. <c>submit</c> asks what <c>validate</c> asks, reads
/// the catalog, and opens, or prints, the catalog's update or submission form, sending nothing. <c>update</c> and
/// <c>remove</c> bring the placed packages to the release's or take one off (<see cref="PluginPackageCommands"/>), and ask
/// only that reload. A package of a person's own is still a directory copied in by hand, and a reload that finds a broken
/// package changes nothing.
/// </summary>
public static class PluginCommands
{
    public static Command Build(CliEnvironment env, Option<string?> actor)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(actor);

        var plugin = new Command("plugin", "Look a plugin up in the plugin store's catalog, place a plugin package the release publishes, bring the placed ones to the release's or take one off, show the plugins the runtime has loaded, load them again from disk, grant a plugin what its manifest asks for or take a grant back, and give a setting its manifest declares a value or take it out; and, for an author, write a new package's skeleton, check a package as a reload would, and open the catalog's form to list it.");
        plugin.Subcommands.Add(PluginCatalogCommands.Search(env));
        plugin.Subcommands.Add(PluginCatalogCommands.Info(env));
        plugin.Subcommands.Add(Install(env, actor));
        plugin.Subcommands.Add(PluginPackageCommands.Update(env, actor));
        plugin.Subcommands.Add(PluginPackageCommands.Remove(env, actor));
        plugin.Subcommands.Add(List(env, actor));
        plugin.Subcommands.Add(Reload(env, actor));
        plugin.Subcommands.Add(Grant(env, actor, revoke: false));
        plugin.Subcommands.Add(Grant(env, actor, revoke: true));
        plugin.Subcommands.Add(SetConfig(env, actor, unset: false));
        plugin.Subcommands.Add(SetConfig(env, actor, unset: true));
        plugin.Subcommands.Add(Validate(env, actor));
        plugin.Subcommands.Add(New(env));
        plugin.Subcommands.Add(Submit(env, actor));
        return plugin;
    }

    /// <summary>
    /// The verb's help is its contract, published where it is used: what it fetches, what it checks, what it never touches.
    /// </summary>
    private static Command Install(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "install",
            "Place a plugin package this release publishes in the plugins directory, then ask the runtime to load it. "
            + "It downloads the package the release's manifest.json names for the id, from the release's own directory, and "
            + "checks it twice: against its line in the release's checksums.txt, and, unpacked, against the content digest the "
            + "manifest gives. Only then is it moved in whole as plugins/<id>; on any refusal nothing is placed and exit 1 says "
            + "why. A different package already there under that id (edited or built on this machine, or another version) is "
            + "kept unless --replace says to swap it whole; the release's own package already there is left as it is. Other "
            + "packages, settings, grants and data are never touched, and no runtime is started: one that answers is asked to "
            + "reload, and otherwise the package loads at the runtime's next start. A runtime that answers and refuses the "
            + "reload leaves the package placed, and the verb exits 1 with load: rejected in its body and the runtime's refusal "
            + "under error. After a reload that answered, the body also carries the plugin's status, problems and capabilities "
            + "as the runtime answered them, and the settings file this CLI uses; with --human, each problem is named with the "
            + "runtime's words and each capability granted nothing of with the jason plugin grant command that grants it.");
        var id = new Argument<string>("id") { Description = "The plugin's id, as the release's manifest names it." };
        var feed = new Option<string?>("--feed")
        {
            Description = "Read a different release: the https address of its manifest.json, or http on this machine. Default: the public release feed.",
        };
        var replace = new Option<bool>("--replace")
        {
            Description = "Swap a different package already in plugins/<id> for the release's. Without it, such a package is kept and nothing is changed.",
        };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(feed);
        command.Options.Add(replace);
        command.Options.Add(reason);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            var by = ActorOption.Default(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env.AccountName);
            var named = parseResult.GetValue(id)!;
            if (!PluginIds.IsWellFormed(named))
            {
                throw new UsageException($"'{named}' is not a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
            }

            return InstallAsync(
                env,
                new InstallRequest(named, parseResult.GetValue(feed), parseResult.GetValue(replace), parseResult.GetValue(reason), by, parseResult.GetValue(human)),
                cancellationToken);
        });
        return command;
    }

    private sealed record InstallRequest(string Id, string? Feed, bool Replace, string? Reason, JsonObject? Actor, bool Human);

    private static async Task<int> InstallAsync(CliEnvironment env, InstallRequest request, CancellationToken cancellationToken)
    {
        var built = SkillsSource.BuildVersion(env);
        if (!SemanticVersion.TryParse(built, out var version))
        {
            env.Error.WriteLine($"This build reports its version as '{built}', which is not a version, so it has no release to fetch a plugin package from.");
            return ExitCodes.ApiError;
        }

        // No development build is ever published, so the public feed is not asked for one; a feed named here can carry
        // one, which is how a local build is tried and how the tests run.
        if (request.Feed is null && version.IsDevelopment)
        {
            env.Error.WriteLine(
                $"This build, {built}, is not a release, so no plugin package is published for it. Copy a package's directory into {env.Paths.PluginsDirectory} and run `jason plugin reload`, or name a release that carries one with --feed.");
            return ExitCodes.ApiError;
        }

        PluginPlaced placed;
        try
        {
            placed = await PluginInstaller.InstallAsync(env, UpdateCommands.Address(request.Feed), version, request.Id, request.Replace, cancellationToken).ConfigureAwait(false);
        }
        catch (PluginInstallException refused)
        {
            env.Error.WriteLine(refused.InPlaceDiffers && !request.Replace
                ? $"{refused.Message} --replace replaces it with the release's."
                : refused.Message);
            return ExitCodes.ApiError;
        }

        var (load, exit, refusal, loaded) = await LoadAsync(env, placed, request, cancellationToken).ConfigureAwait(false);
        var settingsFile = env.Paths.UserSettingsFile;
        env.Out.WriteLine(request.Human
            ? RenderText.Lines(
                new[]
                {
                    $"{Said(placed)} {Said(load)}",
                    loaded is null ? null : PluginRenderers.Problems(loaded),
                    loaded is null ? null : PluginRenderers.Ungranted(loaded.Id, loaded.Capabilities, loaded.Config),
                }.OfType<string>())
            : JsonSerializer.Serialize(
                new PluginInstallResponse(placed.Id, placed.Version.ToString(), placed.Directory, placed.Digest, placed.FileCount, placed.Placement, load, refusal)
                {
                    Status = loaded?.Status,
                    Problems = loaded?.Problems,
                    Capabilities = loaded?.Capabilities,
                    SettingsFile = load == PluginLoad.Activated ? settingsFile : null,
                },
                JasonJson.Options));
        return exit;
    }

    /// <summary>
    /// The reload <c>plugin reload</c> asks for, and its three answers. A runtime that answers and refuses is the verb's
    /// refusal: the package stays placed, and the runtime's envelope comes back to go in the body. A runtime that refuses
    /// the descriptor's token, or none that answers, is no failure of this verb: the package is placed, the runtime reads it
    /// when it starts, and starting one is the person's to decide. A reload performed answers the registry, and the placed
    /// plugin is read out of it as the runtime answered it.
    /// </summary>
    private static async Task<(PluginLoad Load, int Exit, ErrorBody? Refusal, PluginDto? Loaded)> LoadAsync(CliEnvironment env, PluginPlaced placed, InstallRequest request, CancellationToken cancellationToken)
    {
        var answer = await PluginReload.AskAsync(env, request.Reason, request.Actor, cancellationToken).ConfigureAwait(false);
        switch (answer.Load)
        {
            case PluginLoad.AtNextStart:
                env.Error.WriteLine(answer.TokenRefused
                    ? $"The runtime at the descriptor's address refused the descriptor's capability token, so {placed.Id} loads at the runtime's next start."
                    : $"No runtime answered, so {placed.Id} loads at the runtime's next start, or at `jason plugin reload` once one runs; then `jason plugin list --human` says what it asks for and what it is granted.");
                return (PluginLoad.AtNextStart, ExitCodes.Success, null, null);
            case PluginLoad.Rejected:
                env.Error.WriteLine($"{placed.Id} is placed, and the runtime refused to reload: {answer.RefusalText}");
                return (PluginLoad.Rejected, ExitCodes.ApiError, answer.Refusal, null);
            default:
                var registry = RenderText.Read<PluginRegistryDto>(answer.Registry!);
                var loaded = registry?.Plugins?.FirstOrDefault(plugin => string.Equals(plugin.Id, placed.Id, StringComparison.Ordinal));
                return (PluginLoad.Activated, ExitCodes.Success, null, loaded);
        }
    }

    private static string Said(PluginPlaced placed) => placed.Placement switch
    {
        PluginPlacement.AlreadyInPlace => $"{placed.Id} {placed.Version} was already in {placed.Directory}.",
        PluginPlacement.Replaced => $"Replaced what was in {placed.Directory} with {placed.Id} {placed.Version}.",
        _ => $"Placed {placed.Id} {placed.Version} in {placed.Directory}.",
    };

    private static string Said(PluginLoad load) => load switch
    {
        PluginLoad.Activated => "The runtime has loaded it.",
        PluginLoad.AtNextStart => "It loads at the runtime's next start.",
        _ => "The runtime did not load it.",
    };

    /// <summary>What <c>--human</c> says under what <c>list</c> and <c>reload</c> always said: what each plugin still needs.</summary>
    private const string HumanNeeds =
        "With --human, each unavailable plugin's problems are named with the runtime's words, and each capability a plugin "
        + "asks for and is granted nothing of is named with the jason plugin grant command that grants it, in force at once. "
        + "A variable the manifest declares as the stand-in of a setting that holds a value is not asked for: the plugin reads "
        + "the setting first.";

    private static Command List(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "list",
            "List the active snapshot: every plugin with its digest, capabilities, settings and problems. " + HumanNeeds
            + " With --human, each plugin that declares a setting or has one set also has a line naming the keys set, the "
            + "variables that stand in for one and the keys it will miss, never a value.");
        var human = VerbOptions.Human();
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());

            return OperationRunner.RunAsync(
                env,
                Operations.PluginList,
                RequestBody.Empty(),
                new RunOptions(parseResult.GetValue(human), json => PluginRenderers.Registry(json)),
                cancellationToken);
        });

        return command;
    }

    private static Command Reload(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "reload",
            "Read every package again and swap the snapshot, or keep the old one and say what is wrong. " + HumanNeeds + " " + ActorOption.ChangesJasonInsideARun);
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var body = RequestBody.Empty()
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return OperationRunner.RunAsync(
                env,
                Operations.PluginReload,
                body,
                new RunOptions(parseResult.GetValue(human), json => PluginRenderers.Reload(json)),
                cancellationToken);
        });

        return command;
    }

    /// <summary>The folder a verb names, full: as given where it is absolute, else under the folder the command runs in.</summary>
    private static string Folder(CliEnvironment env, string given)
    {
        if (string.IsNullOrWhiteSpace(given))
        {
            throw new UsageException("Name the package's folder.");
        }

        return Path.IsPathFullyQualified(given)
            ? Path.GetFullPath(given)
            : Path.GetFullPath(given, env.WorkingDirectory ?? Environment.CurrentDirectory);
    }

    /// <summary>
    /// <c>plugin.validate</c>, one to one: the checks a reload makes of one package, run by the runtime on a folder of this
    /// machine, and its digest. The CLI reads no manifest itself; it sends the folder, full.
    /// </summary>
    private static Command Validate(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "validate",
            "Check a package as a reload would, and give its digest, without loading it. The runtime reads the folder's "
            + "plugin.yaml against every rule a reload holds a package to, hashes the package, resolves the grants the settings "
            + "give its id and looks for the programs it declares; it starts none of them, writes nothing, and changes neither "
            + "the plugins in force nor the journal. A package that passes is answered as plugin list shows a plugin; one that does "
            + "not exits 1 with plugin_invalid, each problem one a reload gives it, with the reload's own code, or one of the "
            + "validation's own, stricter than a reload's: a link inside the folder, more than 1024 folders, a plugin.yaml over "
            + "1 MiB, an entry module under a name that starts with a dot. The folder is named as the plugin's id, as a package "
            + "in the plugins directory is, and is a folder of this machine. The validation refuses, where a reload would not, "
            + "a folder on a share (on Windows, where a path names one or a link in it leads to one), the home directory, the top of a drive, the data "
            + "directory or a folder holding any of them, and a folder inside the data directory that is not below its plugins "
            + "directory, the plugins directory itself included. " + HumanNeeds);
        var folder = new Argument<string>("dir") { Description = "The package's folder; a relative path is taken from the folder the command runs in." };
        var human = VerbOptions.Human();
        command.Arguments.Add(folder);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var body = RequestBody.Empty().Set("path", Folder(env, parseResult.GetValue(folder)!));

            return OperationRunner.RunAsync(
                env,
                Operations.PluginValidate,
                body,
                new RunOptions(parseResult.GetValue(human), json => PluginRenderers.Validated(json)),
                cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// A skeleton written as a new folder in the plugins directory, from the ones this executable carries: no runtime is
    /// asked anything, and nothing is loaded until a reload reads it.
    /// </summary>
    private static Command New(CliEnvironment env)
    {
        var command = new Command(
            "new",
            "Write the skeleton of a new plugin package as plugins/<id> in the data directory: plugin.yaml, main.js, a README "
            + "and a changelog, from the skeletons this jason carries, each of which passes jason plugin validate. The id names "
            + "the folder and the manifest's id; its name, description and homepage in plugin.yaml, and its README, are "
            + "placeholders to replace with your own, as are its vendor calls. Only a new folder is written, whole or not at all: a "
            + "folder already there under the id is refused with exit 1 and plugin_folder_exists, and left as it is. No runtime is asked anything and "
            + "nothing is loaded: jason plugin validate checks the package, and jason plugin reload loads it.");
        var id = new Argument<string>("id") { Description = "The plugin's id, which is also the folder's name: a lowercase letter, then lowercase letters, digits or dashes. A plugin for the catalog carries its author's name, as yourname-crm." };
        var kind = new Option<string>("--kind")
        {
            Description = "The kind of plugin: provider, which performs canonical operations for a campaign; notification, which delivers Jason's pointer to a channel; or subscriber, which is handed journal lines. Default: provider.",
            DefaultValueFactory = _ => PluginTemplates.DefaultKind,
        };
        kind.AcceptOnlyFromAmong([.. PluginTemplates.Kinds]);
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(kind);
        command.Options.Add(human);
        command.SetAction(parseResult =>
        {
            var named = parseResult.GetValue(id)!;
            if (!PluginIds.IsWellFormed(named))
            {
                throw new UsageException($"'{named}' is not a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
            }

            var chosen = parseResult.GetValue(kind)!;
            var folder = env.Paths.PluginPackageDirectory(named);
            IReadOnlyList<string> files;
            try
            {
                files = PluginTemplates.Write(folder, chosen, named);
            }
            catch (PluginTemplateException refused)
            {
                CliErrors.Print(env.Out, parseResult.GetValue(human), ExitCodes.ApiError, CliErrors.Serialize(PluginTemplates.FolderExists, refused.Message, retryable: false));
                return ExitCodes.ApiError;
            }

            env.Out.WriteLine(parseResult.GetValue(human)
                ? RenderText.Lines(
                [
                    $"Wrote the {chosen} skeleton {named} in {folder}: {string.Join(", ", files)}.",
                    $"Nothing is loaded. Replace its placeholders, then check it with `jason plugin validate \"{folder}\"` and load it with `jason plugin reload`.",
                ])
                : JsonSerializer.Serialize(new { id = named, kind = chosen, directory = folder, files }, JasonJson.Options));
            return ExitCodes.Success;
        });

        return command;
    }

    /// <summary>
    /// What <c>validate</c> asks, then the catalog read as <c>plugin search</c> reads it, and the form it publishes handed to
    /// the browser or printed: the update form where the catalog lists the package's id from the package's own repository,
    /// the submission form otherwise. Nothing is sent anywhere: the form is filled in and sent by the person, on the
    /// catalog's page. No form's address is written here; the catalog names both, and a page other than a repository's new-issue
    /// form on github.com is none this verb opens or prints (<see cref="PluginCatalog"/>). Under <c>JASON_CONFINED</c> the verb is refused whole
    /// (<see cref="ConfinedVerbs"/>), since a turn that only reads and proposes opens no page in the person's browser.
    /// </summary>
    private static Command Submit(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "submit",
            "Check a package as jason plugin validate does, then read the plugin store's catalog, as jason plugin search does, "
            + "and open in the default browser the form it publishes to list the package: the update form where the catalog "
            + "already lists the package's id from the package's own repository, the submission form otherwise. With --no-open, "
            + "or where no browser can be started, it prints the form's address. It sends nothing: the form asks for the public "
            + "repository the package is published in, and the person fills it in and sends it on the catalog's page. The "
            + "package's repository is --repo, else the manifest's homepage, where an address in a repository's tree, "
            + "https://github.com/<owner>/<repository>/tree/<ref>/<path>, names that repository. Where the catalog already lists "
            + "the package's id and neither names a repository on github.com, no form fits, so it opens and prints none and exits 1 "
            + "with plugin_repository_unknown: pass --repo. A package the validation refuses exits 1 with the "
            + "runtime's refusal and opens nothing, and so does a catalog that cannot be read or that names its form anywhere "
            + "but as a repository's new-issue form on github.com, https://github.com/<owner>/<repository>/issues/new with its "
            + "query and no user in the address; a runtime that cannot be asked exits 3.");
        var folder = new Argument<string>("dir") { Description = "The package's folder; a relative path is taken from the folder the command runs in." };
        var repo = new Option<string?>("--repo") { Description = "The public repository the package is published in, https://github.com/<owner>/<name>. Default: the manifest's homepage." };
        var noOpen = new Option<bool>("--no-open") { Description = "Print the form's address and open nothing." };
        var catalog = PluginCatalogCommands.CatalogOption();
        var human = VerbOptions.Human();
        command.Arguments.Add(folder);
        command.Options.Add(repo);
        command.Options.Add(noOpen);
        command.Options.Add(catalog);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            return SubmitAsync(
                env,
                Folder(env, parseResult.GetValue(folder)!),
                parseResult.GetValue(repo),
                parseResult.GetValue(catalog),
                parseResult.GetValue(noOpen),
                parseResult.GetValue(human),
                cancellationToken);
        });

        return command;
    }

    private static async Task<int> SubmitAsync(CliEnvironment env, string folder, string? repo, string? catalogNamed, bool noOpen, bool human, CancellationToken cancellationToken)
    {
        if (PluginCatalogCommands.RefusesOption(env, catalogNamed, human))
        {
            return ExitCodes.ApiError;
        }

        var (exit, response) = await OperationRunner.SendAsync(env, Operations.PluginValidate, RequestBody.Empty().Set("path", folder), human, cancellationToken).ConfigureAwait(false);
        if (response is null)
        {
            return exit;
        }

        if (!response.IsSuccess)
        {
            CliErrors.Print(env.Out, human, ExitCodes.ApiError, OperationRunner.ErrorText(response));
            return ExitCodes.ApiError;
        }

        var plugin = RenderText.Read<PluginDto>(response.Body);
        if (await PluginCatalogCommands.ReadAsync(env, catalogNamed, human, cancellationToken).ConfigureAwait(false) is not { } catalog)
        {
            return ExitCodes.ApiError;
        }

        var repository = Repository(repo ?? plugin?.Homepage);
        var listed = catalog.Plugins.FirstOrDefault(entry => string.Equals(entry.Id, plugin?.Id, StringComparison.Ordinal));
        var update = listed is not null && repository is not null && string.Equals(Repository(listed.Repo), repository, StringComparison.Ordinal);
        if ((update ? catalog.UpdateForm : catalog.SubmitForm) is not { } form)
        {
            PluginCatalogCommands.Refuse(env, human, new PluginCatalogException(
                PluginCatalogException.Invalid,
                $"What {catalog.Address.AbsoluteUri} answered is not a plugin catalog this Jason reads: it publishes no new-issue form of a repository on github.com, https://github.com/<owner>/<repository>/issues/new with its query and no user in its address, to {(update ? "update a listing" : "submit a plugin")}."));
            return ExitCodes.ApiError;
        }

        if (listed is not null && repository is null)
        {
            CliErrors.Print(env.Out, human, ExitCodes.ApiError, CliErrors.Serialize(
                RepositoryUnknown,
                $"The catalog already lists '{listed.Id}' from {RenderText.Shown(listed.Repo) ?? "a repository it does not name"}, and this package names no "
                + "repository on github.com, neither by --repo nor by the manifest's homepage, so neither form fits: the catalog refuses a "
                + "second listing of an id, and a new version of a listing is an update from its own repository. Pass the repository "
                + "the package is published in with --repo https://github.com/<owner>/<name>. Nothing was opened or sent.",
                retryable: false));
            return ExitCodes.ApiError;
        }

        if (listed is not null && !update)
        {
            env.Error.WriteLine(
                $"The catalog already lists '{listed.Id}' from {RenderText.Shown(listed.Repo) ?? "a repository it does not name"}, and "
                + $"this package is published in {repository}"
                + ": a new version of a listing is an update from its own repository, and the catalog refuses a second listing of an id.");
        }

        var which = update ? "update" : "submit";
        var named = update ? "update form" : "submission form";
        var opened = !noOpen && env.Opener is { } opener && opener.Open(form.AbsoluteUri);
        if (!human)
        {
            // Beside the JSON document a person reads this line; under --human the text below says the address, once.
            env.Error.WriteLine(opened
                ? $"Opened the catalog's {named} in your browser: {form.AbsoluteUri}"
                : $"Open the catalog's {named} in your browser: {form.AbsoluteUri}");
        }

        env.Out.WriteLine(human
            ? RenderText.Lines(
            [
                $"{plugin?.Id} {plugin?.Version} passes the checks a reload makes. Digest: {plugin?.Digest}",
                $"{(opened ? "Opened" : "Open")} the {named}: {form.AbsoluteUri}",
                "It asks for the public repository the package is published in; nothing has been sent.",
            ])
            : JsonSerializer.Serialize(
                new { id = plugin?.Id, version = plugin?.Version, digest = plugin?.Digest, catalog = catalog.Address.AbsoluteUri, form = which, address = form.AbsoluteUri, opened },
                JasonJson.Options));
        return ExitCodes.Success;
    }

    /// <summary>The code of the refusal of <c>plugin submit</c> where the catalog lists the id and no repository is known.</summary>
    public const string RepositoryUnknown = "plugin_repository_unknown";

    /// <summary>
    /// A repository's address as the store compares it: an https GitHub repository, its owner and name in lower case, with
    /// no <c>.git</c> and no trailing slash; null for anything else, which no listing matches. An address in a repository's
    /// tree, <c>https://github.com/&lt;owner&gt;/&lt;repo&gt;/tree/&lt;ref&gt;[/&lt;path&gt;]</c>, names that repository: the
    /// homepage of a package published from a folder of a repository, as those of most of Jason's own are, is written so.
    /// </summary>
    internal static string? Repository(string? named)
    {
        if (named is null || !Uri.TryCreate(named.Trim(), UriKind.Absolute, out var address)
            || address.Scheme != Uri.UriSchemeHttps || !string.Equals(address.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = address.AbsolutePath.Trim('/').Split('/');
        var inTree = parts.Length > 3 && parts[2] == "tree" && parts[3].Length > 0;
        if (inTree)
        {
            parts = parts[..2];
        }

        if (parts.Length != 2 || parts.Any(string.IsNullOrEmpty))
        {
            return null;
        }

        var name = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        return name.Length == 0 ? null : $"https://github.com/{parts[0]}/{name}".ToLowerInvariant();
    }

    /// <summary>Each grant a flag names: the capability the request names, the noun a person reads, and what the flag's help says.</summary>
    private static readonly (string Flag, string Capability, string Placeholder, string Noun, string Grants)[] Grants =
    [
        ("--http", "http", "host", "host", "A host it may send requests to, as its manifest names it, or any host where the manifest says any_granted_host. * grants every host the manifest names."),
        ("--exec", "exec", "program", "program", "A program it may run, by the name its manifest gives it. * grants every program it names."),
        ("--env", "env", "name", "variable", "An environment variable it may read, by name. The value stays in the runtime's environment and is never written here. * grants every variable it names."),
        ("--api", "api", "family", "API family", "A family of Runtime API operations its handler may call (read, campaign, contact, workitem, suppression, report, journal.append), out of those its manifest asks for. * grants every family it asks for."),
        ("--files", "files", "path", "directory", "An absolute directory it may append lines in, where its manifest asks to write files. Never the home directory, the data directory or the harness root, a folder inside or holding one of them, or the top of a drive."),
        ("--subscription", "subscriptions", "kind", "journal kind", "A journal kind it is handed lines of, out of those its manifest subscribes to. * admits every kind it declares."),
    ];

    /// <summary>A grant named by no flag, or by more than one.</summary>
    internal const string OneGrant = "Name one grant: --http, --exec, --env, --api, --files or --subscription, once.";

    /// <summary>
    /// <c>grant</c> and <c>revoke</c>: one entry of one capability, written to the settings file by the runtime and in force
    /// when it answers. The runtime refuses what the manifest does not ask for, and what is asked from inside a run.
    /// </summary>
    private static Command Grant(CliEnvironment env, Option<string?> actor, bool revoke)
    {
        var command = new Command(
            revoke ? "revoke" : "grant",
            (revoke
                ? "Take a grant back. Written and in force at once; work already running keeps what it was started with. "
                : "Grant a plugin something its manifest asks for: a host, a program, a variable, an API family, a folder or a subscription. Written to the settings file and in force at once; a grant the manifest does not ask for is refused. ")
            + ActorOption.NoDefaultForAnAct + " " + ActorOption.ChangesJasonInsideARun);
        var id = new Argument<string>("id") { Description = "The plugin's id." };
        var flags = Grants.Select(grant => new Option<string?>(grant.Flag)
        {
            HelpName = grant.Placeholder,
            Description = revoke ? $"The {grant.Noun} to take back, as it was granted. * takes back a * entry and nothing named beside it." : grant.Grants,
        }).ToArray();
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        foreach (var flag in flags)
        {
            command.Options.Add(flag);
        }

        command.Options.Add(reason);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            var named = parseResult.GetValue(id)!;
            if (!PluginIds.IsWellFormed(named))
            {
                throw new UsageException($"'{named}' is not a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
            }

            var given = flags
                .Select((flag, at) => (Grant: Grants[at], Value: parseResult.GetValue(flag)))
                .Where(flag => flag.Value is not null)
                .ToList();
            if (given.Count != 1 || string.IsNullOrWhiteSpace(given[0].Value))
            {
                throw new UsageException(OneGrant);
            }

            var (grant, entry) = given[0];
            var body = RequestBody.Empty()
                .Set("plugin_id", named)
                .Set("capability", grant.Capability)
                .Set("entry", entry)
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()));
            ActorOption.Named(
                body,
                revoke ? "plugin revoke" : "plugin grant",
                "the CLI will not put this account's name on a change of what a plugin may use by itself",
                $"name who does it, e.g. {ActorOption.Name} human:<Name>");

            return OperationRunner.RunAsync(
                env,
                revoke ? Operations.PluginRevoke : Operations.PluginGrant,
                body,
                new RunOptions(parseResult.GetValue(human), json => PluginRenderers.Granted(json, named, Enum.Parse<PluginGrantCapability>(grant.Capability, ignoreCase: true), grant.Noun, entry!, revoke)),
                cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// The prompt a terminal is shown before a value is read from it without echo. It repeats no word of the command line:
    /// a value given by habit where the key belongs would be printed back beside it.
    /// </summary>
    internal const string ValuePrompt = "Value (not shown): ";

    /// <summary>
    /// What <c>set-config</c> and <c>unset-config</c> say of a command line that holds a word where none belongs, in place of
    /// the parser's own message, which repeats the word: the word may be the value, given there by habit.
    /// </summary>
    internal const string ValueNeverOnTheCommandLine =
        "takes a plugin's id and one key, and nothing more: a value is read from standard input, never from the command line. The words given are not repeated here, since one of them may be the value.";

    /// <summary>Whether <paramref name="verb"/>, as <c>CliApp</c> names a parsed one, is <c>plugin set-config</c> or <c>plugin unset-config</c>.</summary>
    internal static bool TakesItsValueOnStandardInput(string verb) => verb is "plugin set-config" or "plugin unset-config";

    /// <summary>
    /// <c>set-config</c> and <c>unset-config</c>: one setting the plugin's manifest declares, written to the settings file by
    /// the runtime and in force when it answers. The value travels on standard input and never in the command line, where a
    /// shell's history and the machine's list of processes would keep it; at a terminal it is asked for and read without
    /// being shown. Nothing here prints it: the answer is the plugins' list, which names keys and never values.
    /// </summary>
    private static Command SetConfig(CliEnvironment env, Option<string?> actor, bool unset)
    {
        var command = new Command(
            unset ? "unset-config" : "set-config",
            (unset
                ? "Take a setting a plugin's manifest declares out of the settings file. Written and in force at once; work already running keeps what it was started with. "
                : "Give a setting a plugin's manifest declares its value. The value is read from standard input, the whole of it less one final line break, and never from the command line; at a terminal it is asked for and not shown as it is typed, and in a terminal whose input is not the console (mintty, ssh without -t), pipe the value in. Written to the settings file and in force at once; a key the manifest does not declare is refused, and the value is never printed, logged or journaled. ")
            + ActorOption.NoDefaultForAnAct + " " + ActorOption.ChangesJasonInsideARun);
        var id = new Argument<string>("id") { Description = "The plugin's id." };
        var key = new Argument<string>("key")
        {
            Description = "The setting's key, as jason plugin list names it under the plugin's settings; for a notification channel named with a destination, the key its template makes for it, as <destination>_token.",
        };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Arguments.Add(key);
        command.Options.Add(reason);
        command.Options.Add(human);
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var named = parseResult.GetValue(id)!;
            if (!PluginIds.IsWellFormed(named))
            {
                throw new UsageException($"'{named}' is not a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
            }

            var setting = parseResult.GetValue(key)!;
            var body = RequestBody.Empty()
                .Set("plugin_id", named)
                .Set("key", setting)
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()));
            ActorOption.Named(
                body,
                unset ? "plugin unset-config" : "plugin set-config",
                "the CLI will not put this account's name on a change of a plugin's settings by itself",
                $"name who does it, e.g. {ActorOption.Name} human:<Name>");

            // Asked for only once the command line is known good, so nobody types a secret into a verb that was refused.
            if (!unset)
            {
                body.Set("value", await ValueAsync(env, cancellationToken).ConfigureAwait(false), onlyIfNotNull: false);
            }

            return await OperationRunner.RunAsync(
                env,
                unset ? Operations.PluginUnsetConfig : Operations.PluginSetConfig,
                body,
                new RunOptions(parseResult.GetValue(human), json => PluginRenderers.Configured(json, named, setting, unset)),
                cancellationToken).ConfigureAwait(false);
        });

        return command;
    }

    /// <summary>
    /// The value <c>set-config</c> sends: at a terminal, the line typed after the prompt, read without echo; otherwise the
    /// whole of standard input, read as strict UTF-8, less one final line break, which every shell's echo and here-document
    /// adds and no setting's text holds. Anything else is the value as it came: the runtime refuses an empty one, and one that
    /// holds a line break or white space at an end, by the rule it breaks and never by the text.
    /// </summary>
    private static async Task<string> ValueAsync(CliEnvironment env, CancellationToken cancellationToken)
    {
        if (env.HiddenLine is { } hidden)
        {
            await env.Error.WriteAsync(ValuePrompt).ConfigureAwait(false);
            await env.Error.FlushAsync(cancellationToken).ConfigureAwait(false);
            var typed = hidden() ?? string.Empty;
            await env.Error.WriteLineAsync().ConfigureAwait(false);
            return typed;
        }

        var text = await (env.In ?? TextReader.Null).ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        return text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2]
            : text.EndsWith('\n') ? text[..^1]
            : text;
    }
}
