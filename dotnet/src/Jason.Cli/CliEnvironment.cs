using System.Text;
using Jason.Cli.Autostart;
using Jason.Cli.Doctor;
using Jason.Cli.Installation;
using Jason.Cli.Process;
using Jason.Cli.Skills;
using Jason.Cli.Uninstall;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;

namespace Jason.Cli;

/// <summary>Everything the CLI touches outside itself, so tests can substitute all of it.</summary>
/// <param name="InstallPath">
/// The file this Jason is installed as. Null asks the operating system, which is the answer everywhere but a
/// test: <c>jason update apply</c> replaces the file it is running as, and a test that let it work that out for
/// itself would replace the test host.
/// </param>
/// <param name="Autostart">
/// How this machine registers something to start at logon — and the one seam here whose default is the refusal
/// rather than the real thing. The three above are safe to leave null in a test because a real handler, process
/// table or install path acts on a temporary directory or an unreachable host; a real registrar acts on the
/// machine whatever the data directory says, and two guards in this repository type documented command lines
/// for real. So <see cref="Default()"/> names this machine's registrar and nothing else does: null is
/// <c>autostart_unsupported</c>, which is the wrong answer to get by accident and a harmless one to get.
/// </param>
/// <param name="Harnesses">
/// Where the person's own agent harnesses keep skills — and the second seam whose default is the refusal. The
/// same reasoning as <paramref name="Autostart"/>, with a different directory at the end of it: a verb that
/// detected for itself would write into the home directory of whoever ran the suite, and into three CI
/// runners'. Null refuses, which is the wrong answer to get by accident and a harmless one to get.
/// </param>
/// <param name="Removes">
/// How this machine has things taken off it — and the fourth seam here whose default is the refusal. The same
/// reasoning as <paramref name="Autostart"/> and <paramref name="Harnesses"/>, with the sharpest consequence:
/// the file <c>jason uninstall</c> removes is decided by <paramref name="InstallPath"/>, whose null means "ask
/// the operating system", which under a test is the test host executable — and the PATH it edits belongs to
/// whoever ran the suite. Null refuses before anything at all is removed.
/// </param>
/// <param name="SearchPath">
/// The directories a bare command name is looked up in — <c>PATH</c>. Null asks the operating system, which is
/// the answer everywhere but a test, for the same reason <paramref name="InstallPath"/> gives: whether
/// <c>jason</c> can be typed by name is a fact about the machine, and a test that read the real one would
/// report the developer's machine rather than the installation under test.
/// </param>
/// <param name="Programs">
/// How a program that is not a Jason runtime is run — and the third. One of the verbs those guards will type
/// fetches a skills source with <c>git</c>; a seam that defaulted to the real runner would make a
/// documentation guard the first test in this repository to open a socket to the internet.
/// </param>
/// <param name="Identity">
/// The names this installation goes by — the home directory, the account, the machine, its domain and the account's
/// security identifier — which a diagnostic bundle rewrites before anything is written. Null reads them from this
/// machine, the answer everywhere but a test, and unlike the seams above a harmless one to leave null: reading a name
/// acts on nothing. But a test that checks what a bundle says about a name would be checking the developer's own, so
/// it hands in names of its own, and no fixture ever holds the real ones.
/// </param>
/// <param name="Variables">
/// This process's environment variables, of which a diagnostic bundle describes the <c>JASON_*</c> ones and an uninstall
/// reads whether the host was told to unpack somewhere other than its default. Null reads the process's own, the answer
/// everywhere but a test — and the same kind of seam as <paramref name="Identity"/>: reading a variable acts on nothing,
/// but a test that read the real environment would describe whatever the person running the suite happens to have set,
/// so it hands in variables of its own.
/// </param>
/// <param name="BuildVersion">
/// The version this build goes by, which decides the ref its skills are pinned to and which <c>jason status</c> compares
/// with the version the running runtime reports. Null is this build's own stamp, the answer everywhere but a test, and
/// <see cref="Default()"/> never names one: a release compares its skills and its runtime with itself. A test names one
/// because the suite runs at whatever stamp CI gave it, a development one or a release, and a fact about what a release
/// does with an older deployment, or about a runtime that is not this build, has to hold at both.
/// </param>
/// <param name="Opener">
/// How a link reaches the person's browser — the fifth seam whose default is the refusal, for the reason
/// <paramref name="Autostart"/> gives: a verb that opened a browser for itself would open one on whoever runs the
/// suite. Null opens nothing and says the link is the person's to open; <see cref="Default()"/> names this platform's.
/// </param>
/// <param name="Managers">
/// What the package managers recorded about what they installed, which decides whether this installation is Jason's own
/// or a manager's. Null is "no manager recorded anything", which leaves every installation Jason's own — and the
/// default for the reason <paramref name="Removes"/> gives: winget's record is in this account's registry, and a test
/// that read it would read the registry of whoever ran the suite. <see cref="Default()"/> names this machine's.
/// </param>
/// <param name="WorkingDirectory">
/// The folder the command was typed in, from which a verb that takes a project and was given none finds it by the nearest
/// marker of the harness (<see cref="Folders.WorkingFolder"/>). Null finds nothing, which is the answer everywhere but
/// <see cref="Default()"/>, and the default for the reason <paramref name="Harnesses"/> gives: a test that walked up from
/// its own folder would read whatever folders the person running the suite has above it.
/// </param>
/// <param name="Clipboard">
/// How text reaches the person's clipboard — the sixth seam whose default is the refusal, for the reason
/// <paramref name="Opener"/> gives: a verb that wrote the clipboard for itself would replace what whoever runs the suite
/// had copied. Null puts nothing there and says so; <see cref="Default()"/> names Windows' own, and nothing elsewhere.
/// </param>
/// <param name="AccountName">
/// The name of the account the CLI runs as, which a write that names no actor is made as — <c>human:&lt;name&gt;</c>, the
/// name the runtime's browser door issues its tokens to, so a person carries one name whichever of the two they wrote
/// from. Null names nobody, as a write did before there was a default, and the answer everywhere but <see cref="Default()"/>,
/// for the reason <paramref name="Identity"/> gives: a test that read the real name would write the developer's own into
/// the requests it checks.
/// </param>
/// <param name="Terminals">
/// How a new terminal window is started — the seventh seam whose default is the refusal, for the reason
/// <paramref name="Opener"/> gives: a verb that started a terminal for itself would open a window, and the person's own
/// agent host in it, on whoever runs the suite. Null starts nothing and says how to do it by hand;
/// <see cref="Default()"/> names this platform's.
/// </param>
/// <param name="Desktop">
/// Where Jason Desktop registered its own link scheme for this account, which <c>jason ui open</c> and a click on a toast
/// read before they hand it an address — the eighth seam whose default is the refusal, for the reason
/// <paramref name="Managers"/> gives: the registration is in this account's registry, menu entries or Applications
/// folders, and a test that read it would read those of whoever ran the suite. Null is "no desktop", which opens nothing;
/// <see cref="Default()"/> names this account's on Windows, Linux and macOS.
/// </param>
/// <param name="Setup">
/// The places <c>jason install</c> sets this machine up in — the home, the Path, the folders a terminal finds programs in —
/// and the ninth seam whose default is the refusal, for the reason <paramref name="Removes"/> gives: a verb that found them
/// for itself would write into the profiles and the Path of whoever runs the suite. Null sets nothing up;
/// <see cref="Default()"/> names this machine's on macOS and Windows, and nothing elsewhere.
/// </param>
/// <param name="Moves">
/// What the move of a command-line install into Jason Desktop asks of the operating system — a signature, an unzip, a setup
/// run to its end — and the tenth seam whose default is the refusal, for the reason <paramref name="Setup"/> gives: a move
/// that asked for itself would install an application on whoever runs the suite. Null installs nothing, and the move waits
/// and says so; <see cref="Default()"/> names this machine's.
/// </param>
/// <param name="ToastSetting">
/// Windows' notification settings for the runtime's toast as they stand now, which <c>jason status</c> reads beside what
/// the runtime last saw — the eleventh seam whose default is the refusal, for the reason <paramref name="Desktop"/> gives.
/// Null reads nothing, and the check says what the runtime reported; <see cref="Default()"/> names this account's on
/// Windows, and nothing elsewhere.
/// </param>
/// <param name="ClaudeCode">
/// Claude Code's own program, through which a deployment registers Claude Code's plugin jason: the twelfth seam whose default
/// is the refusal, and the one with the widest reach. The program writes the account's real Claude Code configuration
/// whatever home a test names, and every session of that account loads what it registered at its next start, so a
/// deployment that found it for itself would register Jason's plugin for whoever runs the suite. Null registers nothing and
/// says so; <see cref="Default()"/> names this machine's, and nothing else in the product does.
/// </param>
/// <param name="HostProblem">
/// Why an agent host starts no role on this machine, or null where it does: what the claim refuses the work by, which
/// <c>jason status</c> says before there is any. Null asks nothing, so a test's answer is not the machine's it runs on;
/// <see cref="Default()"/> names <see cref="Jason.Contracts.Hosts.HostSandbox"/>.
/// </param>
/// <param name="HiddenLine">
/// One line typed at the terminal and never shown as it is typed, or null where standard input is no terminal: how
/// <c>jason plugin set-config</c> asks a person for a value, a secret often, that a screen, a recording of it or a person
/// behind them would otherwise read. Null reads <paramref name="In"/> as every other verb does, which is what a test and a
/// pipe hand in; <see cref="Default()"/> names the console's own where standard input is not redirected.
/// </param>
public sealed record CliEnvironment(TextWriter Out, TextWriter Error, JasonPaths Paths, HttpMessageHandler? HttpHandler = null, TextReader? In = null, IRuntimeProcessControl? Processes = null, string? InstallPath = null, IAutostartRegistrar? Autostart = null, IHarnessLocator? Harnesses = null, IProgramRunner? Programs = null, string? SearchPath = null, IInstallationRemover? Removes = null, IdentityFacts? Identity = null, IReadOnlyDictionary<string, string>? Variables = null, string? BuildVersion = null, IManagerRecords? Managers = null, IUrlOpener? Opener = null, string? WorkingDirectory = null, string? AccountName = null, IClipboard? Clipboard = null, Session.ITerminalStarter? Terminals = null, TimeProvider? Clock = null, Link.IDesktopRegistration? Desktop = null, SetupPlaces? Setup = null, Update.IMoveSystem? Moves = null, Status.IToastSetting? ToastSetting = null, CardsPlugin.IClaudeCodeProgram? ClaudeCode = null, Func<Jason.Contracts.Api.AgentHostKind, string?>? HostProblem = null, Func<string?>? HiddenLine = null)
{
    public static CliEnvironment Default() => Default(Console.Out, Console.Error, Console.OutputEncoding);

