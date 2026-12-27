using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// A stand-in for the part of Attio's API that the Attio plugin calls, on the loopback interface: it holds people, notes and
/// list entries, and answers the exchanges in the shapes Attio's published reference gives them. Where the reference says
/// nothing, the shape is marked as unconfirmed here.
/// </summary>
/// <remarks>
/// Sources, read 2026-12-26, and Attio's OpenAPI files https://api.attio.com/openapi/api and
/// https://api.attio.com/openapi/standard-objects:
/// authentication https://docs.attio.com/rest-api/guides/authentication;
/// rate limits https://docs.attio.com/rest-api/guides/rate-limiting;
/// filters and sorts https://docs.attio.com/rest-api/guides/filtering-and-sorting;
/// pagination https://docs.attio.com/rest-api/guides/pagination;
/// the email attribute https://docs.attio.com/rest-api/attribute-types/attribute-types-email-address;
/// the name attribute https://docs.attio.com/rest-api/attribute-types/attribute-types-personal-name;
/// people https://docs.attio.com/docs/standard-objects/standard-objects-people.
/// Each exchange names its own page below.
/// </remarks>
internal sealed class FakeAttio : IDisposable
{
    private const string Stamp = "2026-12-20T09:00:00.000000000Z";
    private const string Workspace = "14beef7a-99f7-4534-a87e-70b564330a4c";
    private const string PeopleObject = "97052eb9-e65e-443f-a297-f2d9a4a7f795";

    /// <summary>The one list the stand-in holds, by its slug and its ID.</summary>
    public const string ListSlug = "outreach";
    public const string ListId = "33ebdbe9-e529-47c9-b894-0ba25e9c15c0";

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly Lock _gate = new();
    private readonly List<Person> _persons = [];
    private readonly List<Note> _notes = [];
    private readonly List<Entry> _entries = [];
    private readonly Task _serving;
    private int _next = 500;

