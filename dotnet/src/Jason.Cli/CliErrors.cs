using System.Text.Json;
using Jason.Contracts.Api;
using Jason.Contracts.Json;

namespace Jason.Cli;

/// <summary>
/// Failures detected on the client side (no descriptor, dead port, rejected token, stale descriptor) are
/// reported on stdout in the same envelope the API uses, so agents parse one shape.
/// </summary>
public static class CliErrors
{
    public const string NoDescriptor = "no_descriptor";
    public const string RuntimeUnreachable = "runtime_unreachable";

    /// <summary>
    /// The runtime took the request and did not answer within the operation's budget and a margin: it is reachable, and
    /// may still be working, so asking again starts the work over.
    /// </summary>
    public const string RequestTimedOut = "request_timed_out";
    public const string Unauthorized = "unauthorized";
    public const string StaleDescriptor = "stale_descriptor";
    public const string ShutdownTimeout = "shutdown_timeout";
    public const string RuntimeStartFailed = "runtime_start_failed";

    /// <summary>
    /// The runtime answered with an error and a body that is not JSON — the server's own answer to a failure, not one
    /// the runtime composed — so there was no envelope to print and this one says what came back instead.
    /// </summary>
    public const string RuntimeError = "runtime_error";

    /// <summary>No remover was named for this environment, so <c>jason uninstall</c> touched nothing.</summary>
    public const string RemoverUnsupported = "remover_unsupported";

    /// <summary>The runtime acknowledged the shutdown and did not go, so nothing further was removed.</summary>
    public const string RuntimeStillRunning = "runtime_still_running";

    /// <summary>An uninstall understood the command and declined to perform it.</summary>
    public const string UninstallRefused = "uninstall_refused";

    /// <summary>
    /// This jason is the one the desktop application carries, so <c>jason uninstall</c> would delete it out of the
    /// application: nothing was read or removed, and the application is removed the way the system removes one.
    /// </summary>
    public const string UninstallCarriedByDesktop = "uninstall_carried_by_desktop";

    /// <summary>
    /// <c>jason uninstall</c> run by the jason the desktop application carries found Jason Desktop open: nothing was read
    /// or removed, since the application it would remove is running.
    /// </summary>
    public const string DesktopRunning = "desktop_running";

    /// <summary>
    /// <c>jason uninstall</c> run on Windows from a terminal by the jason the desktop application carries found another process
    /// running that jason, which keeps the application's uninstaller from removing its folder: nothing was removed.
    /// </summary>
    public const string JasonRunning = "jason_running";

    /// <summary>
    /// <c>jason install</c> run by a jason the desktop application does not carry: it sets the machine up for the
    /// application's own, and nothing was read or written.
    /// </summary>
    public const string InstallNotCarried = "install_not_carried";

    /// <summary>
    /// <c>jason install</c> held the update's lock, <c>&lt;data&gt;/update/update.lock</c>, while it set the machine up, and
    /// another <c>jason install</c>, an update, its finish or a rollback found it held: nothing was begun. Retryable: the
    /// setup takes seconds.
    /// </summary>
    public const string InstallInProgress = "install_in_progress";

    /// <summary>
    /// <c>jason install</c> run elevated - on Windows as an administrator above the account's ordinary rights, or as another
    /// account than the session's; on macOS as root - which would set the terminal command, the skills and a logon
    /// registration up as that account: nothing was read or written.
    /// </summary>
    public const string InstallElevated = "install_elevated";

    /// <summary>
    /// <c>jason install</c> run by a jason the application carries from a place that goes away: a mounted disk image, or a
    /// copy macOS runs translocated. Nothing was placed, retired or stopped; the sentence says to move Jason to Applications
    /// first. Not retryable: the same place answers the same.
    /// </summary>
    public const string InstallVanishingPlace = "install_vanishing_place";

    /// <summary><c>jason install</c> on a system it does not set up — anything but macOS and Windows: nothing was read or written.</summary>
    public const string InstallUnsupported = "install_unsupported";

    /// <summary>The log directory exists and <c>jason logs</c> could not read it: nothing was shown rather than less.</summary>
    public const string LogsUnreadable = "logs_unreadable";

    /// <summary>Something is already at the path <c>jason doctor --output</c> names, and a bundle is never written over anything.</summary>
    public const string DoctorOutputExists = "doctor_output_exists";

    /// <summary>The path <c>jason doctor</c> would write its bundle to cannot be written, so nothing was.</summary>
    public const string DoctorOutputUnwritable = "doctor_output_unwritable";

    /// <summary>The runtime runs, and a verb that works on its files cold was not told to stop it, so nothing was written.</summary>
    public const string RuntimeRunning = "runtime_running";

    /// <summary>The data directory's stamp names a layout newer than this build runs, so a verb that touches a part that moves did nothing.</summary>
    public const string LayoutNewer = Contracts.Discovery.LayoutStamp.NewerCode;

    /// <summary>The data directory's stamp is there and cannot be read, so a verb that touches a part that moves did nothing.</summary>
    public const string LayoutUnreadable = Contracts.Discovery.LayoutStamp.UnreadableCode;

    /// <summary>Something is already at the path <c>jason export</c> would write, and an archive is never written over anything.</summary>
    public const string ExportOutputExists = "export_output_exists";

    /// <summary>The path <c>jason export</c> would write its archive to cannot be written, so nothing was.</summary>
    public const string ExportUnwritable = "export_unwritable";

