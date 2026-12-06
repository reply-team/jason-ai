using System.Text.Json.Nodes;
using Jason.Contracts.Events;
using Jason.Contracts.Notifications;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Tests;

namespace Jason.Contracts.Tests.Events;

/// <summary>
/// The events contract: a family of its own beside the canonical operations and the delivery contract, never among
/// either. A read of what happened at a provider belongs to no campaign, so it is not work a work item could name, a
/// route could carry or a lease would be sized for; and it is not a pointer put in front of a person.
/// </summary>
[Pages]
public sealed class EventsContractTests
{
    [Fact]
    [Critical(Family.R3, "the events family is one document")]
    public void The_family_publishes_one_contract_events_read_at_version_1()
    {
        var contract = Assert.Single(EventsCatalog.All);

        Assert.Equal("events.read", contract.Id);
        Assert.Equal(1, contract.Version);
        Assert.Equal(EventsContract.CurrentVersion, contract.Version);
        Assert.Equal(60_000, contract.TimeoutMs);
        Assert.Equal(
            [
                ("events_unreachable", FailureClass.Transient),
                ("events_unauthorized", FailureClass.Permanent),
                ("events_unsupported", FailureClass.Permanent),
                ("events_cursor_unknown", FailureClass.Permanent),
            ],
            contract.FailureCodes.Select(code => (code.Code, code.Class)));
        Assert.Same(contract, EventsCatalog.Find("events.read"));
        Assert.True(EventsCatalog.Knows("events.read"));
    }

    [Fact]
    public void A_read_is_neither_a_canonical_operation_nor_a_delivery()
    {
        Assert.False(OperationCatalog.Knows("events.read"));
        Assert.False(DeliveryCatalog.Knows("events.read"));
        Assert.False(EventsCatalog.Knows("conversation.list"));
        Assert.False(EventsCatalog.Knows("notification.send"));
        Assert.Equal(Directory.EnumerateFiles(Path.Combine(OperationContracts.ContractFiles.Package, "events"), "*.json").Count(), EventsCatalog.All.Count);
    }

    /// <summary>
    /// Held here rather than as the document loads: checking the dialect compiles every pattern, and the command-line
    /// client, which matches none, loads this catalog too.
    /// </summary>
    [Fact]
    public void Both_of_its_schemas_are_in_the_published_dialect()
    {
        var contract = EventsCatalog.Find("events.read")!;
        Assert.Empty(SchemaValidator.CheckDialect(contract.InputSchema));
        Assert.Empty(SchemaValidator.CheckDialect(contract.OutputSchema));
    }

    /// <summary>The five kinds, read from the document's own branches, so nothing else in the build lists them twice.</summary>
    [Fact]
    public void The_kinds_are_the_five_the_output_schema_publishes()
    {
        Assert.Equal(
            ["thread_moved", "reply_detected", "invitation_accepted", "bounce", "message_sent"],
            EventsCatalog.Find("events.read")!.Kinds);
    }

    /// <summary>
    /// A message the account sent is a kind of its own, at version 1: a branch a plugin may return, which an older plugin
    /// never does. It names the person it went to, always, and the provider campaign it belongs to where it has one;
    /// nothing anybody wrote travels with it, as with every kind.
    /// </summary>
    [Fact]
    public void A_send_names_its_person_always_and_its_provider_campaign_where_it_has_one()
    {
        var contract = EventsCatalog.Find("events.read")!;
        var send = (JsonObject)contract.OutputSchema["$defs"]!["message_sent"]!;

        Assert.Equal(1, contract.Version);
        Assert.False((bool)send["additionalProperties"]!);
        Assert.Equal(
            ["kind", "id", "occurred_at", "contact", "campaign", "thread", "message", "channel"],
            ((JsonArray)send["required"]!).Select(member => (string?)member));
        var members = (JsonObject)send["properties"]!;
        Assert.Equal("#/$defs/identifier", (string?)members["contact"]!["$ref"]);
        Assert.All(
            ["id", "campaign", "thread", "message"],
            member => Assert.Equal("#/$defs/maybe_identifier", (string?)members[member]!["$ref"]));
        Assert.Equal("#/$defs/channel", (string?)members["channel"]!["$ref"]);
        Assert.Contains("a message the account sent", contract.Intent, StringComparison.Ordinal);
    }