    /// <summary>
    /// The environment <see cref="Default()"/> names, over the console's writers and the encoding they write through.
    /// </summary>
    internal static CliEnvironment Default(TextWriter output, TextWriter error, Encoding encoding) =>
        new(
            ConsoleText.Guarded(output, encoding),
            ConsoleText.Guarded(error, encoding),
            JasonPaths.FromEnvironment(),
            null,
            StandardInputText.For(Console.IsInputRedirected, Console.OpenStandardInput, () => Console.In),
            RuntimeProcessControl.Instance,
            null,
            AutostartRegistrars.ForThisMachine(),
            HarnessLocators.ForThisMachine(),
            ProgramRunners.ForThisMachine(),
            null,
            InstallationRemovers.ForThisMachine(),
            Managers: ManagerRecords.ForThisMachine(),
            Opener: new PlatformUrlOpener(),
            WorkingDirectory: WorkingDirectoryOf(() => Environment.CurrentDirectory),
            AccountName: AccountNameOf(() => Environment.UserName),
            Clipboard: OperatingSystem.IsWindows() ? new WindowsClipboard() : null,
            Terminals: new Session.PlatformTerminalStarter(),
            Desktop: Link.DesktopRegistrations.ForThisMachine(),
            Setup: SetupPlaces.ForThisMachine(),
            Moves: Update.MoveSystem.Instance,
            ToastSetting: OperatingSystem.IsWindows() ? new Status.WindowsToastSetting() : null,
            ClaudeCode: CardsPlugin.ClaudeCodePrograms.ForThisMachine(),
            HostProblem: Jason.Contracts.Hosts.HostSandbox.Problem,
            HiddenLine: Console.IsInputRedirected ? null : ConsoleHiddenLine.Read);

