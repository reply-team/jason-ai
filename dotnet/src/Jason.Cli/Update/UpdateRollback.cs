using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli.Commands;
using Jason.Cli.Discovery;
using Jason.Cli.Files;
using Jason.Cli.Installation;
using Jason.Cli.Process;
using Jason.Cli.Ui;
using Jason.Cli.Uninstall;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Files;
using Jason.Contracts.Json;
using Jason.Contracts.Update;

namespace Jason.Cli.Update;

/// <summary>
/// Putting an update back. The previous executable returns to the install path, and — only if the update's own
/// first start migrated the database — the backup that start wrote is restored with it.
/// </summary>
/// <remarks>
/// <para>
/// This is where rolling a binary back and rolling a database back stop being the same thing. The binary can
/// always go back: it is one rename of a file this update kept. The database cannot, once the new version has
/// been used — restoring a backup then deletes whatever was done since, which is somebody's work. So the
/// database is restored only while the evidence says nothing has happened, and the refusal is not a failure of
/// the rollback: the binary goes back either way, and the message says exactly what was left as it was. Evidence
/// means an update that reached <c>healthy</c>, recorded where the chronicle stood, and a chronicle that still
/// stands there; everything else - a chronicle that moved, a runtime that cannot be asked, an update that never
/// got that far - leaves the database alone.
/// </para>
/// <para>
/// Nothing here opens the database. It renames one file, copies another over a third, and takes two sidecars
/// out of the way — because a WAL written by the new schema against a restored older file is corruption. Those
/// two are the only part of this that cannot be undone by putting a file back, so they are moved aside before
/// anything else moves and deleted only once the database they belonged to is gone.
/// </para>
/// </remarks>
public sealed class UpdateRollback(CliEnvironment env, UpdatePaths update, TimeProvider clock)
{
    /// <summary>Everything the rollback did, in order, for the caller to print.</summary>
    public List<string> Steps { get; } = [];

    /// <summary>
    /// How long a move of the executable waits for another program to let go of it, and how often it tries: the uninstall's
    /// own rule. A test holds it short.
    /// </summary>
    internal HeldFileRule HeldFiles { get; init; } = InstallationRemovers.HeldFiles;

    /// <summary>
    /// The same rule for a rename of a plugin package's directory, with access denied counted as a hold: Windows refuses
    /// a directory whose file is held open that way, as the plugin installer's own moves count it.
    /// </summary>
    private HeldFileRule PackageMoves => HeldFiles with { AccessDeniedCounts = true };

    /// <summary>How a pause between two tries is taken: <see cref="HeldFileRetry.Sleep"/> outside a test, which counts them.</summary>
    internal Action<TimeSpan, CancellationToken> Pause { get; init; } = HeldFileRetry.Sleep;

    /// <summary>How a plugin package's directory is renamed: <see cref="Directory.Move"/> outside a test.</summary>
    internal Action<string, string> MovePackage { get; init; } = Directory.Move;

    /// <summary>
    /// What loads every assembly this process may still need, before the executable at the install path is moved aside:
    /// <see cref="AssemblyWarmUp.Run"/> outside a test, which sees when it ran.
    /// </summary>
    /// <remarks>
    /// A rollback typed from the PATH is the executable it moves aside, and what it does after the move — starting the
    /// runtime above all — would otherwise read assemblies it had not needed yet out of the file put back in its place,
    /// another build. The update's own warm-up says why that fails.
    /// </remarks>
    internal Action WarmUp { get; init; } = AssemblyWarmUp.Run;

    /// <summary>
    /// The folder of the application whose carried jason the update replaced, where it was one Jason Desktop carries: then
    /// the application is the Desktop's to put back, by hand, and this rollback puts back the plugin packages and the
    /// database and starts no runtime, since the jason that would start it is still the newer one. Null for a jason of its own.
    /// </summary>
    internal string? Application { get; init; }

