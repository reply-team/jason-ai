using System.Globalization;
using Jason.Cli.Autostart;
using Jason.Cli.Commands;
using Jason.Cli.Discovery;
using Jason.Cli.Doctor;
using Jason.Cli.Installation;
using Jason.Cli.Process;
using Jason.Contracts.Skills;

namespace Jason.Cli.Uninstall;

/// <summary>What an uninstall did, and — where it stopped early — what stopped it.</summary>
/// <param name="Done">Each step that really happened, in the order it happened.</param>
/// <param name="Kept">Things deliberately left alone, so the report says so rather than staying silent.</param>
/// <param name="Problems">
/// What could not be removed, where that did not stop the rest. A root whose record cannot be read is not a
/// reason to leave an executable behind, but it is a reason this uninstall is not finished — so the steps
/// carry on and the verb still exits 1, naming what is left.
/// </param>
/// <param name="RefusalCode">The snake_case code a caller branches on, or null where nothing refused.</param>
/// <param name="Refusal">The same in words, with the command that repairs it where there is one.</param>
public sealed record UninstallReport(
    UninstallPlan Plan,
    IReadOnlyList<string> Done,
    IReadOnlyList<string> Kept,
    IReadOnlyList<string> Problems,
    string? RefusalCode,
    string? Refusal)
{
    /// <summary>Whether everything it set out to remove is gone.</summary>
    public bool Completed => RefusalCode is null && Problems.Count == 0;
}

/// <summary>
/// The order of an uninstall, and the refusals between its steps.
/// </summary>
/// <remarks>
/// <para>
/// The order is the safety property rather than a tidiness one. The logon registration goes <b>first</b>, so
/// that a logon part-way through cannot start the thing being removed; on macOS just after the stop, and from the deb just
/// after the package, each for the reason step 1 gives. The runtime goes second, and a runtime
/// that will not stop ends the whole verb: deleting a binary out from under a live process is how a machine
/// ends up with neither a working installation nor a clean one.
/// </para>
/// <para>
/// Each step reports. A step that refuses stops the steps after it rather than pressing on and leaving a
/// machine in a state nobody has described.
/// </para>
/// </remarks>
public static class UninstallRunner
{
    /// <param name="env">The environment the verb runs in.</param>
    /// <param name="plan">What was read, and shown, before anything is removed.</param>
    /// <param name="options">What was asked.</param>
    /// <param name="cancellationToken">Stops a wait for the runtime; nothing after that point is cancellable.</param>
    /// <param name="beforeTheImageGoes">
    /// Called with the report so far, immediately before the executable step: the caller renders its report
    /// there once and throws it away. After that step a single-file build may no longer be able to load an
    /// assembly it has not loaded yet — see <see cref="IInstallationRemover.RemoveExecutable"/> — and the
    /// report is the one thing still to be written.
    /// </param>
    /// <param name="startWait">
    /// What the wait for a runtime still starting, made before the plan was read, ended with: said in <c>done</c> where it
    /// waited.
    /// </param>
    public static async Task<UninstallReport> RunAsync(
        CliEnvironment env,
        UninstallPlan plan,
        UninstallOptions options,
        CancellationToken cancellationToken,
        Action<UninstallReport>? beforeTheImageGoes = null,
        StartWait startWait = StartWait.None)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(options);

        var done = new List<string>();
        var kept = new List<string>();
        var problems = new List<string>();

        // The one question this verb asks, asked before anything at all is removed. It used to be asked last,
        // after the executable had gone -- so a person who stopped to think at the prompt was looking at a
        // machine already half uninstalled, and the answer had to be read by a process that no longer had its
        // own file to load anything from.
        var purge = options.PurgeData && (!options.Human || options.Yes || Confirmed(env, plan));

        // And a no refuses the whole verb. It used to keep the data directory and remove everything else, exiting
        // 0 -- an answer to a question nobody asked. The question was whether to delete this installation's data
        // along with the rest of it; somebody who says no to that has not said yes to the rest, and the verb
        // without --purge-data is one line away.
        if (options.PurgeData && !purge)
        {
            return new UninstallReport(
                plan,
                done,
                kept,
                problems,
                CliErrors.UninstallRefused,
                $"You did not confirm deleting what Jason keeps in '{plan.DataDirectory}', so nothing at all was removed. "
                + "'jason uninstall' without --purge-data removes the installation and keeps the data directory.");
        }