    /// <summary>
    /// The attempt this CLI was launched inside, as the launcher named it in <c>JASON_ATTEMPT_ID</c> — read from
    /// <see cref="Variables"/> when they are handed in, from the process otherwise — or null outside a run. Every request
    /// names it to the runtime, whatever actor the request claims.
    /// </summary>
    public string? AttemptFromEnvironment() =>
        Variables is { } variables
            ? variables.GetValueOrDefault(ExecutionEnvironment.AttemptIdVariable)
            : Environment.GetEnvironmentVariable(ExecutionEnvironment.AttemptIdVariable);

    /// <summary>
    /// The work item this CLI was launched for inside a run, as the launcher named it in <c>JASON_WORK_ITEM_ID</c>, read as
    /// <see cref="AttemptFromEnvironment"/> reads its variable, or null: with the attempt, it names the attempt's own work
    /// directory, the one place under the data directory's own entries a file option reads inside a run.
    /// </summary>
    public string? WorkItemFromEnvironment() =>
        Variables is { } variables
            ? variables.GetValueOrDefault(ExecutionEnvironment.WorkItemIdVariable)
            : Environment.GetEnvironmentVariable(ExecutionEnvironment.WorkItemIdVariable);

    /// <summary>
    /// Whether this call is confined (<see cref="Confinement"/>): <c>JASON_CONFINED</c> holds a value that is not empty,
    /// read from <see cref="Variables"/> when they are handed in, from the process otherwise.
    /// </summary>
    public bool Confined() =>
        Confinement.Confines(
            Variables is { } variables
                ? variables.GetValueOrDefault(Confinement.Variable)
                : Environment.GetEnvironmentVariable(Confinement.Variable));

