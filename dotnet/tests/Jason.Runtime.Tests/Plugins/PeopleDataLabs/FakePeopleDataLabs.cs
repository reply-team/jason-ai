using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.PeopleDataLabs;

/// <summary>
/// A stand-in for the part of People Data Labs' API the plugin calls, on the loopback interface: it holds people, runs the
/// query it is sent over them, charges one credit for each record it returns, and answers in the shapes the published
/// reference gives.
/// </summary>
/// <remarks>
/// Sources, read 2026-12-26: https://docs.peopledatalabs.com/docs/reference-person-search-api and its input and output pages,
/// https://docs.peopledatalabs.com/docs/errors, https://docs.peopledatalabs.com/docs/usage-limits (the credit headers),
/// https://docs.peopledatalabs.com/docs/reference-autocomplete-api and https://docs.peopledatalabs.com/docs/fields (a plan
/// without contact data answers true or false in place of an address or a number).
/// </remarks>
internal sealed class FakePeopleDataLabs : IDisposable
{
    private static readonly string[] Contacts = ["work_email", "mobile_phone", "phone_numbers"];

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly List<JsonObject> _people = [];
    private readonly Task _serving;

    public FakePeopleDataLabs()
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
        public JsonObject Json => JsonNode.Parse(Body)!.AsObject();