    public FakeAttio()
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
    }

    /// <summary>
    /// A person as Attio holds it; <paramref name="SearchLags"/> and <paramref name="ListLags"/> keep it out of the answers to
    /// a filter and to the sorted list.
    /// </summary>
    public sealed record Person(string Id, IReadOnlyList<string> Emails, bool SearchLags = false, bool ListLags = false);

    public sealed record Note(string Id, string PersonId, string Title, string? CreatedAt, string Content);

    public sealed record Entry(string Id, string ListId, string PersonId);

    /// <summary>An answer a row sets in place of the stand-in's own: a status and a body, or <see cref="Lost"/>.</summary>
    public sealed record Reply(int Status, string Body)
    {
        /// <summary>The connection is cut after the request was taken: the plugin host hands the plugin status 0.</summary>
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    public int Port { get; }

    /// <summary>The host as a grant and a manifest name it.</summary>
    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

    public IReadOnlyList<Person> Persons => Snapshot(_persons);

    public IReadOnlyList<Note> Notes => Snapshot(_notes);

    public IReadOnlyList<Entry> Entries => Snapshot(_entries);

    /// <summary>
    /// The answer for a request the row wants answered otherwise, or null for the stand-in's own. Where it is a 2xx or
    /// <see cref="Reply.Lost"/>, the stand-in acts first, as Attio would have; any other status is answered without acting.
    /// </summary>
    public Func<Received, Reply?>? Override { get; set; }

    /// <summary>Whether a filter does not show a person the plugin made yet (unconfirmed either way: Attio's pages do not say).</summary>
    public bool SearchLagsBehindCreates { get; set; }

    /// <summary>Whether the list sorted by created_at does not show such a person yet (unconfirmed either way).</summary>
    public bool ListLagsBehindCreates { get; set; }

    /// <summary>An id shaped as Attio's are, a UUID, whose order is the number's.</summary>
    public static string Uuid(int number) => string.Create(CultureInfo.InvariantCulture, $"{number:x8}-9141-415d-9b2a-2238a6cc012d");

    public string AddPerson(params string[] emails) => AddPerson(null, emails);

    public string AddPerson(int? number, params string[] emails)
    {
        lock (_gate)
        {
            var id = Uuid(number ?? ++_next);
            _persons.Add(new Person(id, emails));
            return id;
        }
    }

    /// <summary>A note the row puts on a person, as a seller or another app might have.</summary>
    public void AddNote(string personId, string content)
    {
        lock (_gate)
        {
            _notes.Add(new Note(Uuid(++_next), personId, "Call", Stamp, content));
        }
    }

    /// <summary>An error as every one of Attio's documented: status_code, type, code and message.</summary>
    public static Reply Error(int status, string message, string code = "validation_type") => new(
        status,
        new JsonObject { ["status_code"] = status, ["type"] = "invalid_request_error", ["code"] = code, ["message"] = message }.ToJsonString());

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

    private List<T> Snapshot<T>(List<T> held)
    {
        lock (_gate)
        {
            return [.. held];
        }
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
        context.Response.ContentType = "application/json";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes, _stopping.Token).ConfigureAwait(false);
        context.Response.Close();
    }

    private Reply Answer(Received request)
    {
        // "Authorization: Bearer <access_token>" (the authentication guide). The 401's body is not shown (unconfirmed).
        if (!request.Headers.TryGetValue("Authorization", out var token) || !token.StartsWith("Bearer ", StringComparison.Ordinal) || token.Length < 8)
        {
            return Error(401, "Unauthorized", "unauthorized");
        }

        const string People = "/v2/objects/people/records";
        return (request.Method, request.Path) switch
        {
            ("POST", People + "/query") => QueryPeople(request.Json),
            ("POST", People) => CreatePerson(request.Json),
            ("GET", "/v2/notes") => ListNotes(request.Query),
            ("POST", "/v2/notes") => CreateNote(request.Json),
            ("GET", var path) when path.StartsWith(People + "/", StringComparison.Ordinal) && path.EndsWith("/entries", StringComparison.Ordinal) =>
                ListEntries(path[(People.Length + 1)..^"/entries".Length]),
            ("POST", "/v2/lists/" + ListSlug + "/entries" or "/v2/lists/" + ListId + "/entries") => CreateEntry(request.Json),
            _ => Error(404, "Not found.", "not_found"),
        };
    }

    /// <summary>
    /// POST /v2/objects/people/records/query, https://docs.attio.com/rest-api/endpoint-reference/people/list-person-records:
    /// <c>filter</c> or <c>sorts</c>, <c>limit</c> (500 by default); the answer <c>data[]</c> of <c>id</c> (workspace_id,
    /// object_id, record_id), created_at, web_url and <c>values</c>, each attribute an array. The filter compares the
    /// normalized <c>email_address</c>, which is lower case here (unconfirmed). Order of adding stands for created_at.
    /// </summary>
    private Reply QueryPeople(JsonObject body)
    {
        var limit = body["limit"]?.GetValue<int>() ?? 500;
        var persons = Persons;
        IEnumerable<Person> found;
        if (body["filter"] is JsonObject filter)
        {
            var wanted = (filter["$or"] is JsonArray any ? any.Select(one => one!) : [filter])
                .Select(one => one["email_addresses"]!["email_address"]!["$eq"]!.GetValue<string>()).ToList();
            found = persons.Where(person => !person.SearchLags && person.Emails.Any(email => wanted.Contains(Normalized(email), StringComparer.Ordinal)));
        }
        else if (body["sorts"]?[0] is JsonObject sort && sort["attribute"]!.GetValue<string>() == "created_at" && sort["direction"]!.GetValue<string>() == "desc")
        {
            found = persons.Where(person => !person.ListLags).Reverse();
        }
        else
        {
            return Error(400, "Error in filter.", "filter_error");
        }

        return Ok(new JsonArray([.. found.Take(limit).Select(person => (JsonNode)PersonJson(person))]));
    }

    /// <summary>
    /// POST /v2/objects/people/records, https://docs.attio.com/rest-api/endpoint-reference/people/create-a-person-record:
    /// "This endpoint will throw on conflicts of unique attributes, like `email_addresses`", a 409 whose code is
    /// <c>uniqueness_conflict</c>. A name is a string, or an object of all three of its parts (the name attribute's page).
    /// </summary>
    private Reply CreatePerson(JsonObject body)
    {
        var values = body["data"]!["values"]!;
        if (values["name"] is JsonArray names && names.Any(name => name!["first_name"] is null || name["last_name"] is null || name["full_name"] is null))
        {
            return Error(400, "Invalid name.");
        }

        var emails = values["email_addresses"]!.AsArray().Select(email => email!["email_address"]!.GetValue<string>()).ToList();
        lock (_gate)
        {
            if (_persons.Any(person => person.Emails.Any(held => emails.Any(email => Normalized(email) == Normalized(held)))))
            {
                return Error(409, "A record with this value already exists.", "uniqueness_conflict");
            }

            var made = new Person(Uuid(++_next), emails, SearchLagsBehindCreates, ListLagsBehindCreates);
            _persons.Add(made);
            return Ok(PersonJson(made));
        }
    }

    /// <summary>
    /// GET /v2/notes, https://docs.attio.com/rest-api/endpoint-reference/notes/list-notes: <c>limit</c> "between 1 and 50",
    /// <c>offset</c>, <c>parent_object</c> and <c>parent_record_id</c>; the answer <c>data[]</c>, whose order is not stated
    /// (unconfirmed; the oldest first here) and which carries no word of more pages.
    /// </summary>
    private Reply ListNotes(string query)
    {
        var parameters = HttpUtility.ParseQueryString(query);
        if (!int.TryParse(parameters["limit"], CultureInfo.InvariantCulture, out var limit) || limit is < 1 or > 50
            || !int.TryParse(parameters["offset"], CultureInfo.InvariantCulture, out var offset) || parameters["parent_object"] != "people")
        {
            return Error(400, "Invalid query.");
        }

        return Ok(new JsonArray([.. Notes.Where(note => note.PersonId == parameters["parent_record_id"]).Skip(offset).Take(limit).Select(note => (JsonNode)NoteJson(note))]));
    }

    /// <summary>
    /// POST /v2/notes, https://docs.attio.com/rest-api/endpoint-reference/notes/create-a-note: parent_object,
    /// parent_record_id, title, format and content are required; "dates before 1970 or in the future are not allowed".
    /// </summary>
    private Reply CreateNote(JsonObject body)
    {
        var data = body["data"]!;
        var at = data["created_at"]?.GetValue<string>();
        if (data["parent_object"]?.GetValue<string>() != "people" || data["format"]?.GetValue<string>() != "plaintext"
            || data["title"] is null || data["content"] is null
            || (at is not null && (!DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, out var moment) || moment.Year < 1970 || moment > DateTimeOffset.UtcNow)))
        {
            return Error(400, "Invalid note.");
        }

        lock (_gate)
        {
            var note = new Note(Uuid(++_next), data["parent_record_id"]!.GetValue<string>(), data["title"]!.GetValue<string>(), at, data["content"]!.GetValue<string>());
            _notes.Add(note);
            return Ok(NoteJson(note));
        }
    }

    /// <summary>
    /// GET /v2/objects/people/records/{record_id}/entries,
    /// https://docs.attio.com/rest-api/endpoint-reference/people/list-person-record-entries: <c>data[]</c> of list_id,
    /// list_api_slug, entry_id and created_at.
    /// </summary>
    private Reply ListEntries(string personId) => Ok(new JsonArray([.. Entries.Where(entry => entry.PersonId == personId).Select(entry => (JsonNode)new JsonObject
    {
        ["list_id"] = entry.ListId,
        ["list_api_slug"] = ListSlug,
        ["entry_id"] = entry.Id,
        ["created_at"] = Stamp,
    })]));

    /// <summary>
    /// POST /v2/lists/{list}/entries,
    /// https://docs.attio.com/rest-api/endpoint-reference/entries/create-an-entry-add-record-to-list: parent_record_id,
    /// parent_object and entry_values are required; "Multiple list entries are allowed for the same parent record".
    /// </summary>
    private Reply CreateEntry(JsonObject body)
    {
        var data = body["data"]!;
        if (data["parent_object"]?.GetValue<string>() != "people" || data["entry_values"] is not JsonObject)
        {
            return Error(400, "Invalid entry.");
        }

        lock (_gate)
        {
            var entry = new Entry(Uuid(++_next), ListId, data["parent_record_id"]!.GetValue<string>());
            _entries.Add(entry);
            return Ok(new JsonObject
            {
                ["id"] = new JsonObject { ["workspace_id"] = Workspace, ["list_id"] = ListId, ["entry_id"] = entry.Id },
                ["parent_record_id"] = entry.PersonId,
                ["parent_object"] = "people",
                ["created_at"] = Stamp,
                ["entry_values"] = new JsonObject(),
            });
        }
    }

    private static string Normalized(string email) => email.ToLowerInvariant();

    private static JsonObject PersonJson(Person person) => new()
    {
        ["id"] = new JsonObject { ["workspace_id"] = Workspace, ["object_id"] = PeopleObject, ["record_id"] = person.Id },
        ["created_at"] = Stamp,
        ["web_url"] = "https://app.attio.com/example/person/" + person.Id,
        ["values"] = new JsonObject
        {
            ["email_addresses"] = new JsonArray([.. person.Emails.Select(email => (JsonNode)new JsonObject
            {
                ["active_from"] = Stamp,
                ["active_until"] = null,
                ["original_email_address"] = email,
                ["email_address"] = Normalized(email),
                ["attribute_type"] = "email-address",
            })]),
        },
    };

    private static JsonObject NoteJson(Note note) => new()
    {
        ["id"] = new JsonObject { ["workspace_id"] = Workspace, ["note_id"] = note.Id },
        ["parent_object"] = "people",
        ["parent_record_id"] = note.PersonId,
        ["title"] = note.Title,
        ["meeting_id"] = null,
        ["content_plaintext"] = note.Content,
        ["content_markdown"] = note.Content,
        ["tags"] = new JsonArray(),
        ["created_at"] = note.CreatedAt ?? Stamp,
    };

    private static Reply Ok(JsonNode data) => new(200, new JsonObject { ["data"] = data }.ToJsonString());
}