    public async Task<UpdateLedger> RollBackAsync(CancellationToken cancellationToken)
    {
        var ledger = UpdateLedger.ReadFile(update.Ledger)
            ?? throw new UpdateException(
                UpdateCodes.NothingToRollBack,
                $"There is no record of an update at {update.Ledger}, so there is nothing to put back.");

        // A carried update put nothing aside before the Desktop kept the application: a record before that names no copy, and
        // a rollback of it would write a record naming one that was never made.
        if (Application is not null && ledger.Step < UpdateStep.Kept)
        {
            var step = ledger.Step.ToString().ToLowerInvariant();
            throw CarriedExecutable.Of(ledger.InstallPath)?.Version is { } named && SemanticVersion.TryParse(named, out var version) && version == ledger.ToVersion
                ? new UpdateException(
                    UpdateCodes.InProgress,
                    $"The update to {ledger.ToVersion} stands at '{step}', and the application is {ledger.ToVersion} already: `jason update apply` finishes it, and `jason update rollback` goes back once it has.")
                : new UpdateException(
                    UpdateCodes.NothingToRollBack,
                    $"The update to {ledger.ToVersion} stands at '{step}': Jason Desktop never kept the application or handed it to its installer, so there is nothing to put back. `jason update apply` carries the update on.");
        }

        // At kept the command line has changed nothing yet, and where the installer has not put the new version in place the
        // application is still the version the update left: a step by hand that put the kept copy back would put that version
        // over itself.
        if (Application is not null
            && ledger.Step == UpdateStep.Kept
            && CarriedExecutable.Of(ledger.InstallPath)?.Version is { } carriedNow
            && SemanticVersion.TryParse(carriedNow, out var stillThere)
            && stillThere == ledger.FromVersion)
        {
            throw new UpdateException(
                UpdateCodes.NothingToRollBack,
                $"The update to {ledger.ToVersion} stands at 'kept', and the application is {ledger.FromVersion} already: Jason Desktop's installer has not put {ledger.ToVersion} in place, so there is nothing to put back. `jason update apply` carries the update on.");
        }

        if (Application is null && !File.Exists(ledger.PreviousPath))
        {
            throw new UpdateException(
                UpdateCodes.NothingToRollBack,
                $"The executable this update replaced is not at {ledger.PreviousPath}, so there is nothing to put back.");
        }

        // Asked while the new version is still the one answering: after the swap below there is nothing to ask.
        var chronicle = await ChronicleAsync(ledger, cancellationToken).ConfigureAwait(false);

        await StopAsync(cancellationToken).ConfigureAwait(false);

        // A version with no cards knows nothing of Claude Code's plugin, and its executable has no mode the registration
        // starts: the plugin is taken off before that executable is put back, and a typed `jason skills install` of a version
        // that has cards registers it again.
        if (!CardsPlugin.CardsPluginRemoval.HasCards(ledger.FromVersion) && CardsPlugin.CardsPluginRemoval.Read(env.Paths) is { } cards)
        {
            var (done, kept, problems) = (new List<string>(), new List<string>(), new List<string>());
            await CardsPlugin.CardsPluginRemoval.RemoveAsync(env, cards, done, kept, problems, cancellationToken, keepTheirWord: true).ConfigureAwait(false);
            foreach (var line in done.Concat(kept).Concat(problems))
            {
                Say($"{ledger.FromVersion} has no cards: {line}");
            }
        }

        if (Application is null)
        {
            // Before the first move: from then on the file at this process's own path may be another build, and the start
            // below is from the executable put back there, which is whole.
            WarmUp();
            Restore(ledger);
        }

        // Whether this update's first start migrated the database, decided before the restore below reads it: a database it
        // migrated and that is not put back is one a version from DataNewer.FirstRefusing on does not start on, whatever the
        // reason it stays, a backup that is gone among them.
        var migrated = ledger.NewlyApplied.Count > 0 || (ledger.BackupFile ?? BackupWrittenByThisUpdate(ledger)) is not null;
        var (restored, unsafeToRestore) = RestoreDatabase(ledger, chronicle);
        RestorePlugins(ledger);

        if (Application is { } application)
        {
            // The application is still the newer one, and so is the jason it carries: a runtime started from it would migrate
            // a restored database again. Putting the application back is the one step by hand, and the start follows it.
            Say($"the application at {application} is still {ledger.ToVersion}, and no runtime was started: quit Jason Desktop, "
                + $"put {ledger.KeptApplication ?? "the copy Jason Desktop kept under its rollback folder"} back in the place of {application} by hand, "
                + $"then run `jason runtime start` to start {ledger.FromVersion}");
        }
        else
        {
            // Whatever was decided about the database, the runtime is started on the version that is now installed, and a
            // refusal below is about the database, never about the start. A version from DataNewer.FirstRefusing on does not
            // start on a database the newer one migrated and that was left as it is: then nothing is running, its refusal is
            // said as a step, and the database refusal below says how to go the rest of the way.
            await StartAsync(ledger, refusesTheDatabase: !restored && migrated && RefusesNewerData(ledger.FromVersion), cancellationToken).ConfigureAwait(false);
        }

        var back = ledger with { Step = UpdateStep.Complete, ToVersion = ledger.FromVersion, FromVersion = ledger.ToVersion, Plugins = [] };
        var record = Keep(back, restored);

        if (unsafeToRestore is { } refusal)
        {
            // The database's refusal is the one somebody is waiting for. A bookkeeping file that would not go
            // is said in the same breath rather than instead of it.
            throw record is null
                ? refusal
                : new UpdateException(refusal.Code, $"{refusal.Message} {record.Message}", refusal);
        }

        if (record is not null)
        {
            throw record;
        }

        return back;
    }

