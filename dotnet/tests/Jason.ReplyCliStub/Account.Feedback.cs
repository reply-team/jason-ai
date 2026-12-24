using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

// Deliberately in the global namespace with the rest of this program.

/// <summary>
/// The raw calls the official package makes for a person's feedback on Jason: <c>api /v3/support/jason-feedback --method
/// POST --body -</c>, which Reply makes a request of under the account's own user, and, from the release that added
/// <c>--form</c>, <c>api /v3/support/jason-feedback/&lt;id&gt;/attachments --method POST --form file=@&lt;path&gt;</c>,
/// which adds one file to it. reply-cli prints any answer of the raw call as <c>{code, data}</c> on stdout, Reply's status
/// and body, and exits 1 at 400 or above, so that is what this answers. Reply's answers are imitated from the routes'
/// published shapes: the request it made, at 201, or its validation problem, at 400, and the same request again for a key
/// it holds with the same item, or 409 for one it holds with another; a file added, at 201, a request it holds nothing
/// under, at 404, a form with no file in its part <c>file</c>, an empty file or one over 25 MB, at 400, and an eleventh
/// file, at 409. Every other answer of Reply's is one a test scripts with <c>prints</c>. <c>api --help</c> is printed as
/// each release prints it.
/// </summary>
internal static partial class Account
{
    /// <summary>The requests Reply made of the items it was sent, oldest first, each with the files added to it.</summary>
    private const string FeedbackFile = "feedback.json";

    private const long MaxFileBytes = 25L * 1024 * 1024;

    private const int MaxFiles = 10;

    private static readonly string[] FeedbackKinds = ["problem", "idea", "question"];

    /// <summary><c>reply api --help</c> as the release <see cref="Jason.ReplyCliStub.ReplyCliRelease"/> names prints it.</summary>
    private const string OlderHelp = """
        Usage: reply api [options] <path>

        Raw authenticated request to a v3 endpoint; prints {code, data}

        Arguments:
          path             v3 path as in the docs, e.g. /v3/whoami; query goes in the path

        Options:
          --method <verb>  HTTP method (default GET; POST when --body is given)
          --body <json>    JSON body: inline, @file, or - for stdin
          -h, --help       display help for command

        Docs: https://docs.reply.io/api-reference/introduction

        """;

    /// <summary><c>reply api --help</c> as the release that added <c>--form</c> and <c>--header</c> prints it to a pipe.</summary>
    private const string NewerHelp = """
        Usage: reply api [options] <path>

        Raw authenticated request to a v3 endpoint; prints {code, data}

        Arguments:
          path               v3 path as in the docs, e.g. /v3/whoami; query goes in the
                             path

        Options:
          --method <verb>    HTTP method (default GET; POST when --body or --form is
                             given)
          --body <json>      JSON body: inline, @file, or - for stdin
          --form <field>     A multipart/form-data part: name=@path sends a file,
                             name=value a text (repeat for more) (default: [])
          --header <header>  Add a request header, 'Name: value' (repeat for more)
                             (default: [])
          -h, --help         display help for command

        Docs: https://docs.reply.io/api-reference/introduction

        Use the path exactly as in the docs (starts with /v3); the query string
        goes in the path.

        Examples:
          reply api /v3/whoami                        # your identity + team
          reply api /v3/sequences                     # list sequences
          reply api /v3/contacts --pretty             # list contacts (indented)
          reply api /v3/sequences/12345               # one sequence by id
          reply api /v3/contacts --body @contact.json # create a contact (POST; body per docs)
          echo '<json>' | reply api /v3/contacts --body -   # body from stdin
          reply api /v3/support/requests/CS-1234/attachments --form file=@shot.png   # add a file
          reply api /v3/voices --form audioFile=@sample.mp3 --form 'name=Sales voice' --form languageCode=en
          reply api /v3/sequences --body @sequence.json --header 'Idempotency-Key: 3f9c1e'

        --form sends its parts in the order given, each under the name you give it:
        the field names in the endpoint's docs. A file's bytes go as they are, with its
        name and a type from its extension (application/octet-stream when the CLI does
        not know it). A value that starts with @ is always a file's path, never a text.

        --header cannot set a header the CLI sets itself: Authorization, User-Agent,
        Content-Type, X-TEAM-ID, X-USER-ID, X-User-Email (use --api-key, --team-id,
        --user-id, --user-email), nor one the HTTP connection sets: Host,
        Content-Length, Transfer-Encoding, Connection, Keep-Alive, Upgrade, Expect.

        Git Bash / MSYS on Windows rewrites a leading-slash argument into a Windows
        path, and quoting does not help. Double the slash — reply api //v3/whoami —
        or set MSYS_NO_PATHCONV=1. PowerShell, macOS and Linux are unaffected.

        """;

