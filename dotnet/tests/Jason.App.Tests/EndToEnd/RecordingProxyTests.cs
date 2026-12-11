using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// The proof's stand-in for a company's proxy passes on what it is asked and says where it was going; a proof that rests
/// on it holds it to that first.
/// </summary>
public class RecordingProxyTests
{
    [Fact]
    public async Task A_request_is_passed_on_and_its_target_is_recorded()
    {
        using var target = new TcpListener(IPAddress.Loopback, 0);
        target.Start();
        var port = ((IPEndPoint)target.LocalEndpoint).Port;
        var served = Task.Run(async () =>
        {
            using var client = await target.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
            var stream = client.GetStream();
            var buffer = new byte[4096];
            var said = new StringBuilder();
            while (!said.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                said.Append(Encoding.ASCII.GetString(buffer, 0, await stream.ReadAsync(buffer, TestContext.Current.CancellationToken)));
            }

            await stream.WriteAsync(
                Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"),
                TestContext.Current.CancellationToken);
            return said.ToString().Split("\r\n")[0];
        }, TestContext.Current.CancellationToken);

        using var proxy = new RecordingProxy();
        using var http = new HttpClient(new SocketsHttpHandler { Proxy = new WebProxy(proxy.Address), UseProxy = true });
        var answer = await http.GetStringAsync($"http://127.0.0.1:{port}/a/path?q=1", TestContext.Current.CancellationToken);

        Assert.Equal("ok", answer);
        Assert.Equal("GET /a/path?q=1 HTTP/1.1", await served);
        Assert.Equal([$"127.0.0.1:{port}"], proxy.Targets);
    }

    /// <summary>A name that resolves nowhere, given as an alias, is reached through the proxy alone, and is recorded as named.</summary>
    [Fact]
    public async Task A_name_given_as_an_alias_is_passed_on_to_the_host_it_stands_for()
    {
        using var target = new TcpListener(IPAddress.Loopback, 0);
        target.Start();
        var port = ((IPEndPoint)target.LocalEndpoint).Port;
        var served = Task.Run(async () =>
        {
            using var client = await target.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
            var stream = client.GetStream();
            var buffer = new byte[4096];
            var said = new StringBuilder();
            while (!said.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                said.Append(Encoding.ASCII.GetString(buffer, 0, await stream.ReadAsync(buffer, TestContext.Current.CancellationToken)));
            }

            await stream.WriteAsync(
                Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"),
                TestContext.Current.CancellationToken);
            return said.ToString();
        }, TestContext.Current.CancellationToken);

        using var proxy = new RecordingProxy(new Dictionary<string, string> { ["model.invalid"] = "127.0.0.1" });
        using var http = new HttpClient(new SocketsHttpHandler { Proxy = new WebProxy(proxy.Address), UseProxy = true });
        var answer = await http.GetStringAsync($"http://model.invalid:{port}/v1/models", TestContext.Current.CancellationToken);

        Assert.Equal("ok", answer);
        Assert.Contains($"Host: 127.0.0.1:{port}", await served, StringComparison.Ordinal);
        Assert.Equal([$"model.invalid:{port}"], proxy.Targets);
    }

    [Fact]
    public async Task A_tunnel_is_opened_and_its_target_is_recorded()
    {
        using var target = new TcpListener(IPAddress.Loopback, 0);
        target.Start();
        var port = ((IPEndPoint)target.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            using var client = await target.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
            await client.GetStream().WriteAsync("hello"u8.ToArray(), TestContext.Current.CancellationToken);
        }, TestContext.Current.CancellationToken);

        using var proxy = new RecordingProxy();
        using var client = new TcpClient();
        await client.ConnectAsync(new Uri(proxy.Address).Host, new Uri(proxy.Address).Port, TestContext.Current.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"CONNECT 127.0.0.1:{port} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n"), TestContext.Current.CancellationToken);
        var read = new List<byte>();
        var buffer = new byte[256];
        while (!Encoding.ASCII.GetString([.. read]).EndsWith("hello", StringComparison.Ordinal))
        {
            var count = await stream.ReadAsync(buffer, TestContext.Current.CancellationToken);
            Assert.NotEqual(0, count);
            read.AddRange(buffer.AsSpan(0, count).ToArray());
        }

        Assert.StartsWith("HTTP/1.1 200", Encoding.ASCII.GetString([.. read]), StringComparison.Ordinal);
        Assert.Equal([$"127.0.0.1:{port}"], proxy.Targets);
    }
}
