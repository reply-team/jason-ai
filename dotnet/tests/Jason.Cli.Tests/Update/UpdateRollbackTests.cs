using System.Diagnostics;
using Jason.Cli.Update;
using Jason.Contracts.Update;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Update;

/// <summary>
/// Putting an update back: the previous executable always, and the database only while nothing has happened
/// since. This is where rolling a binary back and rolling a database back stop being the same thing.
/// </summary>
public class UpdateRollbackTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Critical(Family.I2, "rollback")]
    public async Task A_rollback_puts_the_previous_executable_back_and_starts_it()
    {
        using var installation = await UpdatedAsync();

        var back = await installation.Rollback().RollBackAsync(Ct);

        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.True(installation.Running, "a rollback left the machine with nothing running");
        Assert.Equal(installation.From, back.ToVersion);
    }

    /// <summary>
    /// A runtime that stopped but could not remove its descriptor has stopped, so the rollback goes on and puts the
    /// previous executable back; it used to refuse as "would not stop". The stop's line about the descriptor reaches
    /// standard error.
    /// </summary>
    [Fact]
    public async Task A_rollback_goes_on_past_a_runtime_that_stopped_but_left_its_descriptor_behind()
    {
        using var installation = await UpdatedAsync();
        installation.LeavesItsDescriptorOnStop = true;

        var rollback = installation.Rollback();
        var back = await rollback.RollBackAsync(Ct);

        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.Equal(installation.From, back.ToVersion);

        // Started, by the runtime it launched: another instance than the one whose descriptor was left behind.
        Assert.Contains(rollback.Steps, step => step.StartsWith("started ", StringComparison.Ordinal));
        Assert.Contains(
            $"Its endpoint descriptor at '{installation.Paths.DescriptorFile}' was left behind: the runtime could not remove it.",
            installation.Error.ToString(),
            StringComparison.Ordinal);
        Assert.DoesNotContain("would not stop", installation.Error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A runtime that ended without being stopped leaves its descriptor behind, naming a process that has gone. No runtime
    /// is running there, so the rollback asks it nothing and stops nothing, puts the previous executable back and starts
    /// it — and its stdout carries nothing of a call to the dead address.
    /// </summary>
    [Fact]
    public async Task A_rollback_over_a_descriptor_whose_runtime_has_gone_stops_nothing_and_writes_nothing_on_stdout()
    {
        using var installation = await UpdatedAsync();
        installation.RuntimeDies();
        installation.Operations.Clear();

        var rollback = installation.Rollback();
        var back = await rollback.RollBackAsync(Ct);

        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.Equal(installation.From, back.ToVersion);
        Assert.DoesNotContain("stopped the runtime", rollback.Steps);
        Assert.Contains(rollback.Steps, step => step.StartsWith("started ", StringComparison.Ordinal));
        Assert.Empty(installation.Operations);
        Assert.Equal(string.Empty, installation.Out.ToString());
    }

    /// <summary>
    /// PB2's case, and the one that made the amendment: the verb is typed long after the update finished, and
    /// everything it needs comes from the record that update left behind.
    /// </summary>
    [Fact]
    public async Task A_rollback_an_hour_after_a_completed_update_reads_the_record_that_update_left()
    {
        using var installation = await UpdatedAsync(migrates: true);
        Assert.Equal(UpdateStep.Complete, installation.Ledger()!.Step);

        // Nothing is asked of the update itself: it is over. The ledger is the only source.
        var recorded = installation.Ledger()!;
        Assert.NotEmpty(recorded.NewlyApplied);
        Assert.NotNull(recorded.BackupFile);
        Assert.NotNull(recorded.ChronicleId);

        var back = await installation.Rollback().RollBackAsync(Ct);

        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.Equal(installation.From, back.ToVersion);
    }

    /// <summary>An update that migrated is undone whole: the backup comes back and its write-ahead log goes.</summary>
    [Fact]
    [Critical(Family.P2, "the pre-migration backup is the way back")]
    public async Task An_update_that_migrated_restores_the_backup_and_deletes_the_sidecars()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("migrated by the new version");
        File.WriteAllText(installation.Paths.DatabaseFile + "-wal", "a log written against the new schema");
        File.WriteAllText(installation.Paths.DatabaseFile + "-shm", "shared memory");

        await installation.Rollback().RollBackAsync(Ct);

        Assert.Equal(FakeInstallation.BackupContent, File.ReadAllText(installation.Paths.DatabaseFile));
        Assert.False(File.Exists(installation.Paths.DatabaseFile + "-wal"), "a WAL from the new schema would be replayed into the restored file");
        Assert.False(File.Exists(installation.Paths.DatabaseFile + "-shm"));

        // And they are gone rather than merely out of the way. A restore that stopped deleting what it set
        // aside would satisfy the two lines above — the rename alone does — and leave the files that make the
        // next rollback refuse with a message about two others.
        Assert.False(File.Exists(installation.Paths.DatabaseFile + "-wal.rolling"), "the log was set aside and never deleted");
        Assert.False(File.Exists(installation.Paths.DatabaseFile + "-shm.rolling"));
    }

    /// <summary>
    /// And once the new version has been used, the database is not undone: restoring it would erase work
    /// somebody did. The binary still goes back, and the message says what was left and how to finish the job.
    /// </summary>
    [Fact]
    [Critical(Family.P2, "a restore never loses new work")]
    public async Task A_database_written_since_the_migration_refuses_the_restore_and_says_so()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("work done under the new version");

        // A line in the chronicle that was not there when the update was declared healthy.
        installation.Chronicle = "jrn_01LATERLATERLATERLATERLATER";

        // This build is on the side of the guard that refuses a database a newer Jason migrated, so once put back it does
        // not start on the database left as it is.
        Assert.True(UpdateRollback.RefusesNewerData(installation.From), "the test's premise: the version put back has the guard.");
        installation.PutBackRefusesTheDatabase = true;
        var rollback = installation.Rollback();

        var refused = await Assert.ThrowsAsync<UpdateException>(() => rollback.RollBackAsync(Ct));

        Assert.Equal(UpdateCodes.RollbackUnsafe, refused.Code);
        Assert.Contains("state/jason.db", refused.Message, StringComparison.Ordinal);

        // The version put back refuses the migrated database itself, and the refusal says so rather than "may".
        Assert.Contains($"{installation.From} does not start on a database {installation.To} migrated, and says so with data_newer", refused.Message, StringComparison.Ordinal);

        // The binary went back anyway and the database is untouched. Its runtime is not running: it refused the database,
        // and the step says so in its own words and names no start, which would only be refused again.
        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.False(installation.Running, "the version put back started on the database it refuses");
        Assert.Equal("work done under the new version", File.ReadAllText(installation.Paths.DatabaseFile));
        var step = Assert.Single(rollback.Steps, step => step.Contains("did not start", StringComparison.Ordinal));
        Assert.Contains($"it refused the database {installation.To} migrated with data_newer", step, StringComparison.Ordinal);
        Assert.Contains("was changed by a newer Jason", step, StringComparison.Ordinal);
        Assert.DoesNotContain(rollback.Steps, said => said.Contains("jason runtime start", StringComparison.Ordinal));
    }

    /// <summary>
    /// An update whose first start migrated nothing, and only brought stored email addresses to the form the new version
    /// keeps them in, leaves a copy of the database beside a migration's backups, under a name of its own. The version
    /// before starts on that database, so the copy is not read as a migration's: whatever has been recorded since, nothing is
    /// restored and nothing refused, the version put back runs, and the work done under the new version is there.
    /// </summary>
    [Fact]
    [Critical(Family.P2, "a copy that is no migration's never stands in a rollback's way")]
    public async Task A_copy_taken_before_stored_addresses_were_keyed_is_no_migration_s_backup_to_a_rollback()
    {
        using var installation = await UpdatedAsync();
        var copy = installation.WriteBackup(installation.Ledger()!.StoppedAt!.Value, "email-keys");
        installation.WriteDatabase("work done under the new version");
        installation.Chronicle = "jrn_01LATERLATERLATERLATERLATER";
        var rollback = installation.Rollback();

        var back = await rollback.RollBackAsync(Ct);

        Assert.Equal((installation.From, installation.From.ToString()), (back.ToVersion, installation.Installed()));
        Assert.True(installation.Running, "the version put back is not running");
        Assert.Contains("the database was not migrated by this update, so it is left as it is", rollback.Steps);
        Assert.Equal("work done under the new version", File.ReadAllText(installation.Paths.DatabaseFile));
        Assert.True(File.Exists(copy), "the copy is gone");
    }

    /// <summary>
    /// The same refusal where the start that did not answer said no envelope of its own: the version put back still does
    /// not start on that database, so the step names putting the database back, never another start.
    /// </summary>
    [Fact]
    public async Task A_put_back_start_that_did_not_answer_on_a_database_it_refuses_names_no_start()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("work done under the new version");
        installation.Chronicle = "jrn_01LATERLATERLATERLATERLATER";
        installation.PutBackRefusesTheDatabase = true;
        installation.PutBackSays = "something else";
        var rollback = installation.Rollback();

        await Assert.ThrowsAsync<UpdateException>(() => rollback.RollBackAsync(Ct));

        var step = Assert.Single(rollback.Steps, step => step.Contains("before it answered", StringComparison.Ordinal));
        Assert.EndsWith($"; it does not start on the database {installation.To} migrated (data_newer) until that database is put back", step, StringComparison.Ordinal);
        Assert.DoesNotContain(rollback.Steps, said => said.Contains("jason runtime start", StringComparison.Ordinal));
    }

    /// <summary>
    /// The same where the backup the update's migration took is gone, so the database is left as it is with no refusal of its
    /// own: the version put back still does not start on a database the newer one migrated, so the step names putting a
    /// database back, never another start.
    /// </summary>
    [Fact]
    public async Task A_put_back_start_on_a_migrated_database_whose_backup_is_gone_names_no_start()
    {
        using var installation = await UpdatedAsync(migrates: true);
        File.Delete(installation.Ledger()!.BackupFile!);
        installation.PutBackRefusesTheDatabase = true;
        installation.PutBackSays = "something else";
        var rollback = installation.Rollback();

        await rollback.RollBackAsync(Ct);

        Assert.Contains(rollback.Steps, step => step.Contains("its backup is not at", StringComparison.Ordinal));
        var step = Assert.Single(rollback.Steps, step => step.Contains("before it answered", StringComparison.Ordinal));
        Assert.EndsWith($"; it does not start on the database {installation.To} migrated (data_newer) until that database is put back", step, StringComparison.Ordinal);
        Assert.DoesNotContain(rollback.Steps, said => said.Contains("jason runtime start", StringComparison.Ordinal));
    }

    /// <summary>
    /// Which side of the guard the version put back is on decides the sentence: from the first version that refuses a
    /// database a newer one migrated, its development builds included, it does not start; before it, it may run on it.
    /// </summary>
    [Theory]
    [InlineData("0.48.2", "0.49.0", "0.48.2 may refuse to open a database migrated by 0.49.0; to go all the way back, ")]
    [InlineData("0.48.2-dev", "0.49.0", "0.48.2-dev may refuse to open a database migrated by 0.49.0; to go all the way back, ")]
    [InlineData("0.49.0-dev", "0.50.0", "0.49.0-dev does not start on a database 0.50.0 migrated, and says so with data_newer; to go all the way back, ")]
    [InlineData("0.49.0", "0.50.0", "0.49.0 does not start on a database 0.50.0 migrated, and says so with data_newer; to go all the way back, ")]
    [InlineData("1.2.0", "1.3.0-rc.1", "1.2.0 does not start on a database 1.3.0-rc.1 migrated, and says so with data_newer; to go all the way back, ")]
    public void The_version_put_back_is_said_to_refuse_the_database_only_from_the_first_version_that_does(string from, string to, string said)
    {
        Assert.Equal(said, UpdateRollback.OlderOnNewer(SemanticVersion.Parse(from), SemanticVersion.Parse(to)));
    }

    /// <summary>
    /// "Never healthy" is not "never served". An update whose new version came up, migrated, and then failed
    /// its health check leaves that runtime <b>running</b> — neither the start's timeout nor the version
    /// refusal stops it — and it goes on recording work through the new schema for as long as it takes somebody
    /// to read the message. Nothing recorded where the chronicle stood, because that is written at
    /// <c>healthy</c>; a rollback that read the missing id as "nothing has happened" copied the backup over
    /// that work and exited 0.
    /// </summary>
    /// <remarks>
    /// The same missing id covers the narrower case of a rollback typed while the new version is still
    /// migrating: no descriptor yet, so nothing is stopped, and the copy would land on a database mid-migration.
    /// A missing id is now its own answer — "this was never recorded" — and it is treated as the dangerous one.
    /// </remarks>
    [Fact]
    public async Task A_rollback_after_an_update_that_never_reached_healthy_leaves_the_database_alone()
    {
        using var installation = new FakeInstallation();
        installation.WithRuntime();

        // The new version comes up and answers as something else, which is what a health check is for. The
        // applier refuses the update - and leaves that runtime serving.
        installation.ServesVersion = installation.From.ToString();
        var failed = await Assert.ThrowsAsync<UpdateException>(
            () => installation.Applier().ApplyAsync(new UpdateRequest(installation.Feed, null, TimeSpan.FromSeconds(2)), Ct));

        Assert.Equal(UpdateCodes.NotHealthy, failed.Code);
        Assert.True(installation.Running, "the applier left nothing running, so this test is not the case it describes");

        // Nothing recorded where the chronicle stood, because that happens at `healthy`. What the start did
        // before it answered wrongly is on disk: it migrated the database and backed it up.
        var ledger = installation.Ledger()!;
        Assert.Null(ledger.ChronicleId);
        var backup = installation.WriteBackup(ledger.StoppedAt!.Value);

        // And it is used, because it is up: work recorded after the update failed.
        installation.WriteDatabase("work recorded by a version that was never declared healthy");
        var before = File.ReadAllBytes(installation.Paths.DatabaseFile);

        var refused = await Assert.ThrowsAsync<UpdateException>(() => installation.Rollback().RollBackAsync(Ct));

        Assert.Equal(UpdateCodes.RollbackUnsafe, refused.Code);
        Assert.Contains(Path.GetFileName(backup), refused.Message, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(installation.Paths.DatabaseFile));

        // The half that is always safe still happened.
        Assert.Equal(installation.From.ToString(), installation.Installed());
    }

    /// <summary>
    /// PA3's case: the new version migrated and then never served, so nothing can be asked of it. The backup is
    /// found on disk instead — and the comparison is at the stamps' own resolution, so a backup written in the
    /// same second as the stop still belongs to this update.
    /// </summary>
    /// <remarks>
    /// Finding it is not restoring it. This update never reached a healthy runtime, so nothing recorded where
    /// the chronicle stood, and "never served" cannot be told from "served and was used" by anything on this
    /// machine: the same state is reached by a new version that answered as the wrong build and kept running.
    /// So the backups directory earns the backup its name in the refusal, and a person puts it back knowing
    /// what they are choosing.
    /// </remarks>
    [Fact]
    public async Task A_new_binary_that_migrated_and_never_served_names_the_backup_it_found_and_restores_nothing()
    {
        using var installation = new FakeInstallation();
        installation.WithRuntime();

        // The update gets as far as starting the new version, which migrates and then does not answer. Both
        // waits for it - the update's own and the rollback's below - are on a clock this test moves.
        installation.StartsButNeverServes = true;
        var clock = new FixedClock(new DateTimeOffset(2026, 9, 20, 4, 30, 0, TimeSpan.Zero));
        var applying = installation.Applier(clock).ApplyAsync(new UpdateRequest(installation.Feed, null, TimeSpan.FromSeconds(2)), Ct);
        await DriveAsync(clock, applying);
        await Assert.ThrowsAsync<UpdateException>(() => applying);

        var ledger = installation.Ledger()!;
        Assert.Null(ledger.BackupFile);
        Assert.NotNull(ledger.StoppedAt);

        // What that start left behind: a backup stamped inside the same second the old runtime was stopped.
        var backup = installation.WriteBackup(ledger.StoppedAt!.Value);
        installation.WriteDatabase("migrated by a version that never served");

        // Nothing this rollback starts will answer either, so its wait for one is moved by this test rather
        // than by a minute of somebody's afternoon.
        var rolling = installation.Rollback(clock).RollBackAsync(Ct);
        await DriveAsync(clock, rolling);

        var refused = await Assert.ThrowsAsync<UpdateException>(() => rolling);

        // Found, named, and left where it is - and the executable went back, as it always does.
        Assert.Equal(UpdateCodes.RollbackUnsafe, refused.Code);
        Assert.Contains(Path.GetFileName(backup), refused.Message, StringComparison.Ordinal);
        Assert.Equal("migrated by a version that never served", File.ReadAllText(installation.Paths.DatabaseFile));
        Assert.Equal(installation.From.ToString(), installation.Installed());
    }

    /// <summary>
    /// A rollback that cannot ask whether work has been done does not assume the answer it prefers. With the
    /// runtime down — stopped by hand, crashed, rebooted — the chronicle cannot be read, so restoring a backup
    /// over a database that has been used since would erase work with nothing to warn anybody.
    /// </summary>
    /// <remarks>
    /// This is the shape of the defect: "has the chronicle moved?" answered *no* when the real answer was
    /// "cannot tell". The binary still goes back, because that half is always safe; the database is left exactly
    /// as it stands and the refusal names the backup, so a person who does want yesterday's database can put it
    /// back by hand knowing what they are choosing.
    /// </remarks>
    [Fact]
    public async Task A_rollback_that_cannot_ask_whether_work_was_done_leaves_the_database_alone()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("work done under the new version");
        var before = File.ReadAllBytes(installation.Paths.DatabaseFile);

        // And now nobody is there to ask.
        installation.RuntimeGoesAway();

        var refused = await Assert.ThrowsAsync<UpdateException>(() => installation.Rollback().RollBackAsync(Ct));

        Assert.Equal(UpdateCodes.RollbackUnsafe, refused.Code);
        Assert.Contains("before-20260920000000_Next.db", refused.Message, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(installation.Paths.DatabaseFile));

        // The half that is always safe still happened.
        Assert.Equal(installation.From.ToString(), installation.Installed());
    }

    /// <summary>
    /// A rollback that can find nowhere to put a write-ahead log stops before the database moves, and says
    /// which directory needs a person.
    /// </summary>
    /// <remarks>
    /// The sidecars are moved out of the way rather than deleted, and a name that is taken is passed over for
    /// the next one - so the way this refuses is by running out of names, not by meeting one. A hundred
    /// leftovers beginning with the same name is more than a machine makes by accident; what matters is that
    /// the refusal happens with the database untouched, which is the whole reason the sidecars are dealt with
    /// before anything else moves.
    /// </remarks>
    [Fact]
    public async Task A_log_with_nowhere_left_to_go_stops_the_restore_before_the_database_does()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("migrated by the new version");
        var log = installation.Paths.DatabaseFile + "-wal";
        File.WriteAllText(log, "a log written against the new schema");
        var before = File.ReadAllBytes(installation.Paths.DatabaseFile);

        File.WriteAllText(log + ".rolling", "one an earlier rollback left");
        for (var ordinal = 2; ordinal <= 100; ordinal++)
        {
            File.WriteAllText($"{log}.rolling.{ordinal}", "and another");
        }

        var refused = await Assert.ThrowsAsync<UpdateException>(() => installation.Rollback().RollBackAsync(Ct));

        Assert.Equal(UpdateCodes.FileRefused, refused.Code);
        Assert.Contains(log + ".rolling", refused.Message, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(installation.Paths.DatabaseFile));
        Assert.Equal("a log written against the new schema", File.ReadAllText(log));

        // The half that is always safe still happened, and the machine is not left dead.
        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.True(installation.Running, "the refusal was about the database, not about leaving the machine dead");
    }

    /// <summary>
    /// A sidecar set aside by an earlier rollback and never deleted does not stop this one. It is reachable
    /// from this code's own paths — a process killed between the aside and the copy, or the best-effort delete
    /// after a restore refusing — and it used to block every rollback that followed, with a refusal naming the
    /// two files it was not about and no mention of the one that was.
    /// </summary>
    [Fact]
    public async Task A_log_left_aside_by_an_earlier_rollback_does_not_stop_this_one()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("migrated by the new version");
        var log = installation.Paths.DatabaseFile + "-wal";
        File.WriteAllText(log, "a log written against the new schema");

        // What a rollback that did not finish left behind, under the name the next one would want.
        File.WriteAllText(log + ".rolling", "a log an earlier rollback set aside and never deleted");

        await installation.Rollback().RollBackAsync(Ct);

        Assert.Equal(FakeInstallation.BackupContent, File.ReadAllText(installation.Paths.DatabaseFile));
        Assert.False(File.Exists(log), "the log from the new schema is still beside the restored database");
    }

    /// <summary>
    /// The defect itself, in the shape a machine really reaches it: a runtime is still holding the write-ahead
    /// log open when the rollback gets to it. The backup was installed first and the delete then refused, so
    /// the database from before the update sat there with a log written against the new schema beside it - and
    /// the refusal a person read said the database had been left exactly as it was.
    /// </summary>
    /// <remarks>
    /// Windows only, because this is a Windows fault: an open file cannot be renamed or deleted there, and on
    /// Unix both succeed while the handle stays valid. The two tests beside this one carry the same rule on
    /// every platform, built out of directories rather than handles.
    /// </remarks>
    [Fact]
    public async Task A_log_still_held_open_stops_the_restore_before_the_database_moves()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to rename or delete a file that is open, which is what this is about.");

        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("migrated by the new version");
        var log = installation.Paths.DatabaseFile + "-wal";
        File.WriteAllText(log, "a log written against the new schema");
        var before = File.ReadAllBytes(installation.Paths.DatabaseFile);

        UpdateException refused;
        using (var held = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            refused = await Assert.ThrowsAsync<UpdateException>(() => installation.Rollback().RollBackAsync(Ct));
        }

        Assert.Equal(UpdateCodes.FileRefused, refused.Code);

        // The sentence the refusal makes, made true: nothing moved.
        Assert.Equal(before, File.ReadAllBytes(installation.Paths.DatabaseFile));
        Assert.Equal("a log written against the new schema", File.ReadAllText(log));
        Assert.Equal(installation.From.ToString(), installation.Installed());
    }

    /// <summary>
    /// And a copy that fails after the sidecars were set aside puts them back: the database beside them is
    /// still the migrated one, and that log is still its own.
    /// </summary>
    /// <remarks>
    /// This is a guard on the order the test above forces, not on anything the old code did: with no aside
    /// there was nothing to put back. Removing the unwind makes it red, which is what it is for - a log left at
    /// <c>jason.db-wal.rolling</c> is invisible to SQLite, so the committed transactions in it are gone from a
    /// database that is still the one they belong to.
    /// </remarks>
    [Fact]
    public async Task A_copy_that_fails_puts_the_write_ahead_log_back()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("migrated by the new version");
        var log = installation.Paths.DatabaseFile + "-wal";
        File.WriteAllText(log, "a log written against the new schema");
        var before = File.ReadAllBytes(installation.Paths.DatabaseFile);

        // The backup is copied beside the database before it is renamed onto it; a directory at that name
        // refuses the copy, after the sidecars have been moved out of the way.
        var arriving = installation.Paths.DatabaseFile + ".restoring";
        Directory.CreateDirectory(arriving);
        File.WriteAllText(Path.Combine(arriving, "occupied"), "not empty");

        var refused = await Assert.ThrowsAsync<UpdateException>(() => installation.Rollback().RollBackAsync(Ct));

        Assert.Equal(UpdateCodes.FileRefused, refused.Code);
        Assert.Equal(before, File.ReadAllBytes(installation.Paths.DatabaseFile));
        Assert.Equal("a log written against the new schema", File.ReadAllText(log));
        Assert.False(File.Exists(log + ".rolling"), "the log was set aside and left there");
    }

    /// <summary>
    /// The record this rollback leaves behind is written with a filesystem call like every other, and it
    /// refuses for the same reasons — so it refuses the same way: with a code, and never in place of the
    /// refusal about the database, which is the message somebody is actually waiting for.
    /// </summary>
    [Fact]
    public async Task A_ledger_that_cannot_be_written_back_does_not_replace_the_refusal_about_the_database()
    {
        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("work done under the new version");
        installation.Chronicle = "jrn_01LATERLATERLATERLATERLATER";

        // The name the ledger's own write renames from. A directory there refuses it on every platform.
        Directory.CreateDirectory(installation.Update.Ledger + ".writing");
        File.WriteAllText(Path.Combine(installation.Update.Ledger + ".writing", "occupied"), "not empty");

        var refused = await Assert.ThrowsAsync<UpdateException>(() => installation.Rollback().RollBackAsync(Ct));

        // The database's refusal, not the bookkeeping file's - and the bookkeeping file is named in it too.
        Assert.Equal(UpdateCodes.RollbackUnsafe, refused.Code);
        Assert.Contains("before-20260920000000_Next.db", refused.Message, StringComparison.Ordinal);
        Assert.Contains(installation.Update.Ledger, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// And when there is no other refusal to make way for, the ledger's own is raised with a code of its own
    /// rather than as a bare line from the filesystem.
    /// </summary>
    [Fact]
    public async Task A_record_that_cannot_be_removed_is_refused_with_a_code()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "A read-only file in a writable directory deletes happily on Unix, so there is nothing to refuse there.");

        using var installation = await UpdatedAsync(migrates: true);
        installation.WriteDatabase("migrated by the new version");

        // The update was undone whole, so its record is deleted - and this one will not be.
        File.SetAttributes(installation.Update.Ledger, FileAttributes.ReadOnly);
        var rollback = installation.Rollback();

        var refused = await Assert.ThrowsAsync<UpdateException>(() => rollback.RollBackAsync(Ct));

        Assert.Equal(UpdateCodes.FileRefused, refused.Code);
        Assert.Contains(installation.Update.Ledger, refused.Message, StringComparison.Ordinal);

        // What the rollback did is still there to be printed beside the refusal.
        Assert.Contains(rollback.Steps, step => step.StartsWith("restored the database", StringComparison.Ordinal));

        File.SetAttributes(installation.Update.Ledger, FileAttributes.Normal);
    }

    /// <summary>
    /// The image a rollback moves aside is named for the version and the moment, and that name may already be
    /// taken: an earlier rollback of the same version, in the same moment, left one there and could not delete
    /// it because that version was still running. A name it cannot have is not a reason to refuse — least of
    /// all here, after the runtime has been stopped and before anything has been put back.
    /// </summary>
    /// <remarks>
    /// Writing over the file instead would be the wrong repair twice over: it is exactly the image that may
    /// still be running, and Windows refuses to write over a running one anyway, which is the fault this whole
    /// rename exists to avoid.
    /// </remarks>
    [Fact]
    public async Task A_rollback_whose_name_is_already_taken_takes_another_one()
    {
        using var installation = await UpdatedAsync();
        var at = new DateTimeOffset(2026, 9, 20, 4, 30, 0, TimeSpan.Zero);

        Directory.CreateDirectory(installation.Update.Replaced);
        var earlier = Path.Combine(
            installation.Update.Replaced,
            UpdateRollback.AsideName(installation.To, at, ReleaseAssets.ExecutableName));
        const string Image = "an image an earlier rollback moved aside and could not delete";
        File.WriteAllText(earlier, Image);

        var rollback = new UpdateRollback(installation.Env, installation.Update, new FixedClock(at));
        await rollback.RollBackAsync(Ct);

        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.Equal(Image, File.ReadAllText(earlier));

        // The name it took instead, said in the step a person reads to find the file. The number goes before
        // the file's name: on the end it would land at the last dot of the whole name, which on Unix is a dot
        // in the version - 0.1.1-<stamp>-jason becoming 0.1-2.1-<stamp>-jason, a version nobody released.
        var taken = UpdateRollback.AsideName(installation.To, at, ReleaseAssets.ExecutableName, 2);
        Assert.StartsWith($"{installation.To}-", taken, StringComparison.Ordinal);
        Assert.Contains(rollback.Steps, step => step.Contains(taken, StringComparison.Ordinal));
    }

    /// <summary>
    /// A rollback starts the version it put back and waits a minute for it to answer. When nothing ever does,
    /// it says so and leaves the machine to somebody — and the minute it waits is a minute on the clock it was
    /// handed, which a test moves in microseconds.
    /// </summary>
    [Fact]
    public async Task A_rollback_whose_runtime_never_answers_gives_up_on_the_clock_it_was_given()
    {
        using var installation = await UpdatedAsync();

        // Whatever is started from here on comes up and never listens.
        installation.StartsButNeverServes = true;

        var clock = new FixedClock(new DateTimeOffset(2026, 9, 20, 4, 30, 0, TimeSpan.Zero));
        var elapsed = Stopwatch.StartNew();
        var rollback = installation.Rollback(clock);
        var rolling = rollback.RollBackAsync(Ct);
        await DriveAsync(clock, rolling);

        await rolling;
        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.Contains(rollback.Steps, step => step.Contains("no runtime answered", StringComparison.Ordinal));
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(10), $"the rollback waited on the real clock for {elapsed.Elapsed}");
    }

    /// <summary>
    /// A descriptor the stopped runtime left behind is not the started runtime's. A rollback that read any descriptor
    /// as its start said "started" at once, over a leftover, while the runtime it launched never came up; it says it
    /// started only once a runtime of another instance has published, and otherwise what it says when none answers.
    /// </summary>
    [Fact]
    public async Task A_rollback_does_not_take_a_descriptor_left_behind_for_its_own_start()
    {
        using var installation = await UpdatedAsync();
        installation.LeavesItsDescriptorOnStop = true;

        // Whatever is started from here on comes up and never listens, so the only descriptor there is the leftover.
        installation.StartsButNeverServes = true;

        var clock = new FixedClock(new DateTimeOffset(2026, 9, 20, 4, 30, 0, TimeSpan.Zero));
        var rollback = installation.Rollback(clock);
        var rolling = rollback.RollBackAsync(Ct);
        await DriveAsync(clock, rolling);

        await rolling;
        Assert.Equal(installation.From.ToString(), installation.Installed());
        Assert.DoesNotContain(rollback.Steps, step => step.StartsWith("started ", StringComparison.Ordinal));
        Assert.Contains(rollback.Steps, step => step.Contains("no runtime answered", StringComparison.Ordinal));
    }

    /// <summary>
    /// Moves the clock a verb is asleep on until it stops being asleep. Nothing else moves it, so the minute an
    /// update or a rollback waits for a runtime that never answers passes here in about as long as it takes to
    /// say so.
    /// </summary>
    /// <remarks>
    /// The clock moves only while something is waiting on it. The waiting side wakes on the thread pool and
    /// arms its next delay from there, and until it has, moving time again passes no timer at all — so a loop
    /// that moves regardless spends its whole allowance on empty seconds, which is what happened: a hundred
    /// thousand moves while the continuation never got a turn, and a test that said the wait never ended while
    /// two other suites had the machine. <see cref="FixedClock.Armed"/> is the question to ask instead, and the
    /// bound is real time rather than a number of moves.
    /// </remarks>
    private static async Task DriveAsync(FixedClock clock, Task waiting)
    {
        var elapsed = Stopwatch.StartNew();
        while (!waiting.IsCompleted && elapsed.Elapsed < TimeSpan.FromSeconds(30))
        {
            if (clock.Armed > 0)
            {
                clock.Advance(TimeSpan.FromSeconds(1));
            }
            else
            {
                // Nothing is waiting on this clock yet: the turn belongs to whoever is arming the next one.
                await Task.WhenAny(waiting, Task.Delay(1, Ct));
            }
        }

        Assert.True(waiting.IsCompleted, $"the wait for a runtime to answer never ended, after {elapsed.Elapsed} of moving its clock");
    }

    [Fact]
    public async Task A_rollback_with_no_record_of_an_update_says_there_is_nothing_to_put_back()
    {
        using var installation = new FakeInstallation().WithRuntime();

        var refused = await Assert.ThrowsAsync<UpdateException>(() => installation.Rollback().RollBackAsync(Ct));

        Assert.Equal(UpdateCodes.NothingToRollBack, refused.Code);
    }

    private static async Task<FakeInstallation> UpdatedAsync(bool migrates = false)
    {
        var installation = new FakeInstallation { Migrates = migrates };
        installation.WithRuntime();
        await installation.Applier().ApplyAsync(new UpdateRequest(installation.Feed, null, TimeSpan.FromSeconds(5)), Ct);
        return installation;
    }
}
