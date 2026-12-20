using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// A stand-in for the part of HubSpot's CRM API, version 3, that the HubSpot plugin calls, on the loopback interface: it
/// holds contacts and notes, and answers the four exchanges in the shapes HubSpot's published reference gives them. Each
/// answer names its source. Where the reference says nothing, the shape is marked as unconfirmed here, and the plugin is
/// written to read only what the reference does say.
/// </summary>
/// <remarks>
/// Sources, read 2026-12-20:
/// contacts guide https://developers.hubspot.com/docs/guides/api/crm/objects/contacts;
/// batch read https://developers.hubspot.com/docs/api-reference/crm-contacts-v3/batch/post-crm-v3-objects-contacts-batch-read;
/// create a contact https://developers.hubspot.com/docs/api-reference/crm-contacts-v3/basic/post-crm-v3-objects-contacts;
/// notes guide https://developers.hubspot.com/docs/guides/api/crm/engagements/notes;
/// search https://developers.hubspot.com/docs/api/crm/search;
/// association types https://developers.hubspot.com/docs/guides/api/crm/associations/associations-v4;
/// errors https://developers.hubspot.com/docs/api-reference/error-handling;
/// limits https://developers.hubspot.com/docs/developer-tooling/platform/usage-guidelines.
/// </remarks>
internal sealed class FakeHubSpot : IDisposable
{
    private const string Stamp = "2026-12-20T09:00:00.000Z";

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _contacts = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Note> _notes = [];
    private readonly Task _serving;
    private int _next = 500;

