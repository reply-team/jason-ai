using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

// Deliberately in the global namespace with the rest of this program.

/// <summary>
/// The one raw call the official package makes, <c>api /v3/support/jason-feedback --method POST --body -</c>: a person's
/// feedback on Jason, which Reply makes a request of under the account's own user. reply-cli prints any answer of the raw
/// call as <c>{code, data}</c> on stdout, Reply's status and body, and exits 1 at 400 or above, so that is what this
/// answers. Reply's answer to this route is imitated from the route's published shape: the request it made, at 201, or its
/// validation problem, at 400. Every other answer of Reply's is one a test scripts with <c>prints</c>.
/// </summary>
internal static partial class Account
{
    /// <summary>The requests Reply made of the items it was sent, oldest first.</summary>
    private const string FeedbackFile = "feedback.json";

    private static readonly string[] FeedbackKinds = ["problem", "idea", "question"];

    private static Ending FeedbackMade(string root, string? stdin)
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
        });
        Write(root, FeedbackFile, made);

        return new Ending(0, Answer(201, new JsonObject
        {
            ["id"] = id,
            ["kind"] = kind,
            ["title"] = title,
            ["status"] = "new",
            ["createdAt"] = createdAt,
        }), null);
    }

    private static JsonObject Answer(int status, JsonObject data) => new() { ["code"] = status, ["data"] = data };

    private static JsonObject Problem(string pointer, string detail) => new() { ["pointer"] = pointer, ["detail"] = detail };
}
