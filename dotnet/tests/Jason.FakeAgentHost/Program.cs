using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Jason.Contracts.Execution;
using Jason.Contracts.Json;
using Jason.FakeAgentHost;

// A stand-in agent host. It is handed one JSON envelope on stdin, reads the descriptor named in it whenever it
// wants to call the Runtime API, and then behaves as badly as its first argument tells it to. Everything the
// dispatcher has to survive is one of these behaviours, so nothing in the test suite has to pretend to be a
// process.
const int UnreadableEnvelope = 64;

// Read and written as an agent host is: UTF-8 on every stream, whatever the console's code page, with no byte-order
// mark looked for. A stand-in that used the console's page would agree with a launcher making the same mistake and
// hide it; bytes that are not UTF-8 make an envelope this host cannot read.
var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
Console.SetIn(new StreamReader(Console.OpenStandardInput(), utf8, detectEncodingFromByteOrderMarks: false));
Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });

// Not a behaviour and not a host: this program standing between the runtime and the Codex CLI the proof of the Codex host
// names. It starts that CLI on the command line and the standard input it was given, with one setting after them, the
// model provider Codex asks, which is the test's own server, and with that CLI's path wherever the command line names
// this program as the Codex it starts; what Codex says and how it ends are handed on as they are.
if (args is ["exec", ..] && Environment.GetEnvironmentVariable("CODEX_PROOF_PROGRAM") is { Length: > 0 } codex)
{
    // TRIAL, never to be merged: the command line the runtime composed, changed as one option of the Windows sandbox would.
    var trial = (Environment.GetEnvironmentVariable("CODEX_PROOF_TRIAL") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);
    var data = (Environment.GetEnvironmentVariable("JASON_DATA_DIR") ?? string.Empty).Replace('\\', '/');
    var words = args.Select(arg => arg.Replace(Environment.ProcessPath!, codex, StringComparison.Ordinal)).ToList();
    for (var at = 0; trial.Length > 0 && at < words.Count; at++)
    {
        var word = words[at];
        if (word.StartsWith("permissions.jason.filesystem={", StringComparison.Ordinal))
        {
            var more = string.Empty;
            more += trial.Contains("drive") ? ", \"C:/\"=\"read\"" : string.Empty;
            more += trial.Contains("root") ? ", \":root\"=\"read\"" : string.Empty;
            more += trial.Contains("descriptor") ? $", \"{data}/run/runtime.json\"=\"read\"" : string.Empty;
            if (trial.Contains("denied"))
            {
                var folder = Path.GetDirectoryName(Environment.GetEnvironmentVariable("CODEX_PROOF_JASON"))!.Replace('\\', '/');
                more += $", \"{folder}/denied.txt\"=\"deny\", \"{folder}/nothing-there.txt\"=\"deny\", \"C:/ProgramData/jason-trial\"=\"deny\", \"{data}/config\"=\"deny\"";
            }

            more += trial.Contains("tmpdir") ? ", \":tmpdir\"=\"read\"" : string.Empty;
            more += trial.Contains("dir") ? $", \"{Path.GetDirectoryName(Environment.GetEnvironmentVariable("CODEX_PROOF_JASON"))!.Replace('\\', '/')}\"=\"read\"" : string.Empty;
            more += trial.Contains("deny") ? $", \"{data}/config\"=\"deny\", \"C:/jason-trial\"=\"deny\"" : string.Empty;
            words[at] = word[..^1] + more + "}";
        }
        else if (word.StartsWith("permissions.jason.network=", StringComparison.Ordinal))
        {
            words[at] = trial.Contains("online") ? "permissions.jason.network={enabled=true}"
                : trial.Contains("open") ? "permissions.jason.network={enabled=true, allow_local_binding=true}"
                : trial.Contains("binding") ? word.Replace("allow_local_binding=false", "allow_local_binding=true", StringComparison.Ordinal) : word;
        }
        else if (word == "features.network_proxy=true" && trial.Contains("online"))
        {
            words[at] = "features.network_proxy=false";
        }
        else if (word == "windows.sandbox=\"elevated\"")
        {
            words[at] = trial.Contains("mxc") ? "windows.sandbox=\"mxc\"" : trial.Contains("unelevated") ? "windows.sandbox=\"unelevated\"" : word;
        }
    }

    Console.Error.WriteLine("TRIAL " + string.Join(' ', words.Where(word => word.StartsWith("permissions.", StringComparison.Ordinal) || word.StartsWith("windows.", StringComparison.Ordinal) || word.StartsWith("features.network", StringComparison.Ordinal))));
    var relayed = new ProcessStartInfo(codex, [.. words, "-c", "model_provider=\"lmstudio\""])
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    if (trial.Contains("tmpdir"))
    {
        relayed.Environment["TMPDIR"] = "C:\\";
    }

    using var host = Process.Start(relayed) ?? throw new InvalidOperationException("The Codex CLI could not be started.");
    await using (var input = host.StandardInput.BaseStream)
    {
        await Console.OpenStandardInput().CopyToAsync(input);
    }

    await Task.WhenAll(
        host.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput()),
        host.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError()));
    await host.WaitForExitAsync();
    return host.ExitCode;
}

