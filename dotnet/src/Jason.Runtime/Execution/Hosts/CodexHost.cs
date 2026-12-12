using System.Runtime.InteropServices;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;
using Jason.Contracts.Harness;
using Jason.Contracts.Hosts;
using Jason.Runtime.Persistence;

namespace Jason.Runtime.Execution.Hosts;

/// <summary>
/// One headless Codex CLI run, started for one attempt with <c>codex exec</c>. Codex confines a run by a sandbox rather
/// than by a list of the commands it may run, so what the runtime composes is the sandbox: a permissions profile of its
/// own, named <c>jason</c> and given whole on the command line, that reads only what a role needs, writes nowhere, and
/// reaches <c>127.0.0.1</c>, where the runtime listens, and no other address, of this machine or another; on Windows,
/// any port of this machine, and no connection to any other machine; a name it asks for is looked up by Windows itself, so
/// what a role puts into a name can leave this machine and an answer can come back. A command the role runs is confined by
/// that sandbox, not by its name.
/// <para>
/// On macOS and Linux that one address is reached through the host's own network proxy and never past it. Let past it onto loopback, a
/// sandbox on Linux finds a loopback of its own, where no runtime listens, and one on macOS every address this machine
/// has. The host names its proxy in the environment of every command, where the CLI's HTTP client, like any other,
/// finds it. The host's list takes a host and no port, so every port of <c>127.0.0.1</c> is reached: a program that
/// listens there, a local proxy or an SSH tunnel among them, is reached too, and through it whatever it reaches.
/// </para>
/// <para>
/// Built from the host's documentation and source for version 0.166.0 (the <c>rust-v0.166.0</c> tag): the brief is read
/// from stdin when no prompt is given; <c>--ignore-user-config</c> leaves the person's <c>config.toml</c> unread while
/// the sign-in is still found where the person keeps it; a <c>-c</c> value is read as TOML and, where it does not parse,
/// taken as a string without a word, which is why every value here is written as exact TOML and held so by tests;
/// <c>--strict-config</c> refuses a key the host does not know, so a setting of another version fails the start
/// rather than being dropped. Restricting the sandbox's network to loopback rests on the host's network proxy, an
/// experimental feature in this version.
/// </para>
/// <para>
/// What no flag reaches: Codex reads the person's global <c>AGENTS.md</c> in its own home for every run, so a role reads
/// it whatever the runtime composes; and it offers every role the skills in <c>~/.agents/skills</c>, in
/// <c>$CODEX_HOME/skills</c> and in its system cache, even with <c>--ignore-user-config</c>, since that flag still builds
/// an empty user layer and each user layer names those roots. Both are the host's facts, said where a person reads the
/// host's row, and not composed away: the switch for skills is a feature still under development in 0.166.0.
/// </para>
/// <para>
/// On Windows the sandbox is the one Windows itself brings, Microsoft eXecution Containers, which nobody sets up: Codex's
/// own two take no profile that keeps a role from reading the whole disk. It takes no run that is to be held off this
/// machine's own network, so on Windows alone that is open past the proxy, and Codex tells a program there to reach this
/// machine without the proxy; and a Windows that has not got it starts no run (<see cref="LaunchProblem()"/>).
/// </para>
/// <para>
/// Proven with the CLI itself, 0.177.1, by <c>.github/scripts/Test-CodexHost.ps1</c>: on macOS and Linux a role completes
/// its work item, reaches <c>127.0.0.1</c>, and is refused every other address, a file outside the list and a write. The
/// proof composes every argument as this host does, with one setting after them (which model provider Codex asks) and,
/// on Linux, the real Codex's path where the stand-in's was named. On Windows 11 it does the same, and reaches this
/// machine's own network address besides.
/// </para>
/// </summary>
/// <param name="runDirectory">
/// The data directory's <c>run</c> folder, which holds the descriptor the CLI reads to find the runtime; null where the
/// runtime has no data directory of its own, and then no such folder is named.
/// </param>
/// <param name="executable">
/// What of the executable the role calls home with must be readable for it to start: the one file a single-file build
/// is, or the folder of a build of many files and, on Windows, of any; null where it is unknown.
/// </param>
/// <param name="extractionDirectory">
/// The folder that executable unpacks its native libraries into when it starts, which it reads again on every start;
/// null where it is unknown.
/// </param>
/// <param name="windows">Whether the paths this host is given are Windows paths.</param>
/// <param name="home">The person's home, for a deny written from it; the current user's unless a test says otherwise.</param>
/// <param name="extractionBase">
/// The base <paramref name="extractionDirectory"/> stands under, where that is the folder a single-file build unpacked
/// into; null where the build unpacks nothing or the folder is unknown.
/// </param>
/// <param name="ownExecutable">
/// Codex's own executable, from the file that starts it, where its sandbox must read it, or null where the file comes
/// to none; the function itself is null where no sandbox does.
/// </param>
/// <param name="sandboxProblem">Why this machine has no sandbox for a run, or null where it has one (<see cref="HostSandbox"/>).</param>
/// <param name="folderProblem">Why a folder a role reads whole on Windows may not be, or null where each may; asked of no other system.</param>
/// <param name="cameTo">
/// The file a program comes to, whatever it is called, which a refusal names; null where it is unknown.
/// </param>
public sealed class CodexHost(
    string? runDirectory,
    string? executable,
    string? extractionDirectory,
    bool windows,
    string? home = null,
    string? extractionBase = null,
    Func<string, string?>? ownExecutable = null,
    Func<string?>? sandboxProblem = null,
    Func<string?>? folderProblem = null,
    Func<string, string?>? cameTo = null) : IAgentHost
{
    /// <summary>The name of the permissions profile composed for every run.</summary>
    private const string Profile = "jason";

    /// <summary>
    /// The characters the sandbox reads in a filesystem path as a pattern. A pattern may only deny, so a file whose path
    /// holds one cannot be made readable as that one file.
    /// </summary>
    private static readonly char[] PatternCharacters = ['*', '?', '[', ']', '{', '}'];

    private readonly string home = home ?? System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);

    public AgentHostKind Kind => AgentHostKind.Codex;

    /// <summary>
    /// <see cref="LaunchProblem()"/>, and where this host's sandbox starts Codex's own executable again inside itself
    /// (Linux), whether <paramref name="program"/> comes to that executable: a shell script of a package manager, a
    /// link to one or a copy of Codex's executable under a name Jason does not take comes to a file the sandbox has no use for, and where that file's path reads as a pattern it cannot be
    /// named as one file. Either way no command of a role would start, so the launch is refused, naming the file.
    /// </summary>
    public string? LaunchProblem(string program)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(program);
        if (LaunchProblem() is { } problem)
        {
            return problem;
        }

        if (ownExecutable is null)
        {
            return null;
        }

        return ownExecutable(program) switch
        {
            null => $"codex cannot be started from '{program}': it comes to "
                + (cameTo?.Invoke(program) is { } came ? $"'{came}'" : "no file")
                + ", and Jason takes for Codex's own executable only a compiled executable (not a script) whose file is named codex, or "
                + "begins with codex-, a link to one, or the npm package's script where the package for this system is beside "
                + "it. Codex's sandbox starts its own executable again inside itself, so no command of a role would run. Name "
                + "Codex's own executable as the profile's program with `jason profile update <profile> --program <path>`: "
                + "the file named codex under bin/ in its package for this system (vendor/<triple>/bin/codex in npm's "
                + "@openai/codex-linux-x64 or -arm64), or, where it came under another name, a copy of it named codex.",
            var own when own.IndexOfAny(PatternCharacters) is var at and >= 0 =>
                $"codex cannot be given '{own}', its own executable, because it holds '{own[at]}', which codex reads in a "
                + "path as a pattern rather than a name. Install Codex at a path that holds none of * ? [ ] { }.",
            _ => null,
        };
    }

    /// <summary>
    /// A Windows with no sandbox for a run, where Codex would start and refuse every command. Then a path this installation
    /// runs from that holds a pattern character: the sandbox would read it as a pattern, and a pattern may only deny, so a
    /// run could not read it and could not call the runtime back. Held to the same check as the memory files, but a memory
    /// file left out costs the run one file, and these cost it the runtime. Last, on Windows, a folder read whole that
    /// holds what a role may not read.
    /// </summary>
    public string? LaunchProblem()
    {
        if (sandboxProblem?.Invoke() is { } unsandboxed)
        {
            return unsandboxed;
        }

        foreach (var (path, what) in new[]
                 {
                     (runDirectory, "the folder of the data directory that tells a run how to reach the runtime"),
                     (executable, "the Jason executable a run calls the runtime back with"),
                     (extractionDirectory, "the folder that executable unpacks its libraries into"),
                 })
        {
            if (path is not null && path.IndexOfAny(PatternCharacters) is var at and >= 0)
            {
                return $"codex cannot be given '{path}', {what}, because it holds '{path[at]}', which codex reads in a "
                    + "path as a pattern rather than a name. Run Jason from a path that holds none of * ? [ ] { }.";
            }
        }

        return windows ? folderProblem?.Invoke() : null;
    }

    /// <summary>
    /// Why a role may not read whole what it reads whole on Windows, or null where it may: the folder the executable is in,
    /// or one of the system's own that Codex reads for every run there (<paramref name="system"/>), is, holds or stands
    /// inside what no role may read: the home, a drive's top, the data directory, the harness root. Compared where each
    /// path leads. A folder named by a share is refused whatever it leads to, since Windows carries a share by a name no
    /// comparison of paths sees through (<c>\\localhost\C$\...</c> is this machine's own disk). No folder of the data
    /// directory is let through: nothing in a release puts an installation there, and its settings, its secrets and its
    /// database stand beside any folder in it.
    /// </summary>
    public static string? FolderProblem(string folder, IEnumerable<string> system, string dataDirectory, string harnessRoot, string home)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(dataDirectory);
        ArgumentNullException.ThrowIfNull(harnessRoot);
        ArgumentNullException.ThrowIfNull(home);
        if (IsShare(FolderPaths.Undevice(folder)))
        {
            return $"codex lets a role read the whole folder Jason's executable is in, and '{folder}' is named by a share, which Windows "
                + "carries to a disk by a name that cannot be compared with the home directory, the data directory or the harness root, "
                + "so what it would open cannot be told. Run Jason from a folder named by a drive letter.";
        }

        var at = FolderPaths.Real(folder);
        var root = FolderPaths.Real(harnessRoot);
        var held = HarnessRootRule.Where(folder, dataDirectory, home) switch
        {
            HarnessPlace.Home or HarnessPlace.HoldsHome => "the home directory",
            HarnessPlace.Top => "a whole drive",
            HarnessPlace.Data or HarnessPlace.InsideData or HarnessPlace.HoldsData => "the data directory",
            _ => FolderPaths.Same(at, root) || FolderPaths.Inside(root, at) || FolderPaths.Inside(at, root) ? "the harness root" : null,
        };
        if (held is not null)
        {
            return $"codex lets a role read the whole folder Jason's executable is in, '{folder}', and that would open {held} to it. "
                + "Run Jason from a folder of its own.";
        }

        var data = FolderPaths.Real(dataDirectory);
        foreach (var one in system)
        {
            var read = FolderPaths.Real(one);
            foreach (var (path, what) in new[] { (data, "the data directory"), (root, "the harness root") })
            {
                if (FolderPaths.Same(path, read) || FolderPaths.Inside(path, read))
                {
                    return $"codex lets a role read all of '{one}', and {what} is in it. Keep {what} somewhere else.";
                }
            }
        }

        return null;
    }

    /// <summary>Whether a path, with any device prefix already taken off, is one a share names: two separators of either kind, then the machine.</summary>
    private static bool IsShare(string path) =>
        path.Length >= 2 && (path[0] is '\\' or '/') && (path[1] is '\\' or '/');

    /// <summary>
    /// The folder problem of this process, which on Windows is a refusal where the folder it reads whole cannot be judged: with
    /// no data directory of its own, no folder of the executable or no harness root, what it would open is not known, and a
    /// run is not started on a guess.
    /// </summary>
    internal static string? FolderProblemHere(JasonPaths? paths, string? folder, string? harnessRoot) =>
        paths is null || folder is null || harnessRoot is null
            ? "codex lets a role read the whole folder Jason's executable is in, and where that folder, the data directory or the "
                + "harness root cannot be told, what it would open cannot be told either. Run Jason from a folder of its own, with its data directory and harness root set."
            : FolderProblem(folder, SystemFolders(), paths.Root, harnessRoot, System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile));

    /// <summary>The folders Codex lets every command read on Windows, as its <c>:minimal</c> names them there.</summary>
    private static IEnumerable<string> SystemFolders() =>
        new[]
        {
            System.Environment.SpecialFolder.Windows,
            System.Environment.SpecialFolder.ProgramFiles,
            System.Environment.SpecialFolder.ProgramFilesX86,
            System.Environment.SpecialFolder.CommonApplicationData,
        }
        .Select(System.Environment.GetFolderPath)
        .Where(path => path.Length > 0);

    /// <summary>
    /// The host as this process registers it: the descriptor's folder of the data directory this runtime keeps, and what
    /// calling home reads of this very build (<see cref="CallHomeReads"/>). <paramref name="harnessRoot"/> is asked at each
    /// claim, since the setting it answers by is read live.
    /// </summary>
    public static CodexHost ForThisProcess(JasonPaths? paths, Func<string?>? harnessRoot = null)
    {
        var windows = OperatingSystem.IsWindows();
        var extracted = ExtractedLibraries.OfThisProcess();
        var (executable, extraction) = CallHomeReads(
            SelfExecutable.InstalledImage,
            ProgramResolver.ExecutableDirectory,
            extracted,
            ExtractedLibraries.DefaultBase(
                System.Environment.GetEnvironmentVariable(ExtractedLibraries.BaseVariable),
                windows,
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
                Path.GetTempPath()),
            windows);
        return new CodexHost(
            paths?.RunDirectory,
            executable,
            extraction,
            windows,
            extractionBase: extracted is null ? null : Path.GetDirectoryName(Path.GetDirectoryName(extracted)),
            ownExecutable: OperatingSystem.IsLinux()
                ? program => CodexExecutable.Of(program, RuntimeInformation.OSArchitecture == Architecture.Arm64)
                : null,
            sandboxProblem: () => HostSandbox.Problem(AgentHostKind.Codex),
            folderProblem: () => FolderProblemHere(paths, ProgramResolver.ExecutableDirectory, harnessRoot?.Invoke()),
            cameTo: program => CodexExecutable.CameTo(program, RuntimeInformation.OSArchitecture == Architecture.Arm64));
    }

    /// <summary>
    /// Where the <c>jason</c> a role calls home with finds what it has already unpacked. Told nothing, a single-file build
    /// looks under the home, and before it looks it asks that the home be readable and writable; in this sandbox it is
    /// neither, and the build ends before its first line. Told the base, it asks nothing and reads the folder the
    /// sandbox lets it read. The variable names a folder and gives access to nothing.
    /// <para>
    /// And that it speaks IPv4: .NET reaches an IPv4 address over an IPv6 socket where it has one, as
    /// <c>::ffff:127.0.0.1</c>, which the macOS sandbox does not read as the <c>127.0.0.1</c> it lets the proxy be reached at.
    /// </para>
    /// </summary>
    public IReadOnlyDictionary<string, string> Environment { get; } = Constants(extractionBase);

    private static Dictionary<string, string> Constants(string? extractionBase)
    {
        var constants = new Dictionary<string, string> { ["DOTNET_SYSTEM_NET_DISABLEIPV6"] = "1" };
        if (extractionBase is not null)
        {
            constants[ExtractedLibraries.BaseVariable] = extractionBase;
        }

        return constants;
    }

    /// <summary>
    /// What a role that calls home must read of the build it calls, beside the descriptor. A single-file build is one
    /// file, which unpacks its native libraries into a folder of its own and reads them there again on every start: that
    /// file and that folder, and nothing else in either place. Any other build is a folder of many files, read whole, and
    /// where it would unpack is the base a build unpacks under by rule. On Windows a single file's folder is read whole
    /// too: PowerShell looks for <c>jason</c> by listing that folder, and finds nothing in one it may not list.
    /// </summary>
    /// <param name="image">The one file this build is installed as, or null where it is no single-file build.</param>
    /// <param name="executableDirectory">The folder of the file that carries this build.</param>
    /// <param name="extracted">The folder this running build unpacked into, as its host names it; null where none is named.</param>
    /// <param name="defaultExtraction">The base a build unpacks under where nothing names its own folder.</param>
    /// <param name="windows">Whether the role runs on Windows.</param>
    public static (string? Executable, string Extraction) CallHomeReads(
        string? image, string? executableDirectory, string? extracted, string defaultExtraction, bool windows) =>
        image is not null && extracted is not null
            ? (windows ? executableDirectory ?? image : image, extracted)
            : (executableDirectory, defaultExtraction);

    /// <summary>
    /// Everything that would change the shape composed below or undo the sandbox it rests on. <c>-c</c> is reserved whole:
    /// one more setting after the runtime's could replace any of them. A model is the person's to choose.
    /// <para>
    /// Read from the parser's own declarations at the tag this host is built from, <c>rust-v0.166.0</c>: every
    /// <c>long</c>, <c>short</c>, <c>alias</c> and <c>visible_alias</c> of the arguments <c>codex exec</c> parses, in
    /// <c>exec/src/cli.rs</c> and <c>utils/cli/src/shared_options.rs</c>, and the root's global ones in
    /// <c>cli/src/main.rs</c> and <c>utils/cli/src/config_override.rs</c>. Never from <c>--help</c>, which prints no
    /// alias: <c>--yolo</c>, a second name for <c>--dangerously-bypass-approvals-and-sandbox</c>, is in no help text.
    /// The parser infers no long flag from a prefix of one, so a whole name is the only name.
    /// </para>
    /// </summary>
    public IReadOnlySet<string> ReservedFlags { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "exec",
        "--json", "--experimental-json",
        "--skip-git-repo-check",
        "--ephemeral",
        "--ignore-user-config",
        "--ignore-rules",
        "--strict-config",
        "-c", "--config",
        "--enable", "--disable",
        "-s", "--sandbox",
        "-a", "--ask-for-approval",
        "--approve-for-me", "--not-so-yolo",
        "--dangerously-bypass-approvals-and-sandbox", "--yolo",
        "--dangerously-bypass-hook-trust",
        "-P", "--permission-profile",
        "-p", "--profile",
        "-C", "--cd",
        "--add-dir",
        "--worktree",
        "-o", "--output-last-message",
        "--output-schema",
        "-i", "--image",
        "--search",
        "--remote", "--remote-auth-token-env",
        "--thread-source",
        "--cyber-access-program",
    };

    /// <summary>
    /// The Windows sandbox every run names on Windows, and nothing elsewhere. Without <c>windows.sandbox</c> this host's
    /// Windows sandbox is disabled and a command runs unconfined; the elevated and the unelevated one both refuse a
    /// profile that does not read the whole disk. <c>mxc</c>, Windows's own, keeps it, with nothing for anybody to set up,
    /// and where it is missing Codex runs nothing in its place.
    /// </summary>
    private string[] WindowsSandbox => windows ? ["-c", "windows.sandbox=\"mxc\""] : [];

    /// <summary>
    /// Whether a command may reach this machine's own network past the host's proxy. On Windows it may: its sandbox runs no
    /// command that is to be kept from it. What gets past the proxy is this machine alone, any of its ports and addresses.
    /// </summary>
    private string LocalNetwork => windows ? "true" : "false";

    public HostLaunch Compose(ExecutionProfileRevision revision, IReadOnlyList<string> launch, MemoryFileLocations memoryFiles)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(memoryFiles);
        if (launch.Count == 0)
        {
            throw new ArgumentException("A launch names at least the program to start.", nameof(launch));
        }

        var (entries, unreadable) = FileSystem(revision, launch[^1], memoryFiles);
        // A search is live only where the revision grants it and does not deny it: the host's deny wins over the grant.
        var search = revision.Tools.Contains(AgentTool.WebSearch) && !revision.Deny.Contains("WebSearch") ? "live" : "disabled";

        return new HostLaunch(
            [
                .. launch,
                "exec",

                // A run that reports as it goes, outside a git repository, that leaves no session file of its own behind,
                // and that reads none of the person's own configuration or command rules; a setting the host does not
                // know fails the start.
                "--json",
                "--skip-git-repo-check",
                "--ephemeral",
                "--ignore-user-config",
                "--ignore-rules",
                "--strict-config",

                // Nobody is asked: a step the sandbox refuses is refused.
                "-c", "approval_policy=\"never\"",

                // The sandbox, as one named profile: what may be read, nothing written, and loopback only, through the
                // host's proxy; on Windows this machine's own network, past it.
                "-c", $"default_permissions={TomlText.BasicString(Profile)}",
                "-c", $"permissions.{Profile}.filesystem={{{string.Join(", ", entries.Select(entry => $"{TomlText.BasicString(entry.Path)}={TomlText.BasicString(entry.Access)}"))}}}",
                "-c", $"permissions.{Profile}.network={{enabled=true, allow_local_binding={LocalNetwork}, domains={{\"127.0.0.1\"=\"allow\"}}}}",
                "-c", "features.network_proxy=true",

                // On Windows, Windows's own sandbox, always. The person's own choice of one is in the configuration this
                // run does not read, and with none named the host runs a command with no sandbox at all.
                .. WindowsSandbox,
                "-c", $"web_search={TomlText.BasicString(search)}",

                // No instruction file of a folder above the work directory, and no hook, plugin, app, memory or MCP
                // server the person installed into the host. Their skills still reach the role, and their global
                // AGENTS.md: no flag of this version takes either away (the class comment says why).
                "-c", "project_root_markers=[]",
                "-c", "features.hooks=false",
                "-c", "features.plugins=false",
                "-c", "features.apps=false",
                "-c", "features.memories=false",
                "-c", "mcp_servers={}",

                // Last, and nothing after them: a profile adds to the shape above and never rewrites it.
                .. revision.Args,
            ],
            null,
            unreadable,
            [],
            []);
    }

    /// <summary>Nothing: every rule of a run is on its command line, so the work directory is left as the runtime made it.</summary>
    public void WriteWorkDirectory(string workDir, IReadOnlyList<string> allow, IReadOnlyList<string> deny)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workDir);
        ArgumentNullException.ThrowIfNull(allow);
        ArgumentNullException.ThrowIfNull(deny);
    }

    /// <summary>
    /// Nothing: this host checks no sign-in before it starts, and an end without one is an exit like any other.
    /// </summary>
    public string? Unavailable(int exitCode, string? stderrTail) => null;

    /// <summary>
    /// The text of an agent message that is complete, and the error of a turn that failed, which is the last thing such a
    /// run says: the events of <c>exec/src/exec_events.rs</c> at the tag this host is built from. The top-level <c>error</c>
    /// event is not read: Codex sends every retry of a stream as one ("Reconnecting... 2/5"), and nothing in the line tells
    /// it from an end, which <c>turn.failed</c> carries as well. A command the sandbox
    /// refused is not among them, because no event says so: the host reports it as <c>failed</c>, as it does any command
    /// that ended with an error, and its <c>declined</c> covers refusals of other kinds
    /// (<c>core/src/tools/events.rs</c>).
    /// </summary>
    public string? FinalMessage(string stdoutLine)
    {
        ArgumentNullException.ThrowIfNull(stdoutLine);
        if (stdoutLine.Contains("\"agent_message\"", StringComparison.Ordinal))
        {
            return JsonWords.Read(stdoutLine, static line =>
                JsonWords.Is(line, "type", "item.completed") && JsonWords.Object(line, "item") is { } item && JsonWords.Is(item, "type", "agent_message")
                    ? JsonWords.Text(item, "text")
                    : null);
        }

        return stdoutLine.Contains("\"turn.failed\"", StringComparison.Ordinal)
            ? JsonWords.Read(stdoutLine, static line =>
                JsonWords.Is(line, "type", "turn.failed") && JsonWords.Object(line, "error") is { } error ? JsonWords.Text(error, "message") : null)
            : null;
    }

    /// <summary>The words of this host's stream are its events, and its final message is read out of them.</summary>
    public bool ReadsFinalMessage => true;

    /// <summary>
    /// The deny words this sandbox holds without an entry of its own: no write root is granted, a search is switched off,
    /// and the host has no tool that fetches a page while the network reaches no other machine.
    /// </summary>
    private static readonly HashSet<string> HeldDenies = new(StringComparer.Ordinal)
    {
        "Write", "Edit", "MultiEdit", "NotebookEdit", "WebSearch", "WebFetch",
    };

    /// <summary>The host mints the id of every run it starts and has no flag that names one, so a launch names none.</summary>
    public bool TakesSessionId => false;

    /// <summary>
    /// Flags only, each value joined to its flag by <c>=</c>. The host reads a bare word as the prompt, which would
    /// replace the brief on stdin, or as a subcommand; and it reads one dash and a letter run together with more as that
    /// letter's flag and its value, which the reserved flags would not catch.
    /// </summary>
    public string? ArgsProblem(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        foreach (var arg in args)
        {
            var flag = arg.Split('=', 2)[0];
            var isLong = flag.Length > 2 && flag.StartsWith("--", StringComparison.Ordinal) && flag[2] != '-';
            var isShort = flag.Length == 2 && flag[0] == '-' && flag[1] != '-';
            if (!isLong && !isShort)
            {
                return $"'{arg}' is not a flag; codex reads a bare word as the prompt or a subcommand, so each argument is a flag with its value joined by '=' (--model=<name>).";
            }
        }

        return null;
    }

    /// <summary>
    /// Which denies this sandbox cannot hold. It holds the words of <see cref="HeldDenies"/> and a read of a path it can
    /// name, from the root, a drive on Windows, or the home. It reads no rule by any other word, since it confines a run by
    /// its sandbox rather than by a list of tools, so a deny of a command by its name, of a tool it does not have, of an
    /// MCP tool or of a fetch of one domain could only be dropped at a launch, and is refused where it is written.
    /// </summary>
    public string? DenyProblem(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        if (HeldDenies.Contains(word) || DeniedPath(word) is not null)
        {
            return null;
        }

        if (word == "Read" || word.StartsWith("Read(", StringComparison.Ordinal))
        {
            return windows
                ? "a read is denied on codex by a path from a drive (Read(//d/...)) or the home (Read(~/...))."
                : "a read is denied on codex by a path from the root (Read(//...)) or the home (Read(~/...)).";
        }

        return "codex reads no rule by that word; it confines a run by its sandbox, not by a list of tools.";
    }

    /// <summary>
    /// A search is the one tool of the vocabulary this host has, and a profile takes it away by the deny word written for
    /// it. The host has no tool that fetches a page, so a grant of one is a tool it does not have.
    /// </summary>
    public string? ToolRule(AgentTool tool) => tool switch
    {
        AgentTool.WebSearch => "WebSearch",
        AgentTool.WebFetch => null,
        _ => throw new ArgumentOutOfRangeException(nameof(tool), tool, "A tool outside the vocabulary has no rule."),
    };

    /// <summary>
    /// The sandbox's filesystem entries, in order and each path once: what the host itself needs to start, the work
    /// directory, what calling home reads, the host's own executable where its sandbox starts it again (the file
    /// <paramref name="program"/> comes to), each memory file the launch names, and last each path the profile denies
    /// reading. A deny wins over a read: a denied path the run would otherwise read is denied in the read's place, never
    /// dropped beside it. On Windows every path is written in the form a deny's is, an upper-case drive and forward
    /// slashes, whichever way the platform spelled it, so a read and a deny of one file are one key.
    /// </summary>
    private (List<(string Path, string Access)> Entries, List<string> Unreadable) FileSystem(
        ExecutionProfileRevision revision, string program, MemoryFileLocations memoryFiles)
    {
        var entries = new List<(string Path, string Access)>();
        void Add(string? path, string access)
        {
            if (path is null)
            {
                return;
            }

            path = Form(path);
            var at = entries.FindIndex(entry => string.Equals(entry.Path, path, StringComparison.Ordinal));
            if (at < 0)
            {
                entries.Add((path, access));
            }
            else if (access == "deny")
            {
                entries[at] = (path, access);
            }
        }

        Add(":minimal", "read");
        Add(":workspace_roots", "read");
        Add(executable, "read");
        Add(extractionDirectory, "read");
        Add(runDirectory, "read");
        if (ownExecutable?.Invoke(program) is { } own && own.IndexOfAny(PatternCharacters) < 0)
        {
            Add(own, "read");
        }

        var unreadable = new List<string>();
        foreach (var (level, path) in memoryFiles.NamedLevels())
        {
            if (path.IndexOfAny(PatternCharacters) >= 0)
            {
                unreadable.Add(level);
            }
            else
            {
                Add(path, "read");
            }
        }

        foreach (var word in revision.Deny)
        {
            Add(DeniedPath(word), "deny");
        }

        return (entries, unreadable);
    }

    /// <summary>
    /// A path in the one form a Windows deny is written in: forward slashes, and a drive letter in upper case. A path of
    /// the host's own special roots (<c>:minimal</c>) and every path off Windows is as it was given.
    /// </summary>
    private string Form(string path)
    {
        if (!windows || path.StartsWith(':'))
        {
            return path;
        }

        var slashes = path.Replace('\\', '/');
        return slashes.Length >= 2 && char.IsAsciiLetter(slashes[0]) && slashes[1] == ':'
            ? char.ToUpperInvariant(slashes[0]) + slashes[1..]
            : slashes;
    }

    /// <summary>
    /// The path a deny word names, or null where it names none: <c>Read(//…)</c> from the root, <c>//d/…</c> on Windows
    /// from that drive, and <c>Read(~/…)</c> from the person's home. Every other word holds without an entry or is not
    /// a deny of reading.
    /// </summary>
    private string? DeniedPath(string word)
    {
        if (!word.StartsWith("Read(", StringComparison.Ordinal) || !word.EndsWith(')'))
        {
            return null;
        }

        var path = word["Read(".Length..^1];
        if (path.StartsWith("~/", StringComparison.Ordinal))
        {
            // On Windows every deny word is a drive and forward slashes, so the home's own backslashes are not carried
            // into a path whose rest is written with forward slashes.
            var from = windows ? home.Replace('\\', '/') : home;
            return $"{from.TrimEnd('/', '\\')}/{path[2..]}";
        }

        if (!path.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        if (!windows)
        {
            return path[1..];
        }

        return path.Length > 3 && char.IsAsciiLetter(path[2]) && path[3] == '/'
            ? $"{char.ToUpperInvariant(path[2])}:{path[3..]}"
            : null;
    }
}
