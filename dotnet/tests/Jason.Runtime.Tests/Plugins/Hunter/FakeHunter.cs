using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.Hunter;

/// <summary>
/// A stand-in for the part of Hunter's API the Hunter plugin calls, on the loopback interface: it holds people by company
/// domain and an account's credits, and answers the three requests in the shapes Hunter's published reference gives them.
/// </summary>
/// <remarks>
/// Source, read 2026-12-26: https://hunter.io/api-documentation/v2, its sections on authentication, errors, Domain Search,
/// Email Count and Account Information. A repeat of the same search in the same billing period costs nothing (its section on
/// the structure of an answer, <c>X-Credits-Used</c>).
/// </remarks>
internal sealed class FakeHunter : IDisposable
{
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly Dictionary<string, List<JsonObject>> _people = new(StringComparer.Ordinal);
    private readonly HashSet<string> _paid = new(StringComparer.Ordinal);
    private readonly Task _serving;

    public FakeHunter()
    {
        const int Tries = 5;
        for (var attempt = 1; ; attempt++)
        {
            Port = LoopbackNtfy.FreePort();
            var listener = new HttpListener();
            listener.Prefixes.Add(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{Port}/"));
            try
            {
                listener.Start();
                _listener = listener;
                break;
            }
            catch (HttpListenerException) when (attempt < Tries)
            {
                listener.Close();
            }
        }

        _serving = Task.Run(ServeAsync);
    }

    /// <summary>One request as the stand-in saw it.</summary>
    public sealed record Received(string Path, string Query, IReadOnlyDictionary<string, string> Headers)
    {
        public NameValueCollection Parameters => HttpUtility.ParseQueryString(Query);
    }

    /// <summary>An answer a row sets in place of the stand-in's own, or <see cref="Lost"/>: Hunter acts, and its answer never arrives.</summary>
    public sealed record Reply(int Status, string Body)
    {
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    public int Port { get; }

    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

    /// <summary>The credits spent: one for each ten addresses returned, rounded up, and none for the same request again.</summary>
    public int Spent { get; private set; }

    /// <summary>The credits left, answered by <c>/account</c>.</summary>
    public double Remaining { get; set; } = 50;

    /// <summary>Whether the team has one pool of credits, or searches and verifications counted apart.</summary>
    public bool OnePool { get; set; } = true;

    /// <summary>Whether the account is on the free plan, which refuses a limit and an offset that pass ten together.</summary>
    public bool Free { get; set; }

    /// <summary>The day the billing period ends, as <c>/account</c> says it.</summary>
    public string ResetDate { get; set; } = DateTime.UtcNow.AddDays(15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The answer for a request the row wants answered otherwise, or null for the stand-in's own; the number is the request's, from 1.</summary>
    public Func<Received, int, Reply?>? Override { get; set; }

    /// <summary>A person Hunter knows at the domain, shaped as the reference's example of an address.</summary>
    public FakeHunter With(
        string domain,
        string local,
        string first,
        string last,
        string title = "Head of Operations",
        string department = "operations",
        string? linkedin = null,
        string? phone = null,
        int sources = 1)
    {
        if (!_people.TryGetValue(domain, out var people))
        {
            _people[domain] = people = [];
        }

        var seen = Enumerable.Range(0, sources).Select(at => (JsonNode)new JsonObject
        {
            ["domain"] = "blog.example",
            ["uri"] = "http://blog.example/2015/07/a-title-as-long-as-the-titles-of-real-pages-are/" + at.ToString(CultureInfo.InvariantCulture),
            ["extracted_on"] = "2015-07-29",
            ["last_seen_on"] = "2017-07-01",
            ["still_on_page"] = true,
        });
        people.Add(new JsonObject
        {
            ["value"] = local + "@" + domain,
            ["type"] = "personal",
            ["provenance"] = "found",
            ["confidence"] = 92,
            ["sources"] = new JsonArray([.. seen]),
            ["first_name"] = first,
            ["last_name"] = last,
            ["position"] = title,
            ["position_raw"] = title,
            ["seniority"] = "senior",
            ["department"] = department,
            ["decision_maker"] = false,
            ["linkedin"] = linkedin,
            ["twitter"] = null,
            ["phone_number"] = phone,
            ["verification"] = new JsonObject { ["date"] = "2019-12-06", ["status"] = "valid" },
        });
        return this;
    }

    /// <summary>An error in the shape of the reference's example: <c>errors</c>, each an <c>id</c>, a <c>code</c> and <c>details</c>.</summary>
    public static Reply Error(int status, string id, string details = "Hunter's own words") => new(
        status,
        new JsonObject { ["errors"] = new JsonArray(new JsonObject { ["id"] = id, ["code"] = status, ["details"] = details }) }.ToJsonString());

    public void Dispose()
    {
        _stopping.Cancel();
        _listener.Close();
        try
        {
            _serving.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The listener was closed under it; that is how this server stops.
        }

        _stopping.Dispose();
    }

    private async Task ServeAsync()
    {
        while (!_stopping.IsCancellationRequested)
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
                var received = new Received(context.Request.Url?.AbsolutePath ?? "/", context.Request.Url?.Query ?? string.Empty, headers);
                _requests.Enqueue(received);

                var reply = Override?.Invoke(received, _requests.Count);
                if (reply is null || reply == Reply.Lost)
                {
                    var own = Answer(received, out var credits);
                    if (reply == Reply.Lost)
                    {
                        LostAnswer.Cut(context.Response);
                        continue;
                    }

                    if (credits is { } used)
                    {
                        context.Response.Headers["X-Credits-Used"] = used.ToString(CultureInfo.InvariantCulture);
                        context.Response.Headers["X-Credits-Unit"] = "credit";
                    }

                    reply = own;
                }

                var bytes = Encoding.UTF8.GetBytes(reply.Body);
                context.Response.StatusCode = reply.Status;
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes, _stopping.Token).ConfigureAwait(false);
                context.Response.Close();
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException or OperationCanceledException)
            {
                // The client went away mid-answer; the test it belongs to has what it needed.
            }
        }
    }

