using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Runtime.Tests.Notifications;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// A stand-in for the part of Notion's API, version 2026-12-01, that the Notion plugin calls, on the loopback interface: one
/// database of one data source, its pages and their comments, answered in the shapes Notion's published reference gives.
/// What the reference leaves open is marked as unconfirmed here.
/// </summary>
/// <remarks>
/// Sources, read 2026-12-26:
/// version https://developers.notion.com/reference/versioning;
/// database https://developers.notion.com/reference/retrieve-database;
/// data source https://developers.notion.com/reference/retrieve-a-data-source;
/// query https://developers.notion.com/reference/query-a-data-source;
/// filters https://developers.notion.com/reference/filter-data-source-entries;
/// create a page https://developers.notion.com/reference/post-page;
/// comments https://developers.notion.com/reference/list-comments and https://developers.notion.com/reference/create-a-comment;
/// errors https://developers.notion.com/reference/status-codes;
/// limits https://developers.notion.com/reference/request-limits.
/// </remarks>
internal sealed class FakeNotion : IDisposable
{
    public const string Database = "1a44be1209534631b4989e5817518db8";
    public const string DataSource = "bc1211ca-e3f1-4939-ae34-5260b16f627c";
    public const string Version = "2026-12-01";

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<Received> _requests = new();
    private readonly Lock _gate = new();
    private readonly List<Page> _pages = [];
    private readonly List<Comment> _comments = [];
    private readonly Task _serving;

    public FakeNotion()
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

