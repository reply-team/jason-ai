using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// A forward proxy on this machine's loopback that passes every request on and says where each one was going: the
/// stand-in for a company's proxy in an agent host's environment. What it records is the host and the port a request was
/// sent to, as a client names them to a proxy, and never what the request held. A name given to it as an alias is passed
/// on to the address it stands for, so that a client can be given an address that resolves nowhere and reaches its server
/// by this proxy alone.
/// </summary>
internal sealed class RecordingProxy : IDisposable
{
    private static readonly byte[] EndOfHead = "\r\n\r\n"u8.ToArray();

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopped = new();
    private readonly List<string> targets = [];

    private readonly IReadOnlyDictionary<string, string> aliases;

    /// <param name="aliases">Host names this proxy passes on to the host each stands for; the port is kept.</param>
    public RecordingProxy(IReadOnlyDictionary<string, string>? aliases = null)
    {
        this.aliases = aliases ?? new Dictionary<string, string>();
        listener.Start();
        _ = Task.Run(AcceptAsync);
    }

    /// <summary>The address a client names this proxy by.</summary>
    public string Address => $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";

    /// <summary>The <c>host:port</c> of each request it was given, in the order they came.</summary>
    public IReadOnlyList<string> Targets
    {
        get
        {
            lock (targets)
            {
                return [.. targets];
            }
        }
    }

    public void Dispose()
    {
        stopped.Cancel();
        listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!stopped.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stopped.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            var from = client.GetStream();
            var (head, rest) = await ReadHeadAsync(from);
            var lines = head.Split("\r\n");
            var request = lines[0].Split(' ');
            var connect = request[0] == "CONNECT";
            string host;
            int port;
            if (connect)
            {
                var at = request[1].LastIndexOf(':');
                (host, port) = (request[1][..at], int.Parse(request[1][(at + 1)..]));
            }
            else
            {
                var uri = new Uri(request[1]);
                (host, port) = (uri.Host, uri.Port);
            }

            lock (targets)
            {
                targets.Add($"{host}:{port}");
            }

            var stands = aliases.GetValueOrDefault(host, host);
            using var upstream = new TcpClient();
            await upstream.ConnectAsync(stands, port, stopped.Token);
            var to = upstream.GetStream();
            if (connect)
            {
                await from.WriteAsync("HTTP/1.1 200 Connection Established\r\n\r\n"u8.ToArray(), stopped.Token);
            }
            else
            {
                // Origin form, and one request to a connection: the answer ends with the connection.
                var forwarded = new List<string> { $"{request[0]} {new Uri(request[1]).PathAndQuery} HTTP/1.1" };
                forwarded.AddRange(lines.Skip(1).Where(line =>
                    !line.StartsWith("Proxy-Connection:", StringComparison.OrdinalIgnoreCase)
                    && !line.StartsWith("Connection:", StringComparison.OrdinalIgnoreCase)
                    && line.Length > 0)
                    .Select(line => line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase) ? $"Host: {stands}:{port}" : line));
                forwarded.Add("Connection: close");
                await to.WriteAsync(Encoding.ASCII.GetBytes(string.Join("\r\n", forwarded) + "\r\n\r\n"), stopped.Token);
            }

            await to.WriteAsync(rest, stopped.Token);
            await Task.WhenAny(from.CopyToAsync(to, stopped.Token), to.CopyToAsync(from, stopped.Token));
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException or FormatException or UriFormatException or IndexOutOfRangeException)
        {
            // A client that went away, or said something that is no request: nothing to pass on.
        }
    }

    /// <summary>The head of a request, and what was read past it.</summary>
    private async Task<(string Head, byte[] Leftover)> ReadHeadAsync(NetworkStream stream)
    {
        var received = new List<byte>();
        var buffer = new byte[4096];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, stopped.Token);
            if (read == 0)
            {
                throw new IOException("The client closed before it finished its request.");
            }

            received.AddRange(buffer.AsSpan(0, read).ToArray());
            var end = received.ToArray().AsSpan().IndexOf(EndOfHead);
            if (end >= 0)
            {
                var all = received.ToArray();
                return (Encoding.ASCII.GetString(all, 0, end), all[(end + EndOfHead.Length)..]);
            }
        }
    }
}