    /// <summary>
    /// The record of the update, brought up to date: gone where the update was undone whole, kept where it was
    /// not. It is a filesystem call like the renames above and fails for the same reasons, so it is coded like
    /// them, and returned rather than thrown, because a refusal about the database has to reach the person
    /// first and this one goes in beside it.
    /// </summary>
    private UpdateException? Keep(UpdateLedger back, bool restored) =>
        restored
            ? Refusal(
                "removing the record of the update this rollback undid",
                update.Ledger,
                $"The rollback itself is done. Delete {update.Ledger} by hand, or the next `jason update rollback` will act on a record of an update that has already been put back.",
                () => File.Delete(update.Ledger))
            : Refusal(
                "writing back the record of this rollback",
                update.Ledger,
                $"The executable was put back all the same. Until {update.Ledger} can be written, `jason update status` goes on reporting the update this rollback undid.",
                () => back.Write(update.Ledger));

    /// <summary>The same turning of a filesystem refusal into this product's own, for a step that must not pre-empt another.</summary>
    private UpdateException? Refusal(string what, string path, string remedy, Action act)
    {
        try
        {
            OnDisk(what, path, remedy, act);
            return null;
        }
        catch (UpdateException error)
        {
            Say($"{what} failed at '{path}'");
            return error;
        }
    }

    /// <summary>The same turning of a filesystem refusal into this product's own, as an update's steps use.</summary>
    private static void OnDisk(string what, string path, string remedy, Action move)
    {
        try
        {
            move();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new UpdateException(
                UpdateCodes.FileRefused,
                $"{what} failed at '{path}': {error.Message} {remedy}",
                error);
        }
    }

    /// <summary>What the chronicle says about whether this update's version has been used since it came up.</summary>
    private enum Chronicle
    {
        /// <summary>The chronicle is where this update left it: nothing has been recorded since.</summary>
        Unchanged,

        /// <summary>Lines have been written since. Restoring a database from before them would erase work.</summary>
        Moved,

        /// <summary>It could not be read, so neither of the above is known.</summary>
        Unknown,

        /// <summary>
        /// It was never recorded: this update never reached a healthy runtime, so there is no line to compare
        /// against and no way to tell whether the new version has been used.
        /// </summary>
        NeverRecorded,
    }

    /// <summary>
    /// Whether the runtime has written anything since this update was declared healthy. The chronicle is
    /// append-only and every state change writes a line, so a newest id that is not the one recorded means work
    /// has happened — and restoring a database from before it would erase that work.
    /// </summary>
    /// <remarks>
    /// <b>"Cannot tell" is not "no".</b> A rollback typed when the runtime is down — stopped by hand, crashed, a
    /// machine that was rebooted — cannot read the chronicle at all, and this used to answer "nothing has
    /// happened" and restore the backup over a database that may have been used all week. The answer is its own
    /// state now, and it is treated as the dangerous one: the binary still goes back, the database is left as it
    /// stands, and the message says which file to put back by hand for a person who decides they want it.
    /// </remarks>
    private async Task<Chronicle> ChronicleAsync(UpdateLedger ledger, CancellationToken cancellationToken)
    {
        if (ledger.ChronicleId is null)
        {
            // Never recorded, because that line is written at `healthy` — and **never healthy is not never
            // served**. The applier stops nothing when a start times out or when the runtime that came up
            // answers as the wrong build: that runtime is still serving, through the new schema, for as long as
            // it takes somebody to read the message and type this. The same missing id covers a rollback typed
            // while the new version is still migrating, where there is no descriptor yet and so nothing to
            // stop. Reading it as "nothing has happened" is how a backup gets copied over a day's work.
            return Chronicle.NeverRecorded;
        }

        var newest = await NewestChronicleIdAsync(cancellationToken).ConfigureAwait(false);
        if (newest is null)
        {
            return Chronicle.Unknown;
        }

        return string.Equals(newest, ledger.ChronicleId, StringComparison.Ordinal) ? Chronicle.Unchanged : Chronicle.Moved;
    }

    private async Task<string?> NewestChronicleIdAsync(CancellationToken cancellationToken)
    {
        if (Live() is null)
        {
            return null;
        }

        var (_, answer) = await OperationRunner
            .SendAsync(env, Operations.JournalList, new JsonObject { ["limit"] = 1 }, cancellationToken)
            .ConfigureAwait(false);

        if (answer is not { IsSuccess: true })
        {
            return null;
        }

        var page = JsonSerializer.Deserialize<Page<JournalEntryDto>>(answer.Body, JasonJson.Options);
        return page?.Items.Count > 0 ? page.Items[0].Id : null;
    }

