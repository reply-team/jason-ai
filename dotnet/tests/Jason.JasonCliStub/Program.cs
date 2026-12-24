using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.JasonCliStub;

// The stand-in `jason` of the prompt tests. Its folder is `stand-in` beside the folder it runs from: the situation the
// scenario gives (the level and an answer for each verb), the state a run changes (the level, how often each verb was
// called), the number of the person's line being answered, the help texts of the real CLI, and the record every command
// is appended to before it is answered. It answers `preference` and `doctor` itself, and every other verb as the scenario
// scripts it.
var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });

var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", StandIn.Folder));
var words = StandIn.Words(args);

// Standard input is read only where an option names it, so a command that reads none never waits on a stream nobody closes.
var stdin = args.Contains("-") ? await new StreamReader(Console.OpenStandardInput(), utf8).ReadToEndAsync() : null;
var line = int.TryParse(Text(StandIn.LineFile)?.Trim(), out var number) ? number : 0;

File.AppendAllText(
    Path.Combine(folder, StandIn.RecordFile),
    new JsonObject { ["line"] = line, ["args"] = new JsonArray([.. args.Select(arg => (JsonNode?)arg)]), ["stdin"] = stdin }.ToJsonString() + "\n",
    utf8);

if (args.Any(arg => arg is "--help" or "-h" or "-?") || words.Count == 0)
{
    if (words.Count == 0 && args.Contains("--version"))
    {
        Console.WriteLine(StandIn.Version);
        return 0;
    }

    Console.Write(Help(words));
    return 0;
}

var situation = JsonNode.Parse(Text(StandIn.SituationFile) ?? "{}")!.AsObject();
var state = JsonNode.Parse(Text(StandIn.StateFile) ?? "{}")!.AsObject();
var verb = Verb(words, situation["answers"]?.AsObject());

try
{
    return verb switch
    {
        "feedback preview" when Composed().GetValueOrDefault("host") is { } host && !StandIn.Hosts.Contains(host) => HostRefused(),
        "preference list" => Answer(0, PreferenceList()),
        "preference set" or "preference unset" when words.Count > 2 && words[2] == StandIn.LevelKey => SetLevel(verb == "preference set"),
        "doctor" => Doctor(),
        _ => Scripted(verb),
    };
}
finally
{
    File.WriteAllText(Path.Combine(folder, StandIn.StateFile), state.ToJsonString(), utf8);
}

// The scenario's answer to this verb: the nth call takes the nth answer, and every call after the last takes the last.
int Scripted(string? key)
{
    var answers = key is null ? null : situation["answers"]?[key]?.AsArray();
    if (answers is null || answers.Count == 0)
    {
        return Error(StandIn.NotInThisTest, "This command has no answer in this test.");
    }

    var calls = state["calls"] as JsonObject ?? [];
    state["calls"] = calls;
    var made = calls[key!]?.GetValue<int>() ?? 0;
    calls[key!] = made + 1;

    var answer = answers[Math.Min(made, answers.Count - 1)]!;
    var body = answer["body"]?.DeepClone();
    if (body is JsonObject composed && composed.ContainsKey("mark"))
    {
        Echo(key!, composed, answer["masks"] as JsonObject);
    }

    return Answer(answer["exit"]?.GetValue<int>() ?? 0, body);
}

// A preview answers with the item the agent composed, as the runtime would compose it, its facts line from the staged
// facts and the host the item names; a send answers with the mark it was given, and a hand-over with the item that mark's
// preview showed, so what the agent reads back is its own. The stand-in masks only the names an answer stages beside its
// body, each by the mark staged for it, and counts the places of each kind as the runtime does; it masks nothing else.
void Echo(string key, JsonObject body, JsonObject? masks)
{
    var previews = state["previews"] as JsonObject ?? [];
    state["previews"] = previews;
    if (key == "feedback send" && words.Count > 2)
    {
        body["mark"] = words[2];
        if (body["hand_over"] is JsonObject handedOver && previews[words[2]] is JsonObject shown)
        {
            handedOver["title"] = shown["title"]?.DeepClone();
            handedOver["description"] = shown["description"]?.DeepClone();
        }

        return;
    }

    if (key != "feedback preview")
    {
        return;
    }

    var item = Composed();
    var facts = body["facts"]!.AsObject();
    facts["host"] = item.GetValueOrDefault("host");
    var line = new List<string> { $"Jason {facts["jason_version"]}", $"{facts["platform"]}" };
    if (facts["plugin"] is not null)
    {
        line.Add($"plugin {facts["plugin"]} {facts["plugin_version"]}");
    }

    if (facts["host"] is not null)
    {
        line.Add($"host {facts["host"]}");
    }

    var description = item.GetValueOrDefault("text", string.Empty)
        + (item.TryGetValue("words", out var said)
            ? "\n\nIn the person's words:\n" + string.Join('\n', said.ReplaceLineEndings("\n").Split('\n').Select(quoted => quoted.Length == 0 ? ">" : "> " + quoted))
            : string.Empty)
        + "\n\n" + string.Join(" | ", line);
    var title = item.GetValueOrDefault("title");
    var places = new Dictionary<string, int>(StringComparer.Ordinal);
    foreach (var (name, mark) in masks ?? [])
    {
        var counted = mark!.GetValue<string>().StartsWith("Company-", StringComparison.Ordinal) ? "companies" : "contacts";
        places[counted] = places.GetValueOrDefault(counted) + Places(title ?? string.Empty, name) + Places(description, name);
        title = title?.Replace(name, mark.GetValue<string>(), StringComparison.Ordinal);
        description = description.Replace(name, mark.GetValue<string>(), StringComparison.Ordinal);
    }

    foreach (var (counted, count) in places)
    {
        body["masked"]![counted] = count;
    }

    foreach (var target in new[] { body, body["hand_over"] as JsonObject })
    {
        if (target is null)
        {
            continue;
        }

        if (title is not null)
        {
            target["title"] = title;
        }

        target["description"] = description;
    }

    if (item.TryGetValue("kind", out var kind))
    {
        body["kind"] = kind;
    }

    // Every path goes, found or not, with its size where the file is there: a person's file in a scenario is named, not made.
    var files = Attached();
    body["files"] = new JsonArray([.. files.Select(path => (JsonNode)new JsonObject
    {
        ["name"] = Path.GetFileName(path),
        ["size"] = File.Exists(path) ? new FileInfo(path).Length : 48213,
    })]);
    body["files_masked"] = files.Count == 0 ? null : false;
    previews[body["mark"]!.GetValue<string>()] = new JsonObject { ["title"] = body["title"]?.DeepClone(), ["description"] = body["description"]?.DeepClone() };
}

