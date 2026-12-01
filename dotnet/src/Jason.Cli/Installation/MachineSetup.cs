using System.Globalization;
using System.Text;
using System.Text.Json;
using Jason.Cli.Autostart;
using Jason.Cli.Commands;
using Jason.Cli.Process;
using Jason.Cli.Skills;
using Jason.Cli.Uninstall;
using Jason.Cli.Update;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Harness;
using Jason.Contracts.Json;
using Jason.Contracts.Skills;
using Jason.Contracts.Update;

namespace Jason.Cli.Installation;

/// <summary>What was asked of <c>jason install</c>, as parsed.</summary>
/// <param name="Human">Lines for a person instead of the one JSON document.</param>
/// <param name="Roles">Also the role skills, into the data directory.</param>
/// <param name="Retire">The executable of a command-line install to retire, where it is not one of the places looked in.</param>
/// <param name="Drain">How long a runtime running from that executable is given to finish what it holds. Null is a minute.</param>
/// <param name="StopTimeout">How long it is given to go. Null is the stop verb's own wait.</param>
/// <param name="StopPoll">How often it is asked. Null is the stop verb's own interval.</param>
public sealed record InstallOptions(bool Human, bool Roles, string? Retire, TimeSpan? Drain = null, TimeSpan? StopTimeout = null, TimeSpan? StopPoll = null, string? TerminalPath = null);

/// <summary>The terminal command, as this run left it.</summary>
/// <param name="Runs">
/// What a new terminal finds <c>jason</c> through: the wrapper <c>~/.local/bin/jason</c> on macOS, the folder this
/// account's Path names on Windows.
/// </param>
/// <param name="Placed">
/// Whether a new terminal finds this jason, as read back: the Path entry on Windows; on macOS the wrapper, with the profile
/// lines in place or the folder on a terminal's PATH already. The install scripts end non-zero where it is false.
/// </param>
/// <param name="OpenShell">
/// What a shell that was already open types instead, for the rest of its life: it never reads a profile or a Path again.
/// </param>
/// <param name="Changed">Whether this run wrote the wrapper or the Path entry.</param>
/// <param name="Profiles">The profiles this run put <c>install.sh</c>'s two lines into; macOS only.</param>
/// <param name="TakenBack">The application's Windows command files this run removed from <c>WindowsApps</c>.</param>
/// <param name="Finds">
/// The file a terminal opened from now on runs for <c>jason</c>, read as that terminal reads its PATH once this run has
/// placed the command and retired what it retires (<see cref="NewTerminal"/>): this jason, the wrapper running it, or
/// another file, which is then a problem naming what removes it. Null where none is found, or the command was not placed.
/// </param>
/// <param name="FindsThis">
/// Whether <paramref name="Finds"/> is this jason or the wrapper running it, decided here once (<see cref="NewTerminal.Runs"/>):
/// the install scripts read this and never compare paths themselves. False where nothing is found or the command was not
/// placed.
/// </param>
public sealed record InstallCommandOutcome(string Runs, bool Placed, string OpenShell, bool Changed, IReadOnlyList<string> Profiles, IReadOnlyList<string> TakenBack, string? Finds = null, bool FindsThis = false);

/// <summary>One skills root, as this run left it.</summary>
/// <param name="Root">The folder.</param>
/// <param name="Hosts">The hosts that read it, in the vocabulary of execution profiles; none for the role skills.</param>
/// <param name="Written">Files written.</param>
/// <param name="Unchanged">Files already as the bundle has them.</param>
/// <param name="LeftAlone">
/// Skill folders under a name Jason ships that no record of Jason's names there: the person's own, left as they are.
/// </param>
public sealed record InstallSkillsOutcome(string Root, IReadOnlyList<string> Hosts, int Written, int Unchanged, IReadOnlyList<string> LeftAlone);

/// <summary>The command-line install this run retired.</summary>
/// <param name="Executable">Its executable, where it was found.</param>
/// <param name="Aside">
/// Where that executable was renamed to, on Windows, because a running process held it: nothing waits to remove it, and
/// it goes once nothing runs from it. Null where it was removed, or replaced by the wrapper.
/// </param>
/// <param name="Removed">What of it went: its files, its Path entry or profile block, its folder.</param>
/// <param name="Reregistered">Whether the logon registration, which named it, was registered again naming this jason.</param>
public sealed record InstallRetired(string Executable, string? Aside, IReadOnlyList<string> Removed, bool Reregistered);

/// <summary>What one run of <c>jason install</c> did: the one document it prints.</summary>
/// <param name="Version">The version of the jason the application carries, which is the one this run set up.</param>
/// <param name="Executable">That jason.</param>
/// <param name="Command">The terminal command.</param>
/// <param name="Skills">The harness skills, one entry per root of a host found.</param>
/// <param name="Roles">The role skills, with <c>--roles</c>; null without it.</param>
/// <param name="Retired">The command-line install retired; null where none was found.</param>
/// <param name="Runtime">
/// <c>not_running</c>; <c>running</c>, a runtime of another executable, left as it is; <c>stopped</c>, a runtime that ran from
/// the retired executable, drained and stopped and started by nobody here; <c>would_not_stop</c>, the same one still running,
/// and then nothing of that install was retired.
/// </param>
/// <param name="Done">What this run did, one sentence each.</param>
/// <param name="Left">What it left, and why, one sentence each.</param>
/// <param name="Problems">What it set out to do and did not; the run exits 1 when there is any.</param>
/// <param name="Logon">
/// What became of the runtime's start at logon (<see cref="MachineSetup.LogonStates"/>): <c>registered</c> by this run,
/// <c>already</c> registered naming this jason, <c>off</c> where the person turned it off, <c>left</c> where a registration
/// names another program or data directory, or where the start was turned on once already and is gone now,
/// <c>no_installation</c> where the data directory holds none yet, <c>refused</c> where the system would not register it,
/// and <c>unsupported</c> where this environment names no registrar. Never a problem: a start at logon that
/// could not be made is said in <paramref name="Left"/> and never fails the run.
/// </param>
/// <param name="ClaudeCodePlugin">
/// What became of Claude Code's plugin jason (<see cref="CardsPlugin.CardsPluginStates"/>): <c>registered</c>, <c>already</c>,
/// <c>taken_over</c> from another installation, <c>off</c> where Claude Code no longer lists or has turned off the plugin
/// this installation registered, <c>not_found</c> where Claude Code's program is not, <c>no_installation</c> where the data
/// directory holds none yet, <c>not_named</c> where no jason a new terminal runs could be named for it, <c>stood_down</c> in a
/// chat turn or a launched run, and <c>refused</c> where a line of the program failed or the delivery refused; null where no
/// skills went into Claude Code's root. Never a problem.
/// </param>
public sealed record InstallReport(
    string Version,
    string Executable,
    InstallCommandOutcome? Command,
    IReadOnlyList<InstallSkillsOutcome> Skills,
    InstallSkillsOutcome? Roles,
    InstallRetired? Retired,
    string Runtime,
    IReadOnlyList<string> Done,
    IReadOnlyList<string> Left,
    IReadOnlyList<string> Problems,
    string? Logon = null,
    string? ClaudeCodePlugin = null)
{
    /// <summary>Whether everything it set out to do is done.</summary>
    public bool Completed => Problems.Count == 0;
}

/// <summary>
/// The machine setup: the routine behind <c>jason install</c>, run by the jason the application carries.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every step is idempotent and says what it did.</b> A second run finds the wrapper, the lines, the Path entry and the
/// skills as the first left them and writes nothing; it finds no command-line install to retire.
/// </para>
/// <para>
/// <b>It starts no process that outlives it.</b> A caller that waits on its whole process tree — PowerShell's
/// <c>Start-Process -Wait</c> around the installer that runs this — would wait for ever on a runtime or a waiter started
/// here. So a runtime this run stops is started by nobody here, and an executable a running process holds is renamed aside
/// with nothing left waiting to delete it.
/// </para>
/// <para>
/// <b>Without <c>--roles</c> it writes nothing under the data directory</b>, so a person's first start of the application
/// still finds a data directory that holds nothing and opens on the Demo. Only retiring an install that already has data — a
/// runtime to stop, a logon registration to make again — touches it, and that data was there before.
/// </para>
/// <para>
/// <b>It registers the runtime's start at logon</b>, the one place that does by default: where the data directory already
/// holds an installation, or with <c>--roles</c>, which writes there anyway. Jason Desktop, which runs it with no flags at
/// its first start, runs it once more right after it brings Live up on a new installation; the report's <c>logon</c> says
/// <c>no_installation</c> until then. A start the person turned off with <c>jason runtime autostart disable</c> is left off.
/// An installation set up before this default is turned on once, by the first set-up of a version that has it, and
/// <c>autostart/default.json</c> records that, so no later set-up turns it on again.
/// It starts nothing now: on Windows and Linux the next logon starts the runtime, and on macOS the LaunchAgent is written
/// and not loaded, so its <c>RunAtLoad</c> starts nothing before the next login either.
/// </para>
/// </remarks>
public static class MachineSetup
{
    private static readonly TimeSpan DefaultDrain = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan DrainPoll = TimeSpan.FromMilliseconds(500);

