using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jason.Contracts.Feedback;

/// <summary>
/// The feedback contracts this build publishes, read once from the documents under <c>docs/contracts/feedback/</c> embedded
/// into this assembly: the file a plugin author reads is the file the runtime enforces. A family of its own, beside the
/// operations, the delivery, events and subscription contracts and never inside any of them.
/// </summary>
public static class FeedbackCatalog
{
    private const string ResourcePrefix = "Jason.Contracts.Feedback.";
    private const string ResourceSuffix = ".json";

    private static readonly Dictionary<string, FeedbackContract> ByIdentifier = Read();

    public static IReadOnlyList<FeedbackContract> All { get; } =
        [.. ByIdentifier.Values.OrderBy(contract => contract.Id, StringComparer.Ordinal)];

    public static FeedbackContract? Find(string operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return ByIdentifier.GetValueOrDefault(operation);
    }

    public static bool Knows(string operation) => Find(operation) is not null;

    private static Dictionary<string, FeedbackContract> Read()
    {
        var assembly = typeof(FeedbackCatalog).GetTypeInfo().Assembly;
        var contracts = new Dictionary<string, FeedbackContract>(StringComparer.Ordinal);

        foreach (var resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !resource.EndsWith(ResourceSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            var file = resource[ResourcePrefix.Length..];
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"{file}: the embedded document could not be opened.");

            JsonNode? document;
            try
            {
                document = JsonNode.Parse(stream);
            }
            catch (JsonException error)
            {
                throw new InvalidOperationException($"{file}: the document is not valid JSON.", error);
            }

            var contract = FeedbackContract.Parse(file, document);
            if (!contracts.TryAdd(contract.Id, contract))
            {
                throw new InvalidOperationException($"{file}: `{contract.Id}` is published twice, and a send has one contract.");
            }
        }

        return contracts;
    }
}
