using System.Runtime.CompilerServices;
using Jason.Cli;
using Jason.Cli.Cards;
using Jason.Cli.Link;
using Jason.Contracts;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;
using Jason.Contracts.Notifications;
using Jason.Contracts.Update;
using Jason.PluginHost;
using Jason.Runtime.Execution.Hosts;
using Jason.Runtime.Hosting;
using Jason.Runtime.Notifications.Desktop;

namespace Jason.App;

public enum Mode
{
    Version,
    RuntimeService,
    PluginHost,
    ToastHost,
    HostHook,
    McpServer,
    Link,
    Cli,
}

/// <summary>
/// One executable, several modes, chosen from the leading arguments. Each mode is entered through its own
/// non-inlined method so the CLI path never JIT-compiles — and therefore never loads — the server side.
/// </summary>
public static class ModeRouter
{
    /// <summary>What a link the shell hands this executable starts with: no verb does, so a click is never read as one.</summary>
    private const string LinkPrefix = AttentionLinks.Scheme + ":";

    public static Mode Select(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args switch
        {
            ["--version"] => Mode.Version,
            ["runtime", "run", ..] => Mode.RuntimeService,
            ["plugin-host", ..] => Mode.PluginHost,
            ["toast-host", ..] => Mode.ToastHost,
            ["host-hook", ..] => Mode.HostHook,
            ["mcp-server", ..] => Mode.McpServer,
            [var first, ..] when first.StartsWith(LinkPrefix, StringComparison.OrdinalIgnoreCase) => Mode.Link,
            _ => Mode.Cli,
        };
    }

