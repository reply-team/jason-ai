using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// A stand-in for the part of Salesforce's REST API that the Salesforce plugin calls, on the loopback interface: it holds
/// contacts, leads and tasks, and answers the three requests in the shapes Salesforce's published reference gives them.
/// Where the reference says nothing, the shape is marked as unconfirmed here.
/// </summary>
/// <remarks>
/// Sources, read 2026-12-26 (REST API Developer Guide, SOQL and SOSL Reference, Object Reference):
/// composite https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/resources_composite_composite_post.htm,
/// https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/requests_composite.htm and
/// https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/resources_composite_subrequest_result.htm;
/// query https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/resources_query.htm and
/// https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/resources_queryall.htm;
/// create https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/dome_sobject_create.htm;
/// errors https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/errorcodes.htm;
/// escapes https://developer.salesforce.com/docs/atlas.en-us.soql_sosl.meta/soql_sosl/sforce_api_calls_soql_select_quotedstringescapes.htm;
/// task https://developer.salesforce.com/docs/atlas.en-us.object_reference.meta/object_reference/sforce_api_objects_task.htm;
/// lead https://developer.salesforce.com/docs/atlas.en-us.object_reference.meta/object_reference/sforce_api_objects_lead.htm;
/// client credentials: Salesforce's own public repository, the request in
/// https://github.com/forcedotcom/sf-skills/blob/main/skills/platform-models-api-configure/scripts/get-orgjwt.sh and the answer in
/// https://github.com/forcedotcom/sf-skills/blob/main/skills/external-diagram-mermaid-generate/assets/oauth/client-credentials.md.
/// Salesforce's help page of the flow is drawn by a script and was not read: the statuses of its refusals are unconfirmed here.
/// </remarks>
internal sealed partial class FakeSalesforce : IDisposable
{
    public const string Composite = "/services/data/v62.0/composite";
    public const string TokenEndpoint = "/services/oauth2/token";
    public const string CreateTask = "/services/data/v62.0/sobjects/Task";
    public const string CreateLead = "/services/data/v62.0/sobjects/Lead";

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly Lock _gate = new();
    private readonly List<Person> _people = [];
    private readonly List<TaskRecord> _tasks = [];
    private readonly string _token;
    private readonly Task _serving;
    private int _next;

