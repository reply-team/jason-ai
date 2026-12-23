using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// A stand-in for the part of Pipedrive's API that the Pipedrive plugin calls, on the loopback interface: it holds persons
/// and notes, and answers the five exchanges in the shapes Pipedrive's published reference gives them. Each answer names its
/// source. Where the reference says nothing, the shape is marked as unconfirmed here, and the plugin is written to read only
/// what the reference does say.
/// </summary>
/// <remarks>
/// Sources, read 2026-12-20:
/// authentication https://pipedrive.readme.io/docs/core-api-concepts-authentication;
/// requests https://pipedrive.readme.io/docs/core-api-concepts-requests;
/// rate limits https://pipedrive.readme.io/docs/core-api-concepts-rate-limiting;
/// status codes https://pipedrive.readme.io/docs/core-api-concepts-http-status-codes;
/// pagination https://pipedrive.readme.io/docs/core-api-concepts-pagination;
/// persons (search, list and add, version 2) https://developers.pipedrive.com/docs/api/v1/Persons and its OpenAPI file
/// https://developers.pipedrive.com/docs/api/v1/openapi-v2.yaml (path /persons, GET: <c>sort_by</c>, <c>sort_direction</c>,
/// <c>limit</c>, and the answer's <c>data[].emails</c> as objects of value, primary and label);
/// notes (list and add, version 1) https://developers.pipedrive.com/docs/api/v1/Notes.
/// </remarks>
internal sealed class FakePipedrive : IDisposable
{
    private const string Stamp = "2026-12-20 09:00:00";

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly Lock _gate = new();
    private readonly List<Person> _persons = [];
    private readonly List<Note> _notes = [];
    private readonly Task _serving;
    private int _next = 500;

    public FakePipedrive()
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

    /// <summary>One request as the stand-in saw it: the method, the path, the query, every header and the body.</summary>
    public sealed record Received(string Method, string Path, string Query, IReadOnlyDictionary<string, string> Headers, string Body)
    {
        public JsonObject Json => JsonNode.Parse(Body)!.AsObject();

        /// <summary>The query's parameters, decoded.</summary>
        public NameValueCollection Parameters => HttpUtility.ParseQueryString(Query);
    }

    /// <summary>
    /// A person as Pipedrive holds it: its id, its name and its email addresses, whether the search does not show it yet
    /// (<paramref name="SearchLags"/>), whether the list does not show it yet (<paramref name="ListLags"/>), and whether it
    /// is deleted.
    /// </summary>
    public sealed record Person(int Id, string Name, IReadOnlyList<string> Emails, JsonObject Created, bool SearchLags = false, bool ListLags = false, bool Deleted = false);

    /// <summary>A note as Pipedrive holds it: its id, the person it is on, its add_time and its HTML content.</summary>
    public sealed record Note(int Id, int PersonId, string AddTime, string Content);

    /// <summary>An answer a row sets in place of the stand-in's own: a status, a body and its type, or <see cref="Lost"/>.</summary>
    public sealed record Reply(int Status, string Body, string ContentType = "application/json")
    {
        /// <summary>The connection is cut after the request was taken (<see cref="LostAnswer"/>): the plugin host hands the plugin no answer, status 0, on every system.</summary>
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    public int Port { get; }

    /// <summary>The host as a grant and a manifest name it.</summary>
    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

    public IReadOnlyList<Person> Persons
    {
        get
        {
            lock (_gate)
            {
                return [.. _persons];
            }
        }
    }

    public IReadOnlyList<Note> Notes
    {
        get
        {
            lock (_gate)
            {
                return [.. _notes];
            }
        }
    }

    /// <summary>
    /// The answer for a request the row wants answered otherwise, or null for the stand-in's own. It is asked before the
    /// stand-in acts. Where it is a 2xx or <see cref="Reply.Lost"/>, the stand-in acts first, as Pipedrive would have, and
    /// only then answers the row's body or cuts the connection: a 2xx means Pipedrive did what it was asked and only its
    /// answer is not the documented one. Any other status is answered without acting.
    /// </summary>
    public Func<Received, Reply?>? Override { get; set; }

