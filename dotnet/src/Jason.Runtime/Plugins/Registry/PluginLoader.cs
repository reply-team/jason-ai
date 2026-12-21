using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Harness;
using Jason.Contracts.Ids;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Harness;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Subscriptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Plugins.Registry;

/// <summary>
/// One pass over the plugins directory: scan, read every manifest, hash every package, resolve grants, ask the
/// machine about the declared programs, and decide whether the set may be activated. The two kinds of problem
/// are kept apart on purpose — a package problem holds the whole set out, an environmental one holds back only
/// the plugin it belongs to.
/// </summary>
public sealed class PluginLoader(
    JasonPaths paths,
    ExecutableResolver resolver,
    IOptionsMonitor<PluginsOptions> options,
    TimeProvider clock,
    ILogger<PluginLoader> logger,
    PatternTiming? timing = null,
    HarnessHome? home = null,
    HarnessFolders? harness = null)
{
    /// <summary>How a manifest's binding patterns are probed: the runtime's one default, which a test replaces.</summary>
    private readonly PatternTiming _timing = timing ?? PatternTiming.Default;

    /// <summary>The home a file grant is held against: the one the runtime was given, as the harness root is, or the account's.</summary>
    private readonly string _home = home?.Directory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static readonly Action<ILogger, string, bool, int, int, Exception?> Loaded = LoggerMessage.Define<string, bool, int, int>(
        LogLevel.Information,
        new EventId(1, nameof(Loaded)),
        "Plugin load ({Source}): activated {Activated}, {Plugins} plugins from {Candidates} candidates");

    private static readonly Action<ILogger, int, Exception?> SectionRefused = LoggerMessage.Define<int>(
        LogLevel.Error,
        new EventId(5, nameof(SectionRefused)),
        "Plugin load refused: the Plugins section of the settings file has {Problems} problem(s); the previous snapshot stays active");

    private static readonly Action<ILogger, Exception?> SettingsFileRefused = LoggerMessage.Define(
        LogLevel.Error,
        new EventId(6, nameof(SettingsFileRefused)),
        "Plugin load refused: the settings file could not be read; the previous snapshot stays active");

    /// <summary>The settings file as a refusal names it: by its own name, never by the path to it, which holds the account's.</summary>
    public const string SettingsFileField = "settings.json";

    private static readonly Action<ILogger, string, string, Exception?> CandidateRejected = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(2, nameof(CandidateRejected)),
        "Plugin candidate {Directory} is not loadable: {Codes}");

    private static readonly Action<ILogger, string, string, Exception?> CandidateUnavailable = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(3, nameof(CandidateUnavailable)),
        "Plugin {Directory} is unavailable on this machine: {Codes}");

    private static readonly Action<ILogger, string, int, int, int, Exception?> GrantsResolved = LoggerMessage.Define<string, int, int, int>(
        LogLevel.Debug,
        new EventId(4, nameof(GrantsResolved)),
        "Plugin {Id} granted {Exec} executables, {Http} hosts, {Env} variables");

    private static readonly Action<ILogger, string, int, Exception?> SubscriptionsGranted = LoggerMessage.Define<string, int>(
        LogLevel.Debug,
        new EventId(7, nameof(SubscriptionsGranted)),
        "Plugin {Id} granted {Subscriptions} subscriptions");

    public Task<LoadResult> LoadAsync(SnapshotSource source, CancellationToken cancellationToken) =>
        LoadAsync(source, probeTimeoutsHoldOnlyThePlugin: false, cancellationToken);

    /// <summary>
    /// A load. With <paramref name="probeTimeoutsHoldOnlyThePlugin"/>, a package whose only problems are binding probes
    /// that did not finish loads <c>unavailable</c> with <see cref="ProblemCodes.ProbeTimedOut"/> instead of refusing the
    /// load: the start's second load, where nobody is there to send a reload, and nothing else.
    /// </summary>
    public async Task<LoadResult> LoadAsync(SnapshotSource source, bool probeTimeoutsHoldOnlyThePlugin, CancellationToken cancellationToken)
    {
        PluginsOptions settings;
        try
        {
            settings = options.CurrentValue;
        }
        catch (OptionsValidationException refused)
        {
            // A load reads the ceilings every package is held to, so it cannot be performed against a section
            // the validator will not hand over. Working from the last value that validated would be the wrong
            // answer here and not the kind one: a reload is an operator asking to make the file true now, and
            // activating a set built from settings the file no longer holds is exactly what they did not ask
            // for. So it is the same rejected reload a bad package gets, naming the setting, with the previous
            // snapshot left active — and never an exception nobody translated, which says the runtime broke.
            return Refused(source, refused);
        }
        var bounds = new ManifestBounds(settings.Limits.MaxTimeoutMs, settings.Limits.MaxMemoryMb);
        var environment = CurrentEnvironment();
        var candidates = new List<CandidateReport>();
        var plugins = new List<LoadedPlugin>();

        foreach (var candidate in PackageScanner.Scan(paths))
        {
            if (!candidate.HasManifest)
            {
                // A stray folder is not a plugin, and must never stand between every other plugin and the user.
                candidates.Add(new CandidateReport(
                    candidate.Name,
                    null,
                    CandidateStatus.Skipped,
                    [new ManifestProblem(ProblemCodes.ManifestMissing, PackageScanner.ManifestFileName, $"'{candidate.Name}' holds no {PackageScanner.ManifestFileName}.")]));
                continue;
            }

            var (loaded, plugin) = await LoadCandidateAsync(candidate, bounds, settings, environment, probeTimeoutsHoldOnlyThePlugin, startsPrograms: true, bounded: false, cancellationToken).ConfigureAwait(false);
            candidates.Add(loaded);
            if (plugin is not null)
            {
                plugins.Add(plugin);
            }

            switch (loaded.Status)
            {
                case CandidateStatus.Invalid:
                    CandidateRejected(logger, loaded.Directory, Codes(loaded.Problems), null);
                    break;
                case CandidateStatus.Unavailable:
                    CandidateUnavailable(logger, loaded.Directory, Codes(loaded.Problems), null);
                    break;
                default:
                    break;
            }
        }

        var activated = candidates.All(candidate => candidate.Status != CandidateStatus.Invalid);
        var now = clock.GetUtcNow().UtcDateTime;
        var report = new ReloadReport(now, source, activated, candidates, []);
        Loaded(logger, source.ToString(), activated, plugins.Count, candidates.Count, null);

        return new LoadResult(
            activated ? new PluginSnapshot(PublicId.New(PluginProtocol.SnapshotIdPrefix), now, source, plugins) : null,
            report);
    }

    /// <summary>
    /// The checks a reload makes of one package, on a folder that need not be in the plugins directory: the manifest read
    /// against the same rules and ceilings, the package hashed, the grants the settings give its id resolved, and the
    /// declared programs looked for. It loads nothing — the snapshot, the last reload's report and the journal are not
    /// touched — and it starts no program: the version command a reload runs for a granted program is not run, so a
    /// manifest read from anywhere never chooses the arguments a program the person granted is started with. A folder
    /// with no manifest is reported as a reload reports it, <c>skipped</c> with <c>manifest_missing</c>. Nothing is
    /// logged: the folder is a value a request carried.
    /// </summary>
    /// <param name="folder">A full path to a folder that is there; the caller holds it to where a package may be read from.</param>
    /// <returns>The report a reload would make of the package, and the plugin it would load, or null where it would load none.</returns>
    /// <exception cref="OptionsValidationException">The <c>Plugins</c> section is invalid, so no package can be measured against it.</exception>
    public async Task<(CandidateReport Report, LoadedPlugin? Plugin)> ValidateAsync(string folder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var settings = options.CurrentValue;
        var candidate = new CandidateDirectory(OnDiskName(folder), folder, File.Exists(Path.Combine(folder, PackageScanner.ManifestFileName)));
        if (!candidate.HasManifest)
        {
            return (new CandidateReport(
                candidate.Name,
                null,
                CandidateStatus.Skipped,
                [new ManifestProblem(ProblemCodes.ManifestMissing, PackageScanner.ManifestFileName, $"'{candidate.Name}' holds no {PackageScanner.ManifestFileName}.")]), null);
        }

        var bounds = new ManifestBounds(settings.Limits.MaxTimeoutMs, settings.Limits.MaxMemoryMb);
        return await LoadCandidateAsync(candidate, bounds, settings, CurrentEnvironment(), probeTimeoutsHoldOnlyThePlugin: false, startsPrograms: false, bounded: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The name a folder has on disk, which is the name a reload reads from the directory that holds it. A request's
    /// spelling can differ from it only in case, and only where the file system ignores case (Windows, and macOS by
    /// default); that difference is taken from the disk, so the id is compared as a reload compares it. Only the names in
    /// the folder that holds it are read, never what they hold.
    /// </summary>
    private static string OnDiskName(string folder)
    {
        var spelt = Path.GetFileName(folder);
        if (Path.GetDirectoryName(folder) is not { } parent)
        {
            return spelt;
        }

        try
        {
            string? found = null;
            var names = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = false };
            foreach (var entry in new DirectoryInfo(parent).EnumerateDirectories("*", names))
            {
                if (string.Equals(entry.Name, spelt, StringComparison.Ordinal))
                {
                    return spelt;
                }

                if (string.Equals(entry.Name, spelt, StringComparison.OrdinalIgnoreCase))
                {
                    found ??= entry.Name;
                }
            }

            return found ?? spelt;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return spelt;
        }
    }

    /// <summary>
    /// A load that never looked at a package, because the section it reads its own ceilings from is invalid. The
    /// report is what <c>plugin.list</c> shows afterwards and what the caller is answered with, in the
    /// vocabulary an operator repairing an installation already reads.
    /// </summary>
    private LoadResult Refused(SnapshotSource source, OptionsValidationException refused)
    {
        var problems = refused.Failures
            .Select(failure => new ErrorDetail(
                SettingsFailure.Name(PluginsOptions.Section, failure),
                ProblemCodes.PluginsSettingsInvalid,
                failure))
            .ToList();

        SectionRefused(logger, problems.Count, null);
        return new LoadResult(null, new ReloadReport(clock.GetUtcNow().UtcDateTime, source, Activated: false, [], [], problems));
    }

    /// <summary>
    /// A reload that never looked at a package, because the settings file it resolves the grants and the global routes
    /// from is there and could not be read: it is not valid JSON, or another handle holds it. It is refused as a
    /// <c>Plugins</c> section the validator will not hand over is, and for the same reason — activating a set built from
    /// settings the file no longer holds is exactly what the operator did not ask for — with one detail that names the
    /// file and the failure by its type, and for JSON by its line and byte, never by anything the file holds.
    /// </summary>
    public LoadResult Unreadable(SnapshotSource source, SettingsFileFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var problem = new ErrorDetail(
            SettingsFileField,
            ProblemCodes.SettingsFileUnreadable,
            $"the settings file could not be read ({failure.Describe()}), so nothing it grants or routes can be resolved; fix it, or close what holds it open, and reload again.");
        SettingsFileRefused(logger, null);
        return new LoadResult(null, new ReloadReport(clock.GetUtcNow().UtcDateTime, source, Activated: false, [], [], [problem]));
    }

    /// <summary>
    /// The runtime's own environment, as the base every plugin child is built from. Read here rather than in the
    /// child, because the child is given a fresh environment and never inherits one.
    /// </summary>
    public static Dictionary<string, string> CurrentEnvironment()
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var current = new Dictionary<string, string>(comparer);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string name && entry.Value is string value)
            {
                current[name] = value;
            }
        }

        return current;
    }

    private async Task<(CandidateReport Report, LoadedPlugin? Plugin)> LoadCandidateAsync(
        CandidateDirectory candidate,
        ManifestBounds bounds,
        PluginsOptions settings,
        Dictionary<string, string> environment,
        bool probeTimeoutsHoldOnlyThePlugin,
        bool startsPrograms,
        bool bounded,
        CancellationToken cancellationToken)
    {
        // A validation reads a folder a request named, so it walks it bounded before it reads a byte (BoundedPackageRead):
        // the files it hashes are the ones that walk found, and the manifest is read from among them, up to its size.
        IReadOnlyList<PackageFile>? walked = null;
        string yaml;
        if (bounded)
        {
            var location = "(package)";
            try
            {
                walked = BoundedPackageRead.Files(candidate.Path);
                location = PackageScanner.ManifestFileName;
                yaml = BoundedPackageRead.Manifest(walked, PackageScanner.ManifestFileName, PluginValidation.MaxManifestBytes);
            }
            catch (PackageTooLargeException exception)
            {
                return (Invalid(candidate, null, ProblemCodes.PackageTooLarge, location, exception.Message), null);
            }
            catch (PackageEntryRefusedException exception)
            {
                return (Invalid(candidate, null, ProblemCodes.PackageUnreadable, location, exception.Message), null);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return (Invalid(candidate, null, ProblemCodes.PackageUnreadable, location, Unread(exception)), null);
            }
        }
        else
        {
            try
            {
                yaml = await File.ReadAllTextAsync(Path.Combine(candidate.Path, PackageScanner.ManifestFileName), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return (Invalid(candidate, null, ProblemCodes.PackageUnreadable, PackageScanner.ManifestFileName, exception.Message), null);
            }
        }

        // A validation looks for the entry module among the files its walk found, and refuses one under a hidden name.
        var read = walked is null
            ? ManifestReader.Read(yaml, candidate.Name, candidate.Path, bounds, _timing, probeTimeoutsHoldOnlyThePlugin)
            : ManifestReader.Read(
                yaml,
                candidate.Name,
                candidate.Path,
                bounds,
                _timing,
                probeTimeoutsHoldOnlyThePlugin,
                SubscribableKinds.Catalog,
                walked.Select(file => file.Path).ToHashSet(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase));
        if (read.Manifest is null)
        {
            return (new CandidateReport(candidate.Name, null, CandidateStatus.Invalid, read.Problems), null);
        }

        var manifest = read.Manifest;
        PackageDigestResult digest;
        try
        {
            digest = walked is null ? PackageDigest.Compute(candidate.Path) : PackageDigest.Compute(walked);
        }
        catch (PackageTooLargeException exception)
        {
            return (Invalid(candidate, manifest.Id, ProblemCodes.PackageTooLarge, "(package)", exception.Message), null);
        }
        catch (PackageEntryRefusedException exception)
        {
            return (Invalid(candidate, manifest.Id, ProblemCodes.PackageUnreadable, "(package)", exception.Message), null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (Invalid(candidate, manifest.Id, ProblemCodes.PackageUnreadable, "(package)", bounded ? Unread(exception) : exception.Message), null);
        }

        var grants = GrantResolver.Resolve(manifest, settings.Grants.GetValueOrDefault(manifest.Id));
        if (!bounded)
        {
            GrantsResolved(logger, manifest.Id, grants.Exec.Count, grants.Http.Count, grants.Env.Count, null);
            SubscriptionsGranted(logger, manifest.Id, grants.Subscriptions.Count, null);
        }

        // A directory is frozen as written and as it leads, so the door can tell a path it was given from one that has
        // moved since. Each that may not stand is named, and one that may does not save the load.
        var refused = RefusedFileGrants(grants);
        if (refused.Count > 0)
        {
            return (new CandidateReport(candidate.Name, manifest.Id, CandidateStatus.Invalid, refused), null);
        }

        grants = grants with { FileDirectories = [.. grants.Files.Select(directory => new FileDirectoryGrant(directory, FolderPaths.Real(directory)))] };

        var executables = await ResolveExecutablesAsync(manifest, grants, settings, environment, startsPrograms, cancellationToken).ConfigureAwait(false);
        // A manifest read with problems is one the start's second load kept for its unfinished probes alone: those come
        // first, environmental, and hold the plugin back like any other.
        var problems = new List<ManifestProblem>(read.Problems);
        problems.AddRange(grants.Warnings);
        problems.AddRange(executables.Select(executable => executable.Problem).OfType<ManifestProblem>());

        // A warning about a grant says something about the settings, not about whether the plugin can run.
        var status = problems.Any(problem => problem.Environmental) ? PluginStatus.Unavailable : PluginStatus.Valid;
        var plugin = new LoadedPlugin(
            manifest,
            candidate.Path,
            digest.Digest,
            executables,
            grants,
            new EffectivePluginLimits(
                Clamp(manifest.Limits.TimeoutMs ?? settings.Limits.TimeoutMs, settings.Limits.MaxTimeoutMs),
                Clamp(manifest.Limits.MemoryMb ?? settings.Limits.MemoryMb, settings.Limits.MaxMemoryMb)),
            status,
            problems)
        {
            Config = FrozenConfig(settings.Config.GetValueOrDefault(manifest.Id)),

            // Whether a stand-in variable holds text is read here, once, as the grants it rests on are: the names are
            // kept, never the text.
            ConfigVariables = ConfigKeys.PresentVariables(manifest.Config, grants.Env, environment),
        };

        var candidateStatus = status == PluginStatus.Valid ? CandidateStatus.Valid : CandidateStatus.Unavailable;
        return (new CandidateReport(candidate.Name, manifest.Id, candidateStatus, problems), plugin);
    }

    private async Task<IReadOnlyList<ResolvedExecutable>> ResolveExecutablesAsync(
        PluginManifest manifest,
        ResolvedGrants grants,
        PluginsOptions settings,
        Dictionary<string, string> environment,
        bool startsPrograms,
        CancellationToken cancellationToken)
    {
        if (manifest.Capabilities.Exec is null)
        {
            return [];
        }

        var resolved = new List<ResolvedExecutable>();
        var requests = manifest.Capabilities.Exec.Executables;
        for (var index = 0; index < requests.Count; index++)
        {
            var request = requests[index];
            var executable = resolver.Resolve(request, index);

            // Presence is established for every declared program; the version command runs only for one the user
            // granted, because a reload must never start a program nobody consented to; and never for a validation, whose
            // manifest may be read from any folder and would otherwise choose what a granted program is started with.
            if (startsPrograms
                && executable.Path is not null
                && request.VersionCommand is not null
                && grants.Exec.Contains(request.Name, StringComparer.Ordinal))
            {
                var childEnvironment = BaseEnvironment.Build(environment, grants.Env);
                executable = await resolver.CheckVersionAsync(
                    executable,
                    request,
                    index,
                    childEnvironment,
                    TimeSpan.FromMilliseconds(settings.Invoker.VersionCheckTimeoutMs),
                    cancellationToken,
                    new Redactor(grants.Env.Select(name => childEnvironment.GetValueOrDefault(name)))).ConfigureAwait(false);
            }

            resolved.Add(executable);
        }

        return resolved;
    }

    private List<ManifestProblem> RefusedFileGrants(ResolvedGrants grants)
    {
        var refused = new List<ManifestProblem>();
        if (grants.Files.Count == 0)
        {
            return refused;
        }

        for (var index = 0; index < grants.Files.Count; index++)
        {
            if (FileGrantRefusal(grants.Files[index]) is { } sentence)
            {
                refused.Add(new ManifestProblem(ProblemCodes.GrantPathRefused, string.Create(CultureInfo.InvariantCulture, $"grants.files[{index}]"), sentence));
            }
        }

        return refused;
    }

    /// <summary>
    /// Why a load would refuse this directory as a <c>Files</c> grant, in the sentence the refusal says, or null where it
    /// would keep it: held against the home and the harness root this load holds every grant against.
    /// </summary>
    internal string? FileGrantRefusal(string directory) =>
        HarnessRoot.GrantRefusal(directory, paths, _home, harness?.Root ?? HarnessRoot.Of(new HarnessOptions(), _home));

    private static CandidateReport Invalid(CandidateDirectory candidate, string? id, string code, string path, string message) =>
        new(candidate.Name, id, CandidateStatus.Invalid, [new ManifestProblem(code, path, message)]);

    /// <summary>
    /// What a validation says of a file or folder the system would not let it read: the kind of failure, never the path
    /// the system's own message carries, which a request named and is not said back.
    /// </summary>
    private static string Unread(Exception exception) =>
        exception is UnauthorizedAccessException
            ? "a file or folder of the package could not be read: this account may not read it."
            : $"a file or folder of the package could not be read ({exception.GetType().Name}).";

    private static int Clamp(int asked, int ceiling) => Math.Min(asked, ceiling);

    /// <summary>A plugin's configuration as this load saw it, copied; a key written as nothing is no key.</summary>
    private static FrozenDictionary<string, string> FrozenConfig(Dictionary<string, string>? config) =>
        (config ?? []).Where(entry => entry.Value is not null).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static string Codes(IReadOnlyList<ManifestProblem> problems) =>
        string.Join(", ", problems.Select(problem => problem.Code).Distinct(StringComparer.Ordinal));
}