    /// <summary>
    /// <c>reply api --help</c>: commander prints it before any account is read, so it asks for no sign-in; it is recorded
    /// with the rest, under the profile named, where a store this stand-in planted is found. A test may script it, by a
    /// <c>prints</c> instruction whose <c>match</c> is <c>--help</c>, to print something else and exit as it says; an
    /// instruction for the raw call that names no match is left for the call it was meant for. A help that hangs is held
    /// where the package's clock can be moved, not here, where it would cost a test the help's whole ten seconds.
    /// </summary>
    public static async Task<int> ApiHelpAsync(string profile, string[] argv)
    {
        var store = Locate();
        if (File.Exists(Path.Combine(store, MarkerFile)))
        {
            var root = Path.Combine(store, profile);
            Directory.CreateDirectory(root);
            RecordCommand(root, "api", ["--help"], null, argv);
            if (TakeCommand(root, "api", argv, matchedOnly: true) is { } instruction && Text(instruction, "kind") == "prints")
            {
                return await PlayAsync(instruction);
            }
        }

        await Console.Out.WriteAsync(KnowsFormAndHeader() ? NewerHelp : OlderHelp);
        return 0;
    }

    private static Ending FeedbackMade(string root, Parsed line, string? stdin)
    {
        JsonObject? item;
        try
        {
            item = stdin is null ? null : JsonNode.Parse(stdin) as JsonObject;
        }
        catch (JsonException)
        {
            item = null;
        }

        var refused = new JsonArray();
        var kind = Text(item, "kind");
        var title = Text(item, "title");
        var description = Text(item, "description");
        if (!FeedbackKinds.Contains(kind))
        {
            refused.Add(Problem("/kind", "Kind must be one of problem, idea, question."));
        }

        if (title.Trim().Length == 0 || title.Length > 255 || title.Contains('\n', StringComparison.Ordinal))
        {
            refused.Add(Problem("/title", "Title is required, one line, at most 255 characters."));
        }

        if (description.Trim().Length == 0 || description.Length > 8000)
        {
            refused.Add(Problem("/description", "Description is required, at most 8000 characters."));
        }

        if (refused.Count > 0)
        {
            return new Ending(1, Answer(400, new JsonObject { ["title"] = "Bad Request", ["status"] = 400, ["errors"] = refused }), null);
        }

        var made = Read(root, FeedbackFile);
        string? key = null;
        if (line.Option("--header") is { } header)
        {
            var colon = header.IndexOf(':', StringComparison.Ordinal);
            if (colon < 1)
            {
                return Refused("usage.api", "--header takes 'Name: value'.", exit: 2);
            }

            key = string.Equals(header[..colon].Trim(), "Idempotency-Key", StringComparison.OrdinalIgnoreCase) ? header[(colon + 1)..].Trim() : null;
        }

        // Reply holds a key a day for the user who sent it: the same item under it is answered with the request it made,
        // and another item under it is refused, with nothing made.
        if (key is not null && made.OfType<JsonObject>().FirstOrDefault(entry => (string?)entry["key"] == key) is { } first)
        {
            return Text(first, "kind") == kind && Text(first, "title") == title && Text(first, "description") == description
                ? new Ending(0, Answer(201, RequestShown(first)), null)
                : new Ending(1, Answer(409, new JsonObject { ["status"] = 409, ["code"] = "idempotency.idempotencyKeyReused" }), null);
        }

        var id = "FB-" + (made.Count + 1).ToString(CultureInfo.InvariantCulture);
        var createdAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        made.Add(new JsonObject
        {
            ["id"] = id,
            ["kind"] = kind,
            ["title"] = title,
            ["description"] = description,
            ["status"] = "new",
            ["createdAt"] = createdAt,
            ["key"] = key,
            ["files"] = new JsonArray(),
        });
        Write(root, FeedbackFile, made);

        return new Ending(0, Answer(201, RequestShown((JsonObject)made[^1]!)), null);
    }

