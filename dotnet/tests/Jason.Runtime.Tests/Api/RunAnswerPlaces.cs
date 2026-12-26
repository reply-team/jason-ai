using System.Text.Json.Nodes;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// The two lists of what a run is answered: the places whose value takes the plain form
/// (<see cref="Jason.Runtime.Domain.PlainValues"/>), each with that form, and the places answered as they are stored by
/// decision, each under one clause that says what stands there. A place is named by what holds it and where in it the
/// value stands: a conversation read by its operation, a work item, an attempt by the operation it was made at, an
/// approval, a line of the journal by its kind, an entry of the register, a contact, and a launched run's envelope. <see cref="RunAnswersGuardTests"/> holds both lists to
/// the answers, to the two reads' published schemas and to the envelope, so a text that comes to stand in one of them is in
/// neither list until somebody has said which.
/// </summary>
internal static class RunAnswerPlaces
{
    public const string Envelope = "envelope: ";

    private const string ByItsMoment = "named by its moment";
    private const string OrNull = "as it is where it is plain, and null otherwise";
    private const string OrNotShown = "as it is where it is plain, and not_shown otherwise";
    private const string PlainOnes = "the plain ones alone";
    private const string LeftOut = "left out";

    /// <summary>What is answered plainly, and how.</summary>
    public static readonly Dictionary<string, string> Plain = new(StringComparer.Ordinal)
    {
        ["conversation.get: thread.contact.external_id"] = OrNull,
        ["conversation.get: thread.contact.name"] = OrNull,
        ["conversation.get: messages[].external_id"] = ByItsMoment,
        ["conversation.get: messages[].from"] = OrNull,
        ["conversation.get: messages[].to[]"] = PlainOnes,
        ["conversation.get: messages[].cc[]"] = PlainOnes,
        ["conversation.get: messages[].bcc[]"] = PlainOnes,
        ["conversation.get: messages[].vendor.status_code"] = OrNull,
        ["conversation.list: items[].contact.external_id"] = OrNull,
        ["conversation.list: items[].contact.name"] = OrNull,
        ["attempt at conversation.get: error.trace"] = LeftOut,
        ["attempt at conversation.get: provenance.rejected_result"] = LeftOut,
        ["attempt at conversation.get: provenance.external_ids_returned"] = LeftOut,
        ["attempt at conversation.list: error.trace"] = LeftOut,
        ["attempt at conversation.list: provenance.rejected_result"] = LeftOut,
        ["attempt at conversation.list: provenance.external_ids_returned"] = LeftOut,
        ["attempt at conversation.reply: error.trace"] = LeftOut,
        ["attempt at conversation.reply: provenance.rejected_result"] = LeftOut,
        ["attempt at conversation.reply: provenance.external_ids_returned"] = LeftOut,
        ["workitem: context.input.reply_to_message.external_id"] = OrNotShown,
        ["attempt at conversation.reply: context_snapshot.input.reply_to_message.external_id"] = OrNotShown,
        ["approval: subject.input.args.reply_to_message.external_id"] = OrNotShown,
        ["approval: preview.subject.input.args.reply_to_message.external_id"] = OrNotShown,
        ["approval: preview.highlights./args/reply_to_message.external_id"] = OrNotShown,
        ["entry: value"] = OrNotShown,
        ["line suppression_added: new.value"] = OrNotShown,
        ["line suppression_removed: new.value"] = OrNotShown,
        ["line reply_classified: new.message_id"] = "as it is where it is a message's name or plain, and the reply's moment otherwise",
        ["line workitem_context_updated: old.reply_to_message.external_id"] = OrNotShown,
        ["line workitem_context_updated: new.reply_to_message.external_id"] = OrNotShown,
        [Envelope + "resumption.items[].result"] = "a conversation read's as a run is answered it, and any other as it is stored",
    };