    public FakeSalesforce(string token)
    {
        _token = token;
        const int Tries = 5;
        for (var attempt = 1; ; attempt++)
        {
            Port = LoopbackNtfy.FreePort();
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://{HostKey}/");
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

        /// <summary>The queries a composite request carries, decoded, by their reference id.</summary>
        public IReadOnlyDictionary<string, string> Queries => Json["compositeRequest"]!.AsArray().ToDictionary(
            entry => entry!["referenceId"]!.GetValue<string>(),
            entry => Uri.UnescapeDataString(entry!["url"]!.GetValue<string>().Split("?q=")[1]));
    }

    /// <summary>A contact or a lead: its id, its object's name, its address, whether it is a converted lead, and the body it was created from.</summary>
    public sealed record Person(string Id, string Kind, string Email, bool Converted, JsonObject? Created);

    /// <summary>A task: its id, the person it is on and the body it was created from.</summary>
    public sealed record TaskRecord(string Id, string WhoId, JsonObject Body, bool Deleted);

    /// <summary>An answer a row sets in place of the stand-in's own, or <see cref="Lost"/>.</summary>
    public sealed record Reply(int Status, string Body)
    {
        /// <summary>The connection is cut after the request was taken: the plugin is handed no answer, status 0.</summary>
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    public int Port { get; }

    /// <summary>The host as a grant names it.</summary>
    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

    public IReadOnlyList<Person> People
    {
        get
        {
            lock (_gate)
            {
                return [.. _people];
            }
        }
    }

    public IReadOnlyList<TaskRecord> Tasks
    {
        get
        {
            lock (_gate)
            {
                return [.. _tasks];
            }
        }
    }

    /// <summary>
    /// The answer for a request the row wants answered otherwise, or null for the stand-in's own. Where it is a 2xx or
    /// <see cref="Reply.Lost"/> the stand-in acts first, as Salesforce would have; any other status is answered without acting.
    /// </summary>
    public Func<Received, Reply?>? Override { get; set; }

    /// <summary>Whether the first page of a query says more records follow though it holds fewer than were asked, as the reference allows.</summary>
    public int? BatchSize { get; set; }

    /// <summary>The consumer key and secret the token endpoint takes.</summary>
    public (string Key, string Secret) Client { get; set; }

    /// <summary>A refusal of the token endpoint: <c>error</c> and <c>error_description</c>.</summary>
    public static Reply TokenError(int status, string error, string description = "salesforce words that stay with salesforce") =>
        new(status, new JsonObject { ["error"] = error, ["error_description"] = description }.ToJsonString());

    public string AddContact(string email) => Add("Contact", email, false, null);

    public string AddLead(string email, bool converted = false) => Add("Lead", email, converted, null);

    public string AddTask(string whoId, string subject, string? description, bool deleted = false)
    {
        lock (_gate)
        {
            var id = NextId("00T");
            _tasks.Add(new TaskRecord(id, whoId, new JsonObject { ["Subject"] = subject, ["Description"] = description }, deleted));
            return id;
        }
    }

    public static Reply Error(int status, string code, string message = "salesforce words that stay with salesforce") =>
        new(status, ErrorBody(code, message).ToJsonString());

    /// <summary>A composite answer, 200 as always, whose every query ended with this error.</summary>
    public static Reply InnerError(Received request, int status, string code) => new(200, new JsonObject
    {
        ["compositeResponse"] = new JsonArray([.. request.Queries.Keys.Select(name => (JsonNode)Result(name, status, ErrorBody(code, "salesforce words that stay with salesforce")))]),
    }.ToJsonString());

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

    private string Add(string kind, string email, bool converted, JsonObject? created)
    {
        lock (_gate)
        {
            var id = NextId(kind == "Contact" ? "003" : "00Q");
            _people.Add(new Person(id, kind, email, converted, created));
            return id;
        }
    }

    /// <summary>An id as Salesforce gives one: the object's three characters, then to eighteen; in the order they are made.</summary>
    private string NextId(string prefix) => prefix + (++_next).ToString("D12", CultureInfo.InvariantCulture) + "AAA";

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
                var headers = context.Request.Headers.AllKeys.Where(name => name is not null)
                    .ToDictionary(name => name!, name => context.Request.Headers[name] ?? string.Empty, StringComparer.OrdinalIgnoreCase);
                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync(_stopping.Token).ConfigureAwait(false);
                var received = new Received(context.Request.HttpMethod, context.Request.Url?.AbsolutePath ?? "/", context.Request.Url?.Query ?? string.Empty, headers, body);
                _requests.Enqueue(received);

                var reply = Override?.Invoke(received);
                if (reply is null || reply == Reply.Lost || reply.Status is >= 200 and < 300)
                {
                    var own = Answer(received);
                    if (reply == Reply.Lost)
                    {
                        LostAnswer.Cut(context.Response);
                        continue;
                    }

                    reply ??= own;
                }

                var bytes = Encoding.UTF8.GetBytes(reply.Body);
                context.Response.StatusCode = reply.Status;
                context.Response.ContentType = "application/json;charset=UTF-8";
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
        if ((request.Method, request.Path) == ("POST", TokenEndpoint))
        {
            var form = System.Web.HttpUtility.ParseQueryString(request.Body);
            return request.Headers.GetValueOrDefault("Content-Type") != "application/x-www-form-urlencoded" || form["grant_type"] != "client_credentials"
                ? TokenError(400, "unsupported_grant_type")
                : form["client_id"] != Client.Key ? TokenError(400, "invalid_client_id")
                : form["client_secret"] != Client.Secret ? TokenError(400, "invalid_client")
                : new Reply(200, new JsonObject { ["access_token"] = _token, ["instance_url"] = "https://acme.my.salesforce.com", ["token_type"] = "Bearer", ["issued_at"] = "1702123456789" }.ToJsonString());
        }

        if (!request.Headers.TryGetValue("Authorization", out var authorization) || authorization != "Bearer " + _token)
        {
            return Error(401, "INVALID_SESSION_ID");
        }

        return (request.Method, request.Path) switch
        {
            ("POST", Composite) => RunComposite(request.Json),
            ("POST", CreateTask) => MakeTask(request.Json),
            ("POST", CreateLead) => MakeLead(request.Json),
            _ => Error(404, "NOT_FOUND"),
        };
    }

    /// <summary>
    /// POST composite: up to 25 subrequests, at most 5 of them queries; "In either case, the top-level request returns HTTP
    /// 200 and includes responses for each subrequest", each with <c>body</c>, <c>httpHeaders</c>, <c>httpStatusCode</c> and
    /// <c>referenceId</c>. A subrequest's url "must start with /services/data/vXX.X/", its query string URL-encoded.
    /// </summary>
    private Reply RunComposite(JsonObject body)
    {
        var results = new JsonArray();
        foreach (var entry in body["compositeRequest"]!.AsArray())
        {
            var name = entry!["referenceId"]!.GetValue<string>();
            var match = SubrequestUrl().Match(entry["url"]!.GetValue<string>());
            results.Add(entry["method"]!.GetValue<string>() != "GET" || !match.Success
                ? Result(name, 400, ErrorBody("INVALID_REQUEST", "not understood"))
                : RunQuery(name, match.Groups["resource"].Value, Uri.UnescapeDataString(match.Groups["q"].Value)));
        }

        return new Reply(200, new JsonObject { ["compositeResponse"] = results }.ToJsonString());
    }

    /// <summary>
    /// The three queries the plugin makes, read strictly: any other is the reference's 400 MALFORMED_QUERY. The answer is
    /// <c>totalSize</c>, <c>done</c>, <c>nextRecordsUrl</c> where more follow, and <c>records</c> with <c>attributes</c>.
    /// </summary>
    private JsonObject RunQuery(string name, string resource, string soql)
    {
        lock (_gate)
        {
            if (resource == "query" && PersonQuery().Match(soql) is { Success: true } person
                && (person.Groups["open"].Success == (person.Groups["kind"].Value == "Lead")))
            {
                var email = Unescape(person.Groups["email"].Value);
                var found = _people
                    .Where(held => held.Kind == person.Groups["kind"].Value && !held.Converted && string.Equals(held.Email, email, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(held => held.Id, StringComparer.Ordinal).Take(1)
                    .Select(held => Record(held.Kind, held.Id)).ToArray();
                return Result(name, 200, Page(found, done: true));
            }

            if (resource == "queryAll" && TaskQuery().Match(soql) is { Success: true } task)
            {
                var limit = int.Parse(task.Groups["limit"].Value, CultureInfo.InvariantCulture);
                var after = task.Groups["after"].Value;
                var all = _tasks
                    .Where(held => held.WhoId == task.Groups["who"].Value && !held.Deleted && string.CompareOrdinal(held.Id, after) > 0
                        && held.Body["Subject"]!.GetValue<string>().StartsWith("Jason: ", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(held => held.Id, StringComparer.Ordinal).Take(limit).ToList();
                var page = all.Take(BatchSize ?? limit).Select(held =>
                {
                    var record = Record("Task", held.Id);
                    record["Description"] = held.Body["Description"]?.DeepClone();
                    return record;
                }).ToArray();
                return Result(name, 200, Page(page, done: page.Length == all.Count));
            }

            return Result(name, 400, ErrorBody("MALFORMED_QUERY", "not understood"));
        }
    }

    /// <summary>
    /// POST sobjects/Task: 201 and <c>id</c>, <c>errors</c>, <c>success</c>. Status is required; Subject takes 255 characters;
    /// ActivityDate is a date (task reference).
    /// </summary>
    private Reply MakeTask(JsonObject body)
    {
        lock (_gate)
        {
            if (!_people.Exists(held => held.Id == body["WhoId"]?.GetValue<string>())
                || body["Subject"]?.GetValue<string>() is not { Length: > 0 and <= 255 }
                || body["Status"]?.GetValue<string>() is not { Length: > 0 }
                || (body["ActivityDate"] is { } date && !DateOnly.TryParseExact(date.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
            {
                return Error(400, "INVALID_FIELD");
            }

            var id = NextId("00T");
            _tasks.Add(new TaskRecord(id, body["WhoId"]!.GetValue<string>(), body, false));
            return Made(id);
        }
    }

    /// <summary>POST sobjects/Lead: LastName, at most 80 characters, and Company are required (lead reference).</summary>
    private Reply MakeLead(JsonObject body) =>
        body["LastName"]?.GetValue<string>() is not { Length: > 0 and <= 80 } || body["Company"]?.GetValue<string>() is not { Length: > 0 and <= 255 }
            ? Error(400, "REQUIRED_FIELD_MISSING")
            : Made(Add("Lead", body["Email"]!.GetValue<string>(), false, body));

    private static Reply Made(string id) =>
        new(201, new JsonObject { ["id"] = id, ["errors"] = new JsonArray(), ["success"] = true }.ToJsonString());

    private static JsonObject Record(string kind, string id) => new()
    {
        ["attributes"] = new JsonObject { ["type"] = kind, ["url"] = $"/services/data/v62.0/sobjects/{kind}/{id}" },
        ["Id"] = id,
    };

    private static JsonObject Page(JsonObject[] records, bool done)
    {
        var page = new JsonObject { ["totalSize"] = records.Length, ["done"] = done, ["records"] = new JsonArray([.. records]) };
        if (!done)
        {
            page["nextRecordsUrl"] = "/services/data/v62.0/query/01g000000000001AAA-200";
        }

        return page;
    }

    private static JsonObject Result(string name, int status, JsonNode body) => new()
    {
        ["body"] = body,
        ["httpHeaders"] = new JsonObject(),
        ["httpStatusCode"] = status,
        ["referenceId"] = name,
    };

    private static JsonArray ErrorBody(string code, string message) => [new JsonObject { ["message"] = message, ["errorCode"] = code }];

    /// <summary>A quoted string's content as SOQL reads it, by the table of escape sequences.</summary>
    private static string Unescape(string quoted) => Escape().Replace(quoted, match => match.Groups["code"].Success
        ? ((char)int.Parse(match.Groups["code"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString()
        : match.Groups["one"].Value switch { "n" => "\n", "r" => "\r", "t" => "\t", "b" => "\b", "f" => "\f", var same => same });

    // What a quoted string may hold: no bare quote, no raw control character, and a backslash only before a sequence the table has.
    private const string Quoted = """(?:[^'"\\\x00-\x1f\x7f]|\\(?:[nrtbf"'\\]|u[0-9a-fA-F]{4}))*""";

    [GeneratedRegex(@"^/services/data/v62\.0/(?<resource>query|queryAll)\?q=(?<q>[A-Za-z0-9\-_.!~*'()%]+)$")]
    private static partial Regex SubrequestUrl();

    [GeneratedRegex("^SELECT Id FROM (?<kind>Contact|Lead) WHERE Email = '(?<email>" + Quoted + ")'(?<open> AND IsConverted = false)? ORDER BY Id LIMIT 1$")]
    private static partial Regex PersonQuery();

    [GeneratedRegex("^SELECT Id, Description FROM Task WHERE WhoId = '(?<who>[A-Za-z0-9]{18})' AND Subject LIKE 'Jason: %' AND IsDeleted = false(?: AND Id > '(?<after>[A-Za-z0-9]{18})')? ORDER BY Id LIMIT (?<limit>[0-9]+)$")]
    private static partial Regex TaskQuery();

    [GeneratedRegex(@"\\(?:u(?<code>[0-9a-fA-F]{4})|(?<one>.))")]
    private static partial Regex Escape();
}
