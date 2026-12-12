using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// A role run by an agent host that confines its commands to a network proxy of its own (the Codex CLI does) reaches the
/// runtime only through that proxy, which the host names in the environment's <c>http_proxy</c>. The CLI's HTTP client
/// takes the environment's proxy on purpose where it is on this machine's loopback, as the host's own is, so a call with
/// that variable set goes to the proxy, with the runtime's address as its target, and not to the address itself. The proof
/// of the Codex host rests on it, and a change that turns the proxy off takes every such role's call home away. A proxy
/// named anywhere else is not taken, since it could never reach the runtime's loopback address: the call goes straight to
/// the runtime.
/// </summary>
public class CallHomeThroughProxyTests
{
    [Fact]
    public async Task A_command_whose_environment_names_a_proxy_calls_the_runtime_through_it()
    {
        using var tree = new TempTree();
        var data = tree.NewDirectory("data");
        var paths = new JasonPaths(data);

        // Nothing listens at the runtime's address: the call is answered only if it goes where the environment says.
        var absent = FreePort();
        Directory.CreateDirectory(paths.RunDirectory);
        File.WriteAllText(
            paths.DescriptorFile,
            JsonSerializer.Serialize(
                new RuntimeDescriptor("1", "0.0.0", "rt_stand_in", Environment.ProcessId, $"http://127.0.0.1:{absent}", "a-token", DateTimeOffset.UtcNow),
                JasonJson.Options));

        using var proxy = new TcpListener(IPAddress.Loopback, 0);
        proxy.Start();
        var asked = AnswerOnce(proxy, TestContext.Current.CancellationToken);

        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "jason.dll"), "workitem", "get", "wi_none" },
        };
        TestRuntimeEnvironment.Offline(start.Environment, data);
        foreach (var name in new[] { "no_proxy", "NO_PROXY", "all_proxy", "ALL_PROXY", "HTTP_PROXY", "https_proxy", "HTTPS_PROXY" })
        {
            start.Environment.Remove(name);
        }

        start.Environment["http_proxy"] = $"http://127.0.0.1:{((IPEndPoint)proxy.LocalEndpoint).Port}";

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        // The proxy's answer is the runtime's own refusal, which a command ends with 1; no proxy would end it with 3.
        var said = $"exit {process.ExitCode}: {await output}{await error}";
        Assert.True(process.ExitCode == 1, said);
        Assert.StartsWith($"POST http://127.0.0.1:{absent}/v1/workitem.get ", await asked, StringComparison.Ordinal);
    }

    /// <summary>
    /// A proxy the environment names somewhere other than this machine's loopback is not taken: the runtime's address is
    /// this machine's own, which no proxy elsewhere could reach. The call goes straight to the runtime, so its request line
    /// names the path alone, as a request no proxy carried does. The proxy named here is an address set aside for
    /// documentation, which no machine has.
    /// </summary>
    [Fact]
    public async Task A_proxy_the_environment_names_off_loopback_is_not_taken_and_the_call_goes_straight_to_the_runtime()
    {
        using var tree = new TempTree();
        var data = tree.NewDirectory("data");
        var paths = new JasonPaths(data);

        // The runtime's stand-in, on loopback: the call is answered only if it comes here.
        using var runtime = new TcpListener(IPAddress.Loopback, 0);
        runtime.Start();
        var port = ((IPEndPoint)runtime.LocalEndpoint).Port;
        Directory.CreateDirectory(paths.RunDirectory);
        File.WriteAllText(
            paths.DescriptorFile,
            JsonSerializer.Serialize(
                new RuntimeDescriptor("1", "0.0.0", "rt_stand_in", Environment.ProcessId, $"http://127.0.0.1:{port}", "a-token", DateTimeOffset.UtcNow),
                JasonJson.Options));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var asked = AnswerOnce(runtime, stop.Token);

        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "jason.dll"), "workitem", "get", "wi_none" },
        };
        TestRuntimeEnvironment.Offline(start.Environment, data);
        foreach (var name in new[] { "no_proxy", "NO_PROXY", "https_proxy", "HTTPS_PROXY" })
        {
            start.Environment.Remove(name);
        }

        foreach (var name in new[] { "http_proxy", "HTTP_PROXY", "all_proxy", "ALL_PROXY" })
        {
            start.Environment[name] = "http://192.0.2.1:9";
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        var said = $"exit {process.ExitCode}: {await output}{await error}";
        var reached = asked.IsCompletedSuccessfully;
        await stop.CancelAsync();
        await Task.WhenAny(asked);

        // The runtime's own refusal of a work item it does not hold ends the command with 1; a call that never reached it, 3.
        Assert.True(reached, $"The runtime was never asked. {said}");
        Assert.True(process.ExitCode == 1, said);
        Assert.StartsWith("POST /v1/workitem.get ", await asked, StringComparison.Ordinal);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>Takes one request and answers it as the runtime would refuse a work item it does not hold; returns its request line.</summary>
    private static async Task<string> AnswerOnce(TcpListener listener, CancellationToken cancellation)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellation);
        await using var stream = client.GetStream();
        var received = new StringBuilder();
        var buffer = new byte[4096];
        while (!received.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, cancellation);
            if (read == 0)
            {
                break;
            }

            received.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        const string Body = """{"error":{"code":"not_found","message":"There is no such work item.","retryable":false}}""";
        var answer = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 404 Not Found\r\nContent-Type: application/json\r\nContent-Length: {Body.Length}\r\nConnection: close\r\n\r\n{Body}");
        await stream.WriteAsync(answer, cancellation);
        return received.ToString().Split("\r\n")[0];
    }
}