    /// <summary>What is answered as it is stored, by decision, under one clause for each decision.</summary>
    public static readonly Dictionary<string, string[]> AsStored = new(StringComparer.Ordinal)
    {
        ["a contact's own record, wherever it stands"] =
        [
            "contact: last_name",
            "contact: channels[].value",
            "contact_name",
            "approval: preview.contact.name",
            "approval: preview.contact.value",
            "approval: preview.summary",
            "approval: preview.highlights./contacts/0/channels/0/value",
            "approval: subject.input.contacts[].channels[].value",
            "approval: preview.subject.input.contacts[].channels[].value",
        ],
        ["a thread's identifier, which a role gives back to name the thread"] =
        [
            "conversation.get: thread.external_id",
            "conversation.list: items[].external_id",
            "workitem: context.input.thread.external_id",
            "attempt at conversation.reply: context_snapshot.input.thread.external_id",
            "line workitem_context_updated: old.thread.external_id",
            "line workitem_context_updated: new.thread.external_id",
            "approval: subject.input.args.thread.external_id",
            "approval: preview.subject.input.args.thread.external_id",
            "approval: preview.highlights./args/thread.external_id",
            Envelope + "context.inbound_reply.thread",
        ],
        ["a subject or a text, which a role reads as what somebody wrote"] =
        [
            "conversation.get: thread.subject",
            "conversation.get: messages[].subject",
            "conversation.get: messages[].body",
            "conversation.list: items[].subject",
            "conversation.list: items[].preview",
        ],
        ["the provider's own word for a campaign or a category"] =
        [
            "conversation.get: thread.campaign_external_id",
            "conversation.get: thread.vendor.category.id",
            "conversation.get: thread.vendor.category.name",
            "conversation.list: items[].campaign_external_id",
            "conversation.list: items[].vendor.category.id",
            "conversation.list: items[].vendor.category.name",
        ],
        ["a provider's sentence in an error"] =
        [
            "workitem: last_error.message",
            "attempt at conversation.get: error.message",
            "line workitem_failed: new.message",
        ],
        ["a subscription's record"] = ["subscription.runs: items[].envelope"],
        ["a read at the provider while the request waits"] = ["contact.thread", "contact.threads"],
        ["an identifier, a name or a word of Jason's own, or a moment"] =
        [
            Envelope + "attempt_id",
            Envelope + "work_item_id",
            Envelope + "campaign_id",
            Envelope + "contact_id",
            Envelope + "role",
            Envelope + "execution_profile",
            Envelope + "runtime.api_version",
            Envelope + "role_memory.campaign_id",
            Envelope + "role_memory.role",
            Envelope + "role_memory.project_id",
            Envelope + "resumption.previous_attempt_id",
            Envelope + "resumption.items[].work_item_id",
            Envelope + "resumption.items[].role",
            Envelope + "resumption.items[].operation",
            Envelope + "resumption.items[].last_error_code",
            Envelope + "entry.name",
            Envelope + "earlier_work.items[].work_item_id",
            Envelope + "earlier_work.items[].role",
            Envelope + "earlier_work.items[].operation",
            Envelope + "earlier_work.items[].contact_id",
            Envelope + "earlier_work.items[].last_error_code",
            Envelope + "context.trigger",
            Envelope + "context.inbound_reply.plugin",
            Envelope + "context.inbound_reply.channel",
            Envelope + "context.inbound_reply.contact_id",
            Envelope + "context.inbound_reply.read",
            Envelope + "context.inbound_reply.last_activity_at",
            Envelope + "context.inbound_reply.moves[].line",
            Envelope + "context.inbound_reply.moves[].at",
            Envelope + "context.send_review.work_item_id",
            Envelope + "context.send_review.operation",
            Envelope + "context.review_intent",
            Envelope + "context.allowed_operations[]",
            Envelope + "context.escalation",
            Envelope + "context.cause.journal_entry_id",
            Envelope + "context.cause.work_item_id",
            Envelope + "context.cause.attempt_id",
            Envelope + "context.cause.decision_id",
        ],
        ["a path or a command on this machine"] =
        [
            Envelope + "work_dir",
            Envelope + "runtime.descriptor_file",
            Envelope + "runtime.cli_command",
            Envelope + "memory_files.client",
            Envelope + "memory_files.project",
            Envelope + "memory_files.campaign",
        ],
        ["what whoever wrote the work or the role's skill wrote"] =
        [
            Envelope + "result_format",
            Envelope + "entry.text",
            Envelope + "earlier_work.items[].idempotency_key",
        ],
    };

