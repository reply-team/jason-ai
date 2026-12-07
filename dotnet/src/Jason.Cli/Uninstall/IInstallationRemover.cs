using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Jason.Cli.Doctor;
using Jason.Cli.Files;
using Jason.Cli.Process;
using Jason.Contracts.Discovery;
using Jason.Contracts.Files;
using Jason.Contracts.Harness;

namespace Jason.Cli.Uninstall;

/// <summary>A removal this build will not perform, in words the operator can act on.</summary>
/// <remarks>
/// Named for the act rather than for the verb, because <see cref="CliErrors.UninstallRefused"/> is the code
/// an envelope carries and two things with one name in one file is how the next reader picks the wrong one.
/// </remarks>
public sealed class RemovalRefused(string code, string message) : Exception(message)
{
    /// <summary>The snake_case code the error envelope carries, so an agent branches on one shape.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// A file another program held open for the whole of the uninstall's wait, or a directory that a program held, or a file
/// inside it.
/// </summary>
/// <remarks>
/// An <see cref="IOException"/>, as the refusal it stands for was, so every step that reported that one reports this.
/// Its sentence leaves the operating system's message out: that message repeats the absolute path, and says nothing the
/// sentence does not.
/// </remarks>
public sealed class HeldOpen(string target, bool isDirectory, HeldFileRule rule, Exception? held = null)
    : IOException(Sentence(target, isDirectory, rule), held)
{
    /// <summary>The path the removal was asked for.</summary>
    public string Target { get; } = target;

    /// <summary>Whether the removal was a directory's, which a file anywhere inside it can hold.</summary>
    public bool IsDirectory { get; } = isDirectory;

    /// <summary>The rule the removal was tried under.</summary>
    public HeldFileRule Rule { get; } = rule;

    /// <summary>The sentence, with the path written from the home directory: <c>~</c> and the rest, where it is inside it.</summary>
    public string Said(string home) => Sentence(IdentityRewriter.FromHome(Target, home), IsDirectory, Rule);

    private static string Sentence(string path, bool isDirectory, HeldFileRule rule) =>
        isDirectory
            ? $"'{path}' or a file in it is held open by another program; it was tried for {rule.WaitInWords}."
            : $"'{path}' is held open by another program; it was tried for {rule.WaitInWords}.";
}

/// <summary>
/// The one place uninstall touches the machine: files go away here, the PATH entry is edited here, and nothing
/// else in this product knows how either is done.
/// </summary>
/// <remarks>
/// <para>
/// <b>Defaulted the fail-closed way, like the autostart registrar and the harness locator.</b> An HTTP
/// handler, a process table or an install path is safe to default to the real thing in a test, because a real
/// one points at a temporary directory or an unreachable host. This one is not. The file it removes is decided
/// by <see cref="CliEnvironment.InstallPath"/>, whose null means "ask the operating system" — under a test,
/// the test host — and the PATH it edits belongs to whoever ran the suite. Three guards in this repository
/// type documented command lines <em>for real</em>, and one of the pages they will read prints this verb.
/// </para>
/// <para>
/// So <see cref="CliEnvironment.Default"/> names this machine's remover and nothing else does: null is
/// <c>remover_unsupported</c>, refused by the verb before anything at all is read or removed. That is the
/// wrong answer to get by accident and a harmless one to get.
/// </para>
/// </remarks>
public interface IInstallationRemover
{
    /// <summary>
    /// Whether this platform can delete the image of the process that is running. Windows cannot, which is
    /// why the last step of an uninstall is the one that can honestly fail.
    /// </summary>
    bool CanRemoveRunningImage { get; }

    /// <summary>Removes one file. Removing what is not there is not an error.</summary>
    void RemoveFile(string path);

    /// <summary>
    /// Removes the installed executable — which may be the image of the process doing the removing.
    /// </summary>
    /// <remarks>
    /// Its own member rather than <see cref="RemoveFile"/>, because it is the one step whose answer is not
    /// simply yes or no, and because how it is done is a property of the platform and therefore belongs to
    /// the seam that owns the machine.
    /// </remarks>
    ExecutableOutcome RemoveExecutable(string path);

    /// <summary>
    /// Removes a directory only if nothing is left in it, and says whether it went. A directory holding
    /// something this installer did not write is somebody else's, and it stays.
    /// </summary>
    bool RemoveDirectoryIfEmpty(string path);

    /// <summary>
    /// Removes a directory and everything under it. Only ever one of the entries this product keeps in the data
    /// directory — never the data directory itself, which is whatever <c>JASON_DATA_DIR</c> names — and only on
    /// the explicit word, which is why it is a separate member rather than a flag on the one above.
    /// </summary>
    void RemoveTree(string path);

    /// <summary>
    /// How this account's PATH carries that directory, read from the machine.
    /// </summary>
    /// <remarks>
    /// Behind this seam rather than in the reader, for the reason the whole seam exists. On Windows the
    /// answer lives in this account's registry and on Unix in this account's login profiles, so a reader that
    /// worked it out for itself would make every plan depend on the machine the suite happens to run on.
    /// </remarks>
    PathEntryPlan ReadPathEntry(string directory);

    /// <summary>Takes the install directory off this account's PATH, in the way the installer put it on.</summary>
    PathEntryOutcome RemovePathEntry(PathEntryPlan plan);

    /// <summary>
    /// Where this build unpacked the native libraries it carries, when <paramref name="executable"/> is the
    /// image of this very process — or null, for any other file and for a build that unpacked nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A single-file build carries SQLite's native library inside itself and unpacks it, on first run, into a
    /// directory of its own — under the system's temporary directory on Windows, under the home directory's
    /// <c>.net</c> elsewhere: one per build, named for the bundle. The executable went and that directory stayed,
    /// on every uninstall, and neither place is ever cleared by anything else.
    /// </para>
    /// <para>
    /// Only the running process can name its own, because only the host that unpacked it knows which it was.
    /// So this answers for the running image and for nothing else, and a directory it cannot name for certain
    /// is left alone rather than guessed at — the same rule the receipts keep.
    /// </para>
    /// </remarks>
    string? ReadExtractedLibraries(string executable);