    /// <summary>
    /// A plugin reports a send as a send where it can give the moment the message was sent, and never as a move by the
    /// other side; it names the provider campaign the send belongs to, by which alone the send reaches a campaign; and it
    /// gives the send one moment at every read, since the moment is part of what makes two reads one send. A send it
    /// cannot date it leaves out, so reporting sends is no obligation. All three are the plugin's to keep, so the document
    /// says so, and the plugin author's pages, each in the same sentence.
    /// </summary>
    [Fact]
    public void The_conformance_says_a_send_is_reported_as_one_named_by_its_provider_campaign_at_one_moment()
    {
        const string AsASend = "Reports a message sent as the account, by whoever sent it, as message_sent where it can give the moment the message was sent, and otherwise leaves it out; never as a move by the other side.";
        const string ByItsCampaign = "Names under campaign the provider campaign the send belongs to, by the identifier campaign.get pins; a send it cannot place names null, and reaches no campaign.";
        const string OneMoment = "Gives a message_sent as its occurred_at the moment the message was sent, the same at every read of that send, so that a send read twice is said once.";
        var contract = EventsCatalog.Find("events.read")!;

        Assert.Contains(AsASend, contract.Conformance);
        Assert.Contains(ByItsCampaign, contract.Conformance);
        Assert.Contains(OneMoment, contract.Conformance);
        Assert.DoesNotContain(contract.Conformance, line => line.Contains("never as a thread_moved by account", StringComparison.Ordinal));

        var page = Flat(Path.Combine(OperationContracts.ContractFiles.Package, "events", "events.read.md"));
        Assert.Contains("## The five kinds", page, StringComparison.Ordinal);
        Assert.Contains("reports a message sent as the account, by whoever sent it, as `message_sent` where it can give the moment the message was sent, and otherwise leaves it out; never as a move by the other side", page, StringComparison.Ordinal);
        Assert.Contains("report a message sent as the account, by whoever sent it, as `message_sent` where you can give the moment the message was sent, and otherwise leave it out; never as a move by the other side", page, StringComparison.Ordinal);
        Assert.DoesNotContain("where the provider can tell", page, StringComparison.Ordinal);
        Assert.Contains("names under `campaign` the provider campaign the send belongs to, by the identifier `campaign.get` pins; a send it cannot place names `null`, and reaches no campaign", page, StringComparison.Ordinal);
        Assert.Contains("gives a `message_sent` as its `occurred_at` the moment the message was sent, the same at every read of that send, so that a send read twice is said once", page, StringComparison.Ordinal);
        Assert.DoesNotContain("the moment the thread last moved with it", page, StringComparison.Ordinal);
        Assert.DoesNotContain("never as a `thread_moved` by `account`", page, StringComparison.Ordinal);

        var guide = Flat(Path.Combine(OperationContracts.ContractFiles.Root, "docs", "plugins.md"));
        Assert.Contains("Every event is one of five closed kinds", guide, StringComparison.Ordinal);
        Assert.Contains("Report a message sent as the account, by whoever sent it, as `message_sent` where you can give the moment the message was sent, and otherwise leave it out; never as a move by the other side.", guide, StringComparison.Ordinal);
        Assert.DoesNotContain("four closed kinds", guide, StringComparison.Ordinal);

        var readme = Flat(Path.Combine(OperationContracts.ContractFiles.Package, "README.md"));
        Assert.Contains("an invitation accepted, a message that bounced, a message the account sent.", readme, StringComparison.Ordinal);
        Assert.Contains("A branch added to an output's `anyOf`", readme, StringComparison.Ordinal);
    }

