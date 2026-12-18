using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Harness;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Harness;
using Jason.Runtime.Plugins.Manifest;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Plugins.Registry;

/// <summary>
/// <c>plugin.validate</c>: the checks a reload makes of one package, run on a folder of this machine, and its digest, for
/// an author before a package is placed or submitted. The manifest rules live here, in the runtime, so the CLI that asks
/// stays free of YAML. It loads nothing: the snapshot, the last reload's report and the journal are never touched, no file
/// is written and no program is started (<see cref="PluginLoader.ValidateAsync"/>). A package a reload would take is
/// answered as the registry would show it, with its digest; one a reload would refuse is refused with the problems the
/// reload gives it, located in the same words.
/// </summary>
/// <remarks>
/// <para>
/// The folder is read as a package — its <c>plugin.yaml</c>, and every file hashed — so it is held first to where a package
/// may be read from: an absolute path, a folder that is there and on this machine (a share is refused on Windows, the one
/// system whose paths name one), and none of the places no level of the harness may be (the home directory, a folder
/// holding it, the top of a drive, the data directory and a folder holding it), each compared where the path leads;
/// inside the data directory only a folder below its plugins directory, where a reload reads packages, and none of its
/// other entries, which are the runtime's own. The harness root's own rule is not applied: the memory files there are read by nothing
/// here, which writes nothing. A refusal never says the path back. Whether a folder is there is answered before the
/// places are compared, as <c>project.link</c> answers it, and after a share is refused.
/// </para>
/// <para>
/// The rules hold the folder the request names; what is inside it is walked by <see cref="BoundedPackageRead"/>, which
/// follows no link, enters no hidden name and stops at a package's size, and the manifest is read only up to
/// <see cref="MaxManifestBytes"/>.
/// </para>
/// </remarks>
public sealed class PluginValidation(PluginLoader loader, JasonPaths paths, HarnessFolders folders)
{
    /// <summary>The most bytes a validated <c>plugin.yaml</c> may hold; a larger one is refused by its size before it is read.</summary>
    public const long MaxManifestBytes = 1024 * 1024;

    public async Task<PluginDto> ValidateAsync(PluginValidateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var folder = ReadPath(request.Path);

        CandidateReport report;
        LoadedPlugin? plugin;
        try
        {
            (report, plugin) = await loader.ValidateAsync(folder, cancellationToken).ConfigureAwait(false);
        }
        catch (OptionsValidationException refused)
        {
            // The ceilings a package is held to are in a section the validator will not hand over: refused as the reload
            // refuses it, by the setting, since no package can be measured against it.
            throw DomainErrors.PluginInvalid([.. refused.Failures.Select(failure => new ErrorDetail(
                SettingsFailure.Name(PluginsOptions.Section, failure),
                ProblemCodes.PluginsSettingsInvalid,
                failure))]);
        }

        if (plugin is null)
        {
            throw DomainErrors.PluginInvalid(PluginMapper.ToDetails(new ReloadReport(default, SnapshotSource.Reload, Activated: false, [report with { Status = CandidateStatus.Invalid }], [])));
        }

        return PluginMapper.ToDto(plugin);
    }

    /// <summary>The folder a request names, full and without a device prefix, or the refusal of the field.</summary>
    private string ReadPath(string? written)
    {
        if (string.IsNullOrWhiteSpace(written) || written.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(FolderPaths.Undevice(written)))
        {
            throw Refused("not_absolute", "path must be an absolute path, one that starts at a drive or /; ~ is not expanded.");
        }

        var folder = FolderPaths.Normal(FolderPaths.Undevice(written));
        if (Elsewhere(folder))
        {
            throw Refused("not_allowed", "path must be a folder of this machine, not one on a share.");
        }

        if (!Directory.Exists(folder))
        {
            throw Refused("not_found", "path names no folder.");
        }

        var refusal = HarnessRootRule.Where(folder, paths.Root, folders.Home) switch
        {
            HarnessPlace.Home => "path must not be the home directory; a package is a folder of its own.",
            HarnessPlace.Top => "path must not be the top of a drive or the file system; a package is a folder of its own.",
            HarnessPlace.HoldsHome => "path must not hold the home directory; a package is a folder of its own.",
            HarnessPlace.Data => "path must not be the data directory, which is the runtime's own.",
            HarnessPlace.HoldsData => "path must not hold the data directory, which is the runtime's own.",
            HarnessPlace.InsideData when !InsidePlugins(folder) =>
                "path must not be inside the data directory, which is the runtime's own, other than in its plugins directory, where a reload reads packages.",
            _ => null,
        };

        return refusal is null ? folder : throw Refused("not_allowed", refusal);
    }

    /// <summary>Whether a folder of the data directory leads into its plugins directory, below it and never the directory itself.</summary>
    private bool InsidePlugins(string folder) =>
        FolderPaths.Inside(FolderPaths.Real(folder), FolderPaths.Real(paths.PluginsDirectory));

    /// <summary>
    /// On Windows, whether a full path is no folder of this machine: a share, spelt as one or on a drive the system maps to
    /// one. Decided from the spelling and the drive's kind alone; nothing is reached to decide it.
    /// </summary>
    private static bool Elsewhere(string folder)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        if (folder.Length >= 2 && IsSeparator(folder[0]) && IsSeparator(folder[1]))
        {
            return true;
        }

        try
        {
            return Path.GetPathRoot(folder) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;

    private static ValidationException Refused(string code, string message) => new([new ErrorDetail("path", code, message)]);
}