    public FakeHubSpot()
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
    }

    /// <summary>A note as HubSpot holds it: its id, the one contact it is associated with, its moment and its body.</summary>
    public sealed record Note(string Id, string ContactId, string Timestamp, string Body);

    /// <summary>An answer a row sets in place of the stand-in's own: a status and a body, or <see cref="Lost"/>.</summary>
    public sealed record Reply(int Status, string Body)
    {
        /// <summary>The connection is cut after the request was taken (<see cref="LostAnswer"/>): the plugin host hands the plugin no answer, status 0, on every system.</summary>
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    public int Port { get; }

    /// <summary>The host as a grant and a manifest name it.</summary>
    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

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
    /// stand-in acts, except that a <see cref="Reply.Lost"/> for a note is cut only after the note was kept.
    /// </summary>
    public Func<Received, Reply?>? Override { get; set; }

    /// <summary>
    /// How a batch read answers for an address with no contact. The reference documents a 200 and a 207 with an
    /// <c>errors</c> list (StandardError: <c>category</c>, <c>context</c>, <c>errors</c>, <c>id</c>, <c>links</c>,
    /// <c>message</c>, <c>status</c>, <c>subCategory</c>), and states neither for a missing input (unconfirmed); a row asks
    /// for each shape the plugin reads as "none".
    /// </summary>
    public MissingAnswer Missing { get; set; } = MissingAnswer.ErrorNamingTheInputInContext;

    /// <summary>The shapes a batch read may give a missing input, none of them stated by the reference.</summary>
    public enum MissingAnswer
    {
        /// <summary>200, no result.</summary>
        NoResult,

        /// <summary>207, no result, an error whose <c>context.ids</c> holds the input, as HubSpot's answers are commonly seen.</summary>
        ErrorNamingTheInputInContext,

        /// <summary>207, no result, an error whose <c>id</c> is the input.</summary>
        ErrorNamingTheInputById,
    }

    /// <summary>The contact HubSpot holds for an address, made by the row; its id.</summary>
    public string AddContact(string email)
    {
        lock (_gate)
        {
            var id = (++_next).ToString(CultureInfo.InvariantCulture);
            _contacts[email] = id;
            return id;
        }
    }

    public IReadOnlyDictionary<string, string> Contacts
    {
        get
        {
            lock (_gate)
            {
                return new Dictionary<string, string>(_contacts, StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>A note the row puts on a contact, as a person or another app might have.</summary>
    public void AddNote(string contactId, string timestamp, string body)
    {
        lock (_gate)
        {
            _notes.Add(new Note((++_next).ToString(CultureInfo.InvariantCulture), contactId, timestamp, body));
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
                if (reply is not null && reply != Reply.Lost)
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

                await WriteAsync(context, own).ConfigureAwait(false);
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
        context.Response.ContentType = "application/json;charset=utf-8";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes, _stopping.Token).ConfigureAwait(false);
        context.Response.Close();
    }

    /// <summary>
    /// The error body the error-handling page describes: "Most endpoints return JSON with optional status, message, errors,
    /// category, and correlationId fields".
    /// </summary>
    public static Reply Error(int status, string category, string message) => new(
        status,
        new JsonObject
        {
            ["status"] = "error",
            ["message"] = message,
            ["correlationId"] = "c033cdaa-2c40-4a64-ae48-b4cec88dad24",
            ["category"] = category,
        }.ToJsonString());

    /// <summary>
    /// The 429 body of the usage guidelines, as published: "The message and policyName will indicate which limit you hit".
    /// The page's example is the daily one; the name of the ten-second policy is not given there (unconfirmed).
    /// </summary>
    public static Reply RateLimited(string policy) => new(
        429,
        new JsonObject
        {
            ["status"] = "error",
            ["message"] = policy == "DAILY" ? "You have reached your daily limit." : "You have reached your ten secondly limit.",
            ["errorType"] = "RATE_LIMIT",
            ["correlationId"] = "c033cdaa-2c40-4a64-ae48-b4cec88dad24",
            ["policyName"] = policy,
            ["requestId"] = "3d3e35b7-0dae-4b9f-a6e3-9c230cbcf8dd",
        }.ToJsonString());

    private Reply Answer(Received request)
    {
        if (request.Method != "POST" || request.Headers.GetValueOrDefault("Authorization")?.StartsWith("Bearer ", StringComparison.Ordinal) != true)
        {
            return Error(400, "VALIDATION_ERROR", "not a request this stand-in takes");
        }

        return request.Path switch
        {
            "/crm/v3/objects/contacts/batch/read" => BatchRead(request.Json),
            "/crm/v3/objects/contacts" => CreateContact(request.Json),
            "/crm/v3/objects/notes/search" => SearchNotes(request.Json),
            "/crm/v3/objects/notes" => CreateNote(request.Json),
            _ => Error(404, "OBJECT_NOT_FOUND", "no such path"),
        };
    }

    /// <summary>
    /// POST /crm/v3/objects/contacts/batch/read with <c>idProperty</c> <c>email</c>: "For the batch read endpoint, to retrieve
    /// by email or custom unique identifier property, you must use the idProperty" (contacts guide). 200 carries
    /// <c>status</c>, <c>results</c>, <c>startedAt</c>, <c>completedAt</c>; 207 adds <c>numErrors</c> and <c>errors</c>
    /// (batch read reference). What a missing input gives is not stated: the 207 here, with the category HubSpot's
    /// answers are commonly seen to carry, is unconfirmed, and so is the 200 with no result.
    /// </summary>
    private Reply BatchRead(JsonObject body)
    {
        if (body["idProperty"]?.GetValue<string>() != "email" || body["inputs"] is not JsonArray { Count: 1 } inputs || body["properties"] is not JsonArray || body["propertiesWithHistory"] is not JsonArray)
        {
            return Error(400, "VALIDATION_ERROR", "Property values were not valid");
        }

        var email = inputs[0]!["id"]!.GetValue<string>();
        string? id;
        lock (_gate)
        {
            _contacts.TryGetValue(email, out id);
        }

        if (id is not null)
        {
            return new Reply(200, new JsonObject
            {
                ["status"] = "COMPLETE",
                ["results"] = new JsonArray(Contact(id, email)),
                ["startedAt"] = Stamp,
                ["completedAt"] = Stamp,
            }.ToJsonString());
        }

        if (Missing == MissingAnswer.NoResult)
        {
            return new Reply(200, new JsonObject { ["status"] = "COMPLETE", ["results"] = new JsonArray(), ["startedAt"] = Stamp, ["completedAt"] = Stamp }.ToJsonString());
        }

        if (Missing == MissingAnswer.ErrorNamingTheInputById)
        {
            return NotFound207(new JsonObject { ["status"] = "error", ["category"] = "OBJECT_NOT_FOUND", ["id"] = email, ["message"] = "Could not get some CONTACT objects." });
        }

        return NotFound207(new JsonObject
        {
            ["status"] = "error",
            ["category"] = "OBJECT_NOT_FOUND",
            ["message"] = "Could not get some CONTACT objects, they may be deleted or not exist. Check that ids are valid.",
            ["context"] = new JsonObject { ["ids"] = new JsonArray(email) },
        });
    }

    /// <summary>A 207 of the batch read's reference with no result and the one error given.</summary>
    public static Reply NotFound207(JsonObject error) => new(207, new JsonObject
    {
        ["status"] = "COMPLETE",
        ["results"] = new JsonArray(),
        ["numErrors"] = 1,
        ["errors"] = new JsonArray(error),
        ["startedAt"] = Stamp,
        ["completedAt"] = Stamp,
    }.ToJsonString());

    private static JsonObject Contact(string id, string email) => new()
    {
        ["id"] = id,
        ["properties"] = new JsonObject { ["email"] = email, ["hs_object_id"] = id, ["createdate"] = Stamp, ["lastmodifieddate"] = Stamp },
        ["createdAt"] = Stamp,
        ["updatedAt"] = Stamp,
        ["archived"] = false,
    };

    /// <summary>
    /// POST /crm/v3/objects/contacts: the body is <c>{"properties": {...}}</c> with at least one of email, firstname and
    /// lastname (contacts guide); 201 "successful operation" with the object (create reference). What a second contact
    /// with the same address gets is not stated; HubSpot's 409 is commonly seen (unconfirmed), and a row sets it by
    /// <see cref="Override"/>.
    /// </summary>
    private Reply CreateContact(JsonObject body)
    {
        if (body["properties"] is not JsonObject properties || properties["email"]?.GetValue<string>() is not { Length: > 0 } email)
        {
            return Error(400, "VALIDATION_ERROR", "Property values were not valid");
        }

        var id = AddContact(email);
        var contact = Contact(id, email);
        foreach (var (name, value) in properties)
        {
            contact["properties"]![name] = value?.DeepClone();
        }

        return new Reply(201, contact.ToJsonString());
    }

    /// <summary>
    /// POST /crm/v3/objects/notes/search with the pseudo-property <c>associations.contact</c> ("Search for records that are
    /// associated with other specific records by using the pseudo-property associations.{objectType}") and a BETWEEN on
    /// hs_timestamp ("value" and "highValue"); "The maximum number of supported objects per page is 200", paging by
    /// <c>paging.next.after</c> (search guide). The answer carries <c>total</c> and <c>results</c>.
    /// </summary>
    private Reply SearchNotes(JsonObject body)
    {
        var filters = body["filterGroups"]![0]!["filters"]!.AsArray();
        var contact = filters.FirstOrDefault(filter => filter!["propertyName"]!.GetValue<string>() == "associations.contact")?["value"]?.GetValue<string>();
        if (contact is null)
        {
            return Error(400, "VALIDATION_ERROR", "filter missing");
        }

        var window = filters.FirstOrDefault(filter => filter!["propertyName"]!.GetValue<string>() == "hs_timestamp");
        var limit = body["limit"]?.GetValue<int>() ?? 10;
        if (limit > 200)
        {
            return Error(400, "VALIDATION_ERROR", "limit above 200");
        }

        var after = body["after"] is { } given ? int.Parse(given.GetValue<string>(), CultureInfo.InvariantCulture) : 0;
        List<Note> matching;
        lock (_gate)
        {
            matching = [.. _notes.Where(note => note.ContactId == contact && Within(note, window))];
        }

        var page = matching.Skip(after).Take(limit).ToList();
        var answer = new JsonObject
        {
            ["total"] = matching.Count,
            ["results"] = new JsonArray([.. page.Select(note => (JsonNode)new JsonObject
            {
                ["id"] = note.Id,
                ["properties"] = new JsonObject { ["hs_note_body"] = note.Body, ["hs_createdate"] = Stamp, ["hs_lastmodifieddate"] = Stamp, ["hs_object_id"] = note.Id },
                ["createdAt"] = Stamp,
                ["updatedAt"] = Stamp,
                ["archived"] = false,
            })]),
        };
        if (after + page.Count < matching.Count)
        {
            answer["paging"] = new JsonObject { ["next"] = new JsonObject { ["after"] = (after + page.Count).ToString(CultureInfo.InvariantCulture) } };
        }

        return new Reply(200, answer.ToJsonString());
    }

    private static bool Within(Note note, JsonNode? window)
    {
        if (window is null)
        {
            return true;
        }

        var at = DateTimeOffset.Parse(note.Timestamp, CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();
        var low = long.Parse(window["value"]!.GetValue<string>(), CultureInfo.InvariantCulture);
        var high = long.Parse(window["highValue"]!.GetValue<string>(), CultureInfo.InvariantCulture);
        return at >= low && at <= high;
    }

    /// <summary>
    /// POST /crm/v3/objects/notes: properties hs_timestamp ("either a Unix timestamp in milliseconds or UTC format") and
    /// hs_note_body ("limited to 65,536 characters"), and the associations, here to a contact by "202 (note to contact)"
    /// under HUBSPOT_DEFINED (notes guide, association types). 201 with the object, as every create of the CRM answers.
    /// </summary>
    private Reply CreateNote(JsonObject body)
    {
        var properties = body["properties"]?.AsObject();
        var association = body["associations"]?.AsArray() is { Count: 1 } associations ? associations[0] : null;
        var type = association?["types"]?.AsArray() is { Count: 1 } types ? types[0] : null;
        if (properties?["hs_timestamp"]?.GetValue<string>() is not { } timestamp
            || properties["hs_note_body"]?.GetValue<string>() is not { } text
            || text.Length > 65536
            || type?["associationCategory"]?.GetValue<string>() != "HUBSPOT_DEFINED"
            || type["associationTypeId"]?.GetValue<int>() != 202
            || association!["to"]?["id"]?.GetValue<string>() is not { } contact)
        {
            return Error(400, "VALIDATION_ERROR", "Property values were not valid");
        }

        string id;
        lock (_gate)
        {
            id = (++_next).ToString(CultureInfo.InvariantCulture);
            _notes.Add(new Note(id, contact, timestamp, text));
        }

        return new Reply(201, new JsonObject
        {
            ["id"] = id,
            ["properties"] = new JsonObject { ["hs_timestamp"] = timestamp, ["hs_note_body"] = text, ["hs_createdate"] = Stamp, ["hs_lastmodifieddate"] = Stamp, ["hs_object_id"] = id },
            ["createdAt"] = Stamp,
            ["updatedAt"] = Stamp,
            ["archived"] = false,
        }.ToJsonString());
    }
}