    /// <summary>
    /// Whether a person with no note is answered <c>"data": null</c> (true) or an empty list. The notes reference does not
    /// show an empty list's answer (unconfirmed); the plugin reads either as no note.
    /// </summary>
    public bool NoNotesAsNull { get; set; } = true;

    /// <summary>A person Pipedrive holds, made by the row, with the addresses given; its id.</summary>
    public int AddPerson(params string[] emails) => AddPerson(null, emails);

    /// <summary>A person with the id given, so a row can hold two persons whose ids are not in the order they were made.</summary>
    public int AddPerson(int? id, params string[] emails)
    {
        lock (_gate)
        {
            var made = id ?? ++_next;
            _persons.Add(new Person(made, "Ada Okafor", emails, new JsonObject()));
            return made;
        }
    }

    /// <summary>A person with no addresses, as an import of phone numbers makes one; its id.</summary>
    public int AddPersonWithNoAddress()
    {
        lock (_gate)
        {
            var made = ++_next;
            _persons.Add(new Person(made, "Grace Phone", [], new JsonObject()));
            return made;
        }
    }

    /// <summary>A person the list holds as deleted, with the address given; its id.</summary>
    public int AddDeletedPerson(string email)
    {
        lock (_gate)
        {
            var made = ++_next;
            _persons.Add(new Person(made, "Ada Okafor", [email], new JsonObject(), Deleted: true));
            return made;
        }
    }

    /// <summary>
    /// Whether the search does not show a person made by a POST of the plugin yet. Pipedrive does not say how soon its search
    /// shows a new person (unconfirmed), so the rows that need the lag set it.
    /// </summary>
    public bool SearchLagsBehindCreates { get; set; }

    /// <summary>Whether the list does not show a person made by a POST of the plugin yet (unconfirmed either way).</summary>
    public bool ListLagsBehindCreates { get; set; }

    /// <summary>A note the row puts on a person, as a seller or another app might have.</summary>
    public void AddNote(int personId, string addTime, string content)
    {
        lock (_gate)
        {
            _notes.Add(new Note(++_next, personId, addTime, content));
        }
    }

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
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in context.Request.Headers.AllKeys)
                {
                    if (name is not null)
                    {
                        headers[name] = context.Request.Headers[name] ?? string.Empty;
                    }
                }

                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync(_stopping.Token).ConfigureAwait(false);
                var received = new Received(context.Request.HttpMethod, context.Request.Url?.AbsolutePath ?? "/", context.Request.Url?.Query ?? string.Empty, headers, body);
                _requests.Enqueue(received);

                var reply = Override?.Invoke(received);
                if (reply is not null && reply != Reply.Lost && reply.Status is < 200 or >= 300)
                {
                    await WriteAsync(context, reply).ConfigureAwait(false);
                    continue;
                }

                var own = Answer(received);
                if (reply == Reply.Lost)
                {
                    LostAnswer.Cut(context.Response);
                    continue;
                }