    private async Task StopAsync(CancellationToken cancellationToken)
    {
        if (Live() is null)
        {
            return;
        }

        // As in an update, and for the same reason: the stop is a step of this verb, so its own answer stays
        // off the stdout where this rollback's one document goes, and is printed on stderr if it failed.
        using var stopping = new StringWriter();
        if (await RuntimeStopCommand.RunAsync(env with { Out = stopping }, human: false, cancellationToken).ConfigureAwait(false) != ExitCodes.Success)
        {
            env.Error.Write(stopping.ToString());
            throw new UpdateException(
                UpdateCodes.RuntimeUnreachable,
                "The runtime would not stop, so nothing was put back: an executable cannot be replaced under a runtime that is using it.");
        }

        Say("stopped the runtime");
    }

    /// <summary>
    /// The binary half, which always happens: the file at the install path is moved aside and the kept one is
    /// moved in — two renames, and never a write over the file that is there.
    /// </summary>
    /// <remarks>
    /// The file at the install path may be <b>this very program</b>. A person told "`jason update rollback` puts
    /// 0.1.0 back" types it from the PATH, which runs the executable the update installed, and Windows will not
    /// let a running image be overwritten or deleted — but it will let one be renamed. Moving over it with
    /// <c>overwrite</c> therefore failed exactly where the message sends people, after the runtime had already
    /// been stopped, leaving a machine with the new binary in place and nothing running. It is the same rule the
    /// swap in an update follows, for the same reason, and the file moved aside is left under the update
    /// directory when it cannot be deleted — which on Windows it cannot be, because it is still running.
    /// </remarks>
    private void Restore(UpdateLedger ledger)
    {
        if (File.Exists(ledger.InstallPath))
        {
            // Named for the version being moved aside and the moment it was, so that nothing has to be deleted
            // first to make room. Deleting first is what this cannot afford: an image an earlier rollback left
            // here may still be running, and that delete would refuse — after the runtime had been stopped,
            // with nothing put back. Writing over it is the same fault wearing a different hat.
            //
            // And the name may be taken all the same, by an earlier rollback of the same version in the same
            // moment, so the one that is free is taken instead.
            var aside = FreeAside(ledger);
            const string Aside = "moving the installed executable aside";
            var stillToRestore = $"Nothing has been put back yet. {ledger.PreviousPath} is still the executable to restore by hand.";
            OnDisk(
                Aside,
                ledger.InstallPath,
                stillToRestore,
                () =>
                {
                    Directory.CreateDirectory(update.Replaced);
                    ExecutableMove.Run(env, HeldFiles, clock, Pause, Aside, ledger.InstallPath, stillToRestore, () => File.Move(ledger.InstallPath, aside));
                });

            Say($"moved {ledger.ToVersion} aside to {aside}");

            try
            {
                File.Delete(aside);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // It is the program running this rollback, and a running program cannot delete itself. Nothing
                // deletes it afterwards either — no update touches this directory — so it waits there until
                // somebody removes it, which is safe as soon as that version is no longer running.
                Say($"{ledger.ToVersion} is still running, so it waits at {aside} until you delete it");
            }
        }

        const string Back = "putting the previous executable back";
        var empty = $"The install path is empty: copy {ledger.PreviousPath} there by hand.";
        OnDisk(
            Back,
            ledger.InstallPath,
            empty,
            () => ExecutableMove.Run(env, HeldFiles, clock, Pause, Back, ledger.PreviousPath, empty, () => File.Move(ledger.PreviousPath, ledger.InstallPath)));

        Say($"put {ledger.FromVersion} back");

        // Its notices go back with it, by the same rule as everywhere: each one it was kept with is put back, and one it was
        // kept without is not left beside it from the version it replaces. The one there is removed first and the kept one
        // moved after, so that a file another program holds is waited for rather than refused as a file that exists.
        foreach (var notice in ReleaseAssets.Notices)
        {
            var installed = ReleaseAssets.NoticeBeside(ledger.InstallPath, notice);
            var kept = ReleaseAssets.NoticeBeside(ledger.PreviousPath, notice);
            var remedy = $"{ledger.FromVersion} is back without its notices: put {kept} beside it by hand, or remove {installed} if {kept} is not there.";
            const string NoticesBack = "putting the previous notices back";
            OnDisk(
                NoticesBack,
                installed,
                remedy,
                () =>
                {
                    if (File.Exists(installed))
                    {
                        ExecutableMove.Run(env, HeldFiles, clock, Pause, NoticesBack, installed, remedy, () => File.Delete(installed));
                    }

                    if (File.Exists(kept))
                    {
                        ExecutableMove.Run(env, HeldFiles, clock, Pause, NoticesBack, kept, remedy, () => File.Move(kept, installed));
                    }
                });
        }
    }