        /// <summary>What the request asks for, in one word a row can compare.</summary>
        public string Step => (Method, Path) switch
        {
            ("GET", "/v1/databases/" + Database) => "database",
            ("GET", "/v1/data_sources/" + DataSource) => "schema",
            ("POST", "/v1/data_sources/" + DataSource + "/query") => Json.ContainsKey("filter") ? "find" : "newest",
            ("POST", "/v1/pages") => "page",
            ("GET", "/v1/comments") => "comments",
            ("POST", "/v1/comments") => "comment",
            _ => Method + " " + Path,
        };
    }

    /// <summary>A page as Notion holds it: its id, its title, its address and, for one the plugin made, its paragraphs.</summary>
    public sealed record Page(string Id, string Title, string? Email, IReadOnlyList<string> Paragraphs);

    public sealed record Comment(string Id, string PageId, string Text);

    /// <summary>An answer a row sets in place of the stand-in's own: a status and a body, or <see cref="Lost"/>.</summary>
    public sealed record Reply(int Status, string Body)
    {
        /// <summary>The connection is cut after the request was taken and acted on (<see cref="LostAnswer"/>).</summary>
        public static readonly Reply Lost = new(-1, string.Empty);
    }

    public int Port { get; }

    public string HostKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}");

    public IReadOnlyList<Received> Requests => [.. _requests];

    public IReadOnlyList<string> Steps => [.. _requests.Select(request => request.Step)];

    public IReadOnlyList<Page> Pages
    {
        get
        {
            lock (_gate)
            {
                return [.. _pages];
            }
        }
    }

    public IReadOnlyList<Comment> Comments
    {
        get
        {
            lock (_gate)
            {
                return [.. _comments];
            }
        }
    }

    /// <summary>The database's properties by name and type; the title's name is the person's own.</summary>
    public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal) { ["Person"] = "title", ["Email"] = "email", ["Owner"] = "people" };

    public int DataSources { get; set; } = 1;

    /// <summary>
    /// True where a filter shows no page yet, as a search that lags behind the write would. The reference says nothing of
    /// such a lag (unconfirmed); the list of the newest pages shows them.
    /// </summary>
    public bool FilterLags { get; set; }

    /// <summary>The answer for a request the row wants answered otherwise, or null for the stand-in's own.</summary>
    public Func<Received, Reply?>? Override { get; set; }

    public string AddPage(string? email)
    {
        lock (_gate)
        {
            var id = Guid.NewGuid().ToString();
            _pages.Add(new Page(id, "Somebody", email, []));
            return id;
        }
    }

    public void AddComment(string pageId, string text)
    {
        lock (_gate)
        {
            _comments.Add(new Comment(Guid.NewGuid().ToString(), pageId, text));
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

    /// <summary>The error body of the status codes page: object, status, code, message, and additional_data on some.</summary>
    public static Reply Error(int status, string code, string message, JsonObject? additional = null)
    {
        var body = new JsonObject { ["object"] = "error", ["status"] = status, ["code"] = code, ["message"] = message };
        if (additional is not null)
        {
            body["additional_data"] = additional;
        }

        return new Reply(status, body.ToJsonString());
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
                var received = new Received(context.Request.HttpMethod, context.Request.Url?.AbsolutePath ?? "/", context.Request.Url?.Query ?? string.Empty, headers, body);
                _requests.Enqueue(received);

                var reply = Override?.Invoke(received);
                if (reply == Reply.Lost)
                {
                    Answer(received);
                    LostAnswer.Cut(context.Response);
                    continue;
                }

                reply ??= Answer(received);
                var bytes = Encoding.UTF8.GetBytes(reply.Body);
                context.Response.StatusCode = reply.Status;
                context.Response.ContentType = "application/json; charset=utf-8";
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

    /// <summary>The stand-in's own answer; a row that wants a write done and then answered otherwise calls it itself.</summary>
    public Reply Answer(Received request)
    {
        if (request.Headers.GetValueOrDefault("Authorization")?.StartsWith("Bearer ", StringComparison.Ordinal) != true)
        {
            return Error(401, "unauthorized", "API token is invalid.");
        }

        if (request.Headers.GetValueOrDefault("Notion-Version") != Version)
        {
            return Error(400, "missing_version", "Notion-Version header failed validation");
        }

        lock (_gate)
        {
            return request.Step switch
            {
                "database" => new Reply(200, new JsonObject
                {
                    ["object"] = "database",
                    ["id"] = Database,
                    ["data_sources"] = new JsonArray([.. Enumerable.Range(0, DataSources).Select(i =>
                        (JsonNode)new JsonObject { ["id"] = i == 0 ? DataSource : Guid.NewGuid().ToString(), ["name"] = "Replies" })]),
                }.ToJsonString()),
                "schema" => new Reply(200, new JsonObject
                {
                    ["object"] = "data_source",
                    ["id"] = DataSource,
                    ["properties"] = new JsonObject(Properties.Select(property => KeyValuePair.Create<string, JsonNode?>(
                        property.Key,
                        new JsonObject { ["id"] = property.Value == "title" ? "title" : "p%3A" + property.Key, ["name"] = property.Key, ["type"] = property.Value, [property.Value] = new JsonObject() }))),
                }.ToJsonString()),
                "find" or "newest" => Query(request),
                "page" => CreatePage(request.Json),
                "comments" => ListComments(request.Query),
                "comment" => CreateComment(request.Json),
                _ => Error(404, "object_not_found", "Could not find what was asked for."),
            };
        }
    }

    /// <summary>
    /// A query: a compound <c>or</c> of <c>email.equals</c>, whose regard to case is not stated (exact here, unconfirmed),
    /// sorted by <c>created_time</c>; a page carries only the properties <c>filter_properties</c> names, and the list carries
    /// <c>has_more</c> and <c>next_cursor</c>.
    /// </summary>
    private Reply Query(Received request)
    {
        var body = request.Json;
        string[] allowed = ["filter", "sorts", "page_size", "result_type", "archive_status"];
        if (request.Query != "?filter_properties=Email" || body.Any(field => !allowed.Contains(field.Key)) || body["sorts"]![0]!["timestamp"]!.GetValue<string>() != "created_time")
        {
            return Error(400, "validation_error", "body failed validation");
        }

        var pages = _pages.ToList();
        if (body["filter"] is JsonObject filter)
        {
            var forms = filter["or"]!.AsArray();
            if (forms.Any(form => form!["property"]!.GetValue<string>() != "Email"))
            {
                return Error(400, "validation_error", "Could not find property");
            }

            var wanted = forms.Select(form => form!["email"]!["equals"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            pages = FilterLags ? [] : [.. pages.Where(page => page.Email is not null && wanted.Contains(page.Email))];
        }

        if (body["sorts"]![0]!["direction"]!.GetValue<string>() == "descending")
        {
            pages.Reverse();
        }

        var size = body["page_size"]!.GetValue<int>();
        return new Reply(200, List("page_or_data_source", pages.Take(size).Select(PageObject), pages.Count > size ? "next" : null));
    }

    private static string List(string type, IEnumerable<JsonObject> results, string? next) => new JsonObject
    {
        ["object"] = "list",
        ["results"] = new JsonArray([.. results]),
        ["next_cursor"] = next,
        ["has_more"] = next is not null,
        ["type"] = type,
        [type] = new JsonObject(),
    }.ToJsonString();

    private static JsonObject PageObject(Page page) => new()
    {
        ["object"] = "page",
        ["id"] = page.Id,
        ["in_trash"] = false,
        ["is_archived"] = false,
        ["properties"] = new JsonObject { ["Email"] = new JsonObject { ["id"] = "p%3AEmail", ["type"] = "email", ["email"] = page.Email } },
    };

    /// <summary>A create: the parent is the data source, the keys names or ids of its properties; 200 with the page.</summary>
    private Reply CreatePage(JsonObject body)
    {
        var properties = body["properties"]!.AsObject();
        if (body["parent"]!["data_source_id"]?.GetValue<string>() != DataSource
            || !properties.Select(property => property.Key).Order(StringComparer.Ordinal).SequenceEqual(["Email", "title"], StringComparer.Ordinal))
        {
            return Error(400, "validation_error", "body failed validation");
        }

        var texts = body["children"]!.AsArray().Select(block => Text(block!["paragraph"]!["rich_text"]!)).ToList();
        var title = Text(properties["title"]!["title"]!);
        if (texts.Append(title).Any(text => text.Length is 0 or > 2000))
        {
            return Error(400, "validation_error", "body failed validation");
        }

        var page = new Page(Guid.NewGuid().ToString(), title, properties["Email"]!["email"]!.GetValue<string>(), texts);
        _pages.Add(page);
        return new Reply(200, PageObject(page).ToJsonString());
    }

    /// <summary>The one text of a rich text the plugin sends; the limits page takes at most 2000 characters in it.</summary>
    private static string Text(JsonNode parts) => parts.AsArray().Single()!["text"]!["content"]!.GetValue<string>();

    /// <summary>The open comments of a page in ascending chronological order, at most 100 at a time.</summary>
    private Reply ListComments(string query)
    {
        var asked = System.Web.HttpUtility.ParseQueryString(query);
        var size = int.Parse(asked["page_size"]!, CultureInfo.InvariantCulture);
        if (size > 100)
        {
            return Error(400, "validation_error", "page_size should be at most 100");
        }

        var after = asked["start_cursor"] is { } cursor ? int.Parse(cursor["cursor/".Length..], CultureInfo.InvariantCulture) : 0;
        var all = _comments.Where(comment => comment.PageId == asked["block_id"]).ToList();
        var page = all.Skip(after).Take(size).ToList();
        var next = after + page.Count < all.Count ? string.Create(CultureInfo.InvariantCulture, $"cursor/{after + page.Count}") : null;
        return new Reply(200, List("comment", page.Select(CommentObject), next));
    }

    private static JsonObject CommentObject(Comment comment) => new()
    {
        ["object"] = "comment",
        ["id"] = comment.Id,
        ["parent"] = new JsonObject { ["type"] = "page_id", ["page_id"] = comment.PageId },
        ["rich_text"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = new JsonObject { ["content"] = comment.Text }, ["plain_text"] = comment.Text }),
    };

    private Reply CreateComment(JsonObject body)
    {
        var page = body["parent"]!["page_id"]!.GetValue<string>();
        var text = Text(body["rich_text"]!);
        if (_pages.All(held => held.Id != page))
        {
            return Error(404, "object_not_found", "Could not find the page.");
        }

        if (text.Length is 0 or > 2000)
        {
            return Error(400, "validation_error", "body failed validation");
        }

        var comment = new Comment(Guid.NewGuid().ToString(), page, text);
        _comments.Add(comment);
        return new Reply(200, CommentObject(comment).ToJsonString());
    }
}