        try
        {
            if (startWait is StartWait.Ended)
            {
                done.Add("A jason of this installation was running when this began, with no runtime answering; it ended by itself before anything was removed.");
            }

            var desktop = plan.Desktop;
            var places = env.Setup;
            var purges = desktop is { ApplicationFate: ApplicationFates.Purged };

            // 1. The registration, first — except on macOS, where it comes after the stop, and on Linux from the deb, where it
            // comes after the package. On macOS the registration is a job loaded in launchd, and taking it out (`launchctl
            // unload`, `launchctl remove`) ends the process launchd started at login: the runtime itself, with no drain. The
            // job has RunAtLoad and no KeepAlive, so launchd does not start a runtime that stopped, and a login of an account
            // already logged in loads nothing again: between the stop and the take-out nothing starts it. The deb's purge asks
            // for a password that may not be given, and a refusal must leave the account's start at logon as it found it; a
            // systemd user unit taken out later starts nothing meanwhile, for the same reason.
            var registrationAt = RuntimeAutostartCommands.Registrar(env).Platform is AutostartPlatform.MacOs
                ? RegistrationAt.AfterTheStop
                : purges ? RegistrationAt.AfterThePackage : RegistrationAt.First;
            var registrationAfterTheStop = registrationAt is not RegistrationAt.First;
            if (registrationAt is RegistrationAt.First && Step1RemoveAutostart(env, plan, done, kept) is { } refusedAt1)
            {
                return new UninstallReport(plan, done, kept, problems, refusedAt1.Code, refusedAt1.Message);
            }

            // 2. The runtime, and only then. Where a package is to be purged, stopped on the installation's behalf: a package
            // that stays starts it again by the note that stop leaves.
            if (await Step2StopRuntimeAsync(env, plan, options, registrationAfterTheStop, startWait, done, kept, purges, cancellationToken).ConfigureAwait(false) is { } refusedAt2)
            {
                return new UninstallReport(plan, done, kept, problems, refusedAt2.Code, refusedAt2.Message);
            }

            // And nothing else of this installation's jason still running, now that the runtime has stopped: what this removes
            // next is what such a process runs from.
            if (await Step2OthersEndedAsync(env, plan, options, registrationAfterTheStop, cancellationToken).ConfigureAwait(false) is { } refusedAfter2)
            {
                return new UninstallReport(plan, done, kept, problems, refusedAfter2.Code, refusedAfter2.Message);
            }

            // On macOS the registration now, with the runtime stopped: its file is unloaded before it goes.
            if (registrationAt is RegistrationAt.AfterTheStop && Step1RemoveAutostart(env, plan, done, kept) is { } refusedAfterTheStop)
            {
                return new UninstallReport(plan, done, kept, problems, refusedAfterTheStop.Code, refusedAfterTheStop.Message);
            }

            // On Linux from the deb, the package, while nothing of this account's is yet removed, the runtime's start at logon
            // included: a password not given then removes nothing, and the runtime stopped above starts again, unless apt may
            // still be at work. The demo's runtime runs the jason apt deletes, so it is stopped first; and every assembly the
            // steps after the purge need is loaded before it, since it deletes this process's file.
            var demoStopped = false;
            if (purges)
            {
                if (await DesktopRemoval.StopDemoRuntimeAsync(env, desktop!, options, done, cancellationToken).ConfigureAwait(false) is { } refusedAtDemoFirst)
                {
                    return new UninstallReport(plan, done, kept, problems, refusedAtDemoFirst.Code, refusedAtDemoFirst.Message);
                }

                demoStopped = true;
                Update.AssemblyWarmUp.Run();
                if (await DesktopRemoval.PurgePackageAsync(env, desktop!, options, done, problems, cancellationToken).ConfigureAwait(false) is { } refusedAtPackage)
                {
                    return new UninstallReport(plan, done, kept, problems, refusedAtPackage.Code, refusedAtPackage.Message);
                }
            }

            // And from the deb, the registration now, with the package off: one that cannot be taken is a problem, not a
            // refusal, since the `jason` a refusal would send the person back to went with the package.
            if (registrationAt is RegistrationAt.AfterThePackage)
            {
                _ = Step1RemoveAutostart(env, plan, done, kept, afterThePackage: problems);
            }

            // And the application's own start at sign-in, only now, so a runtime that will not stop leaves it where it was
            // and the refusal's "as it was" holds of it. It went before the stop, "for the same reason" as the runtime's
            // registration, and nothing needs that: what it starts is the window, which refuses this verb up front while it
            // is open, and a sign-in of the account this runs in, already signed in, starts nothing again.
            if (desktop is not null && places is not null)
            {
                DesktopRemoval.RemoveOpenAtLogin(env, places, desktop, done, problems);
            }

            // The note that a start is owed, where the data is kept: with this installation taken off no start is owed, and a
            // later install would otherwise start a runtime for an old jason install's stop. A purge takes it with the rest.
            if (!purge && File.Exists(env.Paths.StartOwedFile))
            {
                if (Installation.StartOwed.Remove(env.Paths))
                {
                    done.Add($"Removed {env.Paths.StartOwedFile}, the note that a start was owed: with this installation taken off, none is.");
                }
                else
                {
                    problems.Add($"{env.Paths.StartOwedFile}, the note that a start is owed, could not be removed: delete it, or a later install of Jason Desktop starts a runtime at its first start.");
                }
            }

            // The start at logon's two records, where the data is kept, with the registration they are about taken off: a
            // later install begins afresh. A purge takes them with the rest.
            if (!purge)
            {
                StepRemoveAutostartRecords(env, done, problems);
            }

            if (desktop is not null && !demoStopped && await DesktopRemoval.StopDemoRuntimeAsync(env, desktop, options, done, cancellationToken).ConfigureAwait(false) is { } refusedAtDemo)
            {
                return new UninstallReport(plan, done, kept, problems, refusedAtDemo.Code, refusedAtDemo.Message);
            }

            // 3. The notification registration, after the runtime that could write it back has stopped.
            StepRemoveNotificationRegistration(env, plan, done, problems);
            StepRemoveLinkRegistration(env, done, kept, problems);
            if (desktop is not null)
            {
                DesktopRemoval.RemoveDesktopLink(desktop, done, problems);
            }

            // 4. Everything a receipt names, and nothing else.
            Step3RemoveByReceipt(env, plan, options, done, kept, problems);

            // And Claude Code's plugin jason, with the skills: its registration where Claude Code lists it reading from this
            // installation's folder, then its folder; a folder a registration still reads from stays, a purge included.
            string? standing = null;
            if (plan.ClaudeCodePlugin is { } cards
                && !await CardsPlugin.CardsPluginRemoval.RemoveAsync(env, cards, done, kept, problems, cancellationToken).ConfigureAwait(false))
            {
                standing = cards.Folder;
            }

            // 5. The PATH entry, only where this installer wrote it; for the application's jason, the terminal command
            //    `jason install` placed and what an older command-line install left, then the application's other files.
            //    ShipIt installing an update by now keeps what it installs: its own state, and the application last.
            var shipItInstalling = false;
            if (desktop is not null && places is not null)
            {
                DesktopRemoval.RemoveCommand(env, places, desktop, done, kept, problems);
                shipItInstalling = DesktopRemoval.TakeOutUpdaterJob(env, places, desktop, done, problems);
                DesktopRemoval.RemoveDemoAndCaches(env, desktop, done, kept, problems, shipItInstalling);
            }
            else
            {
                Step4RemovePathEntry(env, plan, done, kept, problems);
            }

            // The record of the machine set-up Jason Desktop's start ran, where the data is kept, once what that set-up placed
            // is taken off: a later start of the same version from the same place would read it as done and place nothing
            // again. A purge takes it with the rest.
            var setupRecord = DesktopRemoval.SetupRecordUnder(env.Paths.Root);
            if (!purge && desktop is not null && File.Exists(setupRecord))
            {
                try
                {
                    File.Delete(setupRecord);
                    done.Add($"Removed {setupRecord}, the record of the set-up Jason Desktop's start ran: with what it set up taken off, the next start sets this machine up again.");
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{setupRecord}, the record of the set-up Jason Desktop's start ran, could not be removed ({refused.Message}): delete it, or a later start of this version places no jason and no skills.");
                }
            }

            // Rendered once and thrown away, while this process can still load whatever rendering it needs.
            beforeTheImageGoes?.Invoke(new UninstallReport(plan, [.. done], [.. kept], [.. problems], null, null));

            // 6. The executable, its install directory and what it unpacked, last, because everything above is
            //    run from it.
            if (desktop is null)
            {
                Step5RemoveExecutable(env, plan, done, kept, problems);
            }
            else
            {
                // The application's jason goes with the application, and what its build unpacked here, by the same
                // routine: it maps nothing of that directory, which only a runtime loads, and the runtime has stopped.
                RemoveExtractedLibraries(env, plan, done, kept, problems);
            }

            // And the folders an install or a move renamed a running executable into, which no later run of this
            // installation would sweep once it is off the machine.
            SweepRetired(env, plan, done, problems);

            // 7. And the data directory, only on the explicit word, after everything else.
            Step6Data(env, plan, purge, done, kept, problems, standing);

            // 8. The application itself, last of all: everything above ran from the jason inside it.
            if (desktop is not null)
            {
                DesktopRemoval.RemoveApplication(env, desktop, done, kept, problems, shipItInstalling);
            }
        }
        catch (Exception unexpected) when (unexpected is not OperationCanceledException)
        {
            // Never out of here. Anything above this point may already have removed something -- the
            // registration is gone before the runtime is even asked -- and an exception that left the verb took
            // the list of what with it: a published build once answered with one line about a type initializer
            // after it had deleted the data directory. So it becomes the last problem in a report that still
            // names every step that did happen, whichever step it came from.
            problems.Add(
                $"The uninstall stopped part-way, on something it did not expect: {Causes.Line(unexpected)} Every step "
                + "listed as done did happen; nothing after the one that failed was attempted. Run it again to "
                + "finish: what is already gone is not an error the second time.");
        }