    /// <summary>
    /// The plugin packages the update replaced, put back from where it kept them: each one whose place still holds the
    /// package the update placed, or holds nothing, as a kill in the middle of the update's own move leaves it. A package
    /// there that is neither was installed by somebody since, and a rollback does not undo somebody's install, so it is
    /// left with the kept copy beside it. A package that is not put back never stops the rollback: its line says why.
    /// </summary>
    private void RestorePlugins(UpdateLedger ledger)
    {
        foreach (var plugin in ledger.Plugins)
        {
            var kept = update.PreviousPlugin(plugin.Id);
            if (!Directory.Exists(kept))
            {
                continue;
            }

            var target = env.Paths.PluginPackageDirectory(plugin.Id);
            if (Path.Exists(target) && !string.Equals(PluginUpdates.InstalledDigest(target), plugin.ToDigest, StringComparison.Ordinal))
            {
                Say($"the plugin {plugin.Id} is not the {plugin.To} this update placed, so it is left as it is and {plugin.From} stays at {kept}");
                continue;
            }

            var aside = $"{kept}{SetAside}";
            string? leftAside = null;
            try
            {
                if (Path.Exists(target))
                {
                    DirectoryTrees.Delete(aside);
                    Moved(target, aside);
                }

                try
                {
                    Moved(kept, target);
                }
                catch
                {
                    // The update's own package back into its place; where that fails too, the first refusal is still the
                    // one said, with where the update's package was left.
                    if (Directory.Exists(aside) && !Path.Exists(target))
                    {
                        try
                        {
                            Moved(aside, target);
                        }
                        catch (Exception stuck) when (stuck is IOException or UnauthorizedAccessException)
                        {
                            leftAside = $" The {plugin.To} this update placed could not be moved back either: {stuck.Message} It is in {aside}, and {target} is empty.";
                        }
                    }

                    throw;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Say($"the plugin {plugin.Id} {plugin.From} could not be put back from {kept}: {error.Message}{leftAside}");
                continue;
            }

            UiAssetInstaller.Discard(() => DirectoryTrees.Delete(aside), aside);
            Say($"put the plugin {plugin.Id} {plugin.From} back");
        }
    }

    /// <summary>One rename of a package directory, tried again while a file in it is held.</summary>
    private void Moved(string from, string to)
    {
        Exception? held;
        try
        {
            held = HeldFileRetry.Run(() => MovePackage(from, to), PackageMoves, clock, Pause, CancellationToken.None, () => HeldFileReader.Read(from));
        }
        catch (Exception refused) when (HeldFileRetry.IsAccessDenied(refused))
        {
            throw new AccessRefused(refused);
        }

        if (held is not null)
        {
            throw held;
        }
    }

    /// <summary>
    /// What the version put back does on the database the newer one migrated, as the refusal says it, up to the steps that go
    /// all the way back. A version from <see cref="DataNewer.FirstRefusing"/> on does not start on it, and says so with
    /// <c>data_newer</c>, so its runtime is not running after this rollback; an earlier one has no such check.
    /// </summary>
    internal static string OlderOnNewer(SemanticVersion from, SemanticVersion to) =>
        RefusesNewerData(from)
            ? $"{from} does not start on a database {to} migrated, and says so with {DataNewer.Code}; to go all the way back, "
            : $"{from} may refuse to open a database migrated by {to}; to go all the way back, ";

    /// <summary>Whether <paramref name="version"/> refuses to start on a database a newer Jason migrated: from <see cref="DataNewer.FirstRefusing"/> on.</summary>
    internal static bool RefusesNewerData(SemanticVersion version) => version >= SemanticVersion.Parse(DataNewer.FirstRefusing);

    /// <summary>
    /// The database half, which happens only where this update's own first start migrated and nothing has been
    /// done since.
    /// </summary>
    private (bool Restored, UpdateException? Unsafe) RestoreDatabase(UpdateLedger ledger, Chronicle chronicle)
    {
        var backup = ledger.BackupFile ?? BackupWrittenByThisUpdate(ledger);
        if (ledger.NewlyApplied.Count == 0 && backup is null)
        {
            Say("the database was not migrated by this update, so it is left as it is");
            return (false, null);
        }

        if (backup is null || !File.Exists(backup))
        {
            Say($"this update migrated the database and its backup is not at '{backup ?? "any path it recorded"}', so the database is left as it is");
            return (false, null);
        }

        if (chronicle is not Chronicle.Unchanged)
        {
            var why = chronicle switch
            {
                Chronicle.Moved => "the runtime has recorded work since this update was installed",
                Chronicle.NeverRecorded =>
                    "this update never reached a healthy runtime, so where the chronicle stood was never recorded - "
                    + "and a version that came up and was refused goes on serving until somebody stops it",
                _ => "no runtime was answering, so whether work has been recorded since this update was installed could not be read",
            };

            Say($"the database was left as it is: {why}");
            return (false, new UpdateException(
                UpdateCodes.RollbackUnsafe,
                $"{BackInPlace(ledger)}, but the database was left as it is: {why}, "
                + $"and restoring '{Path.GetFileName(backup)}' would erase it. "
                + OlderOnNewer(ledger.FromVersion, ledger.ToVersion)
                + $"stop the runtime, copy '{backup}' over state/jason.db, delete the -wal and -shm files beside it, and start again."));
        }

        // Copied beside the database and renamed onto it, never copied onto it: a copy that stops halfway — a
        // full disk, a lock, a machine that goes down — would leave a file that is neither the database from
        // before this update nor the one from after it, and nothing can put that right.
        //
        // The sidecars come off before any of that, and they are moved rather than deleted. Both halves of that
        // sentence are paid for. *Before*, because a delete that refused after the backup was already installed
        // left the older file in place with a log written against the new schema beside it — which this
        // product's own page calls corruption — under a refusal that said the database had been left alone.
        // *Moved*, because a write-ahead log found beside a database after a stop is a crash's, and it holds
        // committed transactions: deleting it and then failing the copy would lose them from the migrated
        // database that stays in place.
        var arriving = env.Paths.DatabaseFile + Arriving;
        var aside = new List<(string Sidecar, string Kept)>();
        try
        {
            foreach (var suffix in Sidecars)
            {
                var sidecar = env.Paths.DatabaseFile + suffix;
                if (File.Exists(sidecar))
                {
                    // The free name, not the obvious one: one left behind by an earlier rollback that was
                    // killed, or whose tidying-up refused, would otherwise stop every rollback after it with a
                    // message about the two files it is not about.
                    var kept = Free(sidecar + SetAside);
                    File.Move(sidecar, kept);
                    aside.Add((sidecar, kept));
                }
            }

            File.Copy(backup, arriving, overwrite: true);
            File.Move(arriving, env.Paths.DatabaseFile, overwrite: true);
        }
        catch (UpdateException refusal)
        {
            // The search for a free name gave up. It is a refusal about the database's own files, so it comes
            // back rather than escaping: the caller starts the runtime before it raises anything, and a database
            // that could not be put back is no reason to leave a machine with nothing running.
            Discard(arriving);
            PutBack(aside);
            Say($"the database was left as it is: {refusal.Message}");
            return (false, refusal);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // What was copied and not renamed goes with it: a file left beside the database, named like the
            // database, is the next person's puzzle. And whatever was set aside goes back, because the database
            // beside it is still the one this update migrated and that log is still its own.
            Discard(arriving);
            var stranded = PutBack(aside);

            // Returned rather than thrown, because the caller starts the runtime before it raises anything: a
            // database that could not be put back is no reason to leave a machine with nothing running.
            Say($"the database could not be restored from {Path.GetFileName(backup)}: {error.Message}");
            return (false, new UpdateException(
                UpdateCodes.FileRefused,
                $"{BackInPlace(ledger)}, but the database could not be restored from '{backup}': {error.Message} "
                + "The database is as the update left it. To go the rest of the way, stop the runtime, copy that file over "
                + "state/jason.db, delete the -wal and -shm files beside it, and start again."
                + stranded,
                error));
        }

        // The database they belonged to is gone, so they are of no use to anybody and cannot be replayed into
        // what took its place. A delete that refuses here is worth no refusal of its own: what is left beside
        // the restored database is a file SQLite does not look for, under a name nothing else uses either.
        foreach (var (_, kept) in aside)
        {
            Discard(kept);
        }

        Say($"restored the database from {Path.GetFileName(backup)} and took its write-ahead log away");
        return (true, null);
    }

    /// <summary>
    /// What went back, as a refusal about the database begins: the version, or for an application Jason Desktop carries, its
    /// plugin packages, with the application still to be put back by hand.
    /// </summary>
    private string BackInPlace(UpdateLedger ledger) =>
        Application is null
            ? $"{ledger.FromVersion} is back in place"
            : $"The plugin packages of {ledger.FromVersion} are back, and the application at {Application} is put back by hand";

    /// <summary>
    /// What an image moved out of the install path is kept under: the version it is, the moment it was moved,
    /// and the file's own name — with a number in the middle when that name is taken. Public because a test has
    /// to be able to take the name before the rollback does.
    /// </summary>
    /// <remarks>
    /// The number goes before the file's name rather than inside it. Put on the end through
    /// <c>GetFileNameWithoutExtension</c>, it lands at the last dot of the whole name, which on Unix — where
    /// the executable is <c>jason</c> with no extension — is a dot in the version:
    /// <c>0.1.1-20260920T043000000Z-jason</c> became <c>0.1-2.1-20260920T043000000Z-jason</c>. Unique, and a
    /// version nobody ever released, printed in the line a person reads to find the file.
    /// </remarks>
    public static string AsideName(SemanticVersion version, DateTimeOffset at, string fileName, int ordinal = 1) =>
        ordinal <= 1
            ? $"{version}-{at.UtcDateTime:yyyyMMdd'T'HHmmssfff'Z'}-{fileName}"
            : $"{version}-{at.UtcDateTime:yyyyMMdd'T'HHmmssfff'Z'}-{ordinal}-{fileName}";

    /// <summary>
    /// The first name in the replaced directory nobody has taken. Two rollbacks of one version inside a single
    /// tick of the clock are rare on a machine and ordinary in a test, and what is already there may be an image
    /// that is still running: it is not this rollback's to move or to write over.
    /// </summary>
    private string FreeAside(UpdateLedger ledger)
    {
        for (var ordinal = 1; ordinal <= Names; ordinal++)
        {
            var path = Path.Combine(
                update.Replaced,
                AsideName(ledger.ToVersion, clock.GetUtcNow(), Path.GetFileName(ledger.InstallPath), ordinal));

            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return path;
            }
        }

        throw new UpdateException(
            UpdateCodes.FileRefused,
            $"there is nowhere free in {update.Replaced} to move {ledger.ToVersion} aside: {Names} names are taken. "
            + "Nothing has been put back yet. Delete what is in that directory - every file in it is an executable "
            + "an earlier rollback replaced - and run `jason update rollback` again.");
    }