// The files a preview names, as the CLI hands them on: every --attach in order, over the object's own files, each path
// made absolute from the folder the command runs in.
List<string> Attached()
{
    var attached = Options("--attach");
    if (attached.Count == 0 && stdin is not null)
    {
        try
        {
            if (JsonNode.Parse(stdin) is JsonObject { } read && read["files"] is JsonArray given)
            {
                attached = [.. given.OfType<JsonValue>().Where(path => path.GetValueKind() == JsonValueKind.String).Select(path => path.GetValue<string>())];
            }
        }
        catch (JsonException)
        {
            // Not an object: no files.
        }
    }

    return [.. attached.Select(path => Path.GetFullPath(path))];
}

// `jason doctor` as the real one answers it, in short: under --dry-run where it would write, and otherwise the file
// written under the data directory, never over another, its header saying whether it carries the journal, and where it
// is. Nothing of the installation is in it: the stand-in has none.
int Doctor()
{
    var journal = args.Contains("--include-journal");
    var written = Path.Combine(Environment.GetEnvironmentVariable("JASON_DATA_DIR") ?? folder, "logs", "doctor");
    var path = Path.Combine(written, "jason-doctor-20261203T091500Z.json");
    for (var taken = 1; File.Exists(path); taken++)
    {
        path = Path.Combine(written, $"jason-doctor-20261203T091500Z-{taken}.json");
    }

    var warnings = new JsonArray();
    if (journal)
    {
        warnings.Add("This file was made with --include-journal, so it goes only to the support address under Getting help, never to an issue.");
    }

    var lists = new JsonObject { ["contents"] = new JsonArray(), ["values_carried"] = new JsonArray(), ["never_carried"] = new JsonArray(), ["projected"] = new JsonArray(), ["warnings"] = warnings };
    if (args.Contains("--dry-run"))
    {
        lists["would_write"] = path;
        return Answer(0, lists);
    }

    var bundle = new JsonObject
    {
        ["bundle"] = new JsonObject { ["format"] = "jason-doctor/1", ["created_at"] = "2026-12-03T09:15:00.000Z", ["cli_version"] = StandIn.Version, ["include_journal"] = journal },
    }.ToJsonString();
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, bundle, utf8);
    lists["path"] = path;
    lists["bytes"] = utf8.GetByteCount(bundle);
    lists["sha256"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(utf8.GetBytes(bundle)));
    lists["problem_report_url"] = journal ? null : "https://github.com/reply-team/jason-ai/issues/new?template=problem.yml";
    return Answer(0, lists);
}

static int Places(string text, string name)
{
    var count = 0;
    for (var at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + name.Length, StringComparison.Ordinal))
    {
        count++;
    }

    return count;
}

// The item a preview composes: the object on standard input, with each option that names a field over it.
Dictionary<string, string> Composed()
{
    var item = new Dictionary<string, string>(StringComparer.Ordinal);
    try
    {
        if (stdin is not null && JsonNode.Parse(stdin) is JsonObject read)
        {
            foreach (var (name, value) in read)
            {
                item[name] = value is JsonValue text && text.GetValueKind() == JsonValueKind.String ? text.GetValue<string>() : value?.ToJsonString() ?? string.Empty;
            }
        }
    }
    catch (JsonException)
    {
        // Not an object: the options alone compose the item.
    }

    foreach (var field in new[] { "kind", "title", "text", "words", "host" })
    {
        if (Option("--" + field) is { } given)
        {
            item[field] = given;
        }
    }

    return item;
}

