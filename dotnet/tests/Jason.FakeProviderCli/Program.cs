using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

// A stand-in for a vendor CLI. The first argument names the behaviour; everything a plugin's host.exec has to
// survive — output floods, slow programs, non-zero exits, an environment it cannot see — is one of these, so no
// test has to install a real tool to prove the rules.
const int UnknownBehaviour = 2;
const int StandardInputHandle = -10;

// Read and written as the program it stands in for: node reads its standard input as UTF-8 and writes UTF-8 to a pipe,
// whatever the console's code page. A stand-in that used the console's page would agree with a caller making the same
// mistake and hide it. No byte-order mark is looked for, as node's JSON.parse looks for none: a preamble arrives as a
// character of the text, and bytes that are not UTF-8 end the program instead of reading as something.
var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
Console.SetIn(new StreamReader(Console.OpenStandardInput(), utf8, detectEncodingFromByteOrderMarks: false));
Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });

// Copied under the name sf, it is the Salesforce CLI, and what it answers is in a file beside it.
if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "sf", StringComparison.Ordinal))
{
    return await SalesforceCli.RunAsync(args);
}

// Copied under the name curl, it is curl with a mailbox behind it, kept in files beside it.
if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "curl", StringComparison.Ordinal))
{
    return await CurlCli.RunAsync(args);
}

if (args.Length == 0)
{
    await Console.Error.WriteLineAsync("fake-cli: unknown behaviour");
    return UnknownBehaviour;
}

// Started the way a language runtime is started: the first argument is a script this program was handed to run.
// A copy of this apphost stands in for node.exe wherever a test resolves an npm shim — the machine's own node
// is never used, because CI installs none — so the script is dropped here and the behaviour is read from what
// follows it, exactly as node would. What was handed over is still recorded in full: which entry script a
// resolver chose is the thing such a test is about.
var handed = args;
if (args is ["--no-deprecation", _, ..])
{
    // node's own option, which stands before the script and which the script never sees.
    args = args[1..];
}

if (args.Length > 1 && args[0].EndsWith(".js", StringComparison.OrdinalIgnoreCase))
{
    args = args[1..];
}

// The other half of the program: a provider account held in a directory, which is what the canonical operations
// are implemented against. A plugin is given the directory by its binding and nothing else.
if (args is ["--workspace", var workspaceRoot, .. var subcommand] && subcommand.Length > 0)
{
    return await Workspace.RunAsync(workspaceRoot, subcommand);
}

