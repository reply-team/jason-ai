using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Jason.Cli.Tests.Plugins;

/// <summary>
/// A server on the loopback interface that a client asks for a secure connection, and that answers the handshake in one
/// of the ways a site or a network between can: with a certificate no machine trusts, in plain text, or by closing the
/// connection. It takes one connection. Offline by construction: nothing here leaves the machine.
/// </summary>
public sealed class LoopbackTls : IDisposable
{
    /// <summary>How the server answers the client's first bytes.</summary>
    public enum Answer
    {
        /// <summary>A handshake with a certificate it signed itself, which no machine's store holds.</summary>
        UntrustedCertificate,

        /// <summary>An HTTP answer in plain text, as a captive portal's page or a server that speaks no TLS gives.</summary>
        PlainText,

        /// <summary>The connection closed in the middle of the handshake, as a network that drops it does.</summary>
        Closed,
    }

    private readonly TcpListener _listener;
    private readonly Task _serving;

    public LoopbackTls(Answer answer)
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Address = new Uri(string.Create(CultureInfo.InvariantCulture, $"https://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/catalog.json"));
        _serving = Task.Run(() => ServeAsync(answer));
    }

    /// <summary>The address of the catalog it never serves.</summary>
    public Uri Address { get; }

    public void Dispose()
    {
        _listener.Stop();
        try
        {
            _serving.Wait(TimeSpan.FromSeconds(10));
        }
        catch (AggregateException)
        {
            // What the server met after the client gave up is no part of any test.
        }
    }

    private async Task ServeAsync(Answer answer)
    {
        using var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
        var stream = client.GetStream();
        switch (answer)
        {
            case Answer.UntrustedCertificate:
                using (var certificate = SelfSigned())
                using (var secure = new SslStream(stream))
                {
                    try
                    {
                        await secure.AuthenticateAsServerAsync(certificate).ConfigureAwait(false);
                    }
                    catch (Exception error) when (error is AuthenticationException or IOException)
                    {
                        // The client refuses the certificate, which is the point.
                    }
                }

                break;
            case Answer.PlainText:
                await ReadSomeAsync(stream).ConfigureAwait(false);
                await stream.WriteAsync("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray()).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
                break;
            case Answer.Closed:
                await ReadSomeAsync(stream).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>The client's first bytes, which open its handshake.</summary>
    private static async Task ReadSomeAsync(NetworkStream stream)
    {
        var buffer = new byte[4096];
        _ = await stream.ReadAtLeastAsync(buffer, 1, throwOnEndOfStream: false).ConfigureAwait(false);
    }

    /// <summary>A certificate for 127.0.0.1 that it signed itself, with its key, loaded as a server's is.</summary>
    private static X509Certificate2 SelfSigned()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), password: null);
    }
}
