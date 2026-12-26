using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.Apollo;

/// <summary>
/// A stand-in for the part of Apollo's API the plugin calls, on the loopback interface: it holds people, names them for free
/// as the search does, reveals them for a credit each as the bulk enrichment does, and answers in the shapes the published
/// reference gives.
/// </summary>
/// <remarks>
/// Sources, read 2026-12-26: https://docs.apollo.io/reference/people-api-search, https://docs.apollo.io/reference/bulk-people-enrichment,
/// https://docs.apollo.io/reference/view-credit-usage-stats, https://docs.apollo.io/reference/status-codes and
/// https://docs.apollo.io/reference/error-codes.
/// </remarks>
internal sealed class FakeApollo : IDisposable
{
    public const string SearchPath = "/api/v1/mixed_people/api_search";
    public const string RevealPath = "/api/v1/people/bulk_match";
    public const string CreditsPath = "/api/v1/usage_stats/credit_usage_stats";

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly List<Person> _people = [];
    private readonly Task _serving;

    public FakeApollo()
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
    public sealed record Received(string Method, string Path, string Query, IReadOnlyDictionary<string, string> Headers, string Body)
    {
        public NameValueCollection Filters => HttpUtility.ParseQueryString(Query);

        /// <summary>The identifiers an enrichment names.</summary>
        public IReadOnlyList<string> Ids => [.. JsonNode.Parse(Body)!["details"]!.AsArray().Select(one => (string)one!["id"]!)];
    }

    /// <summary>An answer a row sets in place of the stand-in's own, or <see cref="Lost"/>: the request is served and charged, and its answer never arrives.</summary>
    public sealed record Reply(int Status, string Body)
    {
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    /// <summary>A person: what the search says of them, and what the enrichment gives.</summary>
    public sealed record Person(
        string Id, string First, string Last, string Company, string Title, string? Email, bool HasEmail, bool Matched, string OrganizationId);

    public int Port { get; }

    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

    public IReadOnlyList<Received> Searches => [.. _requests.Where(request => request.Path == SearchPath)];

    public IReadOnlyList<Received> Reveals => [.. _requests.Where(request => request.Path == RevealPath)];

    /// <summary>The credits spent: one for each person an enrichment matched, the same one again included.</summary>
    public int Spent { get; private set; }

    /// <summary>The credits left, as the usage endpoint says them.</summary>
    public int Remaining { get; set; } = 5000;

    /// <summary>The answer for a request the row wants answered otherwise, or null for the stand-in's own; the number is the request's among those of its path, from 1.</summary>
    public Func<Received, int, Reply?>? Override { get; set; }

    /// <summary>A person; an empty address is made from the names, and null is one the enrichment does not give.</summary>
    public FakeApollo With(
        string id,
        string first,
        string last,
        string company,
        string title = "Head of Operations",
        string? email = "",
        bool? hasEmail = null,
        bool matched = true,
        string? organizationId = null)
    {
        _people.Add(new Person(
            id, first, last, company, title, email is { Length: 0 } ? id + "@" + company + ".example" : email,
            hasEmail ?? email is not null, matched, organizationId ?? "org-" + company));
        return this;
    }

    /// <summary>An error in the shape of the reference: <c>error_details</c> with its <c>code</c> and <c>message</c>.</summary>
    public static Reply Error(int status, string code, string message = "Apollo's own words") => new(
        status,
        new JsonObject
        {
            ["error_details"] = new JsonObject
            {
                ["code"] = code, ["message"] = message, ["suggestions"] = new JsonArray(), ["context"] = new JsonObject(),
            },
        }.ToJsonString());

    /// <summary>The body of the free search's own answer to a query.</summary>
    public string SearchBody(string query) => Search(HttpUtility.ParseQueryString(query)).Body;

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
                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync(_stopping.Token).ConfigureAwait(false);
                var received = new Received(
                    context.Request.HttpMethod, context.Request.Url?.AbsolutePath ?? "/", context.Request.Url?.Query ?? string.Empty, headers, body);
                _requests.Enqueue(received);