    /// <summary>Removes that directory and everything this build unpacked into it.</summary>
    void RemoveExtractedLibraries(string directory);

    /// <summary>
    /// The keys of the toast's registration present in this account's registry, in the order they are removed: the
    /// AppUserModelID key the runtime's toast host wrote, and the two entries Windows made for it at the first toast.
    /// None elsewhere than Windows.
    /// </summary>
    IReadOnlyList<string> ReadNotificationRegistration();

    /// <summary>Removes one of those keys, and everything under it, from this account's registry.</summary>
    void RemoveNotificationKey(string key);

    /// <summary>
    /// The <c>jason:</c> link registration in this account's classes, as it stands, or null where there is no such key.
    /// None elsewhere than Windows.
    /// </summary>
    LinkRegistrationRead? ReadLinkRegistration();

    /// <summary>
    /// Removes the <c>jason:</c> link registration, and everything under it, from this account's classes, the one key
    /// this may delete there: read again first, and refused unless it still carries Jason's marker and
    /// <paramref name="command"/> or no command at all (<see cref="LinkRegistrationPlan.Require"/>).
    /// </summary>
    void RemoveLinkRegistration(string? command);

    /// <summary>
    /// The processes running <paramref name="executable"/>: Jason Desktop's own, which an uninstall of the application does
    /// not remove from under. On Windows only this session's; elsewhere every one, since a session there is a terminal's
    /// and never the one the application runs in. One whose image cannot be read, under that file's name, is counted. A
    /// process's image and <paramref name="executable"/> are compared by where each finally leads, every link in either
    /// followed (<see cref="FolderPaths.Real"/>), since the system reports an image at its real path - on macOS the
    /// temporary folder is reached through <c>/var</c>, a link to <c>/private/var</c> - and an application can be reached
    /// through a linked folder; a part that cannot be read is compared as it is written. Names are compared as the system's
    /// own: ignoring case on Windows, exactly elsewhere.
    /// </summary>
    IReadOnlyList<int> RunningFrom(string executable) => [];

    /// <summary>
    /// Windows: the processes running <paramref name="executable"/> in every session, compared by the image's path alone, as
    /// the application's uninstaller looks (<c>installer/uninstall.nsh</c>: every process whose image it can read). One in
    /// this session whose image cannot be read, under that file's name, is counted, as <see cref="RunningFrom"/> counts it;
    /// one in another session only where its image is read. Elsewhere what <see cref="RunningFrom"/> answers.
    /// </summary>
    IReadOnlyList<int> RunningFromInAnySession(string executable) => RunningFrom(executable);

    /// <summary>
    /// Windows: the command line process <paramref name="pid"/> was started with, as Windows hands it over, read only where
    /// the file it runs, read through the same handle, is <paramref name="executable"/> by its exact path, case aside. Null
    /// where the process cannot be opened, where either cannot be read, where it runs another file, and on every other
    /// system: a look that cannot tell what a process is takes it for any process. Never throws.
    /// </summary>
    string? CommandLineOf(int pid, string executable) => null;

    /// <summary>
    /// Windows: the process that started process <paramref name="pid"/>, where it is still that one, having started no later
    /// than <paramref name="pid"/> did; a number another process took since is not its parent. Null where that cannot be
    /// told, where either is gone, and on every other system.
    /// </summary>
    int? ParentOf(int pid) => null;

    /// <summary>
    /// macOS: unloads the LaunchAgent at <paramref name="file"/> from this login session before the file goes, so it is not
    /// left loaded until the person logs out. One not loaded is not an error.
    /// </summary>
    void UnloadLaunchAgent(string file, string label)
    {
    }

    /// <summary>
    /// macOS: deletes the preferences domain <paramref name="domain"/> through the preferences system
    /// (<c>defaults delete</c>, "Removes all default information for domain"), so a copy it holds is not written back over
    /// the file's removal. A domain that is not there is not an error. Nothing elsewhere.
    /// </summary>
    void DeletePreferences(string domain)
    {
    }

    /// <summary>
    /// macOS: the job <paramref name="label"/> in this account's login domain, as <c>launchctl print gui/&lt;uid&gt;/&lt;label&gt;</c>
    /// answers (<see cref="Jason.Cli.Autostart.LaunchdJobs.Read"/>). No such job on every other system.
    /// </summary>
    Jason.Cli.Autostart.LaunchdJob ReadLaunchdJob(string label) => Jason.Cli.Autostart.LaunchdJob.Absent;

    /// <summary>
    /// macOS: takes the job <paramref name="label"/> out of this account's login domain, <c>launchctl bootout
    /// gui/&lt;uid&gt;/&lt;label&gt;</c> and then by its label, as a LaunchAgent's job is taken out
    /// (<see cref="Jason.Cli.Autostart.LaunchdJobs.BootOut"/>). Nothing it is answered is an error; nothing elsewhere.
    /// </summary>
    void BootOutLaunchdJob(string label)
    {
    }

    /// <summary>
    /// Windows: starts the one process an uninstall leaves behind, which waits for process <paramref name="waitFor"/> to
    /// end, then runs a copy of the application's uninstaller silently on <paramref name="application"/>, telling it the
    /// application's steps are done; where that run ends 3 it runs it once more for a person to see, and where the last run
    /// ends with any other code but 0 it writes one line into the log folder <paramref name="logs"/>, where that folder is
    /// still there (<see cref="UninstallerHandOff"/>). Its id, or null where it could not be started.
    /// </summary>
    int? HandToUninstaller(string application, int waitFor, string logs) => null;