switch (args[0])
{
    case "echo-args":
        foreach (var argument in args[1..])
        {
            await Console.Out.WriteLineAsync(argument);
        }

        return 0;

    case "print-env" when args.Length > 1:
        await Console.Out.WriteLineAsync(Environment.GetEnvironmentVariable(args[1]) ?? "<unset>");
        return 0;

    case "sleep" when args.Length > 1 && int.TryParse(args[1], CultureInfo.InvariantCulture, out var milliseconds):
        await Task.Delay(milliseconds);
        await Console.Out.WriteLineAsync("slept");
        return 0;

    case "exit" when args.Length > 1 && int.TryParse(args[1], CultureInfo.InvariantCulture, out var code):
        await Console.Error.WriteLineAsync("exiting");
        return code;

    case "stderr-exit" when args.Length > 2 && int.TryParse(args[1], CultureInfo.InvariantCulture, out var stderrExitCode):
        // A last word on stderr, chosen by the caller: whoever reads that line can be handed one it did not
        // expect, which is what a program that broke in an unforeseen way leaves behind.
        await Console.Error.WriteLineAsync(args[2]);
        return stderrExitCode;

    case "spew" when args.Length > 1 && int.TryParse(args[1], CultureInfo.InvariantCulture, out var bytes):
        {
            var text = new string('x', bytes);
            var writer = args.Length > 2 && args[2] == "stderr" ? Console.Error : Console.Out;
            await writer.WriteAsync(text);
            await writer.FlushAsync();
            return 0;
        }

    case "spew-orphan" when args.Length > 2 && int.TryParse(args[1], CultureInfo.InvariantCulture, out var floodBytes):
        {
            // Both at once: the middle process is waited for rather than left to run, so that by the time the
            // flood starts the helper it left behind is certainly running and certainly out of reach of a tree
            // kill. Whoever reads this stream can end the flood; what holds the pipe open outlives that.
            using (var middle = StartSelf("spawn-orphan-inner", args[2]))
            {
                middle?.WaitForExit();
            }

            await Console.Out.WriteAsync(new string('x', floodBytes));
            await Console.Out.FlushAsync();
            return 0;
        }

    case "spawn-orphan" when args.Length > 1:
        // Leaves a program behind that this process is no longer an ancestor of: the middle one starts the
        // lingering one and exits at once, so killing this process tree never reaches it. It still holds the
        // standard handles it inherited, which is how a helper a program left behind keeps a caller's pipes
        // open long after that program is gone.
        StartSelf("spawn-orphan-inner", args[1])?.Dispose();
        await Task.Delay(Timeout.Infinite);
        return 0;

    case "leave-reader" when args.Length > 2:
        // Exits at once without reading its envelope, leaving behind a helper that holds stdin and reads nothing
        // until a test says so. The helper exists before this exits — starting it is what hands it the handles —
        // so whoever is still writing the envelope is writing into a pipe that neither breaks nor drains. On
        // Windows the helper inherits this pipe without being given it as its own stdin, so it is told which
        // handle it is: an inherited handle keeps its value.
        StartSelf(
            "late-reader",
            args[1],
            args[2],
            OperatingSystem.IsWindows() ? GetStdHandle(StandardInputHandle).ToInt64().ToString(CultureInfo.InvariantCulture) : "stdin")?.Dispose();
        return 0;

    case "late-reader" when args.Length > 3:
        {
            // Nothing a test forgot may keep this alive: it holds the handles of whoever started the test.
            _ = Task.Delay(TimeSpan.FromMinutes(2)).ContinueWith(_ => Environment.Exit(3), TaskScheduler.Default);

            // Reads stdin only once the file named first exists, then says how much of it arrived before it
            // ended: the part the pipe held when its writer let go, or the whole of a write that never stopped.
            var waited = Stopwatch.StartNew();
            while (!File.Exists(args[1]) && waited.Elapsed < TimeSpan.FromSeconds(60))
            {
                await Task.Delay(50);
            }

            long read = 0;
            using (var stdin = args[3] == "stdin"
                ? Console.OpenStandardInput()
                : new FileStream(new SafeFileHandle(new IntPtr(long.Parse(args[3], CultureInfo.InvariantCulture)), ownsHandle: true), FileAccess.Read, 1))
            {
                var buffer = new byte[65536];
                int count;
                while ((count = await stdin.ReadAsync(buffer)) > 0)
                {
                    read += count;
                }
            }

            // Whole or not at all, so that a reader never finds the file with nothing in it yet.
            await File.WriteAllTextAsync(args[2] + ".partial", read.ToString(CultureInfo.InvariantCulture));
            File.Move(args[2] + ".partial", args[2]);
            return 0;
        }

    case "spawn-orphan-inner" when args.Length > 1:
        StartSelf("hold", args[1])?.Dispose();
        return 0;

    case "say-and-hold" when args.Length > 2 && int.TryParse(args[2], CultureInfo.InvariantCulture, out var sayHoldMs):
        // One line said and flushed, then nothing until the hold ends: a program that answered and stays, as notify-send
        // waits on the bus with its notification.
        await Console.Out.WriteLineAsync(args[1]);
        await Console.Out.FlushAsync();
        await Task.Delay(sayHoldMs);
        return 0;

    case "complain-and-hold" when args.Length > 2 && int.TryParse(args[2], CultureInfo.InvariantCulture, out var complainHoldMs):
        // One line said on stderr and nothing on stdout, then nothing until the hold ends: notify-send 0.8.3 that could
        // not show its notification and waits for it all the same.
        await Console.Error.WriteLineAsync(args[1]);
        await Console.Error.FlushAsync();
        await Task.Delay(complainHoldMs);
        return 0;

    case "hold-with-child" when args.Length > 2:
        {
            // A child of its own, held as its child, its id written where the test reads it: a handler with the program it
            // started still under it.
            using var child = StartSelf("hold", args[2]);
            await File.WriteAllTextAsync(args[1], child!.Id.ToString(CultureInfo.InvariantCulture));
            await Task.Delay(Timeout.Infinite);
            return 0;
        }

    case "hold" when args.Length > 1 && int.TryParse(args[1], CultureInfo.InvariantCulture, out var holdMs):
        // Writes nothing and reads nothing: the point is only that the inherited handles stay open.
        await Task.Delay(holdMs);
        return 0;

    case "outcome-orphan" when args.Length > 1:
        {
            // A child that keeps the protocol to the letter and still leaves something behind. The envelope is
            // read so that the answer belongs to this invocation, a helper is started through a middle process
            // that exits at once — so no kill of this tree could reach it — and it holds the inherited handles
            // long after this program is gone. An update notifier left running by a vendor CLI does exactly
            // this, and the answer is already written when it happens.
            var envelope = await Console.In.ReadToEndAsync();
            using var request = JsonDocument.Parse(envelope);
            var invocationId = request.RootElement.GetProperty("invocation_id").GetString();

            using (var middle = StartSelf("spawn-orphan-inner", args[1]))
            {
                middle?.WaitForExit();
            }

            await Console.Out.WriteAsync(
                """
                {"protocol_version":1,"invocation_id":"INVOCATION","status":"succeeded","result":{"ok":true},"external_ids":null,"error":null,"diagnostics":{"duration_ms":1,"exec_calls":0,"http_calls":0,"log_lines":0}}
                """.Replace("INVOCATION", invocationId, StringComparison.Ordinal));
            await Console.Out.FlushAsync();
            return 0;
        }

    case "stdin-codepoints":
        {
            // The bytes that arrived on stdin, decoded here as UTF-8 and said back as code points in ASCII: this console's
            // code page decides nothing, and bytes that are not UTF-8 end the program instead of reading as something.
            // Said into the file named next, when there is one, for a caller that reads this program's stdout as
            // something else: a plugin host's caller reads it as an outcome.
            using var input = Console.OpenStandardInput();
            using var bytes = new MemoryStream();
            await input.CopyToAsync(bytes);
            var text = utf8.GetString(bytes.ToArray());
            var points = string.Join(' ', text.EnumerateRunes().Select(rune => rune.Value.ToString("X4", CultureInfo.InvariantCulture)));
            if (args.Length > 1)
            {
                await File.WriteAllTextAsync(args[1], points);
                return 0;
            }

            await Console.Out.WriteAsync(points);
            await Console.Out.FlushAsync();
            return 0;
        }

    case "record-launch" when args.Length > 1:
        {
            // Started where a plugin host would be: what it was handed — every argument, every variable of its
            // environment and its whole standard input — written to the file named, the input said again on stderr,
            // and nothing answered.
            var variables = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
            {
                variables[(string)entry.Key] = entry.Value as string ?? string.Empty;
            }

            var input = await Console.In.ReadToEndAsync();
            var launch = new Dictionary<string, object>
            {
                ["argv"] = handed,
                ["env"] = variables,
                ["stdin"] = input,
            };
            await File.WriteAllTextAsync(args[1], JsonSerializer.Serialize(launch), utf8);
            await Console.Error.WriteAsync(input);
            return 0;
        }

    case "echo-stdin":
        {
            // Its standard input said back on both of its outputs, character for character: whatever was lost on the
            // way in, or on the way back, shows as a difference from the text the caller sent.
            var text = await Console.In.ReadToEndAsync();
            await Console.Out.WriteAsync(text);
            await Console.Error.WriteAsync(text);
            return 0;
        }

    case "stdin-length":
        {
            var read = await Console.In.ReadToEndAsync();
            await Console.Out.WriteLineAsync(read.Length.ToString(CultureInfo.InvariantCulture));
            return 0;
        }

    case "stdout" when args.Length > 1:
        await Console.Out.WriteAsync(args[1]);
        await Console.Out.FlushAsync();
        return 0;

    case "--version":
    case "-v":
    case "-V":
    case "version":
        Record(handed);
        await Console.Out.WriteLineAsync("fake-cli 1.2.3");
        return 0;

    default:
        await Console.Error.WriteLineAsync("fake-cli: unknown behaviour");
        return UnknownBehaviour;
}