                await WriteAsync(context, reply ?? own).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException or OperationCanceledException)
            {
                // The client went away mid-answer; the test it belongs to has what it needed.
            }
        }
    }

    private async Task WriteAsync(HttpListenerContext context, Reply reply)
    {
        var bytes = Encoding.UTF8.GetBytes(reply.Body);
        context.Response.StatusCode = reply.Status;
        context.Response.ContentType = reply.ContentType;
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes, _stopping.Token).ConfigureAwait(false);
        context.Response.Close();
    }

    /// <summary>
    /// An error as Pipedrive's examples give one: <c>success</c> false, <c>error</c>, <c>error_info</c> and <c>data</c> null
    /// (the leads conversion's 404 in Pipedrive's version 2 OpenAPI; the status codes page shows no body).
    /// </summary>
    public static Reply Error(int status, string error) => new(
        status,
        new JsonObject { ["success"] = false, ["error"] = error, ["error_info"] = "Please check developers.pipedrive.com for more information about Pipedrive API.", ["data"] = null }.ToJsonString());

    /// <summary>
    /// The 401 of Pipedrive's version 1 OpenAPI: <c>success</c> false, <c>error</c> "unauthorized access", <c>errorCode</c>
    /// 401.
    /// </summary>
    public static Reply Unauthorized() => new(401, """{"success":false,"error":"unauthorized access","errorCode":401}""");

    /// <summary>
    /// The 403 page the rate limits page says traffic gets that goes on after a 429: "will also get the 403 response code",
    /// served by Cloudflare as HTML. Its body is not published; only its type is read.
    /// </summary>
    public static Reply EdgeBlocked() => new(403, "<!DOCTYPE html><html><head><title>Attention Required! | Cloudflare</title></head><body>Sorry, you have been blocked</body></html>", "text/html; charset=UTF-8");

    private Reply Answer(Received request)
    {
        if (!request.Headers.TryGetValue("x-api-token", out var token) || token.Length == 0 || request.Parameters["api_token"] is not null)
        {
            return Unauthorized();
        }

        return (request.Method, request.Path) switch
        {
            ("GET", "/api/v2/persons/search") => SearchPersons(request.Parameters),
            ("GET", "/api/v2/persons") => ListPersons(request.Parameters),
            ("POST", "/api/v2/persons") => AddPersonAnswer(request.Json),
            ("GET", "/api/v1/notes") => ListNotes(request.Parameters),
            ("POST", "/api/v1/notes") => AddNoteAnswer(request.Json),
            _ => Error(404, "Resource unavailable"),
        };
    }

    /// <summary>
    /// GET /api/v2/persons/search: <c>term</c> ("Minimum 2 characters (or 1 if using exact_match) and maximum 100
    /// characters"), <c>fields</c> among custom_fields, email, notes, phone and name, <c>exact_match</c> ("only full exact
    /// matches against the given term are returned. It is **not** case sensitive.", developers.pipedrive.com/docs/api/v1/Persons,
    /// Search persons; so an address is matched here without regard to case), <c>limit</c> at most 100. The answer is <c>data.items[]</c> of
    /// <c>result_score</c> and <c>item</c> (id, type, name, phones, emails as strings, visible_to, owner, organization,
    /// custom_fields, notes), with <c>additional_data.next_cursor</c> null at the end (persons reference). An empty result's
    /// shape is not shown (unconfirmed): an empty <c>items</c> here.
    /// </summary>
    private Reply SearchPersons(NameValueCollection query)
    {
        var term = query["term"];
        if (term is not { Length: >= 1 and <= 100 } || query["fields"] != "email" || query["exact_match"] != "true"
            || !int.TryParse(query["limit"], CultureInfo.InvariantCulture, out var limit) || limit > 100)
        {
            return Error(400, "Request not understood");
        }

        List<Person> found;
        lock (_gate)
        {
            found = [.. _persons.Where(person => !person.SearchLags && !person.Deleted && person.Emails.Contains(term, StringComparer.OrdinalIgnoreCase))];
        }

        var items = new JsonArray([.. found.Take(limit).Select(person => (JsonNode)new JsonObject
        {
            ["result_score"] = 1.0,
            ["item"] = new JsonObject
            {
                ["id"] = person.Id,
                ["type"] = "person",
                ["name"] = person.Name,
                ["phones"] = new JsonArray(),
                ["emails"] = new JsonArray([.. person.Emails.Select(email => (JsonNode)email)]),
                ["visible_to"] = 3,
                ["owner"] = new JsonObject { ["id"] = 1 },
                ["organization"] = null,
                ["custom_fields"] = new JsonArray(),
                ["notes"] = new JsonArray(),
            },
        })]);
        return Ok(new JsonObject { ["items"] = items }, new JsonObject { ["next_cursor"] = null });
    }

    /// <summary>
    /// GET /api/v2/persons, "Get all persons" (OpenAPI version 2, path /persons): <c>sort_by</c> among id, update_time and
    /// add_time (default id), <c>sort_direction</c> asc or desc (default asc), <c>limit</c> ("If not provided, 100 items will
    /// be returned. Please note that a maximum value of 500 is allowed"). The answer is <c>success</c> and <c>data[]</c> of
    /// persons (id, name, add_time, update_time, <c>emails</c> as objects of value, primary and label, phones, is_deleted,
    /// visible_to, owner_id, custom_fields), with <c>additional_data.next_cursor</c> null at the end ("The value of the
    /// next_cursor field will be null if you have reached the end of the dataset"). Added order stands for add_time here. An
    /// empty list's shape is not shown (unconfirmed): an empty array here. Whether a person made a moment ago is in the list is
    /// not stated (unconfirmed): see <see cref="ListLagsBehindCreates"/>; whether deleted persons are returned is not stated
    /// either: this one returns them, marked, so that the plugin's reading of the mark is tried.
    /// </summary>
    private Reply ListPersons(NameValueCollection query)
    {
        var sortBy = query["sort_by"] ?? "id";
        var direction = query["sort_direction"] ?? "asc";
        var limit = 100;
        if (sortBy is not ("id" or "update_time" or "add_time") || direction is not ("asc" or "desc")
            || (query["limit"] is { } given && (!int.TryParse(given, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > 500))
            || query["term"] is not null || query["email"] is not null)
        {
            return Error(400, "Request not understood");
        }

        List<Person> shown;
        lock (_gate)
        {
            shown = [.. _persons.Where(person => !person.ListLags)];
        }

        if (direction == "desc")
        {
            shown.Reverse();
        }

        var page = shown.Take(limit).ToList();
        var data = new JsonArray([.. page.Select(person => (JsonNode)new JsonObject
        {
            ["id"] = person.Id,
            ["name"] = person.Name,
            ["add_time"] = Stamp,
            ["update_time"] = Stamp,
            ["emails"] = new JsonArray([.. person.Emails.Select((email, index) => (JsonNode)new JsonObject { ["value"] = email, ["primary"] = index == 0, ["label"] = "work" })]),
            ["phones"] = new JsonArray(),
            ["is_deleted"] = person.Deleted,
            ["visible_to"] = 3,
            ["owner_id"] = 1,
            ["custom_fields"] = new JsonObject(),
        })]);
        var more = shown.Count > page.Count;
        return Ok(data, new JsonObject { ["next_cursor"] = more ? "eyJmaWVsZCI6ImFkZF90aW1lIiwiZmllbGRWYWx1ZSI6IjIwMjYtMTItMjAifQ" : null });
    }

    /// <summary>
    /// POST /api/v2/persons: <c>name</c> "Required unless both first_name and last_name are given; do not combine it with
    /// them", <c>emails</c> an array of value, primary and label; the answer <c>"success": true</c> and <c>data</c>, the
    /// person (persons reference; the field schema of the answer is not shown, unconfirmed beyond its id). Pipedrive keeps
    /// no address unique (unconfirmed): a second person with the same address is made.
    /// </summary>
    private Reply AddPersonAnswer(JsonObject body)
    {
        var name = body["name"]?.GetValue<string>();
        var first = body["first_name"]?.GetValue<string>();
        var last = body["last_name"]?.GetValue<string>();
        if ((name is null) == (first is null || last is null) || (name is not null && (first is not null || last is not null))
            || body["emails"] is not JsonArray { Count: > 0 } emails)
        {
            return Error(400, "Request not understood");
        }

        Person made;
        lock (_gate)
        {
            made = new Person(++_next, name ?? $"{first} {last}", [.. emails.Select(email => email!["value"]!.GetValue<string>())], body.DeepClone().AsObject(), SearchLagsBehindCreates, ListLagsBehindCreates);
            _persons.Add(made);
        }

        var data = body.DeepClone().AsObject();
        data["id"] = made.Id;
        data["name"] = made.Name;
        data["add_time"] = Stamp;
        data["update_time"] = Stamp;
        data["visible_to"] = 3;
        data["owner_id"] = 1;
        return Ok(data);
    }

    /// <summary>
    /// GET /api/v1/notes: <c>person_id</c>, <c>start</c> (default 0), <c>limit</c> ("The maximum limit value is 500"),
    /// <c>sort</c>; the answer <c>data</c>, the notes (id, content, person_id, add_time, ...), and
    /// <c>additional_data.pagination</c> with <c>more_items_in_collection</c> and <c>next_start</c> (notes reference, the
    /// pagination page). A person with no note is answered <c>data</c> null here, as Pipedrive's version 1 lists are commonly
    /// seen (unconfirmed), unless <see cref="NoNotesAsNull"/> is false.
    /// </summary>
    private Reply ListNotes(NameValueCollection query)
    {
        if (!int.TryParse(query["person_id"], CultureInfo.InvariantCulture, out var personId)
            || !int.TryParse(query["start"] ?? "0", CultureInfo.InvariantCulture, out var start)
            || !int.TryParse(query["limit"], CultureInfo.InvariantCulture, out var limit) || limit > 500)
        {
            return Error(400, "Request not understood");
        }

        List<Note> matching;
        lock (_gate)
        {
            matching = [.. _notes.Where(note => note.PersonId == personId)];
        }

        if (query["sort"] == "add_time DESC")
        {
            matching = [.. matching.OrderByDescending(note => note.AddTime, StringComparer.Ordinal).ThenByDescending(note => note.Id)];
        }

        var page = matching.Skip(start).Take(limit).ToList();
        var more = start + page.Count < matching.Count;
        var pagination = new JsonObject { ["start"] = start, ["limit"] = limit, ["more_items_in_collection"] = more };
        if (more)
        {
            pagination["next_start"] = start + page.Count;
        }

        JsonNode? data = page.Count == 0 && NoNotesAsNull ? null : new JsonArray([.. page.Select(note => (JsonNode)NoteJson(note))]);
        return Ok(data, new JsonObject { ["pagination"] = pagination });
    }

    /// <summary>
    /// POST /api/v1/notes: <c>content</c> "The content of the note in HTML format. Subject to sanitization on the back-end",
    /// at most "approximately 100,000 characters (or 100KB per note)"; at least one of the ids of a person, deal,
    /// organization, lead, project or task; <c>add_time</c> "Can be set in the past or in the future" (its format is not on
    /// the page read, unconfirmed: YYYY-MM-DD HH:MM:SS taken here). The answer <c>"success": true</c> and <c>data</c>, the
    /// note (notes reference).
    /// </summary>
    private Reply AddNoteAnswer(JsonObject body)
    {
        if (body["content"]?.GetValue<string>() is not { Length: > 0 and <= 100000 } content
            || body["person_id"]?.GetValue<int>() is not { } personId
            || (body["add_time"] is { } time && !DateTime.TryParseExact(time.GetValue<string>(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
        {
            return Error(400, "Request not understood");
        }

        Note note;
        lock (_gate)
        {
            note = new Note(++_next, personId, body["add_time"]?.GetValue<string>() ?? Stamp, content);
            _notes.Add(note);
        }

        return Ok(NoteJson(note));
    }

    private static JsonObject NoteJson(Note note) => new()
    {
        ["id"] = note.Id,
        ["user_id"] = 1,
        ["deal_id"] = null,
        ["person_id"] = note.PersonId,
        ["org_id"] = null,
        ["lead_id"] = null,
        ["content"] = note.Content,
        ["add_time"] = note.AddTime,
        ["update_time"] = Stamp,
        ["active_flag"] = true,
        ["pinned_to_deal_flag"] = false,
        ["pinned_to_person_flag"] = false,
        ["pinned_to_organization_flag"] = false,
    };

    private static Reply Ok(JsonNode? data, JsonObject? additional = null)
    {
        var answer = new JsonObject { ["success"] = true, ["data"] = data };
        if (additional is not null)
        {
            answer["additional_data"] = additional;
        }

        return new Reply(200, answer.ToJsonString());
    }
}