    /// <summary>What <c>jason export</c> would carry holds something an archive cannot, so nothing was written.</summary>
    public const string ExportRefused = "export_refused";

    /// <summary>The file <c>jason import</c> was given cannot be read as an archive <c>jason export</c> wrote, so nothing was written.</summary>
    public const string ImportUnreadable = "import_unreadable";

    /// <summary>The archive, or the place <c>jason import</c> would put it, holds something an import never writes, so nothing was written.</summary>
    public const string ImportRefused = "import_refused";

    /// <summary>A file in the archive is not the one its listing names by size and digest, so nothing was written.</summary>
    public const string ImportDigestMismatch = "import_digest_mismatch";

    /// <summary>A newer Jason wrote the archive than the one asked to import it, so nothing was written.</summary>
    public const string ImportNewerVersion = "import_newer_version";

    /// <summary>An installation is already here and <c>--replace</c> was not given, so nothing was written.</summary>
    public const string ImportNotEmpty = "import_not_empty";

    /// <summary>What is here could not be moved aside, or the archive could not be placed in full.</summary>
    public const string ImportUnwritable = "import_unwritable";

    /// <summary>
    /// The runtime that is running is older than what the command names: a route's channel, a read in place of a reply or an
    /// address, or a do-not-contact entry's id. It would ignore it, and act on the operation's own route or answer with
    /// everybody, so the request was not sent; or it was sent, and refused for want of what the option stands in place of.
    /// </summary>
    public const string RuntimeTooOld = "runtime_too_old";

    /// <summary><c>session open</c> at a folder: neither the campaign, nor its project, nor the harness root has a folder recorded to stand in.</summary>
    public const string FolderNotRecorded = "folder_not_recorded";

    /// <summary><c>session open</c> at a folder: the folder the runtime records is not on this machine.</summary>
    public const string FolderMissing = "folder_missing";

    /// <summary><c>session open</c> at a folder: the runtime did not answer the preference that names the host.</summary>
    public const string PreferenceUnreadable = "preference_unreadable";

    /// <summary><c>session open</c> at a folder: the preference names a host this jason does not know.</summary>
    public const string HostUnknown = "host_unknown";

    /// <summary><c>session open</c> at a folder: the host's program is not on the search path, or only as a file Jason does not start.</summary>
    public const string HostNotFound = "host_not_found";

    /// <summary><c>session open</c> at a folder: <c>--resume</c> asked a host that has no words Jason knows for continuing a conversation.</summary>
    public const string HostCannotResume = "host_cannot_resume";

    /// <summary><c>session open</c> at a folder: the system's plain shell is not in its place.</summary>
    public const string ShellNotFound = "shell_not_found";

    /// <summary><c>session open</c> at a folder: no terminal was found on this machine.</summary>
    public const string TerminalNotFound = "terminal_not_found";

    /// <summary><c>session open</c> at a folder: the terminal was found and did not start.</summary>
    public const string TerminalStartFailed = "terminal_start_failed";

    /// <summary><c>ui open</c>: no Jason Desktop that takes its links is installed for this account, so nothing was opened.</summary>
    public const string DesktopNotInstalled = "desktop_not_installed";

    /// <summary>
    /// <c>ui open</c> and a click: Jason Desktop is installed for this account, and the system would hand its link to
    /// another program or an entry that is gone, or could not start Jason Desktop's entry, so nothing was opened.
    /// </summary>
    public const string DesktopLinksElsewhere = "desktop_links_elsewhere";

    /// <summary><c>ui open --web</c>: no build of one's own is in the custom UI directory, so nothing was asked or opened.</summary>
    public const string CustomUiNotInstalled = "custom_ui_not_installed";

    public static string Serialize(string code, string message, bool retryable) =>
        JsonSerializer.Serialize(new ErrorResponse(new ErrorBody(code, message, retryable)), JasonJson.Options);

    /// <summary>
    /// An error envelope as a person reads it under <c>--human</c>: the message the runtime or this CLI gave, behind
    /// its code in parentheses so it can be quoted, and a label the exit code chooses — <c>Not reached (runtime_unreachable): …</c>
    /// for exit 3, no runtime could be asked, and <c>Refused (campaign_not_found): The campaign cmp_… was not found.</c>
    /// for any other. A refusal worth repeating ends <c>It can be tried again.</c>, and each of the envelope's details
    /// follows on a line of its own, <c>  field: code (message)</c>, every one of them. Text that is not an envelope with
    /// a code is handed back as it is.
    /// </summary>
    public static string Sentence(string envelope, int exitCode)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ErrorBody? error;
        try
        {
            error = JsonSerializer.Deserialize<ErrorResponse>(envelope, JasonJson.Options)?.Error;
        }
        catch (JsonException)
        {
            return envelope;
        }

        if (error is not { Code.Length: > 0 })
        {
            return envelope;
        }

        var label = exitCode == ExitCodes.RuntimeUnavailable ? "Not reached" : "Refused";
        var lines = new List<string> { $"{label} ({error.Code}): {error.Message}{(error.Retryable ? " It can be tried again." : string.Empty)}" };
        lines.AddRange((error.Details ?? []).Select(detail => $"  {detail.Field}: {detail.Code} ({detail.Message})"));
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Prints an error envelope on <paramref name="output"/>: as it is, or under <c>--human</c> as its <see cref="Sentence"/>
    /// for the exit code the call returns.
    /// </summary>
    public static void Print(TextWriter output, bool human, int exitCode, string envelope)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.WriteLine(human ? Sentence(envelope, exitCode) : envelope);
    }
}