    /// <summary>
    /// Linux, the deb: <paramref name="package"/> purged by apt, with the one password a system package needs, asked as its
    /// install asks it (<see cref="Update.MoveSystem.Asker"/>), waited for up to <paramref name="bound"/>;
    /// <paramref name="progress"/> is told which, before either asks.
    /// A remover that cannot ask answers that no password could be asked, so nothing is taken off.
    /// </summary>
    Task<Update.PackageRun> PurgePackageAsync(string package, TimeSpan bound, Action<string> progress, CancellationToken cancellationToken) =>
        Task.FromResult(new Update.PackageRun(Asked: false, 127, string.Empty));
}

/// <summary>What became of the executable, which is the one step that can honestly half-succeed.</summary>
/// <param name="Removed">Whether the file is gone.</param>
/// <param name="MovedTo">
/// Where it went instead, when it could not be deleted because it is the image of the running process. The
/// installation is off the machine either way — the install directory is empty and goes — but one copy of the
/// binary is somewhere else, and this verb names it rather than calling that a clean uninstall.
/// </param>
/// <param name="Note">What happened, in words, where that is not simply "it is gone".</param>
/// <param name="LeftBehind">
/// True when a copy is left that nothing will remove — no cleanup could be started for it. That is something
/// this uninstall set out to remove and did not, so it is a problem and the verb exits 1, rather than a note
/// beside a success.
/// </param>
/// <summary>
/// The waiter an uninstall of the application leaves on Windows, as the script it runs: it waits for the uninstall's own
/// process to end, since the uninstaller refuses while a process runs from the folder it removes, then copies the
/// uninstaller out of that folder and runs the copy silently on it, in place (<c>_?=</c>), waiting for it; then the copy goes.
/// </summary>
/// <remarks>
/// <para>
/// A silent uninstaller never closes a running Jason Desktop: where it finds one, or cannot look for one, it removes
/// nothing and ends with 3 (<c>desktop/installer/uninstall.nsh</c>). The person who asked for this uninstall is then
/// asked on the screen: the copy is run once more without <c>/S</c>, and its own questions say what runs and offer to
/// close it. Where the last run ends with any other code but 0, nothing is said on any screen, since the verb has already
/// answered; one line, <see cref="LogTemplate"/> with the code alone, goes into the desktop's log file of the day, which
/// <c>jason logs --source desktop</c> shows, and only where the log folder is still there - a purged data directory is
/// never made again.
/// </para>
/// <para>
/// Not the runtime's file: the runtime's logger holds its file of the day open and shares no write, and the likeliest
/// refusal, 3, comes while a Jason Desktop runs, which runs a runtime. The desktop's writer opens and closes its file for
/// each line (<c>desktop/src/log.ts</c>, <c>fileLines</c>: <c>appendFileSync(file, line, ...)</c>), so a line of the
/// waiter's lands beside its own; it goes into the day's newest file, the last the desktop rolled to, and is tried five
/// times a second apart, in case a reader holds the file at that moment. The line has the desktop's own shape and its
/// template is the desktop's <c>uninstaller_exited</c>, held to that table (<c>desktop/test/log.test.ts</c>).
/// </para>
/// </remarks>
public static class UninstallerHandOff
{
    /// <summary>The variable that hands the waiter the application's folder.</summary>
    public const string ApplicationVariable = "JASON_UNINSTALL_APPLICATION";

    /// <summary>The variable that hands the waiter the folder it copies the uninstaller into.</summary>
    public const string AsideVariable = "JASON_UNINSTALL_ASIDE";

    /// <summary>The variable that hands the waiter the data directory's log folder.</summary>
    public const string LogsVariable = "JASON_UNINSTALL_LOGS";

    /// <summary>
    /// The one line the waiter writes, the desktop's template <c>uninstaller_exited</c>, whose only hole is the
    /// uninstaller's exit code. It holds no apostrophe, so it sits in the script's literal as it is.
    /// </summary>
    public const string LogTemplate = "The uninstaller of Jason Desktop, run once jason uninstall had ended, exited {Exit}: the application may still be installed, and uninstalling Jason in Installed apps in Settings removes it";

    /// <summary>The name the desktop's table gives <see cref="LogTemplate"/>, written beside it as the desktop's lines are.</summary>
    public const string LogEventName = "uninstaller_exited";