    /// <summary>
    /// Whether this call is a chat turn's (<see cref="Confinement.ChatTurnVariable"/>): <c>JASON_CHAT_TURN</c> holds a value
    /// that is not empty, read as <see cref="Confined"/> reads its variable.
    /// </summary>
    public bool ChatTurn() =>
        Confinement.Confines(
            Variables is { } variables
                ? variables.GetValueOrDefault(Confinement.ChatTurnVariable)
                : Environment.GetEnvironmentVariable(Confinement.ChatTurnVariable));

    /// <summary>
    /// The variable that holds this call's file half, a file option to standard input and the provider check to a bare
    /// name: <c>JASON_CONFINED</c> where it is set, else <c>JASON_CHAT_TURN</c> where it is, else null.
    /// </summary>
    public string? FileHalfVariable() => Confined() ? Confinement.Variable : ChatTurn() ? Confinement.ChatTurnVariable : null;

    /// <summary>
    /// The folder the command was typed in, or null where the platform cannot name it — on Linux and macOS, a folder
    /// deleted under the shell standing in it — which finds nothing, as everywhere a verb is given no folder: a verb that
    /// does not need one, <c>jason status</c> above all, is never ended by it before it starts.
    /// </summary>
    internal static string? WorkingDirectoryOf(Func<string> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            return read();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The account's name, or null where the platform cannot give one, which writes as it did before there was a default:
    /// a person who gave no name. A name is never what a write is refused over.
    /// </summary>
    internal static string? AccountNameOf(Func<string> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            var name = read();
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch (Exception unread) when (unread is InvalidOperationException or PlatformNotSupportedException)
        {
            return null;
        }
    }
}