        public int Size => (int)Json["size"]!;
    }

    /// <summary>An answer a row sets in place of the stand-in's own, or <see cref="Lost"/>: the search is charged, and its answer never arrives.</summary>
    public sealed record Reply(int Status, string Body)
    {
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    public int Port { get; }

    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

    /// <summary>The credits spent: one for each record returned, the same one again included.</summary>
    public int Spent { get; private set; }

    /// <summary>The credits left, said in a header of each answer; none left refuses every search with 402.</summary>
    public int Remaining { get; set; } = 5000;

    /// <summary>Whether an answer says the credits left.</summary>
    public bool SaysCredits { get; set; } = true;

    /// <summary>Whether the plan is the free one, which gives no contact data.</summary>
    public bool Free { get; set; }

    /// <summary>The answer for a request the row wants answered otherwise, or null for the stand-in's own; the number is the request's, from 1.</summary>
    public Func<Received, int, Reply?>? Override { get; set; }

    /// <summary>A person with the fields of the reference's example record that the plugin reads; an empty address is made from the names.</summary>
    public FakePeopleDataLabs With(
        string id,
        string first,
        string last,
        string company,
        string title = "head of operations",
        string? email = "",
        string? phone = null,
        string country = "france",
        string industry = "computer software",
        string size = "51-200")
    {
        _people.Add(new JsonObject
        {
            ["id"] = id,
            ["first_name"] = first,
            ["last_name"] = last,
            ["job_title"] = title,
            ["job_title_levels"] = new JsonArray("director"),
            ["job_company_id"] = "company-" + company,
            ["job_company_name"] = company,
            ["job_company_website"] = company + ".example",
            ["job_company_size"] = size,
            ["job_company_industry"] = industry,
            ["location_name"] = "paris, ile-de-france, " + country,
            ["location_region"] = "ile-de-france",
            ["location_country"] = country,
            ["linkedin_url"] = "linkedin.com/in/" + id,
            ["work_email"] = email is { Length: 0 } ? id + "@" + company + ".example" : email,
            ["recommended_personal_email"] = id + "@personal.example",
            ["mobile_phone"] = phone,
            ["phone_numbers"] = phone is null ? null : new JsonArray(phone),
        });
        return this;
    }

    /// <summary>An error in the reference's shape: <c>status</c>, and <c>error</c> with its <c>type</c> and <c>message</c>.</summary>
    public static Reply Error(int status, string type, string message = "People Data Labs' own words") => new(
        status,
        new JsonObject { ["status"] = status, ["error"] = new JsonObject { ["type"] = type, ["message"] = message } }.ToJsonString());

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

                var reply = Override?.Invoke(received, _requests.Count);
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

                if (SaysCredits)
                {
                    context.Response.Headers["X-TotalLimit-Remaining"] = Remaining.ToString(CultureInfo.InvariantCulture);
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
        if (!request.Headers.TryGetValue("X-Api-Key", out var key) || key.Length == 0 || request.Query.Contains("api_key", StringComparison.Ordinal))
        {
            return Error(401, "authentication_error");
        }

        return (request.Method, request.Path) switch
        {
            ("POST", "/v5/person/search") => Search(request.Json),
            ("GET", "/v5/autocomplete") => Autocomplete(request.Query),
            _ => Error(405, "invalid_request_error"),
        };
    }

    private Reply Search(JsonObject body)
    {
        var size = (int)body["size"]!;
        if (size is < 1 or > 100)
        {
            return Error(400, "invalid_request_error");
        }

        if (Remaining <= 0)
        {
            return Error(402, "payment_required");
        }

        var matched = _people.Where(person => Matches(person, body["query"]!.AsObject())).ToList();
        if (matched.Count == 0)
        {
            return Error(404, "not_found", "No records were found matching your search");
        }

        var fields = ((string)body["data_include"]!).Split(',');
        var page = matched.Take(size).Select(person => Record(person, fields)).ToArray();
        Spent += page.Length;
        Remaining -= page.Length;
        return new Reply(200, new JsonObject
        {
            ["status"] = 200,
            ["data"] = new JsonArray(page),
            ["scroll_token"] = "1117$12.176522",
            ["total"] = matched.Count,
        }.ToJsonString());
    }

    private JsonNode Record(JsonObject person, string[] fields)
    {
        var record = new JsonObject();
        foreach (var field in fields)
        {
            record[field] = Free && Contacts.Contains(field) ? person[field] is not null : person[field]?.DeepClone();
        }

        return record;
    }

    private static Reply Autocomplete(string query)
    {
        var parameters = HttpUtility.ParseQueryString(query);
        string[] names = parameters["field"] switch
        {
            "industry" => ["computer software", "computer games", "computer software", "logistics and supply chain"],
            "all_location" => ["france", "france, texas, united states"],
            "website" => ["northwind.example", "developers.example/community"],
            "title" => ["head of operations"],
            _ => [],
        };
        var text = parameters["text"]!;
        var found = names.Where(name => name.StartsWith(text, StringComparison.Ordinal)).Take(int.Parse(parameters["size"]!, CultureInfo.InvariantCulture));
        return new Reply(200, new JsonObject
        {
            ["data"] = new JsonArray([.. found.Select(name => (JsonNode)new JsonObject { ["name"] = name, ["count"] = 7 })]),
            ["fields"] = new JsonArray(),
            ["status"] = 200,
        }.ToJsonString());
    }

    /// <summary>The Elasticsearch query types the plugin uses, each among those the reference accepts; any other throws.</summary>
    private static bool Matches(JsonObject person, JsonObject query)
    {
        var (type, body) = query.Single();
        switch (type)
        {
            case "match_all":
                return true;
            case "exists":
                return person[(string)body!["field"]!] is not null;
            case "term":
                var one = body!.AsObject().Single();
                return Values(person, one.Key).Contains((string)one.Value!);
            case "terms":
                var any = body!.AsObject().Single();
                return Values(person, any.Key).Intersect(any.Value!.AsArray().Select(value => (string)value!)).Any();
            case "match_phrase":
                var phrase = body!.AsObject().Single();
                Assert.Equal("job_title.text", phrase.Key);
                return (" " + (string?)person["job_title"] + " ").Contains(" " + (string)phrase.Value! + " ", StringComparison.Ordinal);
            case "bool":
                return Clauses(body!, "must").All(clause => Matches(person, clause))
                    && !Clauses(body!, "must_not").Any(clause => Matches(person, clause))
                    && (body!["should"] is null || Clauses(body, "should").Any(clause => Matches(person, clause)));
            default:
                throw new InvalidOperationException("The stand-in has no query type " + type);
        }
    }

    private static IEnumerable<JsonObject> Clauses(JsonNode body, string name) =>
        body[name] is JsonArray clauses ? clauses.Select(clause => clause!.AsObject()) : [];

    private static IEnumerable<string> Values(JsonObject person, string field) => person[field] switch
    {
        JsonArray many => many.Select(value => (string)value!),
        JsonValue one => [(string)one!],
        _ => [],
    };
}
