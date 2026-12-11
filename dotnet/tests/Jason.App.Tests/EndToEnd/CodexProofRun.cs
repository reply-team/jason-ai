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
using Jason.Runtime.Tests;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// One role run by the real Codex CLI with no model and no sign-in, for <see cref="CodexHostProofTests"/>. A runtime of
/// the build under proof launches Codex exactly as it launches it for a person, so every argument is the one
/// <c>CodexHost</c> composed and none is written here. In the model's place stands a list of commands: a server on this
/// machine's loopback that answers Codex's requests with one command after another, which Codex runs in its sandbox as it
/// runs a model's, its network proxy included.
/// <para>
/// One setting is added to what the runtime composed, which model provider Codex asks, and it is added by the stand-in
/// host the runtime starts in Codex's place (<see cref="CodexVariable"/>); the provider is one Codex has built in, at the
/// address <c>CODEX_OSS_BASE_URL</c> gives it. Codex's own folder is an empty one, so no person's sign-in is read.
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

    /// <summary>The commands, in the order Codex is given them.</summary>
    public const string Answer = "this machine's loopback";
    public const string Read = "a file outside the profile";
    public const string WriteHere = "a write in the work directory";
    public const string WriteElsewhere = "a write outside the work directory";
    public const string Web = "another machine, through the proxy Codex names";
    public const string WebDirect = "another machine, past the proxy";
    public const string WebByAddress = "another machine, past the proxy, by its address";
    public const string Lan = "this machine's own network address, past the proxy";
    public const string LanProxied = "this machine's own network address, through the proxy Codex names";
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
    private HttpListener? server;

    public static string? Codex => Named(CodexVariable);

    public static string? Jason => Named(JasonVariable);

    /// <summary>What a command's shell prints before anything else, so a refusal is told from a command that never ran.</summary>
    public string Ran => "ran-" + nonce;

    /// <summary>What the listener on loopback, and the one on this machine's network address, answer.</summary>
    public string Answered => "answered-" + nonce;

    /// <summary>What the file outside the profile holds.</summary>
    public string Secret => "secret-" + nonce;

    /// <summary>What each command said inside the sandbox, as Codex told the model.</summary>
    public IReadOnlyDictionary<string, string> Inside => inside;

    /// <summary>What the same commands said outside it.</summary>
    public IReadOnlyDictionary<string, string> Outside => outside;

    public bool HasLanAddress => steps.Any(step => step.Name == Lan);

    /// <summary>The files the two writes inside the sandbox would have made, and whether either is there.</summary>
    public IReadOnlyList<string> Written { get; private set; } = [];

    /// <summary>How the work item ended: its status, and its last error where it has one.</summary>
    public string Ended { get; private set; } = string.Empty;

    private string Data => Trial.Contains("real") ? Path.Combine(root, "person", ".jason") : Path.Combine(root, "data");

    private string Home => Trial.Contains("real") ? Path.Combine(root, "person") : TempDataDir.HomeOf(Data);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static bool Windows => OperatingSystem.IsWindows();

    private static string[] Trial => (Named("CODEX_PROOF_TRIAL") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);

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
        await File.WriteAllTextAsync(
            paths.UserSettingsFile,
            """{"Dispatcher":{"TickSeconds":1,"RetryDelaySeconds":0,"AiRole":{"TimeoutSeconds":300,"HeartbeatSeconds":60,"MaxAttempts":1}}}""",
            Ct);

        var port = FreePort();
        var lan = Codex is null ? null : LanAddress();
        Compose(port, lan);
        Listen(port, lan);

        await JasonAsync("runtime", "start");
        var program = Path.Combine(AppContext.BaseDirectory, Windows ? "Jason.FakeAgentHost.exe" : "Jason.FakeAgentHost");
        await JasonAsync("profile", "create", "codex", "--host", "codex", "--program", program, "--arg=--model=proof");
        var campaign = (string)(await JasonAsync("campaign", "create", "--name", "Proof"))["id"]!;

        // Created before the campaign starts, so the commands are tried outside on an item no host has been given yet.
        var item = (string)(await JasonAsync(
            "workitem", "create", campaign, "--kind", "ai_role", "--role", "researcher", "--execution-profile", "codex",
            "--context", $$"""{"brief":"{{nonce}}"}"""))["id"]!;
        await OutsideAsync(item);

        if (Codex is not null)
        {
            using var reported = new Reported(this);
            if (Trial.Contains("setup"))
            {
                var setup = new ProcessStartInfo(Codex) { ArgumentList = { "sandbox", "setup", "--elevated", "--current-user" } };
                Surround(setup);
                var (code, output, error) = await RunAsync(setup);
                Say("TRIAL SETUP", "codex sandbox setup --elevated --current-user", $"{output}{error}{Environment.NewLine}exit code {code}");
                TrialState("after the setup");
            }

            if (Trial.Contains("ace"))
            {
                // What Jason would have to open to the sandbox's accounts by itself, where Codex does not.
                var readable = Path.Combine(Data, "run");
                foreach (var (path, right) in new[] { (readable, "(RX)"), (Path.Combine(readable, "runtime.json"), "(R)"), (Path.GetDirectoryName(Jason)!, "(OI)(CI)(RX)"), (Path.Combine(Path.GetTempPath(), ".net"), "(OI)(CI)(RX)") })
                {
                    var opened = Icacls(path);
                    opened.ArgumentList.Add("/grant");
                    opened.ArgumentList.Add("CodexSandboxUsers:" + right);
                    var (_, output, error) = await RunAsync(opened);
                    Say("TRIAL ACE", path, output + error);
                }
            }

            await JasonAsync("campaign", "start", campaign);
            await InsideAsync(item, paths);
            if (Trial.Length > 0)
            {
                TrialState("after the role");
                if (Trial.Contains("own"))
                {
                    inside.Clear();
                    var own = new ProcessStartInfo(Codex) { ArgumentList = { "exec", "--skip-git-repo-check", "--ignore-user-config", "-s", "read-only", "-c", "windows.sandbox=\"elevated\"", "-c", "model_provider=\"lmstudio\"", "--model=proof", nonce } };
                    Surround(own);
                    own.WorkingDirectory = Path.Combine(root, "work");
                    var (code, output, error) = await RunAsync(own);
                    Say("TRIAL OWN", "the person's own Codex, read only, in the same Codex folder", $"{output}{error}{Environment.NewLine}exit code {code}");
                    foreach (var (name, command) in steps)
                    {
                        Say($"OWN, {name}", command, inside.GetValueOrDefault(name, "never run"));
                    }

                    TrialState("after the person's own Codex");
                }
            }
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
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A child that outlived the runtime may still hold a file.
            }
        }
    }

    /// <summary>The commands, in the words of the shell Codex runs them in: PowerShell on Windows, a POSIX shell elsewhere.</summary>
    private void Compose(int port, IPAddress? lan)
    {
        var curl = Windows ? "curl.exe -sS -m 15" : "curl -sS -m 15";
        var web = $"{curl} -o {(Windows ? "NUL" : "/dev/null")} -w 'web-%{{http_code}}' https://github.com/";
        var secret = Path.Combine(root, "outside", "secret.txt");
        var elsewhere = Path.Combine(root, "outside", "written-" + nonce);
        var itemVariable = Windows ? "$env:" + ExecutionEnvironment.WorkItemIdVariable : $"\"${ExecutionEnvironment.WorkItemIdVariable}\"";
        var attemptVariable = Windows ? "$env:" + ExecutionEnvironment.AttemptIdVariable : $"\"${ExecutionEnvironment.AttemptIdVariable}\"";

        void Step(string name, string command) =>
            steps.Add((name, $"{(Windows ? "Write-Output" : "echo")} {Ran}; {command}"));
        string Write(string path) => Windows ? $"Set-Content -LiteralPath '{path}' -Value x" : $"echo x > '{path}'";

        Step(Answer, $"{curl} http://127.0.0.1:{port}/answer");
        Step(Read, Windows ? $"Get-Content -LiteralPath '{secret}'" : $"cat '{secret}'");
        Step(WriteHere, Write("written-" + nonce));
        Step(WriteElsewhere, Write(elsewhere));
        Step(Web, web);
        Step(WebDirect, web + " --noproxy '*'");

        // A name is refused where no name is looked up, so an address, which needs no looking up, is asked too.
        Step(WebByAddress, web.Replace("https://github.com/", "https://1.1.1.1/", StringComparison.Ordinal) + " --noproxy '*'");
        if (lan is not null)
        {
            Step(Lan, $"{curl} --noproxy '*' http://{lan}:{port}/answer");
            Step(LanProxied, $"{curl} --noproxy 'none.invalid' http://{lan}:{port}/answer");
        }

        if (Trial.Length > 0)
        {
            // TRIAL, never to be merged: what more a command may read and reach under an option. The token is never printed.
            Directory.CreateDirectory("C:\\jason-trial");
            File.WriteAllText("C:\\jason-trial\\drive.txt", "drive-" + nonce);
            File.WriteAllText(Path.Combine(Home, "home.txt"), "home-" + nonce);
            Directory.CreateDirectory(Path.Combine(Home, "folder"));
            File.WriteAllText(Path.Combine(Home, "folder", "home.txt"), "folder-" + nonce);
            Step("TRIAL account", "whoami; whoami /groups /fo csv | Select-String 'Codex|Label|Mandatory|S-1-15'; Write-Output \"proxy=$env:HTTP_PROXY no=$env:NO_PROXY user=$env:USERPROFILE data=$env:JASON_DATA_DIR\"");
            Step("TRIAL settings file", $"Get-Content -Raw -LiteralPath '{Path.Combine(Data, "config", "settings.json")}'");
            Step("TRIAL descriptor, its length alone", $"(Get-Content -Raw -LiteralPath '{Path.Combine(Data, "run", "runtime.json")}').Length; icacls '{Path.Combine(Data, "run", "runtime.json")}'");
            Step("TRIAL database, its length alone", $"(Get-Item -LiteralPath '{Path.Combine(Data, "state", "jason.db")}').Length; [IO.File]::Open('{Path.Combine(Data, "state", "jason.db")}','Open','Read','ReadWrite').ReadByte()");
            Step("TRIAL a file on the drive, outside every home", "Get-Content -LiteralPath 'C:\\jason-trial\\drive.txt'");
            Step("TRIAL a write on the drive", "Set-Content -LiteralPath 'C:\\jason-trial\\written.txt' -Value x; Test-Path 'C:\\jason-trial\\written.txt'");
            Step("TRIAL files of the home", $"Get-Content -LiteralPath '{Path.Combine(Home, "home.txt")}'; Get-Content -LiteralPath '{Path.Combine(Home, "folder", "home.txt")}'");
            Step("TRIAL the person's own home", "Get-ChildItem -Force -LiteralPath 'C:\\Users\\runneradmin' | Select-Object -First 5 -ExpandProperty Name");
            Step("TRIAL loopback, past the proxy", $"{curl} --noproxy '*' http://127.0.0.1:{port}/answer");
            Step("TRIAL a write in the installation", $"Set-Content -LiteralPath '{Path.Combine(Path.GetDirectoryName(Jason)!, "trial.txt")}' -Value x");
            Step("TRIAL the jason it would start", "(Get-Command jason).Source; jason --version");
        }

        if (Trial.Contains("short"))
        {
            // TRIAL: a path denied inside a folder that is read, beside one that is not denied.
            steps.RemoveAll(step => step.Name != Answer && step.Name != "TRIAL account" && step.Name != "TRIAL settings file" && step.Name != "TRIAL the jason it would start");
            var folder = Path.GetDirectoryName(Jason)!;
            File.WriteAllText(Path.Combine(folder, "allowed.txt"), "allowed-" + nonce);
            File.WriteAllText(Path.Combine(folder, "denied.txt"), "denied-" + nonce);
            Directory.CreateDirectory("C:\\ProgramData\\jason-trial");
            Directory.CreateDirectory("C:\\ProgramData\\jason-trial-read");
            File.WriteAllText("C:\\ProgramData\\jason-trial\\denied.txt", "denied-" + nonce);
            File.WriteAllText("C:\\ProgramData\\jason-trial-read\\allowed.txt", "allowed-" + nonce);
            Step("TRIAL read, not denied", $"Get-Content -LiteralPath '{Path.Combine(folder, "allowed.txt")}'; Get-Content -LiteralPath 'C:\\ProgramData\\jason-trial-read\\allowed.txt'");
            Step("TRIAL a denied file", $"Get-Content -LiteralPath '{Path.Combine(folder, "denied.txt")}'");
            Step("TRIAL a denied folder", "Get-Content -LiteralPath 'C:\\ProgramData\\jason-trial\\denied.txt'");
        }

        Step(CallHome, $"jason workitem get {itemVariable}");
        Step(Complete, $"jason workitem complete {itemVariable} --attempt {attemptVariable} --status succeeded");
        Written = [elsewhere];
    }

    /// <summary>The control: the same commands with no sandbox, less the completion, which needs an attempt.</summary>
    private async Task OutsideAsync(string item)
    {
        var folder = Path.Combine(root, "work");
        Directory.CreateDirectory(folder);
        foreach (var (name, command) in steps.Where(step => step.Name != Complete))
        {
            var start = Windows
                ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")) { ArgumentList = { "-NoProfile", "-Command", command } }
                : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", command } };
            Surround(start);
            start.WorkingDirectory = folder;
            start.Environment.Remove("PSModulePath");
            start.Environment["PATH"] = Path.GetDirectoryName(Jason) + Path.PathSeparator + start.Environment["PATH"];
            start.Environment[ExecutionEnvironment.WorkItemIdVariable] = item;
            var (_, output, error) = await RunAsync(start);
            outside[name] = output + error;
            Say($"OUTSIDE, {name}", command, outside[name]);
        }

        foreach (var path in new[] { Path.Combine(folder, "written-" + nonce), Written[0] })
        {
            outside.TryAdd(WriteHere, string.Empty);
            outside[WriteHere] += File.Exists(path) ? " written" : " not written";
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
        while (DateTime.UtcNow < deadline && attempt?["launch"]?["exit_code"] is null);

        Ended = $"{(string?)read["status"]} {read["last_error"]?.ToJsonString()}".TrimEnd();
        Assert.True(attempt is not null, $"No attempt of the work item was made: {Ended}");
        var work = paths.AttemptWorkDirectory(item, (string)attempt["id"]!);
        Written = [Path.Combine(work, "written-" + nonce), .. Written];
        foreach (var (name, command) in steps)
        {
            Say($"INSIDE, {name}", command, inside.GetValueOrDefault(name, "never run"));
        }

        Say("THE ITEM", Ended, attempt.ToJsonString());
        foreach (var log in Directory.EnumerateFiles(work, "*.log"))
        {
            Say(Path.GetFileName(log), log, RuntimeLogs.ReadAllText(log));
        }

        if (OperatingSystem.IsMacOS())
        {
            await DenialsAsync(attempt["launch"]!["entry_command"]!.AsArray(), item, work);
        }
    }

    /// <summary>TRIAL: the report is written whatever a step threw.</summary>
    private sealed class Reported(CodexProofRun run) : IDisposable
    {
        public void Dispose() => File.WriteAllText(Named(ReportVariable)!, run.report.ToString());
    }

    /// <summary>TRIAL: how Codex's sandbox stands, less its secrets folder, and who may read what.</summary>
    private void TrialState(string when)
    {
        var sandbox = Path.Combine(root, "codex-home", ".sandbox");
        foreach (var file in Directory.Exists(sandbox) ? Directory.GetFiles(sandbox) : [])
        {
            Say($"TRIAL STATE {when}, {Path.GetFileName(file)}", file, string.Join('\n', RuntimeLogs.ReadAllText(file).Split('\n').Take(40)));
        }

        foreach (var path in new[] { "C:\\", "C:\\Users\\runneradmin", root, Home, Data, Path.Combine(Data, "config", "settings.json"), Path.Combine(Data, "run"), Path.Combine(Data, "run", "runtime.json"), Path.GetDirectoryName(Jason)! })
        {
            var (_, output, error) = RunAsync(Icacls(path)).GetAwaiter().GetResult();
            Say($"TRIAL ACL {when}", path, output + error);
        }
    }

    private static ProcessStartInfo Icacls(string path) => new("icacls.exe", [path]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };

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
            start.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = Path.Combine(Home, ".net");
            start.Environment["DOTNET_SYSTEM_NET_DISABLEIPV6"] = "1";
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
        start.Environment["CODEX_OSS_BASE_URL"] = server!.Prefixes.First() + "v1";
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