    /// <summary>
    /// One file added to a request Reply made, from the form's part named <c>file</c>, the one Reply's route reads.
    /// reply-cli splits a field at its first <c>=</c>, takes all after <c>=@</c> as a file's path, and reads the file whole
    /// before anything goes; it refuses, as its own usage errors and in its own words, a field with no <c>=</c> or no name,
    /// <c>@-</c>, and a file it cannot read. Reply refuses a form with no file under <c>file</c>, an empty file or one over
    /// 25 MB, a request it holds nothing under, and an eleventh file.
    /// </summary>
    private static Ending FileAdded(string root, string id, Parsed line)
    {
        var field = line.Option("--form")!;
        var equals = field.IndexOf('=', StringComparison.Ordinal);
        if (equals <= 0)
        {
            var missing = equals < 0 ? "no =" : "no name before its =";
            return Refused("usage.api", $"--form takes name=value or name=@path; '{field}' has {missing}.", exit: 2);
        }

        var part = field[..equals];
        var value = field[(equals + 1)..];
        var path = value.StartsWith('@') ? value[1..] : null;
        if (path == "-")
        {
            return Refused(
                "usage.api", $"--form {part}=@- would read stdin, which --form does not do.", exit: 2,
                hint: "Write the content to a file and give its path.");
        }

        if (path is not null && Directory.Exists(path))
        {
            return Refused("usage.api", $"Could not read '{path}' for --form {part}: it is a directory.", exit: 2);
        }

        if (path is not null && (!File.Exists(path) || !Readable(path)))
        {
            var reason = File.Exists(path) ? $"EACCES: permission denied, open '{path}'" : $"ENOENT: no such file or directory, stat '{path}'";
            return Refused("usage.api", $"Could not read '{path}' for --form {part}.", exit: 2, hint: reason);
        }

        if (part != "file" || path is null)
        {
            var required = new JsonArray(Problem("/file", "The file field is required."));
            return new Ending(1, Answer(400, new JsonObject { ["title"] = "Bad Request", ["status"] = 400, ["errors"] = required }), null);
        }

        var made = Read(root, FeedbackFile);
        if (made.OfType<JsonObject>().FirstOrDefault(entry => (string?)entry["id"] == id) is not { } request)
        {
            return new Ending(1, Answer(404, new JsonObject { ["status"] = 404, ["code"] = "jasonFeedback.notFound" }), null);
        }

        var size = new FileInfo(path).Length;
        if (size == 0 || size > MaxFileBytes)
        {
            return new Ending(1, Answer(400, new JsonObject { ["title"] = "Bad Request", ["status"] = 400, ["errors"] = new JsonArray(Problem("/file", "The file is empty or over 25 MB.")) }), null);
        }

        if (request["files"] is not JsonArray files)
        {
            files = [];
            request["files"] = files;
        }

        if (files.Count >= MaxFiles)
        {
            return new Ending(1, Answer(409, new JsonObject { ["status"] = 409, ["code"] = "jasonFeedback.fileLimitReached" }), null);
        }

        files.Add(new JsonObject { ["name"] = Path.GetFileName(path), ["size"] = size });
        Write(root, FeedbackFile, made);
        return new Ending(0, Answer(201, new JsonObject { ["id"] = id + "-" + files.Count.ToString(CultureInfo.InvariantCulture) }), null);
    }

    private static bool Readable(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A request as Reply answers it: without the key and the files this stand-in keeps beside it.</summary>
    private static JsonObject RequestShown(JsonObject request) => new()
    {
        ["id"] = request["id"]?.DeepClone(),
        ["kind"] = request["kind"]?.DeepClone(),
        ["title"] = request["title"]?.DeepClone(),
        ["status"] = request["status"]?.DeepClone(),
        ["createdAt"] = request["createdAt"]?.DeepClone(),
    };

    private static JsonObject Answer(int status, JsonObject data) => new() { ["code"] = status, ["data"] = data };

    private static JsonObject Problem(string pointer, string detail) => new() { ["pointer"] = pointer, ["detail"] = detail };
}
