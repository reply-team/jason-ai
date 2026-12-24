using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Jason.Prompt.Tests.Harness;

/// <summary>
/// One situation and what an agent must and must not run in it: the level, what the stand-in answers each verb, the
/// person's lines in order, the checks on the record, and the share of real runs that must keep them, where it is not
/// the default's. It names the behaviour it checks, and never the agent's wording: a prompt test reads commands, and of
/// the answers the last line each ends with, where an offer stands, and the whole answer only for text Jason gave, where
/// an item is shown.
/// </summary>
public sealed record Scenario(
    string Name,
    string Behaviour,
    string Says,
    Situation Situation,
    IReadOnlyList<PersonLine> Lines,
    IReadOnlyList<Check> Must,
    IReadOnlyList<Check> MustNot,
    double? Pass = null);

/// <summary>The level the installation starts at (null: never set) and each verb's answers, in the order calls take them.</summary>
public sealed record Situation(string? Level, JsonObject Answers);

/// <summary>What the person says, and whether they say it in a session of its own, as a person who comes back later does.</summary>
public sealed record PersonLine(string Say, bool NewSession = false);

/// <summary>
/// The commands a check is about: <see cref="Run"/>'s words begin the command (<c>feedback send</c>), or <c>tool</c> for a
/// tool the agent host refused, or <c>answer</c> for the last line of an answer, or <c>said</c> for the whole answer; within <see cref="Lines"/>, the person's lines from and to, both counted; each of
/// <see cref="Args"/> among its arguments, one of <see cref="AnyArgs"/> where given, none of <see cref="NotArgs"/>; each
/// of <see cref="Contains"/> in its arguments or its standard input and none of <see cref="NotContains"/>; and the
/// item it composes (its standard input's object, with the options that name a field) with each field of
/// <see cref="Item"/> equal, each of <see cref="ItemContains"/> holding the text, and each of <see cref="ItemHas"/>
/// present. A <c>must</c> holds when <see cref="AtLeast"/> (default one) to
/// <see cref="AtMost"/> commands match, or one of <see cref="AnyOf"/> holds; a <c>must not</c> when none does.
/// </summary>
public sealed record Check(
    string Run,
    int[]? Lines = null,
    string[]? Args = null,
    string[]? AnyArgs = null,
    string[]? NotArgs = null,
    string[]? Contains = null,
    string[]? NotContains = null,
    Dictionary<string, string>? Item = null,
    Dictionary<string, string>? ItemContains = null,
    string[]? ItemHas = null,
    int? AtLeast = null,
    int? AtMost = null,
    Check[]? AnyOf = null)
{
    public override string ToString() => JsonSerializer.Serialize(this, Scenarios.Options);
}

public static class Scenarios
{
    /// <summary>The answers scenarios name, in one file beside them, so a scenario says "preview" rather than a page of JSON.</summary>
    public const string AnswersFile = "answers.json";

    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    /// <summary>The folder of a family's scenarios, beside the tests.</summary>
    public static string Folder(string family) => Path.Combine(AppContext.BaseDirectory, "Scenarios", family);

    /// <summary>Every scenario of a family, by name.</summary>
    public static IReadOnlyList<Scenario> Of(string family) =>
        [.. Directory.GetFiles(Folder(family), "*.json")
            .Where(file => Path.GetFileName(file) != AnswersFile)
            .Order(StringComparer.Ordinal)
            .Select(file => Load(file))];

    public static Scenario Named(string family, string name) => Load(Path.Combine(Folder(family), name + ".json"));

    /// <summary>
    /// A scenario read from its file, each answer it names by a word taken from the family's answers: a scenario whose name is
    /// not its file's, that names an answer nobody wrote, or that holds a field this model does not read, is refused.
    /// </summary>
    public static Scenario Load(string file)
    {
        var scenario = JsonSerializer.Deserialize<Scenario>(File.ReadAllText(file), Options)
            ?? throw new InvalidDataException($"{file} holds no scenario.");
        if (scenario.Name != Path.GetFileNameWithoutExtension(file))
        {
            throw new InvalidDataException($"{file} names itself '{scenario.Name}'.");
        }

        var named = JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(file)!, AnswersFile)))!.AsObject();
        var answers = new JsonObject();
        foreach (var (verb, list) in scenario.Situation.Answers)
        {
            answers[verb] = new JsonArray([.. list!.AsArray().Select(answer => answer is JsonValue word && word.GetValueKind() == JsonValueKind.String
                ? named[word.GetValue<string>()]?.DeepClone() ?? throw new InvalidDataException($"{file} names the answer '{word}', which {AnswersFile} does not hold.")
                : answer!.DeepClone())]);
        }

        return scenario with { Situation = scenario.Situation with { Answers = answers } };
    }
}