// This program again, with the standard handles it was given rather than pipes of its own: no redirection, so
// the new process inherits them, and no console of its own, so nothing replaces them.
static Process? StartSelf(params string[] arguments)
{
    var host = Environment.ProcessPath!;
    var info = new ProcessStartInfo(host) { UseShellExecute = false, CreateNoWindow = true };

    // Started through the muxer, the program is an argument rather than the executable.
    if (string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase))
    {
        info.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
    }

    foreach (var argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    return Process.Start(info);
}

// This process's own standard input, as the operating system handed it over. Windows only.
[DllImport("kernel32.dll", SetLastError = true)]
static extern IntPtr GetStdHandle(int standardHandle);

// A version check is the one thing this program does without being asked by a test: the reload runs it. Any
// variable whose name starts with the prefix names a file the run is appended to, so a test can prove exactly
// which executables were started, with which arguments, and from where.
static void Record(string[] args)
{
    foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
    {
        var name = entry.Key as string;
        var file = entry.Value as string;
        if (name is null || file is null || !name.StartsWith("FAKE_CLI_RECORD", StringComparison.Ordinal) || file.Length == 0)
        {
            continue;
        }

        File.AppendAllText(file, string.Create(
            CultureInfo.InvariantCulture,
            $"argv={string.Join(' ', args)} cwd={Environment.CurrentDirectory}{Environment.NewLine}"));
    }
}