    private Reply Answer(Received request, out int? credits)
    {
        credits = null;
        if (!request.Headers.TryGetValue("X-API-KEY", out var key) || key.Length == 0 || request.Parameters["api_key"] is not null)
        {
            return Error(401, "authentication_failed");
        }

        return request.Path switch
        {
            "/v2/account" => Account(),
            "/v2/email-count" => EmailCount(request.Parameters),
            "/v2/domain-search" => DomainSearch(request, out credits),
            _ => Error(404, "not_found"),
        };
    }

    private Reply Account()
    {
        var requests = new JsonObject
        {
            ["searches"] = new JsonObject { ["used"] = 0, ["available"] = 50, ["remaining"] = Math.Floor(Remaining) },
            ["verifications"] = new JsonObject { ["used"] = 0, ["available"] = 100, ["remaining"] = 100 },
        };
        if (OnePool)
        {
            requests["credits"] = new JsonObject { ["used"] = 0, ["available"] = 50.0, ["remaining"] = Remaining };
        }

        return Ok(new JsonObject { ["email"] = "owner@account.example", ["plan_name"] = "Growth", ["reset_date"] = ResetDate, ["requests"] = requests });
    }

    private Reply EmailCount(NameValueCollection query)
    {
        var held = _people.GetValueOrDefault(query["domain"]!) ?? [];
        return Ok(new JsonObject
        {
            ["total"] = held.Count + 3,
            ["personal_emails"] = held.Count,
            ["generic_emails"] = 3,
            ["department"] = new JsonObject
            {
                ["operations"] = held.Count(person => (string?)person["department"] == "operations"),
                ["finance & accounting"] = held.Count(person => (string?)person["department"] == "finance"),
            },
            ["seniority"] = new JsonObject { ["junior"] = 0, ["senior"] = held.Count, ["executive"] = 0 },
        });
    }

    private Reply DomainSearch(Received request, out int? credits)
    {
        credits = null;
        var domain = request.Parameters["domain"]!;
        var limit = int.Parse(request.Parameters["limit"]!, CultureInfo.InvariantCulture);
        if (limit is < 1 or > 100 || (Free && limit > 10))
        {
            return Error(400, "pagination_error");
        }

        var held = _people.GetValueOrDefault(domain);
        var page = (held ?? []).Take(limit).Select(person => person.DeepClone()).ToArray();
        credits = page.Length > 0 && _paid.Add(request.Query) ? (page.Length + 9) / 10 : 0;
        Spent += credits.Value;
        return Ok(
            new JsonObject
            {
                ["domain"] = held is null ? null : domain,
                ["accept_all"] = true,
                ["organization"] = held is null ? null : "Company of " + domain,
                ["emails"] = new JsonArray(page),
            },
            new JsonObject { ["results"] = held?.Count ?? 0, ["results_approximate"] = false, ["limit"] = limit, ["offset"] = 0 });
    }

    private static Reply Ok(JsonObject data, JsonObject? meta = null) =>
        new(200, new JsonObject { ["data"] = data, ["meta"] = meta ?? new JsonObject() }.ToJsonString());
}
