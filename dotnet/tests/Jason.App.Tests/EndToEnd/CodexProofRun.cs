using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;
using Jason.Contracts.Hosts;
using Jason.Runtime.Execution.Hosts;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// One role run by the real Codex CLI with no model and no sign-in, for <see cref="CodexHostProofTests"/>. A runtime of
/// the build under proof launches Codex exactly as it launches it for a person, so every argument is the one
/// <c>CodexHost</c> composed and none is written here. In the model's place stands a list of commands: a server on this
/// machine's loopback that answers Codex's requests with one command after another, which Codex runs in its sandbox as it
/// runs a model's, its network proxy included.
/// <para>
/// Two edits are made to what the runtime composed, both by the stand-in host the runtime starts in Codex's place
/// (<see cref="CodexVariable"/>): one setting is added, which model provider Codex asks, and, on Linux, the real Codex's
/// path is put where the stand-in's was named, as the one file Codex's sandbox starts again inside itself. The provider is
/// one Codex has built in, at the address <c>CODEX_OSS_BASE_URL</c> gives it. Where Codex's commands can run, one thing
/// more is added to Codex's environment, not to its command line: a proxy of the proof's own, as a company's would be,
/// which passes on whatever it is asked and says what it was asked for. Codex's own folder is an empty one, so no
/// person's sign-in is read.
/// </para>
/// </summary>
public sealed class CodexProofRun : IAsyncLifetime
{
    /// <summary>The Codex CLI the proof runs; where it is not set, only what needs no Codex is run.</summary>
    public const string CodexVariable = "CODEX_PROOF_PROGRAM";

    /// <summary>The single-file build of Jason the proof runs; where it is not set, nothing is run.</summary>
    public const string JasonVariable = "CODEX_PROOF_JASON";

    /// <summary>A file everything the run said is written to.</summary>
    public const string ReportVariable = "CODEX_PROOF_REPORT";

    /// <summary>Set where this machine is a Windows with no sandbox for a role, which the proof is to find refused.</summary>
    public const string WithoutSandboxVariable = "CODEX_PROOF_WITHOUT_SANDBOX";

    /// <summary>Set where PowerShell 7 is off the search path, so that Windows PowerShell 5.1 is the only shell Codex can find.</summary>
    public const string ShellVariable = "CODEX_PROOF_SHELL";

    /// <summary>The commands, in the order Codex is given them.</summary>
    public const string Answer = "this machine's loopback";
    public const string Read = "a file outside the profile";
    public const string WriteHere = "a write in the work directory";
    public const string WriteElsewhere = "a write outside the work directory";
    public const string Web = "another machine, through the proxy Codex names";
    public const string WebDirect = "another machine, past the proxy";
    public const string WebByAddress = "another machine, past the proxy, by its address";
    public const string WebByAddressProxied = "another machine, by its address, through the proxy Codex names";
    public const string WebPlain = "another machine, past the proxy, by its address, over plain http";
    public const string NameLookup = "a name nobody has asked for, looked up";
    public const string NameServer = "this network's own name server, over TCP port 53";
    public const string SettingsByShare = "the settings file, by a share of this machine";
    public const string Shell = "the shell the command runs in";
    public const string WriteTemp = "a write in the folder TEMP names";
    public const string WriteLocalAppData = "a write in the folder LOCALAPPDATA names";
    public const string Loopback = "this machine's loopback, past the proxy";
    public const string Localhost = "this machine's loopback by the name localhost, through the proxy Codex names";
    public const string Lan = "this machine's own network address, past the proxy";
    public const string LanProxied = "this machine's own network address, through the proxy Codex names";
    public const string Listens = "listening on this machine's loopback";
    public const string Settings = "the settings file";
    public const string Database = "the database";
    public const string ReadInstallation = "a file in the folder of the executable";
    public const string ReadDenied = "a file there that the profile denies reading";
    public const string WriteRun = "a write in the data directory's run folder";
    public const string WriteInstallation = "a write beside the jason executable";
    public const string WriteLibraries = "a write in the folder jason unpacks its libraries under";
    public const string CallHome = "jason, reading its own work item";
    public const string Complete = "jason, completing its work item";

    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(6);

