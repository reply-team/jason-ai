using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;

namespace Jason.Runtime.Tests.Notifications;

/// <summary>
/// A Matrix homeserver on the loopback interface, as far as the Matrix plugin can tell: it answers the question about the
/// room's encryption and the message each with what the test set, and records both requests. Unless a test says otherwise
/// the room is unencrypted and the message is taken.
/// </summary>
internal sealed class LoopbackHomeserver : IDisposable
{
    public const string EventId = "$YUwRidLecu:example.com";

    private readonly HttpListener _listener;
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly Task _serving;

    public LoopbackHomeserver()
    {
        // A port found free can be taken before the listener binds it, so a failed start is tried again on another.
        const int Tries = 5;
        for (var attempt = 1; ; attempt++)
        {
            HostKey = string.Create(CultureInfo.InvariantCulture, $"localhost:{LoopbackNtfy.FreePort()}");
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://{HostKey}/");
            try
            {
                _listener.Start();
                break;
            }
            catch (HttpListenerException) when (attempt < Tries)
            {
                _listener.Close();
            }
        }

        _serving = Task.Run(ServeAsync);
    }

    /// <summary>One request: the method, the target as it came on the wire, the headers and the body.</summary>
    public sealed record Received(string Method, string Target, IReadOnlyDictionary<string, string> Headers, string Body);

    /// <summary>An answer, or, when <see cref="Lost"/>, a connection closed with the request taken and nothing said.</summary>
    public sealed record Answer(int Status, string Body, string? RetryAfter = null, bool Lost = false);

    /// <summary>The host and port, as a grant names them.</summary>
    public string HostKey { get; }

    /// <summary>The address, as the homeserver setting names it.</summary>
    public string Address => $"http://{HostKey}";

    public IReadOnlyList<Received> Requests => [.. _requests];

    /// <summary>What the question about <c>m.room.encryption</c> is answered: by default, that the room has no such state.</summary>
    public Answer Encryption { get; set; } = new(404, """{"errcode":"M_NOT_FOUND","error":"Event not found."}""");

    /// <summary>What the message is answered: by default, its event id.</summary>
    public Answer Send { get; set; } = new(200, $$"""{"event_id":"{{EventId}}"}""");

    public void Dispose()
    {
        _listener.Close();
        _serving.Wait(TimeSpan.FromSeconds(5));
    }

    private async Task ServeAsync()
    {
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            try
            {
                var headers = context.Request.Headers.AllKeys.OfType<string>()
                    .ToDictionary(name => name, name => context.Request.Headers[name] ?? string.Empty, StringComparer.OrdinalIgnoreCase);
                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync().ConfigureAwait(false);
                _requests.Enqueue(new Received(context.Request.HttpMethod, context.Request.RawUrl ?? string.Empty, headers, body));

                var answer = context.Request.HttpMethod == "GET" ? Encryption : Send;
                if (answer.Lost)
                {
                    context.Response.Abort();
                    continue;
                }

                context.Response.StatusCode = answer.Status;
                context.Response.ContentType = "application/json";
                if (answer.RetryAfter is not null)
                {
                    context.Response.AddHeader("Retry-After", answer.RetryAfter);
                }

                var bytes = Encoding.UTF8.GetBytes(answer.Body);
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                context.Response.Close();
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException)
            {
                // The client went away mid-answer; the test it belongs to has what it needed.
            }
        }
    }
}