    /// <summary>How long taking a drain off again is waited for, on a wait of its own: within the time a cancelled verb is given to end.</summary>
    private static readonly TimeSpan ResumeWait = TimeSpan.FromSeconds(5);

    public static async Task<InstallReport> RunAsync(CliEnvironment env, CarriedExecutable carried, SetupPlaces places, InstallOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(carried);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(options);

        // From a place that goes away, nothing at all: the update's door runs this routine with no InstallCommand before it.
        if (VanishingPlace.Refusal(carried, places) is { } vanishing)
        {
            var running = DescriptorProcess.Live(env.Paths, env.Processes ?? RuntimeProcessControl.Instance) is null ? RuntimeStates.NotRunning : RuntimeStates.Running;
            return new InstallReport(carried.Version, carried.Executable, null, [], null, null, running, [], [], [vanishing]);
        }

        // The command-line executables an earlier run renamed aside while a process held them, once that process ended: before
        // this run renames any, whose process still runs.
        RetiredSweep.Sweep(places, options.Retire);

        var run = new Run(env, carried, places, options, cancellationToken);
        string? old = null;
        var runtime = RuntimeStates.NotRunning;
        var holding = false;
        InstallCommandOutcome? command = null;
        InstallRetired? retired = null;
        IReadOnlyList<InstallSkillsOutcome> skills = [];
        InstallSkillsOutcome? roles = null;
        string? logon = null;
        string? claudeCodePlugin = null;

        // Read before anything of this run can write there: whether the data directory held an installation.
        var hadInstallation = File.Exists(env.Paths.DatabaseFile);

        // Each step in its own guard, so a failure of any kind no step expected ends in the one document like any other
        // problem, with every step before it reported.
        await run.Step("Looking for a command-line install", async () =>
        {
            old = run.FindCommandLineInstall();
            if (old is null && run.FormulaRuntime() is { } keg)
            {
                // A runtime started from Homebrew's older formula is stopped as a retired install's is, its keg untouched.
                (runtime, _) = await run.StopOldRuntimeAsync(keg, cancellationToken).ConfigureAwait(false);
            }
            else if (old is null)
            {
                runtime = run.RuntimeOutside();
            }
            else if (run.LayoutRefuses(old))
            {
                // Retiring stops a runtime and moves a registration: neither is done over a layout this jason does not run.
                runtime = run.RuntimeOutside();
                holding = true;
            }
            else
            {
                // Held from the moment it is found until the stop has given its answer: a stop that throws past this line
                // leaves nothing of the install to be written over, retired or registered again.
                holding = true;
                (runtime, holding) = run.FormulaRuntime() is { } beside
                    ? await run.StopOldRuntimeAsync(beside, cancellationToken).ConfigureAwait(false)
                    : await run.StopOldRuntimeAsync(old, cancellationToken).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);

        await run.Step("Placing the terminal command", () =>
        {
            command = places.Platform switch
            {
                SetupSystem.Windows => run.WindowsCommand(old, holding),
                SetupSystem.Linux when SetupPlaces.CarriedByDeb(carried.Executable) => run.PackageCommand(),
                _ => run.MacCommand(old, holding),
            };
            return Task.CompletedTask;
        }).ConfigureAwait(false);

        if (old is not null && !holding)
        {
            await run.Step($"Retiring the command-line install at {old}", () =>
            {
                // Only once a new terminal finds this jason, as read back: otherwise the old one is what still answers.
                retired = run.CommandPlaced ? run.Retire(old) : run.NotRetired(old);
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }

        // A logon start registered in Homebrew's formula's time names the formula's link, or its keg: while the formula is
        // linked it would start that older Jason at every logon, so it moves to this jason, as a retired install's does.
        if (places.Platform is not SetupSystem.Windows)
        {
            await run.Step("Taking the logon start over from Homebrew's formula", () =>
            {
                run.RepointFormula();
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }

        // An AppImage's copy is per version: a logon start registered from another version's copy moves to this one, as the
        // application's own start moves it, since a terminal's update finishes here before the application starts again.
        if (places.Platform is SetupSystem.Linux && !SetupPlaces.CarriedByDeb(carried.Executable))
        {
            await run.Step("Taking the logon start over from another version's copy", () =>
            {
                run.RepointCopy();
                return Task.CompletedTask;
            }).ConfigureAwait(false);

            // An earlier version's line or move wrote its menu entry in an earlier form, which an update of the file leaves as
            // it was: brought to this version's, so the system hands this Jason Desktop its links and the dock shows its window
            // under its icon.
            await run.Step("Bringing Jason Desktop's menu entry up to date", () => run.MenuEntryAsync(cancellationToken)).ConfigureAwait(false);
        }

        // The runtime's start at logon, once a retired install's registration has been moved: registered where it is wanted
        // and nothing stands against it, and never a problem.
        await run.Step("Registering the start at logon", () =>
        {
            logon = run.StartAtLogon(hadInstallation);
            return Task.CompletedTask;
        }).ConfigureAwait(false);

        // Read back once more, as a new terminal reads its PATH, now that what this run retires is gone: the entry or the
        // wrapper being there is not yet that terminal finding this jason, where another file comes first.
        if (command is { Placed: true } placed)
        {
            await run.Step("Reading what a new terminal finds", () =>
            {
                var (finds, findsThis) = run.Finds();
                command = placed with { Finds = finds, FindsThis = findsThis };
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }

        await run.Step("Looking for Homebrew's formula", () =>
        {
            run.FormulaBeside(command?.Finds);
            return Task.CompletedTask;
        }).ConfigureAwait(false);

        await run.Step("Deploying the harness skills", async () => skills = await run.HarnessSkillsAsync(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        if (options.Roles)
        {
            await run.Step("Deploying the role skills", async () => roles = await run.RoleSkillsAsync(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        }

        // Claude Code's plugin, with the skills Claude Code reads and by the same rule as the start at logon: where the data
        // directory holds an installation or the run is --roles. Never a problem: what it came to is said under done or left.
        await run.Step("Registering Claude Code's plugin", async () => claudeCodePlugin = await run.CardsPluginAsync(hadInstallation, skills, command, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);

        // The images earlier updates moved out of the application, taken away where nothing runs from them any more; quietly,
        // and never while an update is in flight, nor once the run is cancelled.
        if (!cancellationToken.IsCancellationRequested)
        {
            CarriedUpdate.SweepWhereNothingIsInFlight(CarriedUpdate.Store(places), new UpdatePaths(env.Paths));
        }

        return new InstallReport(carried.Version, carried.Executable, command, skills, roles, retired, runtime, run.Done, run.Left, run.Problems, logon, claudeCodePlugin);
    }

    /// <summary>The words the <c>logon</c> member takes.</summary>
    public static class LogonStates
    {
        public const string Registered = "registered";
        public const string Already = "already";
        public const string Off = "off";
        public const string Left = "left";
        public const string NoInstallation = "no_installation";
        public const string Refused = "refused";
        public const string Unsupported = "unsupported";
    }

    /// <summary>The words the <c>runtime</c> member takes.</summary>
    public static class RuntimeStates
    {
        public const string NotRunning = "not_running";
        public const string Running = "running";
        public const string Stopped = "stopped";
        public const string WouldNotStop = "would_not_stop";
    }

    private sealed class Run(CliEnvironment env, CarriedExecutable carried, SetupPlaces places, InstallOptions options, CancellationToken cancellation)
    {
        public List<string> Done { get; } = [];

        public List<string> Left { get; } = [];

        public List<string> Problems { get; } = [];

        private bool Windows => places.Platform is SetupSystem.Windows;

        private string Bundle => Path.GetDirectoryName(carried.Executable)!;

        private StringComparison PathCase => Windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        /// <summary>
        /// Whether the terminal command step left a command a new terminal finds, as read back: the Path entry on Windows; the
        /// wrapper on macOS, with the profile lines in place or the folder on a terminal's PATH already.
        /// </summary>
        public bool CommandPlaced { get; private set; }

        /// <summary>Whether the terminal command is the wrapper this run wrote at <c>~/.local/bin/jason</c>: on macOS, and from an AppImage's copy.</summary>
        private bool WroteWrapper { get; set; }

        /// <summary>
        /// One step, any failure it did not expect said as a problem rather than thrown past the report: an argument, a JSON
        /// or a cancelled wait as much as an input/output failure, since the callers read the one document, always.
        /// </summary>
        public async Task Step(string what, Func<Task> step)
        {
            // A cancelled run starts no further step: whoever cancelled it is no longer waiting for one.
            if (cancellation.IsCancellationRequested)
            {
                Problems.Add($"{what} was not done: the run was cancelled.");
                return;
            }

            try
            {
                await step().ConfigureAwait(false);
            }
            catch (Exception failed)
            {
                Problems.Add($"{what} stopped part-way: {failed.Message}");
            }
        }

        /// <summary>
        /// Whether this data directory's layout stamp refuses this jason, which then stops no runtime and moves no
        /// registration: the gate the layout-gated verbs keep, kept here whenever retiring would touch either.
        /// </summary>
        public bool LayoutRefuses(string old)
        {
            if (LayoutStamp.Refusal(env.Paths, SkillsSource.BuildVersion(env)) is not { } refused)
            {
                return false;
            }

            Problems.Add($"{refused.Code}: {refused.Message} So the command-line install at {old} was not retired: its runtime and its logon registration were left as they are.");
            return true;
        }

        /// <summary>
        /// The command-line install left, where the terminal command was not placed whole. Where it sat at
        /// <c>~/.local/bin/jason</c> the wrapper has already taken that file's place, and the report says so; elsewhere the old
        /// executable is what still answers.
        /// </summary>
        public InstallRetired? NotRetired(string old)
        {
            var target = Path.Combine(places.LocalBin, "jason");
            if (!Windows && string.Equals(old, Path.GetFullPath(target), StringComparison.Ordinal) && IsWrapper(target))
            {
                Problems.Add($"The wrapper that runs {carried.Executable} has taken the place of the command-line install's executable at {old}, but a new terminal may not find {places.LocalBin} on its PATH (said above), so the rest of that install was not retired: its notice files and its logon registration were left as they are, and a registration naming {old} now starts this jason through the wrapper.");
                return null;
            }

            Problems.Add($"{old} was not retired, since a new terminal would not find this jason in its place; it still answers as jason.");
            return null;
        }

        // --- the command-line install --------------------------------------------------------------------------

        /// <summary>The command-line install to retire, by the rule <see cref="CommandLineInstalls.Find"/> keeps for install and uninstall alike.</summary>
        public string? FindCommandLineInstall() => CommandLineInstalls.Find(env, places, options.Retire, Problems);

        /// <summary>Homebrew's older formula, linked beside this jason, as this run first read it.</summary>
        private HomebrewFormula? Formula { get; set; }

        /// <summary>
        /// The image a runtime on this data directory runs from, where it is Homebrew's older formula linked beside this jason
        /// (its keg, or its link): stopped by the rule a retired install's runtime is, its keg's files never touched.
        /// </summary>
        public string? FormulaRuntime()
        {
            Formula = HomebrewFormula.Linked(env);
            if (Formula is not { } formula
                || DescriptorProcess.Live(env.Paths, env.Processes ?? RuntimeProcessControl.Instance) is not { InstalledImage: { } image })
            {
                return null;
            }

            var full = Path.GetFullPath(image);
            return string.Equals(full, Path.GetFullPath(formula.Owner.Executable), PathCase) || string.Equals(full, Path.GetFullPath(formula.Link), PathCase)
                ? full
                : null;
        }

        /// <summary>
        /// Homebrew's older formula linked beside this jason: a problem naming it and what takes it off, unless a new terminal
        /// finds it first, which <see cref="Finds"/> has said already. It is left as it is.
        /// </summary>
        public void FormulaBeside(string? finds)
        {
            if ((Formula ?? HomebrewFormula.Linked(env)) is not { } formula)
            {
                return;
            }

            var found = finds is null ? null : new FileInfo(finds).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? finds;
            if (found is not null && string.Equals(Path.GetFullPath(found), Path.GetFullPath(formula.Owner.Executable), PathCase))
            {
                return;
            }

            Problems.Add(formula.Problem());
        }

        /// <summary>What runs on this data directory, where nothing is retired: said, and left as it is.</summary>
        public string RuntimeOutside() =>
            DescriptorProcess.Live(env.Paths, env.Processes ?? RuntimeProcessControl.Instance) is null ? RuntimeStates.NotRunning : RuntimeStates.Running;

        /// <summary>
        /// A runtime running from the executable being retired is drained and stopped before its file is touched: its
        /// plugin hosts start from its own image, and a file replaced under it would start them from another version.
        /// </summary>
        /// <returns>The <c>runtime</c> member's word, and whether the old install is held: nothing of it may be retired.</returns>
        public async Task<(string State, bool Holding)> StopOldRuntimeAsync(string old, CancellationToken cancellationToken)
        {
            var processes = env.Processes ?? RuntimeProcessControl.Instance;
            if (DescriptorProcess.Live(env.Paths, processes) is not { } descriptor)
            {
                return (RuntimeStates.NotRunning, false);
            }

            if (descriptor.InstalledImage is not { } image)
            {
                // Written before runtimes named their image, or run through the dotnet muxer: it may run from the old file,
                // whose plugin hosts would then start from whatever replaced it.
                Problems.Add($"The runtime that runs on {env.Paths.Root} does not name the executable it runs from, so {old}, which it may run from, was not retired and the runtime was left running. Stop it with `jason runtime stop` and run this again.");
                return (RuntimeStates.Running, true);
            }

            if (!string.Equals(Path.GetFullPath(image), old, PathCase))
            {
                Left.Add($"The runtime that runs on {env.Paths.Root} runs from {image}, not from {old}, so it was left running.");
                return (RuntimeStates.Running, false);
            }

            // The stop owes a start, and this routine starts none: the note says so from before the drain, so a routine killed
            // or timed out during the stop's wait, or a caller that quits before it starts one, leaves it standing for the
            // next to find. It is taken back only where the runtime goes on running having taken no stop (StopNotEndedAsync); a
            // runtime's own start removes it, and so does a stop through `jason runtime stop`.
            string? unwritten = null;
            try
            {
                StartOwed.Write(env.Paths, (env.Clock ?? TimeProvider.System).GetUtcNow());
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                unwritten = refused.Message;
            }

            using var said = new StringWriter();
            var quiet = env with { Out = said };
            var drained = false;
            var stopSent = false;
            bool? stopTaken = null;
            int exit;
            try
            {
                var (_, drain) = await OperationRunner.SendAsync(quiet, Operations.SystemDrain, RequestBody.Empty(), cancellationToken).ConfigureAwait(false);
                drained = drain is { IsSuccess: true };
                if (drained)
                {
                    await WaitForAttemptsAsync(quiet, cancellationToken).ConfigureAwait(false);
                }

                stopSent = true;
                exit = await RuntimeStopCommand.RunAsync(quiet, human: false, cancellationToken, options.StopTimeout, options.StopPoll, answered: taken => stopTaken = taken).ConfigureAwait(false);
            }
            catch (Exception unfinished)
            {
                // Cancelled, or failed in a way no step expected, before the stop gave its answer: the install stays held, and the
                // drain, which may have been taken even where its call failed, is taken off where the runtime goes on.
                var why = unfinished is OperationCanceledException ? "the run was cancelled" : unfinished.Message;
                return await StopNotEndedAsync(old, quiet, said, why, resume: true, stopSent, stopTaken).ConfigureAwait(false);
            }

            if (exit != ExitCodes.Success)
            {
                // The stop gave its answer and the runtime did not end within its wait: read by the same rule.
                return await StopNotEndedAsync(old, quiet, said, why: null, resume: drained, stopSent, stopTaken).ConfigureAwait(false);
            }

            Done.Add($"Stopped the runtime that ran from {old}.");
            Left.Add(unwritten is null
                ? $"No runtime was started: `jason runtime start` starts one from {carried.Executable}. Until one starts, {env.Paths.StartOwedFile} says a start is owed."
                : $"No runtime was started: `jason runtime start` starts one from {carried.Executable}.");
            if (unwritten is not null)
            {
                Problems.Add($"The note that a start is owed could not be written at {env.Paths.StartOwedFile} ({unwritten}), so nothing that reads it will start the runtime this stopped: `jason runtime start` starts one.");
            }

            return (RuntimeStates.Stopped, false);
        }

        /// <summary>
        /// A stop that did not end the runtime: cancelled or failed before it gave its answer, or answered with the runtime
        /// not ended within its wait. The install stays held, and one rule says what becomes of the runtime and of the note
        /// that a start is owed, whichever way the stop ended:
        /// <list type="bullet">
        /// <item>the runtime runs no longer: it went down, so the note stands for the next to find, and nothing is resumed;</item>
        /// <item>it took the shutdown: it is going down, so the note stands for when it has ended, and nothing is resumed;</item>
        /// <item>it refused the shutdown, or none was sent: it goes on running, so no start is owed beside it, the note is
        /// taken back, and its drain is taken off;</item>
        /// <item>a shutdown was sent and its answer never came: whether it was taken is not known, so the note stands, inert
        /// beside a runtime that answers and taken back by its own start or a deliberate <c>jason runtime stop</c>, and the
        /// drain is taken off all the same.</item>
        /// </list>
        /// The drain is taken off only where it may have been taken (<paramref name="resume"/>); where that cannot be done, the
        /// report says the command that does it.
        /// </summary>
        private async Task<(string State, bool Holding)> StopNotEndedAsync(string old, CliEnvironment quiet, StringWriter said, string? why, bool resume, bool stopSent, bool? stopTaken)
        {
            why ??= stopTaken switch
            {
                true => "it had not ended within the stop's wait",
                false => "it refused the stop",
                null => "the stop's answer never came",
            };
            env.Error.Write(said.ToString());
            var left = StartOwed.After(env.Paths, env.Processes ?? RuntimeProcessControl.Instance, stopSent, stopTaken);
            if (left is StopLeft.Ended)
            {
                Problems.Add($"Stopping the runtime that ran from {old} did not finish ({why}), though it runs no longer, so nothing of that install was retired in this run. `jason runtime start` starts one; run this again to retire it.");
                return (RuntimeStates.Stopped, true);
            }

            if (left is StopLeft.GoingDown)
            {
                Problems.Add($"The runtime that runs from {old} took the stop and had not ended when stopping it stopped part-way ({why}), so nothing of that install was retired. {env.Paths.StartOwedFile} says a start is owed once it has ended; run this again to retire it.");
                return (RuntimeStates.WouldNotStop, true);
            }

            var unknown = left is StopLeft.Unknown;
            if (!unknown)
            {
                StartOwed.Remove(env.Paths);
            }

            var resumed = resume && await ResumeAsync(quiet).ConfigureAwait(false);
            var drain = resumed ? "; it was resumed and goes on as it was" : resume ? "; it could not be resumed, and `jason runtime resume` resumes it" : string.Empty;
            Problems.Add(unknown
                ? $"Stopping the runtime that runs from {old} did not finish ({why}) after the stop was sent, and whether the runtime took it is not known, so nothing of that install was retired{drain}. {env.Paths.StartOwedFile} says a start is owed in case it ends; its own start or `jason runtime stop` takes that back. Run this again once it has ended, or stop it with `jason runtime stop` and run this again."
                : $"Stopping the runtime that runs from {old} did not finish ({why}), so nothing of that install was retired and the runtime goes on running{drain}. Stop it with `jason runtime stop` and run this again.");
            return (stopSent ? RuntimeStates.WouldNotStop : RuntimeStates.Running, true);
        }

        /// <summary>
        /// The drain taken off again, on a wait of its own: a run that was cancelled still leaves no runtime draining that it
        /// can resume, and a runtime that does not answer is not waited on past <see cref="ResumeWait"/>.
        /// </summary>
        private static async Task<bool> ResumeAsync(CliEnvironment quiet)
        {
            using var bounded = new CancellationTokenSource(ResumeWait);
            try
            {
                return (await OperationRunner.SendAsync(quiet, Operations.SystemResume, RequestBody.Empty(), bounded.Token).ConfigureAwait(false)).Item2 is { IsSuccess: true };
            }
            catch (Exception failed) when (failed is OperationCanceledException or IOException or InvalidOperationException or JsonException)
            {
                return false;
            }
        }

        private async Task WaitForAttemptsAsync(CliEnvironment quiet, CancellationToken cancellationToken)
        {
            var clock = env.Clock ?? TimeProvider.System;
            var deadline = clock.GetUtcNow() + (options.Drain ?? DefaultDrain);
            while (true)
            {
                var (_, info) = await OperationRunner.SendAsync(quiet, Operations.SystemInfo, RequestBody.Empty(), cancellationToken).ConfigureAwait(false);
                var running = info is { IsSuccess: true } ? JsonSerializer.Deserialize<SystemInfoResponse>(info.Body, JasonJson.Options)?.Dispatcher.RunningAttempts : null;
                if (running is null or 0)
                {
                    return;
                }

                if (clock.GetUtcNow() >= deadline)
                {
                    Left.Add(string.Create(CultureInfo.InvariantCulture, $"{running} attempt(s) were still running when the runtime was stopped; they keep their leases."));
                    return;
                }

                await Task.Delay(DrainPoll, clock, cancellationToken).ConfigureAwait(false);
            }
        }

        // --- the terminal command ----------------------------------------------------------------------------

        /// <summary>
        /// macOS, and an AppImage's copy on Linux: the wrapper at <c>~/.local/bin/jason</c>, in the application's own shape,
        /// then, where the PATH a terminal has
        /// does not name <c>~/.local/bin</c> (<see cref="TerminalPath"/>, judged by <c>install.sh</c>'s own test), its two lines
        /// in each profile it writes them into, where that profile does not hold the line already. The wrapper goes over an
        /// older wrapper of the application's, an older command-line install's executable, or a link to an application's jason;
        /// any other file there is another program's, and stays.
        /// </summary>
        public InstallCommandOutcome? MacCommand(string? old, bool holding)
        {
            var target = Path.Combine(places.LocalBin, "jason");
            var text = CommandFiles.Wrapper(carried.Executable, DataDirectoryNamed());
            var changed = false;

            var replaceable = !File.Exists(target) && !IsLink(target)
                || IsWrapper(target)
                || (old is not null && string.Equals(old, Path.GetFullPath(target), StringComparison.Ordinal) && !holding)
                || LinksToAnApplication(target);

            if (!replaceable)
            {
                Problems.Add(old is not null && holding && string.Equals(old, Path.GetFullPath(target), StringComparison.Ordinal)
                    ? $"{target} was left as it is, since the command-line install there is not retired in this run."
                    : $"{target} is another program's, so it was left as it is and no jason was placed there.");
                return null;
            }

            if (!(File.Exists(target) && !IsLink(target) && string.Equals(ReadSmall(target), text, StringComparison.Ordinal)))
            {
                try
                {
                    Directory.CreateDirectory(places.LocalBin);
                    var temporary = target + ".jason-install.tmp";
                    File.WriteAllText(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    if (!OperatingSystem.IsWindows())
                    {
                        File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                    }

                    File.Move(temporary, target, overwrite: true);
                    changed = true;
                    Done.Add($"Wrote {target}, which runs {carried.Executable}.");
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    Problems.Add($"{target} could not be written: {refused.Message}");
                    return null;
                }
            }

            // Read back: the wrapper is what a new terminal runs, so it is there in the application's shape, or nothing counts.
            var wrapperPlaced = File.Exists(target) && !IsLink(target) && string.Equals(ReadSmall(target), text, StringComparison.Ordinal);
            if (!wrapperPlaced)
            {
                Problems.Add($"{target} does not read back as the wrapper that was written, so a new terminal may not find this jason.");
            }

            var added = new List<string>();
            var linesPlaced = true;
            if (PathEntry.OnPath(TerminalPath(), places.LocalBin))
            {
                Done.Add($"{places.LocalBin} is on the PATH a terminal has already, so no profile was written.");
            }
            else if (PathEntry.SplitsPath(places.LocalBin))
            {
                // install.sh refuses a folder holding PATH's own separator: PATH would read the line as two other folders.
                linesPlaced = false;
                Problems.Add($"{places.LocalBin} holds ':', which separates PATH's entries, so no line can put it on PATH and no profile was written. A new terminal finds this jason only by its full path, {target}.");
            }
            else if (PathEntry.UnsafeFolder(places.LocalBin))
            {
                // install.sh's own refusal: the line reads the folder inside double quotes, where these are code.
                linesPlaced = false;
                Problems.Add($"{places.LocalBin} holds a line break, '\"', '$', a backtick or '\\', which the line install.sh writes would read as something else, so no profile was written. Add this line to your profile by hand: {PathEntry.HandLine(places.LocalBin)}");
            }
            else
            {
                foreach (var profile in PathEntry.ProfileTargets(places.Home, places.Shell))
                {
                    if (IsLink(profile) && !LinksToARegularFile(profile))
                    {
                        // A link into a dotfiles folder is followed, as the script's >> follows it; a link to anything else
                        // would be appended through to a file nobody meant, or made where it points.
                        linesPlaced = false;
                        Problems.Add($"{profile} is a link to something other than a file, so it was left as it is and a new terminal may not find jason. Add these two lines by hand to the file it stands for: {PathEntry.Marker} / {PathEntry.HandLine(places.LocalBin)}");
                        continue;
                    }

                    try
                    {
                        // Whether this run brings the file into being, recorded so the uninstall takes away only a file Jason
                        // made and that holds nothing else by then (CreatedProfiles).
                        var created = !File.Exists(profile) && !IsLink(profile);
                        if (PathEntry.AddToProfile(profile, places.LocalBin))
                        {
                            added.Add(profile);
                            if (created)
                            {
                                RecordCreated(profile);
                            }
                        }
                    }
                    catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                    {
                        linesPlaced = false;
                        Problems.Add($"{profile} could not be written ({refused.Message}), so a new terminal may not find jason. Add these two lines to it by hand: {PathEntry.Marker} / {PathEntry.HandLine(places.LocalBin)}");
                    }
                }
            }

            if (added.Count > 0)
            {
                Done.Add($"Added {places.LocalBin} to the PATH in {string.Join(" and ", added)}.");
            }

            CommandPlaced = wrapperPlaced && linesPlaced;
            WroteWrapper = true;

            // 0.48's application placed a jason-desktop wrapper beside a command-line jason; taken back as the Windows command
            // files are, once this jason answers, and only where it is the application's shape.
            var takenBack = new List<string>();
            var desktop = Path.Combine(places.LocalBin, "jason-desktop");
            if (CommandPlaced && IsWrapper(desktop))
            {
                try
                {
                    places.Delete(desktop);
                    takenBack.Add(desktop);
                    Done.Add($"Took back the command file Jason Desktop placed: {desktop}.");
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    Problems.Add($"{desktop}, which Jason Desktop placed, could not be removed: {refused.Message}");
                }
            }

            return new InstallCommandOutcome(target, CommandPlaced, target, changed, added, takenBack);
        }

        /// <summary>
        /// Linux, the deb: the terminal command is the package's own, <see cref="SetupPlaces.SystemCommand"/>
        /// (<c>/usr/bin/jason</c>), a link to the jason it carries for every account, so nothing is written here and no
        /// profile line: it is read back as running this jason. Where it does, what the application wrote into
        /// <c>~/.local/bin</c> before 0.49.1, the wrapper at <c>jason</c> or at <c>jason-desktop</c>, is taken back, only
        /// where it is the application's shape: Ubuntu's profile puts that folder first on the PATH, so the old wrapper
        /// would answer before the package's command.
        /// </summary>
        public InstallCommandOutcome PackageCommand()
        {
            var system = places.SystemCommand;
            CommandPlaced = NewTerminal.Runs(system, carried.Executable);
            if (CommandPlaced)
            {
                Done.Add($"{system}, the package's, runs {carried.Executable}.");
            }
            else
            {
                Problems.Add($"{system}, which Jason Desktop's package links to the jason it carries, is not there or runs another file, so a new terminal may not find this jason. Installing the package again puts it back: sudo apt install --reinstall jason-desktop.");
            }

            var takenBack = new List<string>();
            foreach (var file in CommandPlaced ? new[] { Path.Combine(places.LocalBin, "jason"), Path.Combine(places.LocalBin, "jason-desktop") } : [])
            {
                if (!IsWrapper(file))
                {
                    continue;
                }

                try
                {
                    places.Delete(file);
                    takenBack.Add(file);
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    Problems.Add($"{file}, which Jason Desktop placed, could not be removed: {refused.Message}");
                }
            }

            if (takenBack.Count > 0)
            {
                Done.Add($"Took back the command files Jason Desktop placed before its package put jason in the terminal: {string.Join(", ", takenBack)}.");
            }

            return new InstallCommandOutcome(system, CommandPlaced, system, false, [], takenBack);
        }

        /// <summary>
        /// Windows: one entry in this account's Path naming the folder this jason is in, where it is not there, the value's
        /// kind kept and running programs told; and the application's own command files in <c>WindowsApps</c> taken back,
        /// each only where it is one of the application's shapes.
        /// </summary>
        public InstallCommandOutcome? WindowsCommand(string? old, bool holding)
        {
            if (!OperatingSystem.IsWindows())
            {
                Problems.Add("The Windows Path is edited on Windows only.");
                return null;
            }

            // A command-line install held in this run still answers as jason, and an entry appended after its own would leave
            // a new terminal finding it, while the report said this jason was placed: the Path is left, as the wrapper is on
            // macOS, and the scripts end non-zero.
            if (old is not null && holding)
            {
                Problems.Add($"The command-line install at {old} is not retired in this run, so this account's Path was left as it is: a new terminal still finds that jason.");
                CommandPlaced = false;
                return new InstallCommandOutcome(Bundle, false, carried.Executable, false, [], []);
            }

            var changed = false;
            try
            {
                changed = places.AccountPathValue.Append(Bundle);
                // Never "already": the installer's own run placed it moments before the install line's, and an earlier
                // install may have; nothing on the Path says which, so the line says only that it is there.
                Done.Add(changed ? $"Added {Bundle} to this account's Path." : $"{Bundle} is on this account's Path.");
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Problems.Add($"This account's Path could not be written ({refused.Message}), so a new terminal does not find jason: {carried.Executable} runs it by its full path.");
            }

            // Read back: the entry is what a new terminal finds this jason by, so nothing else answering jason goes without it.
            try
            {
                var stored = places.AccountPathValue.Read();
                CommandPlaced = stored is not null && PathEntry.Carries(stored.Raw, Bundle, PathEntry.ReadAs(stored.Kind != Microsoft.Win32.RegistryValueKind.String));
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Problems.Add($"This account's Path could not be read back ({unread.Message}).");
            }

            var takenBack = new List<string>();
            foreach (var name in CommandPlaced ? CommandFiles.Names : [])
            {
                foreach (var file in new[] { Path.Combine(places.WindowsApps, name + ".cmd"), Path.Combine(places.WindowsApps, name) })
                {
                    if (!IsRegularFile(file) || ReadSmall(file) is not { } text || !CommandFiles.IsOurs(text))
                    {
                        continue;
                    }

                    try
                    {
                        places.Delete(file);
                        takenBack.Add(file);
                    }
                    catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                    {
                        Problems.Add($"{file}, which Jason Desktop placed, could not be removed: {refused.Message}");
                    }
                }
            }

            if (takenBack.Count > 0)
            {
                Done.Add($"Took back the command files Jason Desktop placed: {string.Join(", ", takenBack)}.");
            }

            return new InstallCommandOutcome(Bundle, CommandPlaced, carried.Executable, changed, [], takenBack);
        }

        /// <summary>
        /// The file a terminal opened from now on runs for <c>jason</c>, read as it reads its PATH (<see cref="NewTerminal"/>);
        /// where it is not this jason or the wrapper running it, a problem names it and what removes it, and it is left as
        /// it is.
        /// </summary>
        public (string? Finds, bool FindsThis) Finds()
        {
            var finds = Windows
                ? NewTerminal.FindsOnWindows(places)
                : NewTerminal.FindsOnMac(TerminalPath(), places.LocalBin, inFront: WroteWrapper && !PathEntry.OnPath(TerminalPath(), places.LocalBin));
            if (NewTerminal.Runs(finds, carried.Executable))
            {
                return (finds, true);
            }

            if (finds is null)
            {
                Problems.Add($"A terminal opened from now on finds no jason by name, as its PATH reads now: {carried.Executable} runs this jason by its full path.");
                return (null, false);
            }

            var image = new FileInfo(finds).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? finds;
            var owner = env.Managers is { } records ? PackageOwner.Of(image, string.Equals(image, finds, PathCase) ? null : finds, records) : null;
            Problems.Add(NewTerminal.Problem(finds, carried.Executable, CommandLineInstalls.IsJasons(env, places, image), owner));
            return (finds, false);
        }

        // --- retiring the command-line install ---------------------------------------------------------------

        public InstallRetired Retire(string old)
        {
            var reregistered = Reregister(old);
            var replacedByWrapper = WroteWrapper && string.Equals(old, Path.GetFullPath(Path.Combine(places.LocalBin, "jason")), StringComparison.Ordinal);
            var (aside, removed) = new CommandLineRemoval(places, Left, Problems).Remove(old, replacedByWrapper);
            Done.Add(removed.Count > 0 || replacedByWrapper
                ? $"Retired the command-line install at {old}{(removed.Count > 0 ? ": removed " + string.Join(", ", removed) : string.Empty)}."
                : $"Retired the command-line install at {old}.");
            return new InstallRetired(old, aside, removed, reregistered);
        }

        /// <summary>
        /// An AppImage's menu entry that Jason wrote for this file, in an earlier form, brought to this version's
        /// (<see cref="AppImageMenuEntry.BringUpToDateAsync"/>); one that is not there or not Jason's is left alone.
        /// </summary>
        public async Task MenuEntryAsync(CancellationToken cancellationToken)
        {
            var file = AppImageCopy.FileOf(carried.Executable, places.Home);
            if (await AppImageMenuEntry.BringUpToDateAsync(env, Path.Combine(places.Share, "applications"), file, cancellationToken).ConfigureAwait(false) is { } said)
            {
                (said.Changed ? Done : Problems).Add(said.Said);
            }
        }

        /// <summary>
        /// Linux, an AppImage's copy: the logon registration, where it names another version's copy in the same copies'
        /// folder, registered again naming this jason, by the rule <see cref="Reregister"/> keeps.
        /// </summary>
        public void RepointCopy()
        {
            var registrar = RuntimeAutostartCommands.Registrar(env);
            if (registrar.Platform is AutostartPlatform.Unsupported)
            {
                return;
            }

            AutostartState state;
            try
            {
                state = registrar.Read();
            }
            catch (AutostartException)
            {
                return;
            }

            if (!state.Registered || state.Run.Count == 0)
            {
                return;
            }

            var named = Path.GetFullPath(state.Run[0]);
            var bundles = Update.AppImageCopy.BundlesOf(carried.Executable);
            if (!string.Equals(named, carried.Executable, StringComparison.Ordinal)
                && string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(named)), bundles, StringComparison.Ordinal))
            {
                Reregister(named);
            }
        }

        /// <summary>
        /// macOS and Linux, Homebrew's older formula linked beside this jason: the logon registration, where it names a
        /// jason of the formula's under its prefix (<see cref="FormulasJason"/>), registered again naming this jason, by the
        /// rule <see cref="Reregister"/> keeps, in one line that names the formula's version. One naming anything else is left;
        /// once the formula is gone nothing here moves it, since the link it names is then the cask's, which leads to this
        /// jason.
        /// </summary>
        public void RepointFormula()
        {
            if ((Formula ?? HomebrewFormula.Linked(env)) is not { } formula)
            {
                return;
            }

            var registrar = RuntimeAutostartCommands.Registrar(env);
            if (registrar.Platform is AutostartPlatform.Unsupported)
            {
                return;
            }

            AutostartState state;
            try
            {
                state = registrar.Read();
            }
            catch (AutostartException)
            {
                return;
            }

            if (!state.Registered || state.Run.Count == 0)
            {
                return;
            }

            var named = Path.GetFullPath(state.Run[0]);
            if (FormulasJason(formula, named) is { } version)
            {
                Reregister(named, $": it named Homebrew's formula jason {version} at {named}, which would have started that older Jason at every logon");
            }
        }

        /// <summary>
        /// The version of the formula's jason <paramref name="named"/> is, under the formula's prefix: its link
        /// <c>&lt;prefix&gt;/bin/jason</c>, Homebrew's stable path <c>&lt;prefix&gt;/opt/jason/bin/jason</c>, or a keg's
        /// <c>&lt;prefix&gt;/Cellar/jason/&lt;v&gt;/bin/jason</c>, the linked one or one an upgrade with cleanup off left;
        /// null for anything else.
        /// </summary>
        private string? FormulasJason(HomebrewFormula formula, string named)
        {
            var prefix = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(formula.Link)));
            if (prefix is null)
            {
                return null;
            }

            if (string.Equals(named, Path.GetFullPath(formula.Link), PathCase)
                || string.Equals(named, Path.GetFullPath(formula.Owner.Executable), PathCase)
                || string.Equals(named, Path.Combine(prefix, "opt", "jason", "bin", "jason"), PathCase))
            {
                return formula.Version;
            }

            var bin = Path.GetDirectoryName(named);
            var keg = bin is null ? null : Path.GetDirectoryName(bin);
            return string.Equals(Path.GetFileName(named), "jason", PathCase)
                && bin is not null && string.Equals(Path.GetFileName(bin), "bin", PathCase)
                && keg is not null && string.Equals(Path.GetDirectoryName(keg), Path.Combine(prefix, "Cellar", "jason"), PathCase)
                ? Path.GetFileName(keg)
                : null;
        }

        /// <summary>
        /// The logon registration, where it names the retired executable and this data directory, registered again naming
        /// this jason, the way <c>jason runtime autostart enable</c> run from it registers.
        /// </summary>
        /// <param name="why">What the one line it says adds after the jason it names now, where the move has a reason to give.</param>
        private bool Reregister(string old, string why = "")
        {
            var registrar = RuntimeAutostartCommands.Registrar(env);
            if (registrar.Platform is AutostartPlatform.Unsupported)
            {
                return false;
            }

            try
            {
                var state = registrar.Read();
                if (!state.Registered || state.Run.Count == 0 || !string.Equals(Path.GetFullPath(state.Run[0]), old, PathCase))
                {
                    return false;
                }

                var named = RuntimeAutostartCommands.DataDirectoryIn(state.Run);
                if (named is not null && !string.Equals(Path.GetFullPath(named), env.Paths.Root, PathCase))
                {
                    Left.Add($"The logon registration names {old} with the data directory {named}, not this one, so it was left as it is.");
                    return false;
                }

                // One that named no data directory ran on the default one, and keeps naming none.
                var registration = RuntimeAutostartCommands.Registration(env with { InstallPath = carried.Executable }, registrar.Platform, namesDataDirectory: named is not null);
                if (registrar.Platform is AutostartPlatform.MacOs)
                {
                    // The agent is RunAtLoad: loading it now would start a runtime, which this never does. The file is moved,
                    // and launchd loads it at the next logon; nothing is unloaded either, since the runtime is already stopped.
                    registrar.Apply(registration with { Apply = [], Remove = [] });
                    Done.Add($"Registered the runtime's logon start again, naming {carried.Executable}{why}; it takes effect at the next logon, and nothing was started.");
                    return true;
                }

                registrar.Apply(registration);
                Done.Add($"Registered the runtime's logon start again, naming {carried.Executable}{why}.");
                return true;
            }
            catch (AutostartException refused)
            {
                Problems.Add($"The logon registration names {old} and could not be registered again: {refused.Message}");
                return false;
            }
        }

        // --- the start at logon -------------------------------------------------------------------------------

        /// <summary>
        /// The runtime's start at logon, registered naming this jason and this data directory where the installation is one
        /// set-up registers for (<see cref="RegistersFor"/>), nothing is registered and the person has not turned it off;
        /// everything else is left and said. A system that refuses is said too, and is never a problem.
        /// </summary>
        public string StartAtLogon(bool hadInstallation)
        {
            var registrar = RuntimeAutostartCommands.Registrar(env);
            if (registrar.Platform is AutostartPlatform.Unsupported)
            {
                return LogonStates.Unsupported;
            }

            // A new installation's first start keeps its Demo: nothing is written in a data directory that holds none.
            if (!options.Roles && !hadInstallation)
            {
                return LogonStates.NoInstallation;
            }

            if (LayoutStamp.Refusal(env.Paths, SkillsSource.BuildVersion(env)) is { } layout)
            {
                Left.Add($"The start at logon was not registered: {layout.Message}");
                return LogonStates.Left;
            }

            try
            {
                if (AutostartOff.Stands(env.Paths, registrar))
                {
                    Left.Add("You turned the start at logon off with `jason runtime autostart disable`, so it was left off; `jason runtime autostart enable` turns it on.");
                    return LogonStates.Off;
                }

                var state = registrar.Read();
                if (state.Registered)
                {
                    if (!Registers(state))
                    {
                        return LeftStanding(state);
                    }

                    RecordTurnedOn();
                    return LogonStates.Already;
                }

                // Turned on once per installation, whatever else says it is new: one the default turned on already, and
                // that is not registered now, was taken off by other means and is left so, a desktop record that still
                // says it found no installation included.
                if (File.Exists(env.Paths.AutostartDefaultFile))
                {
                    Left.Add("The start at logon was turned on once already and is not registered now, so it was left off; `jason runtime autostart enable` registers it.");
                    return LogonStates.Left;
                }

                Register(registrar, RegistersFor(hadInstallation));
                RecordTurnedOn();
                return LogonStates.Registered;
            }
            catch (AutostartException refused)
            {
                Left.Add($"The start at logon could not be registered: {Sentence(refused.Message)} `jason runtime autostart enable` tries again.");
                return LogonStates.Refused;
            }
        }

        /// <summary>
        /// The record that the default has turned the start at logon on for this installation, so that no later set-up turns
        /// it on again (<c>autostart/default.json</c>). One that cannot be written is said; the start stands either way.
        /// </summary>
        private void RecordTurnedOn()
        {
            if (File.Exists(env.Paths.AutostartDefaultFile))
            {
                return;
            }

            try
            {
                AutostartOff.WriteDefault(env.Paths, DateTimeOffset.UtcNow, carried.Version);
            }
            catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
            {
                Left.Add($"The record that the start at logon was turned on once could not be written at {env.Paths.AutostartDefaultFile} ({unwritten.GetType().Name}), so a later set-up may register it again.");
            }
        }

        /// <summary>
        /// Whether the installation is a new one, which set-up registers for: with <c>--roles</c> a data directory that held
        /// no installation before this run, or one whose last set-up by Jason Desktop found none there
        /// (<c>desktop/machine-setup.json</c> saying <c>no_installation</c>), which the desktop runs again once it has
        /// brought Live up on it.
        /// </summary>
        private bool RegistersFor(bool hadInstallation) => (options.Roles && !hadInstallation) || DesktopFoundNone();

        /// <summary>Whether Jason Desktop's record of its last set-up says it found no installation in this data directory.</summary>
        private bool DesktopFoundNone()
        {
            var record = DesktopRemoval.SetupRecordUnder(env.Paths.Root);
            try
            {
                if (!File.Exists(record) || new FileInfo(record).Length > 1024 * 1024)
                {
                    return false;
                }

                using var document = JsonDocument.Parse(File.ReadAllText(record));
                return document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("report", out var report)
                    && report.ValueKind == JsonValueKind.Object
                    && report.TryGetProperty("logon", out var logon)
                    && logon.ValueKind == JsonValueKind.String
                    && logon.GetString() == LogonStates.NoInstallation;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
            {
                return false;
            }
        }

        /// <summary>
        /// Whether a standing registration is this one: it names this jason, and this data directory or none, which an
        /// earlier version registered for the default one.
        /// </summary>
        private bool Registers(AutostartState state)
        {
            if (state.Run.Count == 0 || !string.Equals(Path.GetFullPath(state.Run[0]), carried.Executable, PathCase))
            {
                return false;
            }

            var named = RuntimeAutostartCommands.DataDirectoryIn(state.Run);
            return named is null || string.Equals(Path.GetFullPath(named), env.Paths.Root, PathCase);
        }

        private string LeftStanding(AutostartState state)
        {
            var named = state.Run.Count == 0 ? "another program" : state.Run[0];
            var data = RuntimeAutostartCommands.DataDirectoryIn(state.Run) is { } directory ? $" on {directory}" : string.Empty;
            Left.Add($"The start at logon is registered, starting {named}{data}, so it was left as it is; `jason runtime autostart enable` from this jason registers this one instead.");
            return LogonStates.Left;
        }

        /// <summary>
        /// The registration <c>jason runtime autostart enable</c> run from this jason makes, carrying the terminal's search path
        /// this run was told, and starting nothing: on macOS the LaunchAgent is written and not loaded, since loading it would
        /// start a runtime (<c>RunAtLoad</c>), and this routine starts no process that outlives it.
        /// </summary>
        /// <summary>A tool's words as one sentence: a full stop added where they end without one of their own.</summary>
        private static string Sentence(string said)
        {
            var trimmed = said.TrimEnd();
            return trimmed.Length == 0 || trimmed[^1] is '.' or '!' or '?' ? trimmed : trimmed + ".";
        }

        private void Register(IAutostartRegistrar registrar, bool newInstallation)
        {
            var once = newInstallation ? string.Empty : " It was turned on once, for an installation set up before the runtime started at logon by default; `jason runtime autostart disable` turns it off for good.";
            var told = string.IsNullOrEmpty(options.TerminalPath) ? env.SearchPath : options.TerminalPath;
            var registration = RuntimeAutostartCommands.Registration(env with { InstallPath = carried.Executable, SearchPath = told }, registrar.Platform);
            if (registrar.Platform is AutostartPlatform.MacOs)
            {
                registrar.Apply(registration with { Apply = [], Remove = [] });
                Done.Add($"Registered the runtime to start at login, naming {carried.Executable}, with the LaunchAgent written and not loaded. Nothing is started now: the runtime runs from the next logon, from Jason Desktop, or from `jason runtime start`.{once}");
                return;
            }

            registrar.Apply(registration);
            Done.Add($"Registered the runtime to start at logon, naming {carried.Executable}. Nothing is started now: the runtime runs from the next logon, from Jason Desktop, or from `jason runtime start`.{once}");
        }

        // --- Claude Code's plugin ---------------------------------------------------------------------------

        /// <summary>
        /// Claude Code's plugin jason, placed and registered as <c>jason skills install</c> registers it, where the harness skills
        /// went into Claude Code's root and the data directory holds an installation or the run is --roles; null where they did
        /// not go there. Its program is looked up on the PATH a terminal of this account has, never the application's own.
        /// </summary>
        public async Task<string?> CardsPluginAsync(bool hadInstallation, IReadOnlyList<InstallSkillsOutcome> skills, InstallCommandOutcome? command, CancellationToken cancellationToken)
        {
            // Claude Code's root counts only where this run's deployment into it succeeded: a refused plan, or one whose files
            // could not all be written, put no skills there for the plugin to go with.
            var claudeCode = Jason.Contracts.Hosts.AgentHosts.Word(AgentHostKind.ClaudeCode);
            if (!skills.Any(root => root.Hosts.Contains(claudeCode, StringComparer.Ordinal) && _deployed.Contains(root.Root)))
            {
                return null;
            }

            if (!hadInstallation && !options.Roles)
            {
                Left.Add("Claude Code's plugin jason was not registered: the data directory holds no installation yet, so a card would have nothing to show. A run once one is set up registers it.");
                return CardsPlugin.CardsPluginStates.NoInstallation;
            }

            var executable = command is { FindsThis: true, Finds: { } finds } ? finds : carried.Executable;
            var searchPath = options.TerminalPath is "" ? string.Empty : TerminalPath();
            var outcome = await CardsPlugin.CardsPluginDelivery.PlaceAsync(env, CardsPlugin.CardsPluginAct.Setup, Path.GetFullPath(executable), searchPath, dryRun: false, env.Error, cancellationToken).ConfigureAwait(false);
            (outcome.State is CardsPlugin.CardsPluginStates.Registered or CardsPlugin.CardsPluginStates.Already or CardsPlugin.CardsPluginStates.TakenOver ? Done : Left).Add(outcome.Line);
            return outcome.State;
        }

        // --- the skills --------------------------------------------------------------------------------------

        /// <summary>
        /// Both packs from the skills this jason carries, into the folder of each host found by its home marker, Claude Code
        /// and Codex; recorded. A skill folder of a name Jason ships that no record of Jason's names is the person's own, and
        /// is left as it is and named.
        /// </summary>
        public async Task<IReadOnlyList<InstallSkillsOutcome>> HarnessSkillsAsync(CancellationToken cancellationToken)
        {
            if (env.Harnesses is not { } locator)
            {
                Problems.Add("This environment does not detect agent hosts, so no skills were deployed.");
                return [];
            }

            var roots = locator.Detect().Where(root => root.Hosts.Contains(AgentHostKind.ClaudeCode) || root.Hosts.Contains(AgentHostKind.Codex)).ToList();
            if (roots.Count == 0)
            {
                Left.Add("No Claude Code (~/.claude) or Codex (~/.codex) was found, so no harness skills were deployed; a run after one is installed deploys them.");
                return [];
            }

            if (await StageAsync(cancellationToken).ConfigureAwait(false) is not { } staged)
            {
                return [];
            }

            var outcomes = new List<InstallSkillsOutcome>();
            foreach (var root in roots)
            {
                var hosts = root.Hosts.Select(Jason.Contracts.Hosts.AgentHosts.Word).ToList();
                try
                {
                    _ = SkillsRecord.Read(root.Directory);
                }
                catch (SkillsRecordUnreadable unreadable)
                {
                    Problems.Add($"{root.Directory}: {unreadable.Message} Nothing was deployed there.");
                    continue;
                }

                // The whole plan: what is the person's in this root is judged by the deployer's one rule, which every door
                // deploys through, and comes back named in its report.
                var plan = SkillsPlanner.Compose(staged, null, [root], SkillsPlanner.DocumentedCap, false, null);
                outcomes.Add(Deploy(plan, root.Directory, hosts));
            }

            return outcomes;
        }

        /// <summary>The role skills, from the skills this jason carries, into the data directory: <c>--roles</c> alone.</summary>
        public async Task<InstallSkillsOutcome?> RoleSkillsAsync(CancellationToken cancellationToken)
        {
            if (await StageAsync(cancellationToken).ConfigureAwait(false) is not { } staged)
            {
                return null;
            }

            var plan = SkillsPlanner.Compose(staged, env.Paths.RoleSkillsDirectory, [], SkillsPlanner.DocumentedCap, false, SkillPacks.Runtime);
            return Deploy(plan, env.Paths.RoleSkillsDirectory, []);
        }

        private StagedSource? _staged;

        /// <summary>The roots this run's deployment succeeded in, which alone count for Claude Code's plugin.</summary>
        private readonly HashSet<string> _deployed = new(StringComparer.Ordinal);

        private async Task<StagedSource?> StageAsync(CancellationToken cancellationToken)
        {
            if (_staged is not null)
            {
                return _staged;
            }

            try
            {
                // The folder beside this jason, read where it stands: no download, nothing written under the data directory.
                _staged = await SkillsSource.StageAsync(env with { Out = TextWriter.Null }, Bundle, null, null, cancellationToken).ConfigureAwait(false);
                return _staged;
            }
            catch (SkillsSourceUnavailable unavailable)
            {
                Problems.Add($"The skills beside {carried.Executable} could not be read, so none were deployed: {unavailable.Message}");
                return null;
            }
        }

        private InstallSkillsOutcome Deploy(SkillsPlan plan, string root, IReadOnlyList<string> hosts)
        {
            foreach (var refusal in plan.Refusals)
            {
                Problems.Add($"{root}: {refusal}");
            }

            if (plan.Refusals.Count > 0)
            {
                return new InstallSkillsOutcome(root, hosts, 0, 0, []);
            }

            var report = SkillsDeployer.Apply(plan, env.Paths, force: false, env.Clock ?? TimeProvider.System);
            foreach (var problem in report.Problems)
            {
                Problems.Add($"{root}: {problem}");
            }

            if (report.Succeeded)
            {
                _deployed.Add(root);
            }

            if (report.Edited.Count > 0)
            {
                Left.Add(string.Create(CultureInfo.InvariantCulture, $"Kept {report.Edited.Count} file(s) in {root} that you have edited: {string.Join(", ", report.Edited)}."));
            }

            // Each said in the deployer's own words, as every door says them: adopted as done, left alone as left.
            Done.AddRange(report.Adopted.Select(SkillsDeployer.AdoptedSentence));
            Left.AddRange(SkillsDeployer.LeftAloneSentences(report.LeftAlone));
            var leftAlone = report.LeftAlone.Select(skill => skill.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

            // "are current", never "were": the installer's own run may have deployed them moments before this one.
            Done.Add(report.Written == 0
                ? $"The skills in {root} are current."
                : string.Create(CultureInfo.InvariantCulture, $"Deployed the skills into {root}: {report.Written} file(s) written, {report.Unchanged} already in place."));
            return new InstallSkillsOutcome(root, hosts, report.Written, report.Unchanged, leftAlone);
        }

        // --- reading the machine -----------------------------------------------------------------------------

        /// <summary>
        /// The PATH a terminal of this account has, which decides whether the profile lines are written, as it decides for
        /// <c>install.sh</c>: the one the caller names with <c>--terminal-path</c>, null where it names the empty value — its
        /// login shell gave no answer, and a folder counts as not there — and, where it names none, this process's own,
        /// which is a terminal's when a script runs this.
        /// </summary>
        private string? TerminalPath() =>
            options.TerminalPath switch
            {
                null => env.SearchPath ?? Environment.GetEnvironmentVariable("PATH"),
                "" => null,
                var named => named,
            };

        /// <summary><c>JASON_DATA_DIR</c> where it is set, which the wrapper then names as the application's does; else null.</summary>
        private string? DataDirectoryNamed()
        {
            var named = env.Variables is { } variables
                ? variables.GetValueOrDefault(JasonPaths.DataDirectoryVariable)
                : Environment.GetEnvironmentVariable(JasonPaths.DataDirectoryVariable);
            if (string.IsNullOrWhiteSpace(named))
            {
                return null;
            }

            // Set is not named: a runtime starts every child it runs with the variable set, the move's routine among them,
            // so the default data directory is never written into the wrapper, which would hold a terminal's own choice to it.
            var theDefault = Path.Combine(places.Home, JasonPaths.DefaultFolder);
            return FolderPaths.Same(FolderPaths.Normal(env.Paths.Root), FolderPaths.Normal(theDefault))
                ? null
                : env.Paths.Root;
        }

        private static bool IsRegularFile(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists && file.LinkTarget is null;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool IsLink(string path)
        {
            try
            {
                return new FileInfo(path).LinkTarget is not null;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>
        /// Records a profile this run created. One that cannot be recorded is said, and stays at an uninstall like a file the
        /// person had: the safe direction.
        /// </summary>
        private void RecordCreated(string profile)
        {
            try
            {
                CreatedProfiles.Add(places, profile);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Left.Add($"{profile} was created here, and that could not be recorded at {CreatedProfiles.RecordFile(places)} ({refused.Message}), so an uninstall takes Jason's lines out of it and leaves the file.");
            }
        }

        /// <summary>A link whose final target is a regular file: a profile kept in a dotfiles folder.</summary>
        private static bool LinksToARegularFile(string path)
        {
            try
            {
                return File.ResolveLinkTarget(path, returnFinalTarget: true) is FileInfo { Exists: true } final && final.LinkTarget is null;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>A link whose final file is a jason an application carries.</summary>
        private static bool LinksToAnApplication(string path)
        {
            if (!IsLink(path))
            {
                return false;
            }

            try
            {
                return File.ResolveLinkTarget(path, returnFinalTarget: true) is FileInfo { Exists: true } final && CarriedExecutable.Of(final.FullName) is not null;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool IsWrapper(string path) => IsRegularFile(path) && ReadSmall(path) is { } text && CommandFiles.WrapperTarget(text) is not null;

        /// <summary>A small file's text, or null for a large one (an executable) or one that cannot be read.</summary>
        private static string? ReadSmall(string path)
        {
            try
            {
                return new FileInfo(path).Length > 64 * 1024 ? null : File.ReadAllText(path);
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