    /// <summary>
    /// The same rule for anything else moved out of the way: the name, or the name with a number after it.
    /// </summary>
    /// <remarks>
    /// A sidecar set aside and left behind — by a process killed between the aside and the copy, or by the
    /// best-effort delete that follows a restore refusing — would otherwise block every rollback after it, with
    /// a message naming the two files it is not about. Nothing reads these names, so a number on the end is
    /// free.
    /// </remarks>
    private static string Free(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return path;
        }

        for (var ordinal = 2; ordinal <= Names; ordinal++)
        {
            var numbered = $"{path}.{ordinal}";
            if (!File.Exists(numbered) && !Directory.Exists(numbered))
            {
                return numbered;
            }
        }

        throw new UpdateException(
            UpdateCodes.FileRefused,
            $"there is nowhere free to move '{path}' aside: {Names} names beginning with it are taken, which is "
            + "more leftovers than a machine makes by accident. The database has not been touched. Delete them and "
            + "run `jason update rollback` again.");
    }

    /// <summary>
    /// How many names are tried before a rollback says the directory needs a person. Unbounded, this is a
    /// search that never ends on a machine somebody has filled up.
    /// </summary>
    private const int Names = 100;

    /// <summary>The two files SQLite keeps beside a database, which a restore must not leave behind.</summary>
    private static readonly string[] Sidecars = ["-wal", "-shm"];

    /// <summary>Where the backup is copied to before it is renamed onto the database.</summary>
    private const string Arriving = ".restoring";

    /// <summary>What a sidecar is called while the database beside it is being replaced.</summary>
    private const string SetAside = ".rolling";

    /// <summary>
    /// Puts the sidecars back, for a restore that did not happen, and says which would not go. The database
    /// beside them is still the one this update migrated, so its log is still its own — and a person told that
    /// the database was left alone has to be told if its log was not.
    /// </summary>
    private static string PutBack(List<(string Sidecar, string Kept)> aside)
    {
        var stranded = new List<string>();
        foreach (var (sidecar, kept) in aside)
        {
            try
            {
                File.Move(kept, sidecar);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                stranded.Add(kept);
            }
        }

        return stranded.Count == 0
            ? string.Empty
            : $" Its write-ahead log was moved aside first and could not be moved back: {string.Join(", ", stranded)}. "
              + $"Rename it back, without the '{SetAside}', before starting anything on that database.";
    }

    /// <summary>A leftover that nobody should have to reason about, gone as far as the filesystem allows.</summary>
    private static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // There is nothing useful to say about a temporary file that will not go: the refusal being
            // raised is about the database, and it is the one a person has to read.
        }
    }

    /// <summary>
    /// The backup this update's first start wrote, found on disk where the runtime could not be asked.
    /// </summary>
    /// <remarks>
    /// A new binary that migrates and then never serves is exactly the case a rollback exists for, and it is
    /// also the case where <c>system.info</c> cannot answer: the migration happens before the host listens. So
    /// the backups directory is the second source — a backup whose stamp is at or after the moment this update
    /// stopped the old runtime was written by the start that came next, which is this update's. The comparison
    /// is at the stamps' own resolution: they carry whole seconds, so a stop and a backup inside the same second
    /// must count as "after", not "before".
    /// </remarks>
    private string? BackupWrittenByThisUpdate(UpdateLedger ledger)
    {
        if (ledger.StoppedAt is not { } stopped || !Directory.Exists(env.Paths.BackupsDirectory))
        {
            return null;
        }

        var floor = new DateTimeOffset(
            stopped.UtcDateTime.Year,
            stopped.UtcDateTime.Month,
            stopped.UtcDateTime.Day,
            stopped.UtcDateTime.Hour,
            stopped.UtcDateTime.Minute,
            stopped.UtcDateTime.Second,
            TimeSpan.Zero);

        return Directory.EnumerateFiles(env.Paths.BackupsDirectory, "jason-*-before-*.db")
            .Select(file => (File: file, Stamp: StampOf(file)))
            .Where(candidate => candidate.Stamp >= floor)
            .OrderByDescending(candidate => candidate.Stamp)
            .Select(candidate => candidate.File)
            .FirstOrDefault();
    }

    /// <summary>The moment in a backup's name, or the beginning of time where the name is not one of ours.</summary>
    private static DateTimeOffset StampOf(string file)
    {
        var name = Path.GetFileName(file);
        const string Prefix = "jason-";
        var end = name.IndexOf("-before-", StringComparison.Ordinal);
        if (!name.StartsWith(Prefix, StringComparison.Ordinal) || end < 0)
        {
            return DateTimeOffset.MinValue;
        }

        return DateTimeOffset.TryParseExact(
            name[Prefix.Length..end],
            "yyyyMMdd'T'HHmmss'Z'",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var stamp)
            ? stamp
            : DateTimeOffset.MinValue;
    }

    private async Task StartAsync(UpdateLedger ledger, bool refusesTheDatabase, CancellationToken cancellationToken)
    {
        // A descriptor already there before the launch is the stopped runtime's, left behind when it could not remove
        // it, and is no sign that anything started. Only one naming another instance is, as `jason runtime start` reads it.
        var before = new DescriptorReader(env.Paths).Read()?.InstanceId;

        var processes = env.Processes ?? RuntimeProcessControl.Instance;
        using var child = processes.Launch(env.Paths, [ledger.InstallPath], UpdateLaunch.At(ledger.Step));

        var waited = TimeSpan.Zero;
        var limit = TimeSpan.FromSeconds(60);
        var poll = TimeSpan.FromMilliseconds(200);
        while (waited < limit)
        {
            if (new DescriptorReader(env.Paths).Read() is { } published && !string.Equals(published.InstanceId, before, StringComparison.Ordinal))
            {
                Say($"started {ledger.FromVersion}");
                return;
            }

            if (child.HasExited)
            {
                // As the apply's own start reads it: the run is over, so is the wait, and what it said is the reason.
                var said = child.Said;

                // A start refused for the database a newer Jason migrated is not repaired by another start: it says so in
                // its own sentence, and the database is what is put back.
                if (RuntimeStartCommand.NewerData(said) is { } newer)
                {
                    Say($"{ledger.FromVersion} is back in place and its runtime did not start: it refused the database {ledger.ToVersion} migrated "
                        + $"with {DataNewer.Code} ({newer}); it starts once that database is put back");
                    return;
                }

                Say($"{ledger.FromVersion} is back in place but the runtime it started exited with code {child.ExitCode} before it answered"
                    + (said.Length > 0 ? $" (it said: {said})" : string.Empty)
                    + Repair(ledger, refusesTheDatabase));
                return;
            }

            await Task.Delay(poll, clock, cancellationToken).ConfigureAwait(false);
            waited += poll;
        }

        Say($"{ledger.FromVersion} is back in place but no runtime answered" + Repair(ledger, refusesTheDatabase));
    }

    /// <summary>
    /// The way on after a start of the version put back that did not answer: another start, unless that version refuses
    /// the database the newer one migrated and that was left as it is, which another start would only refuse again.
    /// </summary>
    private static string Repair(UpdateLedger ledger, bool refusesTheDatabase) =>
        refusesTheDatabase
            ? $"; it does not start on the database {ledger.ToVersion} migrated ({DataNewer.Code}) until that database is put back"
            : "; start one with `jason runtime start`";

    /// <summary>The descriptor of a runtime that may still be running; <see cref="DescriptorProcess.Live"/> decides.</summary>
    private RuntimeDescriptor? Live() => DescriptorProcess.Live(env.Paths, env.Processes ?? RuntimeProcessControl.Instance);

    private void Say(string what) => Steps.Add(what);
}
