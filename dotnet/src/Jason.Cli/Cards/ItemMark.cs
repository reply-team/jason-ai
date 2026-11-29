using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jason.Cli.Cards;

/// <summary>
/// The mark of an item a card shows whole, jason-mark-1: a short fingerprint of what the person reads, which the strip
/// under the card recomputes from its own read of the same item before a press, and decides nothing when they differ.
/// Not a secret and not a signature.
/// </summary>
/// <remarks>
/// The input is the item as <c>approval.get</c> or <c>decision.get</c> answers it, parsed: the mark is over the decoded
/// strings, never the JSON text. Each field, in a fixed order, is a netstring over UTF-8: its byte length in decimal, a
/// colon, its bytes, a comma; or <c>-,</c> where its path meets null or a missing member. The mark is the first 16
/// lowercase hexadecimal digits of the SHA-256 of the concatenation. An approval's fields: the name, the kind, its id, its
/// <c>subject_hash</c> (the runtime's own hash of what is approved, so none of the subject's fields is listed here),
/// operation, preview.summary, preview.contact.name, preview.contact.channel, preview.contact.value, the number of
/// doubts, and each doubt's source, by.type, by.id, role, code, note and line. A question's: the name, the kind, its id,
/// question, the number of options, and each option's label and detail. Status and the moments are not in it: whether
/// the item still waits is checked apart. An approval with no subject_hash as text, an item whose field is neither text
/// nor absent, or whose list is not a list of objects, has no mark, and so no deciding button.
/// </remarks>
internal static class ItemMark
{
    public const string Name = "jason-mark-1";

    /// <summary>
    /// An approval's fields after its id. The subject itself is held by the runtime's own canonical hash of it, which cannot
    /// drift from the operations' contracts as a list of the subject's fields would; a subject_hash that is not text gives no mark.
    /// </summary>
    private static readonly string[][] ApprovalFields =
    [
        ["subject_hash"],
        ["operation"],
        ["preview", "summary"],
        ["preview", "contact", "name"],
        ["preview", "contact", "channel"],
        ["preview", "contact", "value"],
    ];

    private static readonly string[][] DoubtFields = [["source"], ["by", "type"], ["by", "id"], ["role"], ["code"], ["note"], ["line"]];

    private static readonly string[][] OptionFields = [["label"], ["detail"]];

    /// <summary>The mark of an approval or a question, or null where the item gives none.</summary>
    public static string? Of(JsonNode? item)
    {
        if (item is not JsonObject whole || McpServer.Text(whole["id"]) is not { } id)
        {
            return null;
        }

        var approval = id.StartsWith("apr_", StringComparison.Ordinal);
        if (!approval && !id.StartsWith("dec_", StringComparison.Ordinal))
        {
            return null;
        }

        var fields = new List<string?> { Name, approval ? "approval" : "decision", id };
        bool ok;
        if (approval)
        {
            ok = McpServer.Text(whole["subject_hash"]) is not null
                && TryAdd(fields, whole, ApprovalFields)
                && TryAddList(fields, Field(whole, ["preview", "doubts"]), DoubtFields);
        }
        else
        {
            ok = TryAdd(fields, whole, [["question"]]) && TryAddList(fields, Field(whole, ["options"]), OptionFields);
        }

        return ok ? Hash(fields) : null;
    }

    /// <summary>What a path reaches: the node, null where it meets null or a missing member, or <see cref="Malformed"/> where it meets anything but an object on the way.</summary>
    private static JsonNode? Field(JsonObject from, string[] path)
    {
        JsonNode? node = from;
        foreach (var step in path)
        {
            if (node is null)
            {
                return null;
            }

            if (node is not JsonObject inner)
            {
                return Malformed;
            }

            node = inner[step];
        }

        return node;
    }

    /// <summary>A node no item holds, standing for a path that met a value that is not an object on its way.</summary>
    private static readonly JsonNode Malformed = new JsonObject();

    private static bool TryAdd(List<string?> fields, JsonObject from, string[][] paths)
    {
        foreach (var path in paths)
        {
            var node = Field(from, path);
            if (node is null)
            {
                fields.Add(null);
            }
            else if (!ReferenceEquals(node, Malformed) && McpServer.Text(node) is { } text)
            {
                fields.Add(text);
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryAddList(List<string?> fields, JsonNode? list, string[][] paths)
    {
        if (list is null)
        {
            fields.Add("0");
            return true;
        }

        if (list is not JsonArray entries || entries.Any(entry => entry is not JsonObject))
        {
            return false;
        }

        fields.Add(entries.Count.ToString(CultureInfo.InvariantCulture));
        return entries.All(entry => TryAdd(fields, (JsonObject)entry!, paths));
    }

    private static string Hash(List<string?> fields)
    {
        using var bytes = new MemoryStream();
        foreach (var field in fields)
        {
            if (field is null)
            {
                bytes.Write("-,"u8);
                continue;
            }

            var utf8 = Encoding.UTF8.GetBytes(field);
            bytes.Write(Encoding.ASCII.GetBytes(utf8.Length.ToString(CultureInfo.InvariantCulture) + ":"));
            bytes.Write(utf8);
            bytes.Write(","u8);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()))[..16];
    }
}