    public static Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default) => Select(args) switch
    {
        Mode.Version => RunVersion(),
        Mode.RuntimeService => RunRuntimeService(args, cancellationToken),
        Mode.PluginHost => RunPluginHost(args, cancellationToken),
        Mode.ToastHost => RunToastHost(args, cancellationToken),
        Mode.HostHook => RunHostHook(args, cancellationToken),
        Mode.McpServer => RunMcpServer(args, cancellationToken),
        Mode.Link => RunLink(args, cancellationToken),
        _ => RunCli(args, cancellationToken),
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunVersion() => Task.FromResult(WriteVersion(Console.Out, Console.Error, JasonVersion.TestBuild));

    /// <summary>
    /// <c>jason --version</c>: the version alone on standard output, which installers and updaters read as it is, and in a
    /// test build <see cref="JasonVersion.TestBuildSentence"/> on standard error; a released build writes nothing there.
    /// </summary>
    internal static int WriteVersion(TextWriter output, TextWriter error, bool testBuild)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        output.WriteLine(JasonVersion.Current);
        if (testBuild)
        {
            error.WriteLine(JasonVersion.TestBuildSentence);
        }

        return 0;
    }

    /// <summary>
    /// Which data directory a run owns: the one named on the command line, or the one the environment names, or
    /// the default. The flag wins, because the one thing that names it has no environment to say it in — a
    /// Windows logon task carries none — and a registration that carries its data directory must not be
    /// overruled by whatever the session it happens to start in has set.
    /// </summary>
    public static JasonPaths PathsFor(RuntimeRunArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.DataDirectory is { } named ? new JasonPaths(named) : JasonPaths.FromEnvironment();
    }

    /// <summary>
    /// The update's mark on this run, taken out of this process's environment: the runtime decides from it whether it may
    /// start around an update left part-way, and nothing it starts — a plugin host, an agent, a toast — may carry it on to
    /// a runtime of its own. Taken before anything reads the environment, the configuration's <c>JASON_</c> variables
    /// included.
    /// </summary>
    public static string? TakeUpdateLaunch()
    {
        var mark = Environment.GetEnvironmentVariable(UpdateLaunch.Variable);
        Environment.SetEnvironmentVariable(UpdateLaunch.Variable, null);
        return mark;
    }

    /// <summary>
    /// Whether this process runs inside a run: the environment names an attempt in <c>JASON_ATTEMPT_ID</c>, as the launcher
    /// names it for the role work a runtime launches, and as no start of a runtime or of its children ever does.
    /// </summary>
    internal static bool InsideARun() => Environment.GetEnvironmentVariable(ExecutionEnvironment.AttemptIdVariable) is { Length: > 0 };

    /// <summary>
    /// What a mode only a runtime starts — the plugin host, the toast host — says inside a run, in one line on standard
    /// error, before it reads its arguments or its standard input: a runtime starts it from an environment that names no
    /// attempt, so one started inside a run was started by something else.
    /// </summary>
    internal static string ChildRefusal(string mode) =>
        $"jason {mode}: refused: inside a run ({ExecutionEnvironment.AttemptIdVariable} names an attempt) this mode is never started; only a runtime starts it, and nothing of it was read.";

    /// <summary>The exit code of a refused child mode: rejected, the plugin host's and the toast host's code alike.</summary>
    internal const int ChildRefused = 3;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunRuntimeService(string[] args, CancellationToken cancellationToken)
    {
        // Inside a run no runtime is started, as `runtime start` is refused there: before anything is parsed, prepared,
        // detached or created.
        if (InsideARun())
        {
            Console.Error.WriteLine(RunVerbs.Sentence);
            return Task.FromResult(ExitCodes.ApiError);
        }

        var updateLaunch = TakeUpdateLaunch();

        RuntimeRunArguments arguments;
        try
        {
            arguments = RuntimeRunArguments.Parse(args);
        }
        catch (RuntimeRunUsageException error)
        {
            Console.Error.WriteLine($"{RuntimeRunArguments.UsageLine} - {error.Message}");
            return Task.FromResult(2);
        }

        if (arguments.Help)
        {
            Console.Out.WriteLine(RuntimeRunArguments.Usage);
            return Task.FromResult(0);
        }

        TextWriter? refusals = null;
        ConsoleAtStart? console = null;
        if (arguments.Detached)
        {
            // The one thing a detached runtime may still say to whoever started it: why it will not start. Kept
            // before the standard streams are let go of, and closed by the host as soon as the runtime has
            // started or refused -- so `jason runtime start` hears a data directory that cannot be prepared
            // rather than an exit code and an empty log directory.
            refusals = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true };

            // Before anything opens a log file or a socket: from here on the process owns no console. What it found
            // is handed to the host, which writes it into the log once there is one.
            console = ProcessDetacher.Detach();
        }

        return RuntimeHost.RunAsync(
            PathsFor(arguments),
            new RuntimeHostOptions(
                ShippedSettingsDirectory: AppContext.BaseDirectory,
                ConsoleLogging: !arguments.Detached,
                Refusals: refusals,
                ConsoleAtStart: console)
            {
                UpdateLaunch = updateLaunch,
            },
            cancellationToken);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunPluginHost(string[] args, CancellationToken cancellationToken) =>
        InsideARun()
            ? RefuseChild(args[0])
            : PluginHostMode.RunAsync(args[1..], Console.In, Console.Out, Console.Error, cancellationToken);

    private static Task<int> RefuseChild(string mode)
    {
        Console.Error.WriteLine(ChildRefusal(mode));
        return Task.FromResult(ChildRefused);
    }

    /// <summary>
    /// The short-lived child that shows one toast on Windows: its payload on stdin, one outcome on stdout, and the
    /// interop it calls inside this child rather than inside the runtime.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunToastHost(string[] args, CancellationToken cancellationToken) =>
        InsideARun()
            ? RefuseChild(args[0])
            : ToastHost.RunAsync(args[1..], Console.In, Console.Out, Console.Error, cancellationToken);

    /// <summary>
    /// The short-lived child an agent host starts to ask whether one tool call is allowed: the call on stdin, one answer
    /// line on stdout, no runtime, no child, no environment read and no file but one look at what stands at the result
    /// path.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunHostHook(string[] args, CancellationToken cancellationToken) =>
        AntigravityHook.RunAsync(args[1..], HostHookInput(), Console.Out, Console.Error, cancellationToken);

    /// <summary>Where the hook reads its call: the process's standard input as bytes, never a console reader. A test swaps it.</summary>
    internal static Func<Stream> HostHookInput { get; set; } = Console.OpenStandardInput;

    /// <summary>
    /// The MCP server an agent host starts for Jason's cards: JSON-RPC on stdin and stdout, a client of the Runtime API as
    /// a verb is. Its own mode, so it is never a verb and nothing it reads is parsed as one.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunMcpServer(string[] args, CancellationToken cancellationToken) =>
        McpServer.RunAsync(args[1..], cancellationToken);

    /// <summary>
    /// A click on a <c>jason:</c> link: the shell starts this executable with the link as its one argument, and the CLI
    /// reads it against the link table. Its own mode, so the link is never parsed as a verb.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunLink(string[] args, CancellationToken cancellationToken) =>
        LinkHandler.RunAsync(args, CliEnvironment.Default(), cancellationToken);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<int> RunCli(string[] args, CancellationToken cancellationToken)
    {
        // What a parent handed this process open, Jason Desktop's files above all, would keep an AppImage's own process alive
        // while the uninstall looks for an open window; the uninstall needs none of it.
        if (args is ["uninstall", ..])
        {
            Jason.Cli.Process.StandardStreams.CloseInherited();
        }

        return CliApp.RunAsync(args, CliEnvironment.Default(), cancellationToken);
    }
}