    /// <summary>The script, for Windows PowerShell's <c>-Command</c>. It names no path: each comes in the environment.</summary>
    /// <remarks>
    /// <para>
    /// The paths are handed in the environment, as the installer's include hands the application's path, so no character
    /// of them is read as PowerShell's. A literal in the script was quoted by doubling the apostrophe, and PowerShell takes
    /// the typographic quotes for quotes as well (about_Quoting_Rules: "PowerShell treats smart quotation marks, also called
    /// typographic or curly quotes, as normal quotation marks for strings"), so a profile folder named with one ended the
    /// literal early, the script did not parse, and nothing ran after a report that said the folder goes.
    /// </para>
    /// <para>
    /// <c>_?=</c> is the last of the arguments and never quoted, a space in the folder included: NSIS reads the rest of the
    /// line as the folder. With it the uninstaller runs where it is started from and the caller can wait for it; without it,
    /// it copies itself to the temporary folder and returns at once. A copy outside the folder is what lets the folder go
    /// whole, the copy of the uninstaller with it.
    /// </para>
    /// </remarks>
    public static string Script(int waitFor)
    {
        var wait = waitFor.ToString(CultureInfo.InvariantCulture);
        return $"$ErrorActionPreference = 'SilentlyContinue'; Wait-Process -Id {wait} -Timeout 600; "
            + $"$folder = $env:{ApplicationVariable}; $aside = $env:{AsideVariable}; $logs = $env:{LogsVariable}; "
            + "[void][System.IO.Directory]::CreateDirectory($aside); "
            + $"$copy = Join-Path $aside '{DesktopRemoval.UninstallerName}'; "
            + $"Copy-Item -LiteralPath (Join-Path $folder '{DesktopRemoval.UninstallerName}') -Destination $copy; "
            + "if (Test-Path -LiteralPath $copy) { "
            + $"$run = Start-Process -Wait -PassThru -FilePath $copy -ArgumentList ('/S {DesktopRemoval.UninstalledByJasonFlag} _?=' + $folder); "
            + "$exit = if ($run) { $run.ExitCode } else { -1 }; "
            + $"if ($exit -eq 3) {{ $run = Start-Process -Wait -PassThru -FilePath $copy -ArgumentList ('{DesktopRemoval.UninstalledByJasonFlag} _?=' + $folder); $exit = if ($run) {{ $run.ExitCode }} else {{ -1 }} }}; "
            + "if ($exit -ne 0 -and $logs -and (Test-Path -LiteralPath $logs -PathType Container)) { "
            + "$line = [ordered]@{ '@t' = [DateTime]::UtcNow.ToString('o'); '@mt' = '" + LogTemplate + "'; '@l' = 'Warning'; 'Exit' = $exit; 'SourceContext' = 'Jason.Cli'; 'EventName' = '" + LogEventName + "' } | ConvertTo-Json -Compress; "
            + "$day = 'desktop-' + [DateTime]::Now.ToString('yyyyMMdd'); $file = Join-Path $logs ($day + '.jsonl'); "
            + "$rolled = @(Get-ChildItem -LiteralPath $logs -File | Where-Object { $_.Name -match ('^' + $day + '_([0-9]{3,9})\\.jsonl$') } | Sort-Object { [long]($_.BaseName.Split('_')[1]) }); "
            + "if ($rolled.Count -gt 0) { $file = $rolled[-1].FullName }; "
            + "for ($try = 1; $try -le 5; $try++) { try { [System.IO.File]::AppendAllText($file, $line + [char]10, (New-Object System.Text.UTF8Encoding $false)); break } catch { Start-Sleep -Seconds 1 } } } }; "
            + "Remove-Item -LiteralPath $aside -Recurse -Force";
    }

    /// <summary>
    /// What the script is handed in its environment: the application's folder, a new folder for the copy, and the data
    /// directory's log folder.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Variables(string application, string temporary, string logs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(application);
        ArgumentException.ThrowIfNullOrWhiteSpace(temporary);
        ArgumentException.ThrowIfNullOrWhiteSpace(logs);

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ApplicationVariable] = Path.TrimEndingDirectorySeparator(application),
            [AsideVariable] = Path.Combine(temporary, $"jason-uninstall-{Guid.NewGuid():N}"),
            [LogsVariable] = Path.TrimEndingDirectorySeparator(logs),
        };
    }
}

/// <summary>
/// The cleanup a moved running image leaves on Windows, as the script it runs: it waits for the uninstall's process to end,
/// then removes the folder the copy was moved into, which it is handed in the environment, as the waiter is.
/// </summary>
public static class AsideCleanup
{
    /// <summary>The variable that hands the cleanup the folder it removes.</summary>
    public const string FolderVariable = "JASON_UNINSTALL_ASIDE";

    /// <summary>The script, for Windows PowerShell's <c>-Command</c>. It names no path.</summary>
    public static string Script(int waitFor) =>
        $"$ErrorActionPreference = 'SilentlyContinue'; Wait-Process -Id {waitFor.ToString(CultureInfo.InvariantCulture)} -Timeout 600; $target = $env:{FolderVariable}; "
            + "for ($attempt = 0; $attempt -lt 40 -and (Test-Path -LiteralPath $target); $attempt++) "
            + "{ Remove-Item -LiteralPath $target -Recurse -Force; if (Test-Path -LiteralPath $target) { Start-Sleep -Milliseconds 250 } }";
}

public sealed record ExecutableOutcome(bool Removed, string? MovedTo, string? Note, bool LeftBehind = false);

/// <summary>The removers this build knows how to make.</summary>
public static class InstallationRemovers
{
    /// <summary>
    /// How long a file another program holds open is tried again before it is reported, and how often: ten seconds, every
    /// quarter of a second, and only for a sharing or lock violation. An access-denied is a permission or a read-only
    /// file, which waiting does not change, so it is reported at once.
    /// </summary>
    public static HeldFileRule HeldFiles { get; } = new(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(250), AccessDeniedCounts: false);

    /// <summary>
    /// This machine's. The file operations are what they look like; taking a directory off this account's
    /// PATH is the installer's own act read backwards and arrives with the rules that describe it.
    /// </summary>
    /// <param name="pathKey">
    /// The key under <c>HKEY_CURRENT_USER</c> whose <c>Path</c> this reads and edits on Windows. Always
    /// <c>Environment</c>, except in a test that points it at a key of its own.
    /// </param>
    public static IInstallationRemover ForThisMachine(string pathKey = UserPathValue.EnvironmentKey) =>
        new MachineRemover(pathKey, HeldFiles, TimeProvider.System, HeldFileRetry.Sleep);

    /// <summary>
    /// The same, under a rule, a clock and a pause of a test's own, so a wait can be held short or its pauses counted. A
    /// test that needs the running image's step without being the running image also says which file is, where it is moved
    /// aside, and what starts the cleanup, so no cleanup process is started for a file a test made.
    /// </summary>
    internal static IInstallationRemover ForThisMachine(
        string pathKey,
        HeldFileRule rule,
        TimeProvider clock,
        Action<TimeSpan, CancellationToken> pause,
        Func<string, bool>? runningImage = null,
        string? temporaryDirectory = null,
        Func<string, int?>? startCleanup = null) =>
        new MachineRemover(pathKey, rule, clock, pause, runningImage, temporaryDirectory, startCleanup);

