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
/// strings, never the JSON text. Each field, in a fixed order, is a netstring over UTF-8 — its byte length in decimal, a
/// colon, its bytes, a comma — or <c>-,</c> where its path meets null or a missing member; the mark is the first 16
/// lowercase hexadecimal digits of the SHA-256 of the concatenation. An approval's fields: the name, the kind, its id,
/// operation, <c>preview.summary</c>, then of <c>subject.input.args</c> (A) and <c>subject.input.follows</c> (F):
/// A.channel, A.sender.external_id, A.sender.address, preview.contact.name, preview.contact.channel,
/// preview.contact.value, A.thread.external_id, F.work_item, F.reference, F.because, A.message.subject, A.message.body,
/// A.body, A.note, the number of doubts, and each doubt's source, by.type, by.id, role, code, note and line. A question's:
/// the name, the kind, its id, question, the number of options, and each option's label and detail. Status and the
/// moments are not in it: whether the item still waits is checked apart. An item whose field is neither text nor absent,
/// or whose list is not a list of objects, has no mark, and so no deciding button.
/// </remarks>
internal static class ItemMark
{
    public const string Name = "jason-mark-1";

    private static readonly string[][] ApprovalFields =
    [
        ["operation"],
        ["preview", "summary"],
        ["subject", "input", "args", "channel"],
        ["subject", "input", "args", "sender", "external_id"],
        ["subject", "input", "args", "sender", "address"],
        ["preview", "contact", "name"],
        ["preview", "contact", "channel"],
        ["preview", "contact", "value"],
        ["subject", "input", "args", "thread", "external_id"],
        ["subject", "input", "follows", "work_item"],
        ["subject", "input", "follows", "reference"],
        ["subject", "input", "follows", "because"],
        ["subject", "input", "args", "message", "subject"],
        ["subject", "input", "args", "message", "body"],
        ["subject", "input", "args", "body"],
        ["subject", "input", "args", "note"],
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
            ok = TryAdd(fields, whole, ApprovalFields) && TryAddList(fields, Field(whole, ["preview", "doubts"]), DoubtFields);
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