// Not a behaviour and not a host: this program asked to hold a pipe open. It reads no envelope and answers
// nothing, because what it is for is being something a finished host left behind.
if (args is ["linger"])
{
    await Task.Delay(TimeSpan.FromSeconds(30));
    return 0;
}

// Not a behaviour either: a host whose standard input is the thing under test. It reads to the end of the stream,
// which only a stream the launcher closed has, and says every byte it read on standard output, as one host that
// echoes what it is given would, so that what the launcher kept of it can be read back.
if (args is ["echo-stdin", ..])
{
    var echoed = await Console.In.ReadToEndAsync();
    await Console.Out.WriteAsync(echoed);
    return 0;
}

// Not a behaviour either: a host that looks for the workspace hook before it reads a byte, as the host whose permissions
// the hook carries does. It says what the file held at that moment, or that there was none, and then drains standard
// input, so that a test can tell a hook written before the launch from one written after it.
if (args is ["echo-hooks", ..])
{
    var hooks = Path.Combine(Directory.GetCurrentDirectory(), ".agents", "hooks.json");
    await Console.Out.WriteLineAsync(File.Exists(hooks) ? File.ReadAllText(hooks) : "no hooks file");
    await Console.In.ReadToEndAsync();
    return 0;
}

string raw;
LaunchEnvelope envelope;
try
{
    raw = Unframed(await Console.In.ReadToEndAsync());
    envelope = JsonSerializer.Deserialize<LaunchEnvelope>(raw, JasonJson.Options)
        ?? throw new JsonException("it was empty");
}
catch (Exception ex) when (ex is JsonException or IOException or ArgumentException or NotSupportedException)
{
    await Diagnostics.WriteAsync($"the launch envelope could not be read: {ex.Message}");
    return UnreadableEnvelope;
}

// Resolved before the host says anything, so a run driven by a script file still announces what it really ran.
var (behaviour, options) = Behaviours.Resolve(args);

// A host launched through an execution profile has a command line the runtime composed, so argv names no
// behaviour and the brief does instead.
if (!Behaviours.Known(behaviour))
{
    var fromContext = Behaviours.FromContext(envelope);
    if (Behaviours.Known(fromContext.Behaviour))
    {
        (behaviour, options) = fromContext;
    }
}

using var api = new RuntimeApi(envelope.Runtime?.DescriptorFile ?? string.Empty);
var descriptor = api.ReadDescriptor();
await Diagnostics.WriteStartLineAsync(behaviour, envelope, descriptor?.Token);

// From here on the host has one obligation of its own: to stop if the runtime that launched it goes away.
// Whether there was one to begin with is read here rather than a second later, so that a runtime stopped
// within the first beat is still a runtime this host saw.
Watchdog.Start(envelope, api, sawRuntime: descriptor is not null, options);

return await Behaviours.RunAsync(behaviour, options, envelope, raw, api);

// A host that reads a stream of lines is handed the envelope as the content of one user event; this stand-in reads
// that as such a host would, and any other input is the envelope itself.
static string Unframed(string input)
{
    var text = input.TrimEnd('\n');
    if (!text.StartsWith("{\"event\":\"user\"", StringComparison.Ordinal) || text.Contains('\n'))
    {
        return input;
    }

    using var line = JsonDocument.Parse(text);
    return line.RootElement.TryGetProperty("message", out var message)
        && message.TryGetProperty("content", out var content)
        && content.ValueKind == JsonValueKind.String
            ? content.GetString()!
            : input;
}