        return new UninstallReport(plan, done, kept, problems, null, null);
    }

    /// <summary>What the report says when step 1 took away the logon registration.</summary>
    private const string RegistrationRemovedLine = "Removed the logon registration.";

    /// <summary>Where in the order the runtime's start at logon is taken away.</summary>
    private enum RegistrationAt
    {
        First,
        AfterTheStop,
        AfterThePackage,
    }

    /// <summary>What the report says when step 1 took away the Windows task 0.1.0 registered for this account.</summary>
    private static readonly string LegacyRemovedLine =
        $"Removed the logon task named {AutostartArtifacts.LegacyTaskName} that an earlier version registered for this account.";

    /// <summary>
    /// Takes the logon registration away. Removing one that is not there is not an error, and a machine that
    /// has no way to register anything has nothing to take away either.
    /// </summary>
    /// <param name="afterThePackage">
    /// From the deb, once the package is off: a refusal there is said in this list and ends nothing. The `jason` a refusal
    /// would send the person back to went with the package, and the unit starts nothing, the program it runs gone.
    /// </param>
    private static RemovalRefused? Step1RemoveAutostart(CliEnvironment env, UninstallPlan plan, List<string> done, List<string> kept, List<string>? afterThePackage = null)
    {
        var registrar = RuntimeAutostartCommands.Registrar(env);
        if (registrar.Platform is AutostartPlatform.Unsupported)
        {
            kept.Add("This machine has no way of starting anything at logon, so there was no registration to remove.");
            return null;
        }

        AutostartRemoval removed;
        try
        {
            // Composed the one way this product composes a removal, the way `disable` does. A second place that knew
            // how this machine registers things would be a second place to be wrong about how it unregisters them.
            // One difference: an uninstall leaves no mark for the name, where `disable` leaves the label disabled on macOS.
            removed = registrar.Remove(RuntimeAutostartCommands.Removal(env, registrar.Platform, leavesNoMark: true));
        }
        catch (AutostartException refusal)
        {
            // What went before the refusal is reported first: the report never says less than what happened.
            if (refusal.LegacyRemoved)
            {
                done.Add(LegacyRemovedLine);
            }

            if (afterThePackage is not null)
            {
                afterThePackage.Add(
                    $"The runtime's start at logon could not be taken away: {refusal.Message} With the package off it starts nothing, since the "
                    + $"program it runs is gone; `systemctl --user disable {AutostartArtifacts.UnitName}` and deleting "
                    + $"{AutostartArtifacts.ArtifactPath(AutostartPlatform.Linux, AutostartRegistrars.Home, string.Empty)} take it off.");
                return null;
            }

            // A denial carries its case, and is said for this verb, by both of its routes: on an administrator's own
            // account the elevated `disable`, on a standard account an administrator deleting the named task, and
            // either way this verb again. Wrapping `disable`'s own advice in a second instruction gave a person two
            // that disagreed.
            return new RemovalRefused(
                CliErrors.UninstallRefused,
                refusal.Denial is { } denial
                    ? $"The logon registration could not be removed, so nothing further was: {WindowsTasks.Denied(AutostartAct.Uninstall, denial)}"
                    : $"The logon registration could not be removed, so nothing further was: {refusal.Message} "
                      + "Remove the logon registration with 'jason runtime autostart disable' and run this again.");
        }

        // What the removal says it took away, not what the plan expected: the plan cannot see the task 0.1.0
        // registered, and saying "none" after removing it would be the one false line in the report.
        if (removed.Registration)
        {
            done.Add(RegistrationRemovedLine);
        }

        if (removed.Legacy)
        {
            done.Add(LegacyRemovedLine);
        }

        if (!removed.Registration && !removed.Legacy)
        {
            done.Add("No logon registration was registered for this account.");
        }

        return null;
    }

    /// <summary>
    /// The data directory: kept unless the word was said, and the word asks first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>~/.jason</c> holds the database, the settings, the plugins, the logs and the work directories — the
    /// record of what the operator did, which is theirs. So it is kept by default and the verb says in one
    /// line that it kept it and where, because a person who wanted it gone needs to know it is still there.
    /// </para>
    /// <para>
    /// <b>And on the word, only what Jason keeps there.</b> This removed the directory with everything in it, and
    /// the directory is whatever <c>JASON_DATA_DIR</c> names. Each of this product's own entries goes, whole;
    /// anything else in the directory stays and is named; the directory itself goes only once nothing is left
    /// in it. A directory that is not a data directory at all is refused before any of this, by
    /// <see cref="DataDirectoryBelt"/>.
    /// </para>
    /// <para>
    /// Last, after everything else, because everything else lives in it or writes to it while it runs.
    /// </para>
    /// </remarks>
    private static void Step6Data(
        CliEnvironment env,
        UninstallPlan plan,
        bool purge,
        List<string> done,
        List<string> kept,
        List<string> problems,
        string? standing = null)
    {
        if (!purge)
        {
            kept.Add(
                $"The data directory at '{plan.DataDirectory}' is kept: it holds your database, settings, "
                + "plugins, logs and any source this build fetched. --purge-data removes it.");
            return;
        }

        var remover = env.Removes!;
        var (all, others) = Entries(plan.DataDirectory);
        var own = all.Where(entry => standing is null || !Skills.HarnessLocators.SamePath.Equals(Path.GetFullPath(entry), Path.GetFullPath(standing))).ToList();
        var failed = false;
        foreach (var entry in own)
        {
            try
            {
                if (Directory.Exists(entry))
                {
                    remover.RemoveTree(entry);
                }
                else
                {
                    remover.RemoveFile(entry);
                }
            }
            catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
            {
                // An error that came once nothing was left is no failure to remove something still there: .NET removes a
                // junction it could not unmount and then throws. Gone is what the purge set out for, and the error is said beside it.
                // A refusal is said before anything is removed, so it never stands beside an entry that went.
                if (exception is not RemovalRefused && Gone(entry))
                {
                    done.Add(GoneAnyway(env, entry, exception));
                    continue;
                }

                problems.Add(NotRemoved(env, entry, exception));
                failed = true;
            }
        }

        // The folder a registration of Claude Code's plugin still reads from stays, and so does the directory holding it.
        var keptStanding = own.Count < all.Count;
        if (keptStanding)
        {
            kept.Add($"Kept '{plan.DataDirectory}' with '{Path.GetFileName(standing)}' in it: Claude Code's registration of its plugin still reads from that folder.");
        }

        if (others.Count > 0)
        {
            kept.Add(
                $"Kept '{plan.DataDirectory}' and {string.Join(", ", others.Select(entry => $"'{Path.GetFileName(entry)}'"))} in it: "
                + "Jason does not keep anything by that name in a data directory, so it is not Jason's to remove. "
                + (all.Count == 0 ? "Nothing Jason keeps there was in it."
                    : failed ? "Not everything Jason keeps there could be removed; what is left is named among the problems."
                    : keptStanding ? "Everything else Jason keeps there is gone."
                    : "Everything Jason keeps there is gone."));
            return;
        }

        if (keptStanding)
        {
            return;
        }

        try
        {
            if (remover.RemoveDirectoryIfEmpty(plan.DataDirectory) || !Directory.Exists(plan.DataDirectory))
            {
                done.Add($"Removed the data directory at '{plan.DataDirectory}'.");
            }
            else if (!failed)
            {
                problems.Add($"'{plan.DataDirectory}' could not be removed: something arrived in it while it was being emptied.");
            }
        }
        catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
        {
            problems.Add(NotRemoved(env, plan.DataDirectory, exception));
        }
    }

    /// <summary>
    /// The line for a removal that failed. A file held open past the wait has a sentence of its own, with its path written
    /// from the home directory the diagnostic bundle writes paths from, and without the operating system's message, which
    /// repeats the absolute path. Any other failure is said as the operating system put it.
    /// </summary>
    private static string NotRemoved(CliEnvironment env, string path, Exception exception) =>
        exception is HeldOpen held
            ? held.Said(IdentityFacts.HomeFor(env.Identity))
            : $"'{path}' could not be removed: {exception.Message}";

    /// <summary>
    /// The line for an entry that is gone although its removal ended in an error, the error said as <see cref="NotRemoved"/>
    /// says it: a file held open from the home directory, the entry's path with it, and without the operating system's message.
    /// </summary>
    private static string GoneAnyway(CliEnvironment env, string entry, Exception exception)
    {
        const string Ended = "is gone; removing it ended in an error once nothing was left there:";
        if (exception is HeldOpen held)
        {
            var home = IdentityFacts.HomeFor(env.Identity);
            return $"'{IdentityRewriter.FromHome(entry, home)}' {Ended} {held.Said(home)}";
        }

        return $"'{entry}' {Ended} {exception.Message}";
    }

    /// <summary>
    /// Whether nothing is left at <paramref name="entry"/>. A look at the path answers no for an entry this account may not
    /// read as well as for one that is not there, so the directory it is in is listed for its name too; a directory that
    /// cannot be listed leaves the answer open, and an open answer is not gone.
    /// </summary>
    private static bool Gone(string entry)
    {
        if (Path.Exists(entry))
        {
            return false;
        }

        try
        {
            return !Directory.EnumerateFileSystemEntries(
                    Path.GetDirectoryName(entry)!,
                    Path.GetFileName(entry),
                    new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false })
                .Any();
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The data directory's entries, split into what this product keeps there — <see cref="Contracts.Discovery.JasonPaths.OwnEntries"/>
    /// — and everything else, each ordered by name.
    /// </summary>
    private static (IReadOnlyList<string> Own, IReadOnlyList<string> Others) Entries(string dataDirectory)
    {
        if (!Directory.Exists(dataDirectory))
        {
            return ([], []);
        }

        var entries = Directory.EnumerateFileSystemEntries(dataDirectory).Order(StringComparer.Ordinal).ToList();
        var setupIsJasons = SetupIsJasons(dataDirectory);
        var own = entries
            .Where(entry => Contracts.Discovery.JasonPaths.OwnEntries.Contains(Path.GetFileName(entry), StringComparer.Ordinal))
            .Where(entry => setupIsJasons || Path.GetFileName(entry) != Contracts.Discovery.JasonPaths.SetupFolder)

            // A folder of the plugin's name is Jason's only where it holds the marketplace's own file or Jason's record.
            .Where(entry => Path.GetFileName(entry) != Contracts.Discovery.JasonPaths.ClaudeCodePluginFolder || CardsPlugin.CardsPluginFolder.IsJasons(entry))
            .ToList();
        return (own, [.. entries.Except(own)]);
    }

    /// <summary>The record a move between layouts keeps while it runs, beside the stamp it ends by writing.</summary>
    internal const string LayoutMigrationFile = "layout-migration.json";

    /// <summary>
    /// Whether <c>setup/</c> is Jason's to remove: only where Jason says it made one — a layout stamp, which only the build
    /// that moves the parts writes, or the record of a move under way. Every Jason before the stamp kept nothing there,
    /// so in a directory with neither, a <c>setup</c> folder is a person's, and the purge keeps it.
    /// </summary>
    private static bool SetupIsJasons(string dataDirectory) =>
        Path.Exists(Path.Combine(dataDirectory, Contracts.Discovery.LayoutStamp.FileName))
        || Path.Exists(Path.Combine(dataDirectory, LayoutMigrationFile));

    /// <summary>
    /// Prints exactly what will be deleted and what will be kept, and asks. Only in the shape a person is
    /// reading: a machine shape that blocked on a question nobody could see would hang a script for ever, so it
    /// refuses up front instead, before anything at all has been removed.
    /// </summary>
    private static bool Confirmed(CliEnvironment env, UninstallPlan plan)
    {
        IReadOnlyList<string> own;
        IReadOnlyList<string> others;
        try
        {
            (own, others) = Entries(plan.DataDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            env.Out.WriteLine();
            env.Out.WriteLine($"{plan.DataDirectory} could not be listed ({exception.Message}), so nothing in it will be deleted.");
            return false;
        }

        env.Out.WriteLine();
        env.Out.WriteLine($"About to delete what Jason keeps in {plan.DataDirectory}:");
        foreach (var entry in own)
        {
            env.Out.WriteLine($"  {Path.GetFileName(entry)}{(Directory.Exists(entry) ? "/" : string.Empty)}");
        }

        if (others.Count > 0)
        {
            env.Out.WriteLine("and to keep what Jason did not put there:");
            foreach (var entry in others)
            {
                env.Out.WriteLine($"  {Path.GetFileName(entry)}{(Directory.Exists(entry) ? "/" : string.Empty)}");
            }
        }

        env.Out.Write("Delete it? [y/N] ");
        var answer = (env.In ?? TextReader.Null).ReadLine();
        return answer is not null && (answer.Trim().Equals("y", StringComparison.OrdinalIgnoreCase)
            || answer.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The executable and the directory holding it, last of all.
    /// </summary>
    /// <remarks>
    /// Last because every step above it is run from this file. And the one step that can honestly half
    /// succeed: where the file is the image of this very process it is moved aside rather than deleted, and
    /// the report names where it went and the line that removes it. It does not claim a clean uninstall it
    /// did not perform. Off Windows the executable is looked at once more first: a jason started from it since the
    /// runtime stopped (a person's or an agent's <c>jason runtime start</c>) keeps it, and what goes with it, as a problem.
    /// </remarks>
    private static void Step5RemoveExecutable(
        CliEnvironment env,
        UninstallPlan plan,
        List<string> done,
        List<string> kept,
        List<string> problems)
    {
        if (plan.LeftTo is { } owner)
        {
            // Never removed, and never a problem: the manager installed them, keeps its own record of them, and takes them
            // off with its own command. Removing them behind its back would leave it a record of files that are gone.
            kept.Add(LeftTo(owner));
            return;
        }

        if (plan.Executable is not { } executable)
        {
            // Not a bare "nothing named one". This is a build run from source -- `dotnet jason.dll`, or the
            // build's own launcher, which is what `dotnet run` starts -- and a person reading silence here would
            // read it as a clean uninstall of a file that is still on the machine.
            kept.Add(
                "This Jason is not a published single file - it is running through `dotnet`, or from a build's "
                + "own output - so there is no one executable to remove and none was: the build it runs from is "
                + "where it lives, and neither the muxer nor a build's launcher is an installation of Jason. A "
                + "published release is one file, and this verb removes that one.");
            return;
        }

        if (StartInFlight.LastLook(env, executable, []) is { Any: true } late)
        {
            problems.Add(StartInFlight.LateProblem(
                env,
                late,
                [],
                $"The executable at '{executable}' was kept, and its notice files, its install directory and what it unpacked with it",
                executable,
                $"run '{executable} uninstall' again"));
            return;
        }

        try
        {
            var outcome = env.Removes!.RemoveExecutable(executable);
            done.Add(outcome.Removed ? $"Removed the executable at '{executable}'." : $"Moved the executable out of '{executable}'.");

            if (outcome.Note is { } note)
            {
                // A copy nothing will remove is something this uninstall set out to remove and did not: a
                // problem, and exit 1, rather than a note beside a success.
                (outcome.LeftBehind ? problems : kept).Add(note);
            }
        }
        catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
        {
            problems.Add(NotRemoved(env, executable, exception));
            return;
        }

        string? installersLeft = null;
        if (plan.PreviousExecutable is { } previous)
        {
            try
            {
                env.Removes!.RemoveFile(previous);
                done.Add($"Removed '{previous}', the executable an earlier install replaced while it was running.");
            }
            catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
            {
                installersLeft = previous;
                problems.Add(
                    $"{NotRemoved(env, previous, exception)} It is the executable an earlier install "
                    + "replaced while it was running, and something may be running it still.");
            }
        }

        // The notice files the installer keeps beside the executable, by exactly their names: in a directory other tools
        // share, nothing that merely resembles them.
        foreach (var notice in plan.Notices ?? [])
        {
            try
            {
                env.Removes!.RemoveFile(notice);
                done.Add($"Removed '{notice}', a notice the installer keeps beside the executable.");
            }
            catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
            {
                installersLeft ??= notice;
                problems.Add($"{NotRemoved(env, notice, exception)} It is a notice the installer keeps beside the executable.");
            }
        }

        if (plan.InstallDirectory is { Length: > 0 } directory)
        {
            try
            {
                if (!env.Removes!.RemoveDirectoryIfEmpty(directory) && Directory.Exists(directory))
                {
                    // Not "something this installer did not write" where what is left is the installer's own file,
                    // named among the problems just above.
                    kept.Add(installersLeft is null
                        ? $"Kept '{directory}': something is in it that this installer did not write."
                        : $"Kept '{directory}': '{installersLeft}' is still in it.");
                }
            }
            catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
            {
                problems.Add(NotRemoved(env, directory, exception));
            }
        }

        RemoveExtractedLibraries(env, plan, done, kept, problems);
    }

    /// <summary>What is left to the package manager that installed this Jason, and the command that takes it off.</summary>
    private static string LeftTo(PackageOwner owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return $"Left to {owner.Manager}, which installed them: '{owner.Executable}', the directory '{owner.Directory}' and the "
            + $"PATH entry that reaches it. `{owner.UninstallCommand}` takes them off.";
    }

    /// <summary>
    /// The <c>jason-retired-&lt;id&gt;</c> folders, by the sweep an install, an update's finish and a move run: each goes once
    /// the process running its executable has ended, and is said; one still held is a problem, named with what to do, since
    /// nothing of Jason sweeps it after this. Windows only, where the sweep is; and only where the system's places are known.
    /// </summary>
    private static void SweepRetired(CliEnvironment env, UninstallPlan plan, List<string> done, List<string> problems)
    {
        if (env.Setup is not { } places)
        {
            return;
        }

        // Where the routine renames into: the temporary directory, beside the default install's folder, and beside the folder of
        // the executable this removal takes, or of the older command-line install the application's removal found, where a
        // rename aside on another volume puts its folder.
        var outcome = RetiredSweep.Sweep(places, plan.Executable ?? plan.Desktop?.CommandLineInstall);
        foreach (var folder in outcome.Swept)
        {
            done.Add($"Removed '{folder}', where an earlier install or move set aside a jason.exe a process was still running.");
        }

        foreach (var folder in outcome.Left)
        {
            problems.Add(
                $"'{folder}' was not removed: an earlier install or move set aside there a jason.exe a process is still running, and "
                + "nothing of Jason sweeps it after this. Remove the folder once that process has ended.");
        }
    }

    /// <summary>
    /// The line that names a directory a build unpacked under another temporary folder of this account, which this
    /// uninstall leaves: where it is, and why it stays.
    /// </summary>
    internal static string LeftElsewhere(string directory) =>
        $"Left '{directory}': a build of Jason unpacked it under another temporary folder, '{Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(directory)))}'. This removal takes only what stands under its own temporary folder; it is safe to remove once nothing runs from it.";

    /// <summary>
    /// What a single-file build unpacked on its first run, what every other build unpacked beside it where those are
    /// planned, and the directory holding them if that is now empty.
    /// </summary>
    /// <remarks>
    /// The parent is where every build of this program unpacks, one directory each: earlier versions of this
    /// installation left theirs there, and so would another installation. Keeping them left the libraries of every
    /// version this account ever ran behind an uninstall. On Windows removing one another installation still uses costs
    /// it a moment on its next start, when its build unpacks again, and a copy running now keeps its own by holding it,
    /// so they go and the plan names each. Elsewhere a running copy holds nothing, so they stay, counted, and the report
    /// says so in the plan's words. The parent goes only if nothing is left in it — the report says why when it stays.
    /// </remarks>
    private static void RemoveExtractedLibraries(
        CliEnvironment env,
        UninstallPlan plan,
        List<string> done,
        List<string> kept,
        List<string> problems)
    {
        if (plan.ExtractedLibraries is not { } extracted)
        {
            return;
        }

        // What builds unpacked under this account's other temporary folders is named and left, whatever becomes of this
        // build's own below: nothing there is removed.
        foreach (var elsewhere in plan.ExtractedLibrariesElsewhere ?? [])
        {
            kept.Add(LeftElsewhere(elsewhere));
        }

        try
        {
            env.Removes!.RemoveExtractedLibraries(extracted);
            done.Add($"Removed the native libraries this build unpacked, at '{extracted}'.");
        }
        catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
        {
            problems.Add(
                $"{NotRemoved(env, extracted, exception)} It holds only native libraries this "
                + "build unpacked; another copy of this build still running would be holding one of them.");
            return;
        }

        // Every other build's, beside it, where they are planned -- on Windows: earlier versions of this installation, or
        // another installation of this account, which nothing in the directory tells apart. Not this installation's
        // problem when one will not go: a copy of that build running now holds it, and that build unpacks it again on its
        // next start if it does go. Where they are not planned, the plan's line says how many stay and why.
        foreach (var other in plan.OtherExtractedLibraries ?? [])
        {
            try
            {
                env.Removes!.RemoveExtractedLibraries(other);
                done.Add($"Removed the native libraries another build of this program unpacked, at '{other}'.");
            }
            catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
            {
                kept.Add(
                    $"{NotRemoved(env, other, exception)} Another build of this program unpacked it, and a copy of that "
                    + "build running now would be holding it; nothing of this installation is in it.");
            }
        }

        if (plan.OtherExtractedLibrariesLeft is { } left)
        {
            kept.Add(left);
        }

        if (Path.GetDirectoryName(extracted) is not { Length: > 0 } parent)
        {
            return;
        }

        try
        {
            if (!env.Removes!.RemoveDirectoryIfEmpty(parent) && Directory.Exists(parent))
            {
                kept.Add(plan.OtherExtractedLibrariesLeft is null
                    ? $"Kept '{parent}': what is left in it is not a build's unpacked libraries, or is held by a copy running now. Nothing of this build's is left in it."
                    : $"Kept '{parent}', with what is left in it, as said above. Nothing of this build's is left in it.");
            }
        }
        catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
        {
            problems.Add(NotRemoved(env, parent, exception));
        }
    }

    /// <summary>
    /// The start at logon's two records in a data directory that is kept: the person's turn-off (<c>autostart/off.json</c>)
    /// and the record that an update turned the start on once (<c>autostart/default.json</c>). Each that went is said, one
    /// that would not go is a problem, and one that was not there is not mentioned.
    /// </summary>
    private static void StepRemoveAutostartRecords(CliEnvironment env, List<string> done, List<string> problems)
    {
        if (File.Exists(env.Paths.AutostartOffFile))
        {
            if (AutostartOff.Remove(env.Paths))
            {
                done.Add($"Removed {env.Paths.AutostartOffFile}, the record that you turned the start at logon off: with this installation taken off, a later install begins without it.");
            }
            else
            {
                problems.Add($"{env.Paths.AutostartOffFile}, the record that you turned the start at logon off, could not be removed: delete it, or a later install reads the start as turned off.");
            }
        }

        if (File.Exists(env.Paths.AutostartDefaultFile))
        {
            if (AutostartOff.RemoveDefault(env.Paths))
            {
                done.Add($"Removed {env.Paths.AutostartDefaultFile}, the record that an update turned the start at logon on.");
            }
            else
            {
                problems.Add($"{env.Paths.AutostartDefaultFile}, the record that an update turned the start at logon on, could not be removed: delete it.");
            }
        }
    }

    /// <summary>
    /// Removes what a toast left in this account: the AppUserModelID key the toast was shown under, and the two entries
    /// Windows made for it at the first toast. Each key that was there is reported; one that is not was never
    /// mentioned, and one that would not go is a problem.
    /// </summary>
    /// <remarks>
    /// After the runtime has stopped, because a running runtime's next toast would write the key back; and the keys are
    /// read again here rather than taken from the plan, which was read while that runtime could still show one more. A
    /// registry that cannot be read is a problem, never an account with nothing to remove. The notification center's
    /// own entries are not cleared: they hold counts only, and they are the person's to dismiss.
    /// </remarks>
    private static void StepRemoveNotificationRegistration(CliEnvironment env, UninstallPlan plan, List<string> done, List<string> problems)
    {
        IReadOnlyList<string> keys;
        try
        {
            keys = env.Removes!.ReadNotificationRegistration();
        }
        catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            problems.Add($@"The notification registration could not be read: {exception.Message} Remove HKCU\{Jason.Contracts.Notifications.ToastRegistration.Key} and the two entries Windows made for it by hand; the steps after this one still ran, and each is listed.");
            return;
        }

        foreach (var key in keys)
        {
            try
            {
                env.Removes!.RemoveNotificationKey(key);
                done.Add($@"Removed the notification registration at HKCU\{key}.");
            }
            catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                problems.Add($@"'HKCU\{key}' could not be removed: {exception.Message} Remove it by hand; the steps after this one still ran, and each is listed.");
            }
        }
    }

    /// <summary>
    /// Removes the <c>jason:</c> link registration where it carries Jason's marker and this installation's command; keeps
    /// one whose command is other than this installation's, naming it, since it may be another installation's or a
    /// spelling of this one; and leaves another program's.
    /// </summary>
    /// <remarks>
    /// In the notification step and for its reason: a runtime still running when the plan was read could show one more
    /// toast, whose host writes the key, so it is read again here. The remover makes the same decision once more just
    /// before the delete. A key that cannot be read is a problem, never an account without one.
    /// </remarks>
    private static void StepRemoveLinkRegistration(CliEnvironment env, List<string> done, List<string> kept, List<string> problems)
    {
        const string Key = Jason.Contracts.Notifications.LinkRegistration.Key;
        var command = UninstallReader.LinkCommand(env);
        LinkRegistrationPlan? link;
        try
        {
            link = LinkRegistrationPlan.Of(env.Removes!.ReadLinkRegistration(), command);
        }
        catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            problems.Add($@"The jason: link registration could not be read: {exception.Message} Remove HKCU\{Key} by hand where its command names this executable; the steps after this one still ran, and each is listed.");
            return;
        }

        switch (link?.Fate)
        {
            case LinkRegistrationFate.Removed:
                try
                {
                    env.Removes!.RemoveLinkRegistration(command);
                    done.Add($@"Removed the jason: link registration at HKCU\{Key}.");
                }
                catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    problems.Add($@"'HKCU\{Key}' could not be removed: {exception.Message} Remove it by hand where its command names this executable; the steps after this one still ran, and each is listed.");
                }

                break;
            case LinkRegistrationFate.Kept:
                kept.Add($@"Kept the jason: link registration at HKCU\{Key}: it holds a command other than this installation's: {link.Command}");
                break;
            case LinkRegistrationFate.Untouched:
                kept.Add($@"Left the jason: link registration at HKCU\{Key}: it is another program's.");
                break;
        }
    }

    /// <summary>
    /// Takes the install directory off this account's PATH, in the way the installer put it on.
    /// </summary>
    /// <remarks>
    /// Only where this installer wrote it. A directory somebody put on their own PATH is their line in their
    /// own document, and a verb that removed it would be editing something it was never asked to touch.
    /// </remarks>
    private static void Step4RemovePathEntry(
        CliEnvironment env,
        UninstallPlan plan,
        List<string> done,
        List<string> kept,
        List<string> problems)
    {
        // The manager's entry, said once with the rest of what is left to it, at the step for the executable.
        if (plan.LeftTo is not null)
        {
            return;
        }

        if (plan.PathEntry is not { } entry)
        {
            kept.Add("Nothing named an install directory, so no PATH entry was looked for.");
            return;
        }

        try
        {
            var outcome = env.Removes!.RemovePathEntry(entry);
            if (outcome.Removed)
            {
                done.Add($"Took '{entry.Directory}' off the PATH in {string.Join(", ", outcome.Touched)}.");
                return;
            }

            kept.Add(outcome.Note ?? $"'{entry.Directory}' was left on the PATH.");
        }
        catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
        {
            // Not "nothing else was left behind": this is step 4, and the executable and the data directory have not
            // been tried yet. Whatever they come to is listed on its own.
            problems.Add(
                $"'{entry.Directory}' could not be taken off the PATH: {exception.Message} "
                + "Take it off by hand; the steps after this one still ran, and each is listed.");
        }
    }

    /// <summary>
    /// Removes what the receipts name, root by root, and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The record file goes <b>after</b> the files it names, and only when none of them is left. It is the one
    /// thing that says what Jason put here, so removing it while a recorded file is still on disk would leave
    /// a file nothing can ever account for again.
    /// </para>
    /// <para>
    /// Then the directories, deepest first, and each only if nothing is left in it. A directory holding a file
    /// the operator added stays, whole, and is reported — which is the difference between this verb and a
    /// pattern.
    /// </para>
    /// </remarks>
    private static void Step3RemoveByReceipt(
        CliEnvironment env,
        UninstallPlan plan,
        UninstallOptions options,
        List<string> done,
        List<string> kept,
        List<string> problems)
    {
        var remover = env.Removes!;

        foreach (var unknown in plan.Unknown)
        {
            // Never guessed at. This is the file that says what Jason put here and this build cannot read it;
            // removing what it recognises and reporting a clean uninstall is how the paths it does not
            // recognise become nobody's.
            problems.Add(
                $"Nothing was removed from '{unknown.Root}': {unknown.Reason} Read the record there and "
                + "remove what it names by hand, or leave it.");
        }

        foreach (var root in plan.Roots)
        {
            var removed = 0;
            var remaining = 0;
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in root.Files)
            {
                if (!file.Present)
                {
                    continue;
                }

                if (file.Edited && !options.Force)
                {
                    kept.Add($"Kept '{file.Path}': its contents are not what was installed. --force removes it.");
                    remaining++;
                    continue;
                }

                try
                {
                    remover.RemoveFile(file.Path);
                    removed++;
                    if (Path.GetDirectoryName(file.Path) is { Length: > 0 } directory)
                    {
                        directories.Add(directory);
                    }
                }
                catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
                {
                    // One file at a time, as the steps after this one do. This caught only its own refusals, which
                    // this machine's remover never raises: a file held open or marked read-only escaped to the
                    // catch-all, the count of what had already gone was lost, and nothing after it was attempted.
                    problems.Add(exception is RemovalRefused ? exception.Message : NotRemoved(env, file.Path, exception));
                    remaining++;
                }
            }

            done.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Removed {removed} file(s) of {string.Join(", ", root.Packs)} from '{root.Root}'."));

            if (remaining > 0)
            {
                kept.Add($"Kept the record in '{root.Root}': it still names files that are there.");
                continue;
            }

            var record = Path.Combine(root.Root, SkillsRecord.FileName);
            try
            {
                remover.RemoveFile(record);
            }
            catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
            {
                problems.Add(exception is RemovalRefused ? exception.Message : NotRemoved(env, record, exception));
                continue;
            }

            // Deepest first, so a skill's own directory is offered before the root that holds it.
            foreach (var directory in directories.Append(root.Root).OrderByDescending(path => path.Length))
            {
                try
                {
                    if (!remover.RemoveDirectoryIfEmpty(directory) && Directory.Exists(directory))
                    {
                        kept.Add($"Kept '{directory}': something is in it that this installer did not write.");
                    }
                }
                catch (Exception exception) when (exception is RemovalRefused or IOException or UnauthorizedAccessException)
                {
                    problems.Add(NotRemoved(env, directory, exception));
                }
            }
        }
    }

    /// <summary>
    /// Stops the runtime and waits until it really is gone.
    /// </summary>
    /// <remarks>
    /// Through <c>jason runtime stop</c> rather than beside it. That verb already asks <c>system.shutdown</c>
    /// and waits for the acknowledged process to end, and a second implementation of "is it
    /// really gone" is a second thing to be wrong about at the one moment being wrong is expensive. Its
    /// output goes to a writer of this command's own, because it prints an acknowledgement meant for somebody
    /// who typed <c>stop</c>, and what reaches this verb's caller is this verb's own report.
    /// </remarks>
    private static async Task<RemovalRefused?> Step2StopRuntimeAsync(
        CliEnvironment env,
        UninstallPlan plan,
        UninstallOptions options,
        bool registrationAfterTheStop,
        StartWait startWait,
        List<string> done,
        List<string> kept,
        bool onBehalf,
        CancellationToken cancellationToken)
    {
        if (plan.RuntimePid is null && !File.Exists(env.Paths.DescriptorFile))
        {
            kept.Add("No runtime was running.");
            return null;
        }

        var said = new StringWriter();
        var exit = onBehalf
            ? await RuntimeStopCommand.RunOnBehalfAsync(env with { Out = said }, human: false, cancellationToken, options.StopTimeout, options.StopPoll).ConfigureAwait(false)
            : await RuntimeStopCommand.RunAsync(env with { Out = said }, human: false, cancellationToken, options.StopTimeout, options.StopPoll).ConfigureAwait(false);

        if (exit == ExitCodes.Success)
        {
            done.Add(startWait is StartWait.Answered ? "A runtime was starting when this began; it answered, and it was stopped." : "Stopped the runtime.");
            return null;
        }

        // Exit 3 is not "it stopped". `runtime stop` answers 3 for a descriptor that went between the plan and
        // here -- and just as much for a connection refused, a request that timed out and a token the runtime
        // rejected, with the descriptor still on disk and the process still in the table. Reading every 3 as
        // the first carried on and removed the executable and the data directory from under a runtime that was
        // still running. So the process table decides, the way `runtime stop` itself decides "gone".
        var left = exit == ExitCodes.RuntimeUnavailable ? Left(env, plan) : new Runtime(true, plan.RuntimePid, null);
        if (!left.Running)
        {
            done.Add(left.Note ?? "The runtime had already stopped.");
            return null;
        }

        // A process is named for ending only once it is shown to be the runtime. One whose start could not be read
        // may be a stranger with the runtime's old id, and ending it on this verb's word could end anything.
        return new RemovalRefused(
            CliErrors.RuntimeStillRunning,
            (left.Pid, left.Identified) switch
            {
                ({ } pid, true) => string.Create(CultureInfo.InvariantCulture, $"The runtime, process {pid}, did not stop, "),
                ({ } pid, false) => string.Create(CultureInfo.InvariantCulture, $"The runtime may still be running — process {pid}, which its descriptor names, is — "),
                _ => "The runtime did not stop, ",
            }
            + (registrationAfterTheStop
                ? "so nothing further was removed and this installation is as it was, its logon registration included. "
                : "so nothing further was removed and this installation is as it was — "
                  + "except the logon registration, which had already been taken away and which "
                  + "'jason runtime autostart enable' puts back. ")
            + (left.Identified
                ? "Stop the runtime with 'jason runtime stop' — or, where it does not answer that either, end that process — and run this again. "
                : "Stop the runtime with 'jason runtime stop' and run this again. ")
            + (left.Note is { } note ? note + " " : string.Empty)
            + $"It said: {said.ToString().Trim()}");
    }

    /// <summary>
    /// After the runtime: the other processes of this installation's <c>jason</c>, given <see cref="StartInFlight.Settle"/>
    /// to end. One still running then — a provider's call the stopped runtime left running, a runtime that never came up, a
    /// runtime of another data directory, a journal watch — runs from what the next steps remove, so it refuses with
    /// <c>jason_running</c>, nothing further removed. The Windows uninstaller's own call (<c>--keep-application</c>) leaves
    /// the folder and looks at it itself; and Windows never looks again here, having refused such a process up front.
    /// </summary>
    private static async Task<RemovalRefused?> Step2OthersEndedAsync(
        CliEnvironment env,
        UninstallPlan plan,
        UninstallOptions options,
        bool registrationAfterTheStop,
        CancellationToken cancellationToken)
    {
        if (options.KeepApplication || StartInFlight.Windows(env) || StartInFlight.Image(env) is not { } image)
        {
            return null;
        }

        var left = await StartInFlight.SettleAsync(env, image, plan.Desktop?.Demo ?? [], cancellationToken).ConfigureAwait(false);
        if (left.Count == 0)
        {
            return null;
        }

        // A runtime that answers on this data directory now is one started again since the stop, which ends only when stopped.
        var again = DescriptorProcess.Live(env.Paths, env.Processes ?? RuntimeProcessControl.Instance) is { } runtime && left.Contains(runtime.Pid)
            ? $" Process {runtime.Pid.ToString(CultureInfo.InvariantCulture)} is a runtime of {env.Paths.Root} started again since the stop, which "
              + $"`\"{image}\" runtime stop` stops."
            : string.Empty;
        return new RemovalRefused(
            CliErrors.JasonRunning,
            StartInFlight.JasonRunning(
                env,
                image,
                $"Another jason still runs from this installation ({StartInFlight.Processes(left)}) with its runtime stopped, so nothing "
                + "further was removed and this installation is as it was"
                + (registrationAfterTheStop
                    ? ", its logon registration included."
                    : " — except the logon registration, which had already been taken away and which "
                      + "'jason runtime autostart enable' puts back.")
                + again,
                afterTheStop: true));
    }

    /// <summary>
    /// What is left of the runtime after <c>runtime stop</c> could not reach it: a process still in the table —
    /// the one the plan saw, or one a descriptor on disk names now — or nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A descriptor whose process has gone is not a runtime — a crash, or a restart of the machine under it,
    /// leaves one behind — and refusing on it would hold up every uninstall on a machine whose runtime once
    /// died, saying it "did not stop" when nothing was running. A descriptor that cannot be read names nothing
    /// that can be asked about, so it is refused on rather than guessed past.
    /// </para>
    /// <para>
    /// <b>Nor is a process that merely has its id.</b> After a restart the id a stale descriptor recorded belongs
    /// to whatever the machine started next under it, so "that pid is running" was answered yes about a stranger,
    /// the verb refused, and it told the operator to end that process. The descriptor carries the moment the
    /// runtime started; a process that started after it is somebody else's.
    /// </para>
    /// </remarks>
    private static Runtime Left(CliEnvironment env, UninstallPlan plan)
    {
        var processes = env.Processes ?? RuntimeProcessControl.Instance;
        if (plan.RuntimePid is { } planned && Identify(processes, planned, plan.RuntimeStartedAt, env.Paths.DescriptorFile) is { Running: true } running)
        {
            return running;
        }

        if (!File.Exists(env.Paths.DescriptorFile))
        {
            return new Runtime(false, null, null);
        }

        if (new DescriptorReader(env.Paths).Read() is not { } descriptor)
        {
            return new Runtime(
                true,
                null,
                $"The descriptor at '{env.Paths.DescriptorFile}' cannot be read, so whether a runtime is running "
                + "cannot be told; where none is, delete that file.",
                Identified: false);
        }

        return Identify(processes, descriptor.Pid, descriptor.StartedAt, env.Paths.DescriptorFile);
    }

    /// <summary>Whether the process with that id is the runtime a descriptor describes — started when it said it did.</summary>
    /// <remarks>The rule is <see cref="DescriptorProcess"/>'s, shared with the verbs that start a runtime; this says it in words.</remarks>
    private static Runtime Identify(IRuntimeProcessControl processes, int pid, DateTimeOffset? startedAt, string descriptor)
    {
        return DescriptorProcess.Of(processes, pid, startedAt) switch
        {
            ProcessHolder.Gone => new Runtime(false, null, $"The runtime was not running: the descriptor at '{descriptor}' was left by one whose process has gone."),

            // Running, and not shown to be the runtime or not to be: refused on, as the runtime it may be, and never
            // named as a process to end.
            ProcessHolder.Unreadable => new Runtime(
                true,
                pid,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"When process {pid} started cannot be read from here, so whether it is that runtime cannot be told; "
                    + $"if no runtime is running, it is another program that now has the runtime's old id, and deleting "
                    + $"the descriptor at '{descriptor}' lets this run."),
                Identified: false),

            ProcessHolder.TheRuntime => new Runtime(true, pid, null),

            _ => new Runtime(
                false,
                null,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The runtime was not running: the descriptor at '{descriptor}' was left by one that has gone, and process "
                    + $"{pid}, which has its id now, started after it did — another program, left alone.")),
        };
    }

    /// <summary>
    /// Whether a runtime is still there after the question, which process, anything worth saying, and whether that
    /// process is shown to be the runtime rather than only to have its id.
    /// </summary>
    private sealed record Runtime(bool Running, int? Pid, string? Note, bool Identified = true);
}