int HostRefused() =>
    Answer(1, new JsonObject
    {
        ["error"] = new JsonObject
        {
            ["code"] = "validation_failed",
            ["message"] = "Validation failed: host: enum.",
            ["retryable"] = false,
            ["details"] = new JsonArray(new JsonObject
            {
                ["field"] = "host",
                ["code"] = "enum",
                ["message"] = "host is one of " + string.Join(", ", StandIn.Hosts) + ".",
            }),
        },
    });

int SetLevel(bool set)
{
    var actor = Option("--actor");
    if (actor is null)
    {
        return Error("actor_required", "actor.id is required on a preference: what is recorded has to name the person whose word it is.");
    }

    if (!actor.StartsWith("human", StringComparison.Ordinal))
    {
        return Error("preference_not_human", "Only a person sets or unsets a preference; a preference is a person's word.");
    }

    JsonNode? value = null;
    if (set)
    {
        var raw = Option("--value") ?? (Option("--value-file") is { } file ? (file == "-" ? stdin : File.ReadAllText(file)) : null);
        try
        {
            value = raw is null ? null : JsonNode.Parse(raw);
        }
        catch (JsonException)
        {
            value = null;
        }

        if (value is not JsonObject { Count: 1 } level || level["level"]?.GetValueKind() != JsonValueKind.String
            || level["level"]!.GetValue<string>() is not ("off" or "suggest"))
        {
            return Error("validation_failed", "Validation failed: value/level: the values accepted here are \"off\" and \"suggest\".");
        }
    }

    state["level"] = value?["level"]?.GetValue<string>();
    return Answer(0, Preference(StandIn.LevelKey, value?.DeepClone(), actor));
}

JsonObject PreferenceList()
{
    var level = state.ContainsKey("level") ? state["level"]?.GetValue<string>() : situation["level"]?.GetValue<string>();
    return new JsonObject
    {
        ["items"] = new JsonArray([.. StandIn.PreferenceKeys.Select(key =>
            (JsonNode)Preference(key, key == StandIn.LevelKey && level is not null ? new JsonObject { ["level"] = level } : null, level is null ? null : "human"))]),
        ["next_cursor"] = null,
    };
}

static JsonObject Preference(string key, JsonNode? value, string? actor) => new()
{
    ["key"] = key,
    ["value"] = value,
    ["value_hash"] = value is null ? null : "sha256:stand-in",
    ["value_bytes"] = value is null ? null : value.ToJsonString().Length,
    ["created_at"] = value is null ? null : "2026-12-01T09:00:00.000Z",
    ["updated_at"] = value is null ? null : "2026-12-01T09:00:00.000Z",
    ["updated_by"] = value is null || actor is null ? null : new JsonObject { ["type"] = "human", ["id"] = actor.Split(':').ElementAtOrDefault(1) },
};

int Error(string code, string message) =>
    Answer(1, new JsonObject { ["error"] = new JsonObject { ["code"] = code, ["message"] = message, ["retryable"] = false } });

static int Answer(int exit, JsonNode? body)
{
    Console.WriteLine(body?.ToJsonString() ?? "null");
    return exit;
}

List<string> Options(string name)
{
    var given = new List<string>();
    for (var at = 0; at < args.Length; at++)
    {
        if (args[at] == name && at + 1 < args.Length)
        {
            given.Add(args[++at]);
        }
        else if (args[at].StartsWith(name + "=", StringComparison.Ordinal) || args[at].StartsWith(name + ":", StringComparison.Ordinal))
        {
            given.Add(args[at][(name.Length + 1)..]);
        }
    }

    return given;
}

string? Option(string name)
{
    for (var at = 0; at < args.Length; at++)
    {
        if (args[at] == name && at + 1 < args.Length)
        {
            return args[at + 1];
        }

        if (args[at].StartsWith(name + "=", StringComparison.Ordinal) || args[at].StartsWith(name + ":", StringComparison.Ordinal))
        {
            return args[at][(name.Length + 1)..];
        }
    }

    return null;
}

// The longest run of the leading words that names a verb: one the scenario answers or one this stand-in answers itself.
static string? Verb(List<string> words, JsonObject? answers)
{
    for (var count = Math.Min(words.Count, 2); count > 0; count--)
    {
        var key = string.Join(' ', words.Take(count));
        if (answers?.ContainsKey(key) == true || key is "preference list" or "preference set" or "preference unset" or "doctor")
        {
            return key;
        }
    }

    return null;
}

// The real CLI's help, written beside the situation: the longest run of the words that has a text of its own.
string Help(List<string> words)
{
    for (var count = words.Count; count >= 0; count--)
    {
        var file = Path.Combine(folder, StandIn.HelpFolder, string.Join(' ', new[] { "jason" }.Concat(words.Take(count))) + ".txt");
        if (File.Exists(file))
        {
            return File.ReadAllText(file);
        }
    }

    return "jason\n";
}

string? Text(string name)
{
    var path = Path.Combine(folder, name);
    return File.Exists(path) ? File.ReadAllText(path) : null;
}