                var reply = Override?.Invoke(received, _requests.Count(request => request.Path == received.Path));
                if (reply is null || reply == Reply.Lost)
                {
                    var own = Answer(received);
                    if (reply == Reply.Lost)
                    {
                        LostAnswer.Cut(context.Response);
                        continue;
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

    private Reply Answer(Received request)
    {
        if (!request.Headers.TryGetValue("x-api-key", out var key) || key.Length == 0)
        {
            return Error(401, "AUTH.AUTHENTICATION.CREDENTIALS_MISSING");
        }

        return (request.Method, request.Path) switch
        {
            ("POST", SearchPath) => Search(request.Filters),
            ("POST", RevealPath) => Reveal(request.Ids),
            ("POST", CreditsPath) => new Reply(200, new JsonObject
            {
                ["credit_usage_stats"] = new JsonObject
                {
                    ["lead_credit"] = new JsonObject { ["limit"] = 10000, ["consumed"] = 10000 - Remaining, ["left_over"] = Remaining },
                    ["direct_dial_credit"] = new JsonObject { ["limit"] = 0, ["consumed"] = 0, ["left_over"] = 0 },
                },
                ["current_credit_cycle"] = new JsonObject { ["start_date"] = null, ["end_date"] = null },
            }.ToJsonString()),
            _ => Error(403, "AUTH.AUTHORIZATION.ENDPOINT_NOT_PUBLIC"),
        };
    }

    /// <summary>The free search. It filters by title, company domain and email status alone; a test reads the other filters off the request.</summary>
    private Reply Search(NameValueCollection filters)
    {
        var titles = filters.GetValues("person_titles[]");
        var domains = filters.GetValues("q_organization_domains_list[]");
        var matched = _people.Where(person =>
            (titles is null || titles.Contains(person.Title, StringComparer.OrdinalIgnoreCase))
            && (domains is null || domains.Contains(person.Company + ".example"))
            && (filters["contact_email_status[]"] is null || person.Email is not null || person.HasEmail)).ToList();
        var (page, size) = (int.Parse(filters["page"]!, CultureInfo.InvariantCulture), int.Parse(filters["per_page"]!, CultureInfo.InvariantCulture));
        Assert.InRange(size, 1, 100);
        return new Reply(200, new JsonObject
        {
            ["total_entries"] = matched.Count,
            ["people"] = new JsonArray([.. matched.Skip((page - 1) * size).Take(size).Select(person => (JsonNode)new JsonObject
            {
                ["id"] = person.Id,
                ["first_name"] = person.First,
                ["last_name_obfuscated"] = person.Last[..2] + "***" + person.Last[^1],
                ["title"] = person.Title,
                ["last_refreshed_at"] = "2026-11-04T23:20:32.690+00:00",
                ["has_email"] = person.HasEmail,
                ["has_city"] = true,
                ["has_direct_phone"] = "Yes",
                ["organization"] = new JsonObject { ["name"] = person.Company, ["has_industry"] = true, ["has_employee_count"] = true },
            })]),
        }.ToJsonString());
    }

    private Reply Reveal(IReadOnlyList<string> ids)
    {
        if (ids.Count is < 1 or > 10)
        {
            return new Reply(400, """{"status":"failed","error_code":"RECORD_LIMIT_EXCEEDED","error_message":"cannot enrich more than 10 in a single request"}""");
        }

        var found = ids.Select(id => _people.Single(person => person.Id == id)).ToList();
        var charged = found.Count(person => person.Matched);
        Spent += charged;
        Remaining -= charged;
        return new Reply(200, new JsonObject
        {
            ["status"] = "success",
            ["error_code"] = null,
            ["total_requested_enrichments"] = ids.Count,
            ["unique_enriched_records"] = charged,
            ["missing_records"] = ids.Count - charged,
            ["credits_consumed"] = charged,
            ["matches"] = new JsonArray([.. found.Select(person => person.Matched ? Record(person) : null)]),
        }.ToJsonString());
    }

    private static JsonObject Record(Person person) => new()
    {
        ["id"] = person.Id,
        ["first_name"] = person.First,
        ["last_name"] = person.Last,
        ["name"] = person.First + " " + person.Last,
        ["linkedin_url"] = "http://www.linkedin.com/in/" + person.Id,
        ["title"] = person.Title,
        ["email_status"] = person.Email is null ? null : "verified",
        ["email"] = person.Email,
        ["organization_id"] = person.OrganizationId,
        ["employment_history"] = new JsonArray([.. Enumerable.Range(0, 8).Select(at => (JsonNode)new JsonObject
        {
            // As long as the reference's own entries, so that a whole record is about as long as a real one.
            ["_id"] = "66d8c632580636000195735f",
            ["created_at"] = null,
            ["current"] = at == 0,
            ["degree"] = null,
            ["description"] = null,
            ["emails"] = null,
            ["end_date"] = null,
            ["grade_level"] = null,
            ["kind"] = null,
            ["major"] = null,
            ["organization_id"] = "5e66b6381e05b4008c8331b8",
            ["organization_name"] = person.Company,
            ["raw_address"] = null,
            ["start_date"] = "2016-01-01",
            ["title"] = person.Title,
            ["updated_at"] = null,
            ["id"] = "66d8c632580636000195735f",
            ["key"] = "66d8c632580636000195735f",
        })]),
        ["state"] = "Ile-de-France",
        ["city"] = "Paris",
        ["country"] = "France",
        ["organization"] = new JsonObject
        {
            ["id"] = person.OrganizationId,
            ["name"] = person.Company,
            ["primary_domain"] = person.Company + ".example",
            ["industry"] = "information technology & services",
            ["estimated_num_employees"] = 160,
            ["keywords"] = Keywords(),
        },
        ["account"] = new JsonObject { ["id"] = "account-1", ["owner_id"] = "workspace-owner", ["keywords"] = Keywords() },
        ["revealed_for_current_team"] = true,
    };

    private static JsonArray Keywords() =>
        new([.. Enumerable.Range(0, 60).Select(at => (JsonNode)("predictive analytics " + at.ToString(CultureInfo.InvariantCulture)))]);
}