    /// <summary>A page's text with its whitespace made single spaces.</summary>
    private static string Flat(string path) =>
        string.Join(' ', File.ReadAllText(path).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public void A_document_with_a_field_of_its_own_is_refused()
    {
        var document = Document();
        document["reach"] = "read";

        var refused = Assert.Throws<InvalidOperationException>(() => EventsContract.Parse("test.json", document));
        Assert.Contains("`reach` is not part of an events contract", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("version")]
    [InlineData("intent")]
    [InlineData("input_schema")]
    [InlineData("output_schema")]
    [InlineData("failure_codes")]
    [InlineData("timeout_ms")]
    [InlineData("conformance")]
    public void A_document_missing_a_field_is_refused(string field)
    {
        var document = Document();
        document.Remove(field);

        var refused = Assert.Throws<InvalidOperationException>(() => EventsContract.Parse("test.json", document));
        Assert.Contains($"`{field}` is missing", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A move both an events read and a conversation read find is said once only because both name it alike: the thread
    /// by the identifier the conversation read returns for it, and the moment as the moment the thread last moved. That is
    /// the plugin's to keep, so the document says so, and the plugin author's page with it.
    /// </summary>
    [Fact]
    public void The_conformance_says_a_moved_thread_is_named_as_the_conversation_read_names_it()
    {
        const string Promise = "with occurred_at the moment the thread last moved — the moment conversation.list reports as its last_activity_at, to the millisecond —";
        var contract = EventsCatalog.Find("events.read")!;

        var line = Assert.Single(contract.Conformance, line => line.Contains(Promise, StringComparison.Ordinal));
        Assert.Contains("the identifier conversation.list returns as the thread's external_id", line, StringComparison.Ordinal);

        var page = string.Join(' ', File.ReadAllText(Path.Combine(OperationContracts.ContractFiles.Package, "events", "events.read.md"))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("the moment `conversation.list` reports as its `last_activity_at`, to the millisecond", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// The inbound read steps aside for a campaign on the strength of one promise: a moved thread names the provider
    /// campaign it belongs to, by the identifier the campaign's own operation pinned. The document makes it, and the
    /// plugin author's page says it and what breaking it costs: a move that names no campaign is placed by the person instead.
    /// </summary>
    [Fact]
    public void The_conformance_says_a_moved_thread_names_its_provider_campaign()
    {
        const string Promise = "Names, under campaign, the provider campaign a moved thread belongs to wherever the provider keeps one, by the identifier campaign.get pins, so that the runtime can leave that campaign's inbound read to the events; null is for a thread outside every provider campaign, a move that reaches, by the person, every campaign that is not archived and holds them as a member. Naming the campaign is still the right course, because the first rule decides alone when it finds one.";
        var contract = EventsCatalog.Find("events.read")!;

        Assert.Contains(Promise, contract.Conformance);
        Assert.Equal(1, contract.Version);

        var page = string.Join(' ', File.ReadAllText(Path.Combine(OperationContracts.ContractFiles.Package, "events", "events.read.md"))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("names, under `campaign`, the provider campaign a moved thread belongs to wherever the provider keeps one, by the identifier `campaign.get` pins", page, StringComparison.Ordinal);
        Assert.Contains("a move that reaches, by the person, every campaign that is not archived and holds them as a member", page, StringComparison.Ordinal);
        Assert.Contains("naming the campaign is still the right course: the first rule decides alone when it finds one", page, StringComparison.Ordinal);
        Assert.DoesNotContain("silences", page, StringComparison.Ordinal);
    }

    /// <summary>A read finds pins and never writes one: any identifier beside its result is refused, whatever its kind.</summary>
    [Fact]
    [Critical(Family.R3, "an events read pins nothing")]
    public void An_answer_carrying_identifiers_is_refused_whatever_their_kind()
    {
        var problems = EventsContract.CheckExternalIds(new JsonObject { ["campaign"] = "p_1", ["contact"] = "c_1" });

        Assert.Equal(["/external_ids/campaign", "/external_ids/contact"], problems.Select(problem => problem.Pointer));
        Assert.All(problems, problem => Assert.Equal("additional_properties", problem.Reason));
        Assert.Empty(EventsContract.CheckExternalIds(null));
        Assert.Empty(EventsContract.CheckExternalIds([]));
    }

    /// <summary>The published document, as a node a test may change.</summary>
    private static JsonObject Document() => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(
        OperationContracts.ContractFiles.Package, "events", "events.read.json")))!;
}