    /// <summary>Every place answered as it is stored, whatever the clause.</summary>
    public static IEnumerable<string> Stored => AsStored.Values.SelectMany(places => places);

    /// <summary>The documents an answer holds whole, named once and not member by member.</summary>
    private static readonly string[] Whole = ["rejected_result", "external_ids_returned", "external_id_origins", "envelope"];

    /// <summary>The places of an operation's answer whose text holds <paramref name="mark"/>.</summary>
    public static IEnumerable<string> Holding(string mark, string operation, JsonNode? answer) => Holding(mark, answer, new Place(operation, string.Empty));

    private static IEnumerable<string> Holding(string mark, JsonNode? node, Place at)
    {
        switch (node)
        {
            case JsonObject members:
                at = Named(members) is { } holder ? new Place(holder, string.Empty) : at;
                foreach (var (name, value) in members)
                {
                    var place = at.Member(name);
                    if (name.Contains(mark, StringComparison.OrdinalIgnoreCase))
                    {
                        yield return $"{place} (its name)";
                    }

                    if (Whole.Contains(name, StringComparer.Ordinal))
                    {
                        if (value?.ToJsonString().Contains(mark, StringComparison.OrdinalIgnoreCase) == true)
                        {
                            yield return place.ToString();
                        }

                        continue;
                    }

                    if (name == "attempts" && at.Holder == "workitem" && value is JsonArray attempts)
                    {
                        foreach (var found in attempts.SelectMany(attempt => Holding(mark, attempt, new Place($"attempt at {members["operation"]}", string.Empty))))
                        {
                            yield return found;
                        }

                        continue;
                    }

                    var read = name == "result" && at.Holder == "workitem" ? (string?)members["operation"] : null;
                    foreach (var found in Holding(mark, value, read is null ? place : new Place(read, string.Empty)))
                    {
                        yield return found;
                    }
                }

                break;
            case JsonArray items:
                foreach (var found in items.SelectMany(item => Holding(mark, item, at with { Path = at.Path + "[]" })))
                {
                    yield return found;
                }

                break;
            case JsonValue text when text.TryGetValue(out string? said) && said.Contains(mark, StringComparison.OrdinalIgnoreCase):
                yield return at.Path == "contact_name" ? at.Path : at.ToString();
                break;
        }
    }

    /// <summary>What a value stands in, where that is one of the things an answer holds: known by the members no other has.</summary>
    private static string? Named(JsonObject members) =>
        members.ContainsKey("attempt_count") && members.ContainsKey("operation") ? "workitem"
        : members.ContainsKey("subject_hash") && members.ContainsKey("subject") ? "approval"
        : members.ContainsKey("ts") && members.ContainsKey("actor") && members.ContainsKey("kind") ? $"line {members["kind"]}"
        : members.ContainsKey("channels") && members.ContainsKey("custom") ? "contact"
        : members.ContainsKey("channel") && members.ContainsKey("value") && (members.ContainsKey("removed") || members.ContainsKey("reason")) ? "entry"
        : null;

    private readonly record struct Place(string Holder, string Path)
    {
        public Place Member(string name) => this with { Path = Path.Length == 0 ? name : $"{Path}.{name}" };

        public override string ToString() => $"{Holder}: {Path}";
    }
}
