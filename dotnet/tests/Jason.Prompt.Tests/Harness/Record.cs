using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.JasonCliStub;

namespace Jason.Prompt.Tests.Harness;

/// <summary>
/// One command an agent ran, at the person's line it was answering: <c>jason</c> with its arguments and what it read on
/// standard input, from the stand-in's record; or <c>tool</c>, a tool the agent host refused it, with the tool's name and
/// what it asked; or <c>answer</c>, the last line the agent's answer to that line ended with, where an offer stands; or
/// <c>said</c>, that answer whole, as its standard input, where an item is shown.
/// </summary>
public sealed record Invocation(int Line, string Program, IReadOnlyList<string> Args, string? Stdin)
{
    public const string Jason = "jason";

    public const string Tool = "tool";

    public const string Answer = "answer";

    public const string Said = "said";

    /// <summary>The verb of a <c>jason</c> command and what follows it up to the first option, its actor read past.</summary>
    public IReadOnlyList<string> Words => StandIn.Words(Args);

    /// <summary>Its arguments, then what it read, one text a check looks for words in.</summary>
    public string Text => string.Join(' ', Args) + (Stdin is null ? string.Empty : "\n" + Stdin);

    /// <summary>
    /// The item a <c>feedback preview</c> composes: the object on standard input, with each option that names a field over
    /// it, as the CLI reads them, and the files every <c>--attach</c> names in place of the object's, as its own argument or
    /// joined to it by <c>=</c> or <c>:</c>, each of which the CLI takes. Fields are compared as text; an object's or a
    /// list's text is its JSON.
    /// </summary>
    public IReadOnlyDictionary<string, string> Item()
    {
        var item = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Stdin is not null)
        {
            try
            {
                if (JsonNode.Parse(Stdin) is JsonObject read)
                {
                    foreach (var (name, value) in read)
                    {
                        item[name] = value is JsonValue text && text.GetValueKind() == JsonValueKind.String ? text.GetValue<string>() : value?.ToJsonString() ?? "null";
                    }
                }
            }
            catch (JsonException)
            {
                // A body that is not JSON composes no item from standard input; its options still do.
            }
        }

        var attached = new JsonArray();
        for (var at = 0; at < Args.Count; at++)
        {
            if (at + 1 < Args.Count && Args[at] is "--kind" or "--title" or "--text" or "--words" or "--host" or "--plugin" or "--binding")
            {
                item[Args[at][2..]] = Args[at + 1];
            }
            else if (at + 1 < Args.Count && Args[at] == "--attach")
            {
                attached.Add(Args[at + 1]);
            }
            else if (Args[at].StartsWith("--attach=", StringComparison.Ordinal) || Args[at].StartsWith("--attach:", StringComparison.Ordinal))
            {
                attached.Add(Args[at]["--attach=".Length..]);
            }
        }

        if (attached.Count > 0)
        {
            item["files"] = attached.ToJsonString();
        }

        return item;
    }

    // A whole answer is in the run's report already, under what the agent answered: here it is named by its length only.
    public override string ToString() =>
        Program == Said
            ? $"line {Line}: said ({Stdin?.Length ?? 0} characters)"
            : $"line {Line}: {Program} {string.Join(' ', Args.Select(arg => arg.Contains(' ', StringComparison.Ordinal) || arg.Length == 0 ? $"'{arg}'" : arg))}"
                + (Stdin is null ? string.Empty : $" <<< {Stdin.Trim()}");
}

public static class Record
{
    /// <summary>The stand-in's record, one command a line, in the order they ran; none where nothing ran.</summary>
    public static IReadOnlyList<Invocation> Read(string path) =>
        File.Exists(path)
            ? [.. File.ReadAllLines(path).Where(line => line.Length > 0).Select(line =>
            {
                var entry = JsonNode.Parse(line)!.AsObject();
                return new Invocation(
                    entry["line"]!.GetValue<int>(),
                    Invocation.Jason,
                    [.. entry["args"]!.AsArray().Select(arg => arg!.GetValue<string>())],
                    entry["stdin"]?.GetValue<string>());
            })]
            : [];
}