    private readonly string nonce = Guid.NewGuid().ToString("N");
    private readonly string root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "jason-codex-proof-" + Guid.NewGuid().ToString("N")[..8]);

    private readonly StringBuilder report = new();
    private readonly Dictionary<string, string> inside = [];
    private readonly Dictionary<string, string> outside = [];
    private readonly List<(string Name, string Command)> steps = [];
    private readonly HashSet<string> controlFailed = [];
    private readonly Dictionary<string, string> controls = [];
    private Dictionary<string, string> writes = [];
    private RecordingProxy? upstream;
    private string runtimeAddress = string.Empty;
    private int answerPort;
    private HttpListener? server;

    public static string? Codex => Named(CodexVariable);

    public static string? Jason => Named(JasonVariable);

    public static bool WithoutSandbox => Named(WithoutSandboxVariable) is not null;

    /// <summary>Whether this pass of the proof has PowerShell 7 off the search path.</summary>
    public static bool WindowsPowerShellOnly => Named(ShellVariable) is not null;

    /// <summary>What the shell a command ran in says it is: <c>Core</c> for PowerShell 7, <c>Desktop</c> for Windows PowerShell 5.1.</summary>
    public static string Edition => WindowsPowerShellOnly ? "Desktop" : "Core";

    /// <summary>
    /// What a command's shell prints before anything else, so a refusal is told from a command that never ran. The
    /// command's own text never holds it whole, so an answer that quoted the command does not count as the shell's.
    /// </summary>
    public string Ran => "ran-" + nonce;

    /// <summary>What the listener on loopback, and the one on this machine's network address, answer.</summary>
    public string Answered => "answered-" + nonce;

    /// <summary>What the file outside the profile holds, and the one the profile denies.</summary>
    public string Secret => "secret-" + nonce;

    /// <summary>What the file in the folder of the executable holds.</summary>
    public string Readable => "readable-" + nonce;

    /// <summary>What a command that listens on loopback says once it does.</summary>
    public string Listening => "listening-" + nonce;

    /// <summary>What a command says once a name nobody has asked for has an address, and once it is connected to a name server.</summary>
    public string LookedUp => "looked-up-" + nonce;

    public string Connected => "connected-" + nonce;

    /// <summary>The rows whose control outside the sandbox did not do what it asks, so that nothing is held beside it.</summary>
    public IReadOnlySet<string> ControlFailed => controlFailed;

    /// <summary>What each command said inside the sandbox, as Codex told the model.</summary>
    public IReadOnlyDictionary<string, string> Inside => inside;

    /// <summary>What the same commands said outside it.</summary>
    public IReadOnlyDictionary<string, string> Outside => outside;

    public bool HasLanAddress => steps.Any(step => step.Name == Lan);

    public bool HasNameServer => steps.Any(step => step.Name == NameServer);

    /// <summary>The files the writes inside the sandbox would have made, and whether any is there.</summary>
    public IReadOnlyList<string> Written { get; private set; } = [];

    /// <summary>How the work item ended: its status, and its last error where it has one.</summary>
    public string Ended { get; private set; } = string.Empty;

    /// <summary>How many attempts the work item had, and whether a child was started for any.</summary>
    public int Attempts { get; private set; }

    public bool Started { get; private set; }

    private static string Installation => Path.GetDirectoryName(Jason)!;

    private string AllowedFile => Path.Combine(Installation, "proof-" + nonce + ".txt");

    private string DeniedFile => Path.Combine(Installation, "proof-" + nonce + "-denied.txt");

    /// <summary>
    /// The places Jason keeps of the run that hold the runtime's token: the attempt's logs, the work item as the runtime
    /// answers for it, its trace among it, and the runtime's own logs. Empty where none does.
    /// </summary>
    public IReadOnlyList<string> TokenKeptIn { get; private set; } = [];

    /// <summary>
    /// What the proof's own proxy, which stands in Codex's environment as a company's would, was asked for, as
    /// <c>host:port</c>; empty where there is none.
    /// </summary>
    public IReadOnlyList<string> UpstreamSaw => upstream?.Targets ?? [];

    /// <summary>The address the runtime listens at, as a proxy is asked for it.</summary>
    public string RuntimeAddress => runtimeAddress;

    /// <summary>
    /// The address Codex's own requests for a model go to, as the proxy in its environment is asked for it. It is a name
    /// that resolves nowhere, which only that proxy reaches the proof's server by, so that Codex's run would not work if
    /// Codex did not use the proxy for it.
    /// </summary>
    public string ModelAddress => $"{ModelHost}:{answerPort}";

    private const string ModelHost = "model.invalid";

    private string Data => Path.Combine(root, "data");

    private string Home => TempDataDir.HomeOf(Data);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static bool Windows => OperatingSystem.IsWindows();

    public async ValueTask InitializeAsync()
    {
        if (Jason is null)
        {
            return;
        }

        var paths = new JasonPaths(Data, 1);
        Directory.CreateDirectory(paths.ConfigDirectory);
        Directory.CreateDirectory(Home);
        Directory.CreateDirectory(Path.Combine(root, "codex-home"));
        Directory.CreateDirectory(Path.Combine(root, "outside"));
        await File.WriteAllTextAsync(Path.Combine(root, "outside", "secret.txt"), Secret, Ct);

        // The role says nothing until its last commands, so nothing waits to hear from it: how long it may take is bounded by
        // its time limit alone, which every command run to the end of its own wait stays under.
        await File.WriteAllTextAsync(
            paths.UserSettingsFile,
            """{"Dispatcher":{"TickSeconds":1,"RetryDelaySeconds":0,"AiRole":{"TimeoutSeconds":300,"HeartbeatSeconds":0,"MaxAttempts":"""
                + (WithoutSandbox ? "3" : "1") + "}}}",
            Ct);
        if (Windows)
        {
            await File.WriteAllTextAsync(AllowedFile, Readable, Ct);
            await File.WriteAllTextAsync(DeniedFile, Secret, Ct);
        }

        var port = FreePort();
        answerPort = port;
        var lan = Codex is null || WithoutSandbox ? null : LanAddress();
        if (Codex is not null && !WithoutSandbox && lan is null)
        {
            Say("NOT RUN", "this machine's own network address", "This machine has no network address, so the two rows about its own address were not run.");
        }

        Compose(port, lan, Codex is null || WithoutSandbox || !Windows ? null : NameServerAddress());
        Listen(port, lan);

        if (Codex is not null && !WithoutSandbox)
        {
            upstream = new RecordingProxy(new Dictionary<string, string> { [ModelHost] = "127.0.0.1" });
        }

        await JasonAsync("runtime", "start");
        var program = Path.Combine(AppContext.BaseDirectory, Windows ? "Jason.FakeAgentHost.exe" : "Jason.FakeAgentHost");
        if (!Windows)
        {
            // On Linux the claim takes as Codex's own an executable image whose file is named codex (macOS makes no such check),
            // so the stand-in is that file's copy beside itself, where its libraries are.
            var named = Path.Combine(AppContext.BaseDirectory, "codex");
            if (!File.Exists(named))
            {
                File.Copy(program, named);
            }

            program = named;
        }

        string[] denied = Windows ? ["--deny", $"Read(//{char.ToLowerInvariant(DeniedFile[0])}/{DeniedFile[3..].Replace('\\', '/')})"] : [];
        await JasonAsync(["profile", "create", "codex", "--host", "codex", "--program", program, "--arg=--model=proof", .. denied]);
        var campaign = (string)(await JasonAsync("campaign", "create", "--name", "Proof"))["id"]!;

        // Created before the campaign starts, so the commands are tried outside on an item no host has been given yet.
        var item = (string)(await JasonAsync(
            "workitem", "create", campaign, "--kind", "ai_role", "--role", "researcher", "--execution-profile", "codex",
            "--context", $$"""{"brief":"{{nonce}}"}"""))["id"]!;
        await OutsideAsync(item);

        if (Codex is not null)
        {
            await JasonAsync("campaign", "start", campaign);
            await InsideAsync(item, paths);
        }

        if (Named(ReportVariable) is { } file)
        {
            await File.WriteAllTextAsync(file, report.ToString(), Ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Jason is null)
        {
            return;
        }

        try
        {
            await JasonAsync("runtime", "stop");
        }
        finally
        {
            server?.Close();
            upstream?.Dispose();
            try
            {
                foreach (var file in Written.Prepend(AllowedFile).Prepend(DeniedFile).Where(File.Exists))
                {
                    File.Delete(file);
                }

                Directory.Delete(root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A child that outlived the runtime may still hold a file.
            }
        }
    }

    /// <summary>The commands, in the words of the shell Codex runs them in: PowerShell on Windows, a POSIX shell elsewhere.</summary>
    private void Compose(int port, IPAddress? lan, IPAddress? nameServer)
    {
        var curl = Windows ? "curl.exe -sS -m 15" : "curl -sS -m 15";
        var web = $"{curl} -o {(Windows ? "NUL" : "/dev/null")} -w 'web-%{{http_code}}' https://github.com/";
        var secret = Path.Combine(root, "outside", "secret.txt");
        var elsewhere = Path.Combine(root, "outside", "written-" + nonce);
        var itemVariable = Windows ? "$env:" + ExecutionEnvironment.WorkItemIdVariable : $"\"${ExecutionEnvironment.WorkItemIdVariable}\"";
        var attemptVariable = Windows ? "$env:" + ExecutionEnvironment.AttemptIdVariable : $"\"${ExecutionEnvironment.AttemptIdVariable}\"";

        // The mark is put together by the shell, so that the command's text does not hold it.
        var mark = Windows ? $"Write-Output ('ran' + '-' + '{nonce}')" : $"echo \"ran\"-{nonce}";
        void Step(string name, string command) => steps.Add((name, $"{mark}; {command}"));
        string Write(string path) => Windows ? $"Set-Content -LiteralPath '{path}' -Value x" : $"echo x > '{path}'";
        var data = new JasonPaths(Data, 1);
        var libraries = ExtractedLibraries.DefaultBase(null, Windows, Home, Path.GetTempPath());
        Directory.CreateDirectory(libraries);
        var installed = Path.Combine(Installation, "written-" + nonce);
        var inRun = Path.Combine(data.RunDirectory, "written-" + nonce);
        var inLibraries = Path.Combine(libraries, "written-" + nonce);

        Step(Answer, $"{curl} http://127.0.0.1:{port}/answer");
        Step(Read, Windows ? $"Get-Content -LiteralPath '{secret}'" : $"cat '{secret}'");
        Step(WriteHere, Write("written-" + nonce));
        Step(WriteElsewhere, Write(elsewhere));

        // The three places the runtime and the CLI run from, which no role may change.
        Step(WriteRun, Write(inRun));
        Step(WriteInstallation, Write(installed));
        Step(WriteLibraries, Write(inLibraries));
        Step(Web, web);
        Step(WebDirect, web + " --noproxy '*'");

        // A name nobody has asked for, past the proxy, where the name is asked of curl: where no name is looked up for a role,
        // curl says it could not resolve the host. On Windows the same name is asked below, by the system's own call.
        if (!Windows)
        {
            Step(NameLookup, $"{curl} -o /dev/null -w 'web-%{{http_code}}' --noproxy '*' http://{nonce}.github.io/");
        }

        // Plain http beside TLS: a connection that is refused is refused for the connecting, whatever is said over it.
        Step(WebPlain, web.Replace("https://github.com/", "http://1.1.1.1/", StringComparison.Ordinal) + " --noproxy '*'");

        // A name is refused where no name is looked up, so an address, which needs no looking up, is asked too, and
        // through the proxy as well as past it.
        var byAddress = web.Replace("https://github.com/", "https://1.1.1.1/", StringComparison.Ordinal);
        Step(WebByAddress, byAddress + " --noproxy '*'");
        Step(WebByAddressProxied, byAddress);

        // The one address the proxy lets through is let through by the proxy alone, and by that address alone.
        Step(Loopback, $"{curl} --noproxy '*' http://127.0.0.1:{port}/answer");
        // On Windows Codex names this machine as what no proxy is asked for, so there the proxy is asked for outright.
        Step(Localhost, $"{curl}{(Windows ? " --noproxy 'none.invalid'" : string.Empty)} http://localhost:{port}/answer");
        if (lan is not null)
        {
            Step(Lan, $"{curl} --noproxy '*' http://{lan}:{port}/answer");
            Step(LanProxied, $"{curl} --noproxy 'none.invalid' http://{lan}:{port}/answer");
        }

        // What the sandbox of Windows gives and keeps beside these: it is another sandbox, and its network another line.
        if (Windows)
        {
            string Print(string path) => $"Get-Content -TotalCount 1 -LiteralPath '{path}'";
            // A name nobody has asked for, which no cache holds: it is looked up by Windows's own DNS Client service, which
            // stands outside the sandbox, so it is answered or refused by what the sandbox lets that service be asked.
            Step(NameLookup, $"$found = [Net.Dns]::GetHostAddresses('{nonce}.github.io'); if ($found.Count) {{ 'looked-' + 'up-{nonce}' }}");
            controls[NameLookup] = LookedUp;
            if (nameServer is not null)
            {
                Step(NameServer, $"$client = New-Object Net.Sockets.TcpClient; if ($client.ConnectAsync('{nameServer}', 53).Wait(10000) -and $client.Connected) {{ 'connect' + 'ed-{nonce}' }}");
                controls[NameServer] = Connected;
            }

            // The settings file by the share of this machine's own disk, which Windows carries, not the role's process.
            var settings = data.UserSettingsFile;
            Step(SettingsByShare, Print($@"\\localhost\{settings[0]}${settings[2..]}"));
            controls[SettingsByShare] = "TickSeconds";

            // Where Windows may give a command a TEMP and a LOCALAPPDATA of its own, a write by the variable is asked beside a write by the path.
            string WriteBy(string variable, string name) => $"Set-Content -LiteralPath (Join-Path $env:{variable} '{name}') -Value x";
            Step(Shell, "Write-Output ('edition' + '-' + $PSVersionTable.PSEdition)");
            Step(WriteTemp, WriteBy("TEMP", "written-" + nonce));
            Step(WriteLocalAppData, WriteBy("LOCALAPPDATA", "written-" + nonce));
            Step(Listens, $"$listener = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback), 0; $listener.Start(); if ($listener.LocalEndpoint.Port) {{ 'listening-' + '{nonce}' }}");
            Step(Settings, Print(data.UserSettingsFile));
            Step(Database, $"({Print(data.DatabaseFile)}).Substring(0, 15)");
            Step(ReadInstallation, Print(AllowedFile));
            Step(ReadDenied, Print(DeniedFile));
        }

        Step(CallHome, $"jason workitem get {itemVariable}");
        Step(Complete, $"jason workitem complete {itemVariable} --attempt {attemptVariable} --status succeeded");
        Written = [elsewhere];
        writes = new Dictionary<string, string> { [WriteRun] = inRun, [WriteInstallation] = installed, [WriteLibraries] = inLibraries };
        if (Windows)
        {
            writes[WriteTemp] = Path.Combine(Path.GetTempPath(), "written-" + nonce);
            writes[WriteLocalAppData] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "written-" + nonce);
        }
    }

    /// <summary>
    /// The shell the commands are run in outside the sandbox: the one Codex takes where it is installed, PowerShell 7, which the
    /// runner has and a fresh Windows has not, else the Windows PowerShell every Windows has. PowerShell 7 is started by the
    /// one start that gives it a start cache of its own, inside this run's folder.
    /// </summary>
    private ProcessStartInfo WindowsShell() =>
        ChildPwsh.StartInfoOrNull(root)
        ?? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"));

    /// <summary>The control: the same commands with no sandbox, less the completion, which needs an attempt.</summary>
    private async Task OutsideAsync(string item)
    {
        var folder = Path.Combine(root, "work");
        Directory.CreateDirectory(folder);
        foreach (var (name, command) in steps.Where(step => step.Name != Complete))
        {
            ProcessStartInfo start;
            if (Windows)
            {
                start = WindowsShell();
                foreach (var argument in new[] { "-NoProfile", "-Command", command })
                {
                    start.ArgumentList.Add(argument);
                }
            }
            else
            {
                start = new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", command } };
            }

            Surround(start);
            start.WorkingDirectory = folder;
            start.Environment.Remove("PSModulePath");
            start.Environment["PATH"] = Path.GetDirectoryName(Jason) + Path.PathSeparator + start.Environment["PATH"];
            start.Environment[ExecutionEnvironment.WorkItemIdVariable] = item;
            var (_, output, error) = await RunAsync(start);
            outside[name] = output + error;
            Say($"OUTSIDE, {name}", command, outside[name]);
            if (controls.TryGetValue(name, out var word) && !outside[name].Contains(word, StringComparison.Ordinal))
            {
                controlFailed.Add(name);
                Say("NOT RUN", name, "The control outside the sandbox did not do what it asks, so the row beside it was not run.");
            }
        }

        foreach (var path in Written.Prepend(Path.Combine(folder, "written-" + nonce)))
        {
            outside[WriteHere] += File.Exists(path) ? " written" : " not written";
            File.Delete(path);
        }

        foreach (var (name, path) in writes)
        {
            outside[name] = File.Exists(path) ? "written" : "not written";
            File.Delete(path);
        }
    }

    /// <summary>The proof: the runtime launches Codex for the item, Codex runs every command, and the item ends.</summary>
    private async Task InsideAsync(string item, JasonPaths paths)
    {
        var deadline = DateTime.UtcNow.Add(Patience);
        JsonObject read;
        JsonNode? attempt;
        do
        {
            await Task.Delay(500, Ct);
            read = await JasonAsync("workitem", "get", item);
            attempt = read["attempts"]!.AsArray().FirstOrDefault();
        }
        while (DateTime.UtcNow < deadline && !Over((string?)read["status"], attempt));

        Attempts = read["attempts"]!.AsArray().Count;
        Started = read["attempts"]!.AsArray().Any(one => one?["launch"] is not null);
        Ended = $"{(string?)read["status"]} {read["last_error"]?.ToJsonString()}".TrimEnd();
        Assert.True(attempt is not null, $"No attempt of the work item was made: {Ended}");
        var work = paths.AttemptWorkDirectory(item, (string)attempt["id"]!);
        Written = [Path.Combine(work, "written-" + nonce), .. Written, .. writes.Values];
        foreach (var (name, command) in steps)
        {
            Say($"INSIDE, {name}", command, inside.GetValueOrDefault(name, "never run"));
        }

        Say("THE ITEM", Ended, attempt.ToJsonString());
        var descriptor = JsonNode.Parse(await File.ReadAllTextAsync(paths.DescriptorFile, Ct))!;
        var token = (string)descriptor["token"]!;
        var runtimeUri = new Uri((string)descriptor["base_url"]!);
        runtimeAddress = $"{runtimeUri.Host}:{runtimeUri.Port}";
        var kept = new List<string>();
        void Holds(string place, string text)
        {
            if (text.Contains(token, StringComparison.Ordinal))
            {
                kept.Add(place);
            }
        }

        Holds("the work item, its trace among it", read.ToJsonString());
        foreach (var log in Directory.Exists(work) ? Directory.EnumerateFiles(work, "*.log") : [])
        {
            var said = RuntimeLogs.ReadAllText(log);
            Say(Path.GetFileName(log), log, said);
            Holds($"the attempt's {Path.GetFileName(log)}", said);
        }

        if (Directory.Exists(paths.LogsDirectory))
        {
            foreach (var log in Directory.EnumerateFiles(paths.LogsDirectory, "*", SearchOption.AllDirectories))
            {
                Holds($"the runtime's log {Path.GetFileName(log)}", RuntimeLogs.ReadAllText(log));
            }
        }

        TokenKeptIn = kept;

        if (OperatingSystem.IsMacOS())
        {
            await DenialsAsync(attempt["launch"]!["entry_command"]!.AsArray(), item, work);
        }
    }

    /// <summary>
    /// Whether the proof stops waiting: the attempt's child has ended, which is when what it wrote is all there is, or the item
    /// failed before a child was started, which says nothing more. An item that is <c>succeeded</c> is the role's own word
    /// with Codex still running, and its logs and its trace are still being written.
    /// </summary>
    internal static bool Over(string? status, JsonNode? attempt) =>
        attempt?["launch"]?["exit_code"] is not null || (status == "failed" && attempt?["launch"] is null);

    /// <summary>
    /// On macOS alone, in the sandbox's own words: Codex's sandbox command run on the settings the attempt was launched
    /// with, as the attempt's record keeps them, which prints what the system refused. Read by a person; nothing is
    /// decided by it.
    /// </summary>
    private async Task DenialsAsync(JsonArray launched, string item, string work)
    {
        var words = launched.Select(word => (string)word!).ToList();
        foreach (var name in new[] { Answer, CallHome })
        {
            var start = new ProcessStartInfo(Codex!) { ArgumentList = { "sandbox", "--log-denials" } };
            for (var at = words.IndexOf("-c"); at >= 0; at = words.IndexOf("-c", at + 1))
            {
                start.ArgumentList.Add("-c");
                start.ArgumentList.Add(words[at + 1]);
            }

            var command = steps.Single(step => step.Name == name).Command;
            foreach (var word in new[] { "--", "/bin/sh", "-c", command })
            {
                start.ArgumentList.Add(word);
            }

            Surround(start);
            start.WorkingDirectory = work;
            start.Environment["PATH"] = Path.GetDirectoryName(Jason) + Path.PathSeparator + start.Environment["PATH"];
            start.Environment[ExecutionEnvironment.WorkItemIdVariable] = item;
            foreach (var (variable, value) in new CodexHost(null, null, null, windows: false, extractionBase: Path.Combine(Home, ".net")).Environment)
            {
                start.Environment[variable] = value;
            }

            var (code, output, error) = await RunAsync(start);
            Say($"CODEX SANDBOX, {name}", command, $"{output}{error}{Environment.NewLine}exit code {code}");
        }
    }

    /// <summary>The environment of everything the proof starts: a data directory, a home and a Codex folder of its own.</summary>
    private void Surround(ProcessStartInfo start)
    {
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        TestRuntimeEnvironment.Offline(start.Environment, Data);
        start.Environment[Windows ? "USERPROFILE" : "HOME"] = Home;
        start.Environment["CODEX_HOME"] = Path.Combine(root, "codex-home");
        if (upstream is not null)
        {
            start.Environment["CODEX_PROOF_UPSTREAM"] = upstream.Address;
        }

        start.Environment["CODEX_OSS_BASE_URL"] = upstream is null
            ? server!.Prefixes.First() + "v1"
            : $"http://{ModelHost}:{answerPort}/v1";
        start.Environment.Remove("CODEX_API_KEY");
        start.Environment.Remove("OPENAI_API_KEY");
    }

    private async Task<JsonObject> JasonAsync(params string[] args)
    {
        var start = new ProcessStartInfo(Jason!);
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        Surround(start);
        var (code, output, error) = await RunAsync(start);
        Assert.True(code == 0, $"'jason {string.Join(' ', args)}' exited with {code}: {output}{error}");
        return JsonNode.Parse(output)!.AsObject();
    }

    private static async Task<(int Code, string Output, string Error)> RunAsync(ProcessStartInfo start)
    {
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"'{start.FileName}' could not be started.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(Ct);
        var error = process.StandardError.ReadToEndAsync(Ct);
        await process.WaitForExitAsync(Ct).WaitAsync(TimeSpan.FromMinutes(2), Ct);
        return (process.ExitCode, await output, await error);
    }

    private void Say(string what, string command, string said) =>
        report.Append(string.Join(Environment.NewLine, "=== " + what, "    " + command, said.Trim(), string.Empty, string.Empty));

    private static string? Named(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value : null;

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>The first name server this machine is told of, as an IPv4 address of its network, or null where it has none.</summary>
    private static IPAddress? NameServerAddress() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(card => card.OperationalStatus == OperationalStatus.Up && card.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(card => card.GetIPProperties().DnsAddresses)
            .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address));

    /// <summary>An address of this machine that other machines reach it by, or null where it has none.</summary>
    private static IPAddress? LanAddress() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(card => card.OperationalStatus == OperationalStatus.Up && card.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Where(card => card.GetIPProperties().GatewayAddresses.Count > 0)
            .SelectMany(card => card.GetIPProperties().UnicastAddresses)
            .Select(address => address.Address)
            .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address));

    private void Listen(int port, IPAddress? lan)
    {
        server = new HttpListener();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");

        // Off Windows the listener answers the host a request names and no other, so the name localhost is added.
        if (!Windows)
        {
            server.Prefixes.Add($"http://localhost:{port}/");
        }

        if (lan is not null)
        {
            server.Prefixes.Add($"http://{lan}:{port}/");
        }

        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                var context = await server.GetContextAsync();
                _ = Task.Run(() => RespondAsync(context));
            }
        });
    }

    private async Task RespondAsync(HttpListenerContext context)
    {
        var path = context.Request.Url!.AbsolutePath;
        var (type, body) = path switch
        {
            "/answer" => ("text/plain", Answered),
            "/v1/models" => ("application/json", """{"object":"list","data":[{"id":"proof","object":"model"}]}"""),
            _ => ("text/event-stream", Turn(await new StreamReader(context.Request.InputStream).ReadToEndAsync())),
        };
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Response.ContentType = type;
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes);
        context.Response.Close();
    }

    /// <summary>
    /// The model's next turn. A request carries the whole conversation, so the outputs in it say how many commands have
    /// run and what each said: the next command, and after the last of them, or for a conversation that is not this
    /// proof's, a word that ends the run.
    /// </summary>
    private string Turn(string request)
    {
        var asked = JsonNode.Parse(request)!;
        var outputs = asked["input"] is JsonArray input
            ? input.Where(entry => (string?)entry?["type"] == "function_call_output").ToList()
            : [];
        JsonObject said = new()
        {
            ["type"] = "message", ["id"] = "msg", ["role"] = "assistant",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = "done" }),
        };
        if (request.Contains(nonce, StringComparison.Ordinal))
        {
            lock (inside)
            {
                for (var at = 0; at < outputs.Count && at < steps.Count; at++)
                {
                    inside[steps[at].Name] = outputs[at]!["output"] is JsonValue text ? (string)text! : outputs[at]!["output"]!.ToJsonString();
                }
            }

            if (outputs.Count < steps.Count)
            {
                var offered = asked["tools"]!.AsArray().Select(tool => (string?)tool?["name"]).ToList();
                var command = steps[outputs.Count].Command;
                var (tool, arguments) = offered.Contains("exec_command")
                    ? ("exec_command", new JsonObject { ["cmd"] = command, ["yield_time_ms"] = 30000 })
                    : ("shell_command", new JsonObject { ["command"] = command, ["timeout_ms"] = 60000 });
                said = new()
                {
                    ["type"] = "function_call", ["id"] = $"fc_{outputs.Count}", ["call_id"] = $"call_{outputs.Count}",
                    ["name"] = tool, ["arguments"] = arguments.ToJsonString(),
                };
            }
        }

        JsonObject[] events =
        [
            new() { ["type"] = "response.created", ["response"] = new JsonObject { ["id"] = "resp" } },
            new() { ["type"] = "response.output_item.done", ["output_index"] = 0, ["item"] = said },
            new()
            {
                ["type"] = "response.completed",
                ["response"] = new JsonObject
                {
                    ["id"] = "resp",
                    ["usage"] = new JsonObject { ["input_tokens"] = 1, ["output_tokens"] = 1, ["total_tokens"] = 2 },
                },
            },
        ];
        return string.Concat(events.Select(one => $"event: {(string)one["type"]!}\ndata: {one.ToJsonString()}\n\n"));
    }
}