    /// <summary>
    /// Moves an executable out of its directory into <see cref="AsideDirectory"/>, having first started what
    /// removes the copy, and says what became of it.
    /// </summary>
    /// <param name="path">The executable: on Windows, the image of the running process.</param>
    /// <param name="temporaryDirectory">The system's temporary directory.</param>
    /// <param name="move">How a file is moved. <see cref="File.Move(string, string)"/>, except in a test.</param>
    /// <param name="startCleanup">
    /// What starts the process that removes the directory the copy is in once this one has exited, answering its
    /// id — or null where none could be started.
    /// </param>
    /// <remarks>
    /// <para>
    /// Public, and handed the move and the cleanup, because both of its failures are the machine's to produce and
    /// no test machine produces them: a move across volumes that copies a running image and leaves it in place,
    /// and a cleanup that cannot be started.
    /// </para>
    /// <para>
    /// <b>The cleanup is started before the move, never after.</b> A single-file build reads each assembly it has
    /// not yet loaded out of its own file, by the path it started from; once that path is gone, the first type
    /// from a new assembly fails to load, and starting a process can need assemblies nothing has loaded yet.
    /// </para>
    /// </remarks>
    public static ExecutableOutcome MoveAside(string path, string temporaryDirectory, Action<string, string> move, Func<string, int?> startCleanup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(move);
        ArgumentNullException.ThrowIfNull(startCleanup);

        var aside = AsideDirectory(path, temporaryDirectory);
        Directory.CreateDirectory(aside);
        var moved = Path.Combine(aside, Path.GetFileName(path));

        var cleanup = startCleanup(aside);
        move(path, moved);

        if (File.Exists(path))
        {
            // A move that copied. Across volumes Windows copies and then deletes the source, and where the source
            // is the image of a running process the delete fails and the move still succeeds. The aside directory
            // is chosen on the executable's own volume so that this does not happen; a volume mounted into a
            // folder can still put two paths with one drive letter on two volumes, and then the executable is
            // still here -- which is a problem, not a move.
            try
            {
                File.Delete(moved);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The cleanup started above removes the whole directory once this process has gone.
            }

            throw new RemovalRefused(
                CliErrors.UninstallRefused,
                $"It is the file this uninstall is running from, and it could not be moved out of its directory: '{aside}' "
                + "is on another volume, where Windows copies a running image rather than moving it and leaves the "
                + $"original in place. Remove '{path}' once this has exited.");
        }

        const string Why = "This is the file the uninstall is running from, and Windows does not delete the image of a "
            + "running process. It was moved out of the install directory instead, so the installation is off "
            + "this machine";

        return cleanup is { } pid
            ? new ExecutableOutcome(
                false,
                moved,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Why}, to '{moved}'; a cleanup, process {pid}, removes '{aside}' as soon as this process has "
                    + $"exited. If it is still there afterwards, `Remove-Item -Recurse '{aside}'` removes it."))
            : new ExecutableOutcome(
                false,
                moved,
                $"{Why}; but one copy of it is left at '{moved}', and no cleanup could be started to remove it. "
                    + $"`Remove-Item -Recurse '{aside}'` removes it once this has exited.",
                LeftBehind: true);
    }

    /// <summary>
    /// Where the running image is moved to on Windows: a directory of its own on <b>the executable's own
    /// volume</b> — the temporary directory where that is on it, and otherwise beside the install directory.
    /// </summary>
    /// <remarks>
    /// Across volumes Windows does not move a file, it copies it and deletes the source — and where the source
    /// cannot be deleted, which is exactly the image of a running process, the move <em>succeeds</em> and leaves
    /// the source where it was. An installation on another drive than the temporary directory was reported as
    /// "moved out", with its directory kept for holding "something this installer did not write": the
    /// executable itself.
    /// </remarks>
    public static string AsideDirectory(string executable, string temporaryDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentException.ThrowIfNullOrWhiteSpace(temporaryDirectory);

        var name = $"jason-uninstall-{Guid.NewGuid():N}";
        var image = Path.GetFullPath(executable);
        var volume = Path.GetPathRoot(image);
        if (string.Equals(volume, Path.GetPathRoot(Path.GetFullPath(temporaryDirectory)), StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(temporaryDirectory, name);
        }

        // Beside the install directory rather than in it, because the install directory is about to be removed
        // once it is empty; at the root of the volume where the executable sits at the root itself.
        var installed = Path.GetDirectoryName(image)!;
        return Path.Combine(Path.GetDirectoryName(installed) ?? installed, "." + name);
    }

    /// <summary>
    /// This machine's remover. Every removal it makes — a file's delete, the running image's move aside, a directory's
    /// delete — goes through <c>Held</c>: tried again while another program holds the file, and a <see cref="HeldOpen"/>
    /// once the rule's wait is over. The call is what is tried again, not the step it is part of.
    /// </summary>
    private sealed class MachineRemover(
        string pathKey,
        HeldFileRule rule,
        TimeProvider clock,
        Action<TimeSpan, CancellationToken> pause,
        Func<string, bool>? runningImage = null,
        string? temporaryDirectory = null,
        Func<string, int?>? startCleanup = null) : IInstallationRemover
    {
        private readonly Func<string, bool> _runningImage = runningImage ?? IsRunningImage;

        private readonly Func<string, int?> _startCleanup = startCleanup ?? StartCleanup;

        /// <summary>One removal, tried again while another program holds what it removes.</summary>
        /// <param name="path">What the removal is asked for, which the refusal names.</param>
        /// <param name="isDirectory">Whether it is a directory's, which a file anywhere inside it can hold.</param>
        /// <param name="removal">The one call.</param>
        private void Held(string path, bool isDirectory, Action removal)
        {
            if (HeldFileRetry.Run(removal, rule, clock, pause) is { } held)
            {
                throw new HeldOpen(path, isDirectory, rule, held);
            }
        }

        // A process cannot delete its own image on Windows. Everywhere else the directory entry goes and the
        // file lives on until the last handle closes, which is exactly what is wanted.
        public bool CanRemoveRunningImage => !OperatingSystem.IsWindows();

        public void RemoveFile(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);

            // File.Delete forgives a missing file and not a missing directory: the second throws
            // DirectoryNotFoundException, which made "removing what is not there is not an error" false of
            // the commonest case there is -- a root somebody had already cleared out by hand.
            if (File.Exists(path))
            {
                Held(path, isDirectory: false, () => File.Delete(path));
            }
        }

        /// <summary>
        /// Deleted where that is allowed; moved aside where it is not, and the copy removed once this process
        /// has gone.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Windows will not delete the image of a running process, and this verb is ordinarily run from the
        /// very file it is removing. It <em>will</em> rename one, though: the file object stays open under its
        /// new name, so moving the executable into the system temporary directory empties the install
        /// directory, which then goes, before this verb returns — which is what anybody checking afterwards
        /// looks at.
        /// </para>
        /// <para>
        /// The copy used to be left there "until the system clears its temporary files", and a Windows left to
        /// itself never does: every uninstall left one executable of the whole product behind, named in the
        /// report and removed by nobody. So a cleanup is started that waits for this process to exit and then
        /// removes the directory the copy is in. It is Windows PowerShell, which every Windows this runs on
        /// carries and <c>install.ps1</c> already needs, started by its full path, holding none of this
        /// process's streams, and deleting nothing but the one directory this call created for the copy.
        /// </para>
        /// <para>
        /// <b>Started before the move, never after.</b> A single-file build reads each assembly it has not yet
        /// loaded out of its own file, by the path it started from; once that path is gone, the first type
        /// from a new assembly fails to load. Starting a process can need assemblies nothing has loaded yet,
        /// so it goes first. The verb's report is rendered once before this step for the same reason — a
        /// published build answered <c>--purge-data</c> with "the type initializer for JsonSerializer threw",
        /// after it had removed everything, because its report was the first JSON it wrote.
        /// </para>
        /// <para>
        /// Two alternatives were considered. Running a copy of itself, the way an update hands its remaining
        /// steps to the executable it has just put in place, solves <em>replacing</em> the file rather than deleting it: the copy would still have to
        /// outlive this process to delete its image, so it needs exactly this cleanup as well, and a caller
        /// waiting for the verb's answer would get it from a process that had not yet done the work. And
        /// marking the file for deletion at the next reboot needs an administrator, which nothing in this
        /// product does.
        /// </para>
        /// </remarks>
        public ExecutableOutcome RemoveExecutable(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);

            if (!File.Exists(path))
            {
                return new ExecutableOutcome(true, null, "It was already gone.");
            }

            if (CanRemoveRunningImage || !_runningImage(path))
            {
                Held(path, isDirectory: false, () => File.Delete(path));
                return new ExecutableOutcome(true, null, null);
            }

            return InstallationRemovers.MoveAside(
                path,
                temporaryDirectory ?? Path.GetTempPath(),
                (from, to) => Held(from, isDirectory: false, () => File.Move(from, to)),
                _startCleanup);
        }

        /// <summary>
        /// Starts the process that removes the moved copy once this one has exited, and says which it is — or
        /// null, where it could not be started and the report has to say so instead.
        /// </summary>
        /// <remarks>
        /// It waits for this process by its id, bounded, and then tries the directory a few times: whatever was
        /// holding the file — this process, or something scanning a new executable — lets go within moments.
        /// Its three streams are its own, and this process's are kept out of it: a caller reading this verb's
        /// output to the end would otherwise wait on the cleanup as well.
        /// </remarks>
        private static int? StartCleanup(string directory)
        {
            var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(powershell))
            {
                return null;
            }

            // The folder in the environment, never in the script: a typographic quote in it would end a literal there.
            var start = ChildProcess.StartInfo(powershell, ChildKind.SystemToolWithInput);
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", AsideCleanup.Script(Environment.ProcessId) })
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment[AsideCleanup.FolderVariable] = directory;

            StandardStreams.KeepOutOfChildren();

            try
            {
                using var process = ChildProcess.Start(start);
                if (process is null)
                {
                    return null;
                }

                process.StandardInput.Close();
                return process.Id;
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                return null;
            }
        }

        public string? ReadExtractedLibraries(string executable)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(executable);

            // The host passes the directories it resolved native libraries from, and for a build that unpacked
            // them the one it unpacked into is among them -- measured on a published build, where it is the
            // only entry. Nothing else in this process knows which directory that was.
            if (!IsRunningImage(executable) || AppContext.GetData(ExtractedLibraries.SearchDirectoriesProperty) is not string searched)
            {
                return null;
            }

            // The host names it <base>/<program>/<bundle id>, and holds nothing in it but files it unpacked. Anything
            // else it searches -- the directory the executable itself is in, above all -- is not something it
            // unpacked, and is not this verb's to remove; nor is a folder that holds a folder of its own.
            return ExtractedLibraries.Candidates(searched, executable)
                .FirstOrDefault(directory => Directory.Exists(directory) && !Directory.EnumerateDirectories(directory).Any());
        }

        /// <summary>
        /// By rule: the three keys a toast under Jason's AppUserModelID leaves in an account, measured on Windows 11
        /// 24H2. All three are under the current user and go from an ordinary prompt. The notification center's own
        /// entries are not cleared: they hold counts only, and they are the person's to dismiss.
        /// </summary>
        public IReadOnlyList<string> ReadNotificationRegistration()
        {
            if (!OperatingSystem.IsWindows())
            {
                return [];
            }

            var present = new List<string>();
            foreach (var key in Jason.Contracts.Notifications.ToastRegistration.Keys)
            {
                using var opened = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key, writable: false);
                if (opened is not null)
                {
                    present.Add(key);
                }
            }

            return present;
        }

        public void RemoveNotificationKey(string key)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            if (!Jason.Contracts.Notifications.ToastRegistration.Keys.Contains(key, StringComparer.Ordinal))
            {
                throw new RemovalRefused(CliErrors.UninstallRefused, $"'{key}' is not part of the notification registration, so it is not this verb's to remove.");
            }

            if (OperatingSystem.IsWindows())
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            }
        }

        /// <summary>
        /// By rule: the one class the toast host writes, under the current user, read without the merged view so a
        /// machine-wide <c>jason</c> is never taken for this account's.
        /// </summary>
        public LinkRegistrationRead? ReadLinkRegistration()
        {
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }

            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Jason.Contracts.Notifications.LinkRegistration.Key, writable: false);
            if (key is null)
            {
                return null;
            }

            using var command = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Jason.Contracts.Notifications.LinkRegistration.CommandKey, writable: false);
            return new LinkRegistrationRead(
                key.GetValue(Jason.Contracts.Notifications.LinkRegistration.MarkerValue) as string,
                command?.GetValue(Jason.Contracts.Notifications.LinkRegistration.DefaultValue) as string);
        }

        public void RemoveLinkRegistration(string? command)
        {
            LinkRegistrationPlan.Require(ReadLinkRegistration(), command);

            if (OperatingSystem.IsWindows())
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Jason.Contracts.Notifications.LinkRegistration.Key, throwOnMissingSubKey: false);
            }
        }

        public IReadOnlyList<int> RunningFrom(string executable) => Running(executable, everySession: false);

        public IReadOnlyList<int> RunningFromInAnySession(string executable) => Running(executable, everySession: true);

        public string? CommandLineOf(int pid, string executable) =>
            OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(executable) ? WindowsProcessTree.CommandLineOf(pid, executable) : null;

        public int? ParentOf(int pid) => OperatingSystem.IsWindows() ? WindowsProcessTree.ParentOf(pid) : null;

        private static IReadOnlyList<int> Running(string executable, bool everySession)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(executable);

            var name = Path.GetFileNameWithoutExtension(executable);

            // A session is this login's only on Windows, where it is the Terminal Services session. On macOS and Linux .NET
            // answers the POSIX session (getsid): a jason typed in a terminal is in the terminal's, and the application,
            // started by the system, never is, so filtering by it there never found the window.
            var windows = OperatingSystem.IsWindows();
            var session = windows ? System.Diagnostics.Process.GetCurrentProcess().SessionId : 0;
            var wanted = FolderPaths.Real(executable);
            var found = new List<int>();
            foreach (var process in ProcessImages.Named(executable))
            {
                using (process)
                {
                    bool? here = windows ? null : true;
                    try
                    {
                        here ??= process.SessionId == session;
                        if (!everySession && here == false)
                        {
                            continue;
                        }

                        if (ImageOf(process) is { } image
                            && string.Equals(FolderPaths.Real(ProcessImages.AtItsPath(image)), wanted, windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                        {
                            found.Add(process.Id);
                        }
                    }
                    catch (Exception unread) when (unread is Win32Exception or InvalidOperationException or NotSupportedException)
                    {
                        // Its image cannot be read: under the application's own name, spelled as it is, it may be the
                        // application, and an uninstall does not remove a running application from under it. In another
                        // session, or one not known, it may be another account's, which the uninstaller cannot read either.
                        if ((everySession ? here == true : here != false) && string.Equals(SafeName(process), name, StringComparison.Ordinal))
                        {
                            found.Add(process.Id);
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// The file a process runs: on Windows by the least right there is to ask (<c>QueryFullProcessImageName</c>), which
        /// a process of this account's in another session or at another integrity level grants, else its main module.
        /// </summary>
        private static string? ImageOf(System.Diagnostics.Process process) =>
            (OperatingSystem.IsWindows() ? WindowsProcessTree.ImageOf(process.Id) : null) ?? process.MainModule?.FileName;

        private static string? SafeName(System.Diagnostics.Process process)
        {
            try
            {
                return process.ProcessName;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        public int? HandToUninstaller(string application, int waitFor, string logs)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(application);

            var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!OperatingSystem.IsWindows() || !File.Exists(powershell))
            {
                return null;
            }

            var start = ChildProcess.StartInfo(powershell, ChildKind.SystemToolWithInput);
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", UninstallerHandOff.Script(waitFor) })
            {
                start.ArgumentList.Add(argument);
            }

            foreach (var (variable, value) in UninstallerHandOff.Variables(application, Path.GetTempPath(), logs))
            {
                start.Environment[variable] = value;
            }

            // Not one of this process's standard streams: a caller reading this verb's output to its end would otherwise wait
            // for the waiter, and the waiter for the uninstaller.
            StandardStreams.KeepOutOfChildren();

            try
            {
                using var process = ChildProcess.Start(start);
                if (process is null)
                {
                    return null;
                }

                process.StandardInput.Close();
                return process.Id;
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                return null;
            }
        }

        public Task<Update.PackageRun> PurgePackageAsync(string package, TimeSpan bound, Action<string> progress, CancellationToken cancellationToken) =>
            OperatingSystem.IsLinux()
                ? Update.MoveSystem.PurgePackageAsync(package, bound, progress, cancellationToken)
                : Task.FromResult(new Update.PackageRun(Asked: false, 127, string.Empty));

        public void DeletePreferences(string domain)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(domain);
            if (!OperatingSystem.IsMacOS())
            {
                return;
            }

            // Its answer is not read: a domain with nothing in it is the ordinary case, and the file goes either way.
            try
            {
                Jason.Cli.Autostart.AutostartRegistrars.Run(["/usr/bin/defaults", "delete", domain], Jason.Cli.Autostart.LaunchdJobs.Limit);
            }
            catch (Jason.Cli.Autostart.AutostartException)
            {
                // defaults could not be started, or did not answer in time; the file is removed all the same.
            }
        }

        public void UnloadLaunchAgent(string file, string label)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(file);
            ArgumentException.ThrowIfNullOrWhiteSpace(label);
            if (!OperatingSystem.IsMacOS())
            {
                return;
            }

            // Without -w, which marks the label disabled for good ("Overrides the Disabled key and sets it to ... true for
            // the ... unload subcommand"), and would keep a later Open at Login from starting it; then by its label. Each
            // waited for ten seconds at most, and neither's answer read: a job that is not loaded is the ordinary case.
            Jason.Cli.Autostart.LaunchdJobs.TakeOut([[Jason.Cli.Autostart.LaunchdJobs.Launchctl, "unload", file]], label);
        }

        public Jason.Cli.Autostart.LaunchdJob ReadLaunchdJob(string label)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(label);
            if (!OperatingSystem.IsMacOS())
            {
                return Jason.Cli.Autostart.LaunchdJob.Absent;
            }

            return Jason.Cli.Installation.AccountDatabase.UserId() is { } account
                ? Jason.Cli.Autostart.LaunchdJobs.Read(Jason.Cli.Autostart.LaunchdJobs.LoginDomain(account), label)
                : new Jason.Cli.Autostart.LaunchdJob(Jason.Cli.Autostart.LaunchdJobState.Unread, Why: "this account's user id could not be read");
        }

        public void BootOutLaunchdJob(string label)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(label);
            if (OperatingSystem.IsMacOS() && Jason.Cli.Installation.AccountDatabase.UserId() is { } account)
            {
                Jason.Cli.Autostart.LaunchdJobs.BootOut(Jason.Cli.Autostart.LaunchdJobs.LoginDomain(account), label);
            }
        }

        public void RemoveExtractedLibraries(string directory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);

            Held(directory, isDirectory: true, () => DirectoryTrees.Delete(directory));
        }

        /// <summary>Whether that path is the image this process is running as.</summary>
        private static bool IsRunningImage(string path) =>
            Environment.ProcessPath is { } self
            && string.Equals(Path.GetFullPath(self), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);

        public bool RemoveDirectoryIfEmpty(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);

            if (!Directory.Exists(path) || Directory.EnumerateFileSystemEntries(path).Any())
            {
                return false;
            }

            // Never recursive. Something arriving between the check above and this call keeps the directory,
            // which is the answer this verb wants: a directory holding somebody else's file stays. A directory that is
            // somebody's working directory, or open in a window, is held like a file and waited for the same way.
            Held(path, isDirectory: true, () =>
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: false);
                }
            });
            return true;
        }

        public void RemoveTree(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);

            Held(path, isDirectory: true, () => DirectoryTrees.Delete(path));
        }

        public PathEntryPlan ReadPathEntry(string directory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);

            if (OperatingSystem.IsWindows())
            {
                // As the registry stores it, %VARIABLE%s and all. This is the value the plan prints and the
                // one the removal edits, so reading it expanded here is where a whole Path's entries turned
                // into fixed strings.
                var stored = new UserPathValue(pathKey).Read();
                var value = stored?.Raw ?? string.Empty;
                var carried = PathEntry.Carries(value, directory, PathEntry.ReadAs(stored?.Kind != Microsoft.Win32.RegistryValueKind.String));

                // No marker here: install.ps1 puts the directory on this account's own Path value, "where a
                // directory is its own mark". Being there used to be what made it ours, and it is not: the
                // installer writes nothing into a Path that already names the directory, and a build copied
                // "somewhere on your PATH" lands where everything else is on the Path through the same entry.
                // So the entry is ours only where the directory is Jason's own.
                return new PathEntryPlan(
                    directory,
                    [],
                    value,
                    carried && PathEntry.JasonsOwn(directory, windows: true),
                    carried ? "this account's Path value" : null);
            }

            return PathEntry.ReadProfiles(directory, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("SHELL"));
        }

        public PathEntryOutcome RemovePathEntry(PathEntryPlan plan)
        {
            ArgumentNullException.ThrowIfNull(plan);

            if (!plan.Ours)
            {
                return new PathEntryOutcome(false, [], PathEntry.WhyLeft(plan, OperatingSystem.IsWindows()));
            }

            if (OperatingSystem.IsWindows())
            {
                // Read again rather than taken from the plan, and written back with the kind it had: the plan
                // is what was shown, this is what is edited, and an account's REG_EXPAND_SZ Path stays one.
                var userPath = new UserPathValue(pathKey);
                var stored = userPath.Read();
                var value = stored?.Raw ?? string.Empty;
                var without = PathEntry.WithoutDirectory(value, plan.Directory, PathEntry.ReadAs(stored?.Kind != Microsoft.Win32.RegistryValueKind.String));
                if (stored is null || ReferenceEquals(without, value))
                {
                    return new PathEntryOutcome(false, [], "That directory is not on this account's PATH.");
                }

                userPath.Write(without, stored.Kind);
                return new PathEntryOutcome(true, ["the Path value for this account"], null);
            }

            var touched = new List<string>();
            foreach (var profile in plan.Profiles)
            {
                // Bytes in, bytes out: every byte of the file that is not the installer's block is written back
                // as it was, whatever encoding or line endings the file is in.
                var bytes = File.ReadAllBytes(profile);
                var without = PathEntry.WithoutEntry(bytes, plan.Directory);

                // The same instance back means the block is not in there, and the file is not opened for
                // writing at all. Rewriting a login profile identically is still rewriting it.
                if (ReferenceEquals(without, bytes))
                {
                    continue;
                }

                File.WriteAllBytes(profile, without);
                touched.Add(profile);
            }

            return new PathEntryOutcome(touched.Count > 0, touched, touched.Count > 0 ? null : "That block is not in any login profile.");
        }

    }
}
