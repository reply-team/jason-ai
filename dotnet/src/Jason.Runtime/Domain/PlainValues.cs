using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts;
using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Contracts.Json;
using Jason.Runtime.Journal;
using Jason.Runtime.WorkItems;

namespace Jason.Runtime.Domain;

/// <summary>
/// The form a run is answered a message, an address and a name in, said here and nowhere else: a message is named by its
/// moment (<see cref="MessageName"/>), and an address or a name is given where it is written plainly. It holds for a work
/// item's read of a conversation, for the message a reply answers, in its work item and in its approval, for the
/// do-not-contact register, and for the journal's lines about the register, a verdict and a reply's arguments. An answer to
/// a run takes this form as it is written (<see cref="Api.RunAnswers"/>), and a launched run's envelope as the claim
/// composes it (<see cref="Dispatch.Resumptions"/>). Everything else a run is answered as it is stored, a contact's own
/// record and a thread's identifier among it, and everybody else is answered all of it so.
/// </summary>
/// <remarks>
/// Every function is pure and answers with a value of its own: the result, the entry or the line it is given stays as it
/// was, so nothing stored is ever changed by being read. What it answers satisfies the contract the value was stored
/// under. Where a read holds, in the place of one of these values, something its contract does not publish there, the
/// answer holds nothing in that place.
/// </remarks>
public static class PlainValues
{
    /// <summary>
    /// What stands for a value that is not written plainly where there always is one: an entry's of the register, and the
    /// identifier of the message a reply answers.
    /// </summary>
    public const string NotShown = "not_shown";

    private const string ConversationGet = "conversation.get";

    private const string ConversationList = "conversation.list";

    private const string ConversationReply = "conversation.reply";

    private const string Arguments = "args";

    private const string MessageAnswered = "reply_to_message";

    private const string LettersDigitsAndSigns = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-+@";

    private static readonly SearchValues<char> InAnAddress = SearchValues.Create(LettersDigitsAndSigns);

    private static readonly SearchValues<char> InAProfile = SearchValues.Create(LettersDigitsAndSigns + ":/");

    /// <summary>
    /// An address, an identifier or a message's status code, as it is, where it is ASCII letters, digits and <c>. _ - + @</c> alone and begins with
    /// neither <c>@</c> nor <c>-</c>; null otherwise.
    /// </summary>
    public static string? Address(string? value) => IsPlain(value, InAnAddress) ? value : null;

    /// <summary>
    /// A name, composed (Unicode's NFC), where it is letters of any script, spaces (U+0020), hyphens and dots alone and
    /// begins with no hyphen; null otherwise. A letter's own marks, a vowel sign say, are part of it, but for one of U+0300
    /// to U+036F that no letter composes with. An apostrophe is neither a letter nor one of the three signs, and nor are the
    /// letters <see cref="IsDrawnAsASign"/> lists; a character nobody sees is none either.
    /// </summary>
    public static string? Name(string? value)
    {
        // Asked before the name is composed too: only text of whole characters can be.
        if (value is null || value.StartsWith('-') || HiddenText.SeenIn(value).Seen.Length != value.Length || !IsLettered(value))
        {
            return null;
        }

        var composed = value.Normalize(NormalizationForm.FormC);
        return IsLettered(composed) && !composed.AsSpan().ContainsAnyInRange('\u0300', '\u036F') ? composed : null;
    }

    private static bool IsLettered(string value)
    {
        var marked = false;
        foreach (var rune in value.EnumerateRunes())
        {
            var mark = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
            var letter = Rune.IsLetter(rune) && !IsDrawnAsASign(rune);
            if (!(letter || (mark && marked) || rune.Value is ' ' or '-' or '.'))
            {
                return false;
            }

            // What a mark may follow: a letter or another mark.
            marked = letter || mark;
        }

        return true;
    }

    /// <summary>
    /// A value of the register as it is, where it is plain as an address is, a LinkedIn profile's with its <c>:</c> and
    /// <c>/</c> besides; <see cref="NotShown"/> otherwise.
    /// </summary>
    public static string Registered(string? channel, string value)
    {
        var plain = string.Equals(channel, ChannelRules.LinkedIn, StringComparison.Ordinal) ? InAProfile : InAnAddress;
        return IsPlain(value, plain) ? value : NotShown;
    }

    /// <summary>Whether a value is written with <paramref name="plain"/> alone and begins with neither <c>@</c> nor <c>-</c>; nothing at all is.</summary>
    private static bool IsPlain(ReadOnlySpan<char> value, SearchValues<char> plain) =>
        !value.ContainsAnyExcept(plain) && !value.StartsWith("@", StringComparison.Ordinal) && !value.StartsWith("-", StringComparison.Ordinal);

    /// <summary>
    /// The result of a work item of <paramref name="operation"/>: of <c>conversation.get</c> and <c>conversation.list</c> a
    /// copy in the plain form, of anything else the result itself. The subject and the text of a message are as they are.
    /// </summary>
    public static JsonNode? Result(string? operation, JsonNode? result) => operation switch
    {
        ConversationGet => Copy(result, Thread),
        ConversationList => Copy(result, Threads),
        _ => result,
    };

    /// <summary>
    /// A work item: a conversation read's with its result in the plain form, and a reply's with the message it answers as
    /// <see cref="Answered"/> names it, in its context and in what each attempt was handed. An attempt at either is told
    /// by its code and its message: the answer its contract refused, the identifiers returned beside an answer and the trace,
    /// any of which may hold what the provider answered, are left out. Any other item is itself.
    /// </summary>
    public static WorkItemDto Of(WorkItemDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Operation switch
        {
            ConversationGet or ConversationList => item with { Result = Result(item.Operation, item.Result), Attempts = Each(item.Attempts, Told) },
            ConversationReply => item with { Context = Replying(item.Context), Attempts = Each(item.Attempts, OfAReply) },
            _ => item,
        };
    }

    /// <summary>
    /// An approval of a reply, the message it answers named as <see cref="Answered"/> does wherever the approval says it: in
    /// its subject, in the subject its preview repeats, and among what the preview highlights. The subject's hash is the
    /// stored one's. Any other approval is itself.
    /// </summary>
    public static ApprovalDto Of(ApprovalDto approval)
    {
        ArgumentNullException.ThrowIfNull(approval);
        if (approval.Operation != ConversationReply)
        {
            return approval;
        }

        var preview = approval.Preview.DeepClone().AsObject();
        Subject(preview["subject"]);
        Answered(preview["highlights"]?[$"/{Arguments}/{MessageAnswered}"]);
        var subject = approval.Subject.DeepClone().AsObject();
        Subject(subject);
        return approval with { Subject = subject, Preview = preview };

        static void Subject(JsonNode? said) => Answered(((said as JsonObject)?["input"] as JsonObject)?[Arguments] is JsonObject arguments ? arguments[MessageAnswered] : null);
    }

    /// <summary>
    /// A line of the journal: one that puts a value on the register or takes it off shows the value as the register does;
    /// a verdict's keeps the name it was recorded with, by which the verdict is found, where that is a message's name
    /// (<see cref="MessageName"/>) or plain as an address is, and names its reply by the moment it came otherwise; and one of
    /// an edit of a reply's arguments names the message the reply answers as <see cref="Answered"/> does. Any other line is
    /// itself.
    /// </summary>
    public static JournalEntryDto Of(JournalEntryDto line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Kind switch
        {
            JournalKinds.SuppressionAdded or JournalKinds.SuppressionRemoved => line with
            {
                New = Copy(line.New, said => Put(said, "value", Text(said["value"]) is { } value ? Registered(Text(said["channel"]), value) : NotShown)),
            },
            JournalKinds.ReplyClassified => line with
            {
                New = Copy(line.New, said => Put(said, "message_id", Text(said["message_id"]) is { } name && (MessageName.Is(name) || Address(name) is not null) ? name : MessageName.Of(Text(said["message_at"])) ?? NotShown)),
            },
            JournalKinds.WorkItemContextUpdated when line.Key == WorkItemService.InputKey && line.WorkItemOperation is null or ConversationReply => line with
            {
                Old = Edited(line.Old),
                New = Edited(line.New),
            },
            _ => line,
        };
    }

    /// <summary>An entry of the register, its value as <see cref="Registered"/> shows it; its id names it all the same.</summary>
    public static SuppressionDto Of(SuppressionDto entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry with { Value = Registered(entry.Channel, entry.Value) };
    }

    /// <summary>The answer about an entry taken off the register, its value as <see cref="Registered"/> shows it.</summary>
    public static SuppressionRemovedDto Of(SuppressionRemovedDto removed)
    {
        ArgumentNullException.ThrowIfNull(removed);
        return removed with { Value = Registered(removed.Channel, removed.Value) };
    }

    private static List<AttemptDto>? Each(IReadOnlyList<AttemptDto>? attempts, Func<AttemptDto, AttemptDto> plain) =>
        attempts is null ? null : [.. attempts.Select(plain)];

    /// <summary>An attempt told by its error's code and message, with nothing beside them that its plugin answered.</summary>
    private static AttemptDto Told(AttemptDto attempt) => attempt with
    {
        Error = attempt.Error is { Trace: not null } error ? error with { Trace = null } : attempt.Error,
        Provenance = attempt.Provenance is { } provenance ? provenance with { RejectedResult = null, ExternalIdsReturned = null, ExternalIdOrigins = null } : null,
    };

    private static AttemptDto OfAReply(AttemptDto attempt) =>
        Told(attempt) with { ContextSnapshot = attempt.ContextSnapshot is { } handed ? Replying(handed) : null };

    /// <summary>A copy of a reply's context, the message its arguments answer named as <see cref="Answered"/> does.</summary>
    private static JsonObject Replying(JsonObject context)
    {
        var copy = context.DeepClone().AsObject();
        Answered((copy[WorkItemService.InputKey] as JsonObject)?[MessageAnswered]);
        return copy;
    }

    /// <summary>A copy of a reply's arguments as a line holds them, or whatever else the line holds, the message they answer named as <see cref="Answered"/> does.</summary>
    private static JsonNode? Edited(JsonNode? arguments)
    {
        if ((arguments as JsonObject)?[MessageAnswered] is null)
        {
            return arguments;
        }

        var copy = arguments!.DeepClone();
        Answered(copy[MessageAnswered]);
        return copy;
    }

    /// <summary>
    /// The message a reply answers, written into the copy it stands in: its identifier as it is where it is plain as an
    /// address is, and <see cref="NotShown"/> otherwise, since a reply that names a message always has one.
    /// </summary>
    private static void Answered(JsonNode? message)
    {
        if (message is JsonObject named)
        {
            Put(named, "external_id", Address(Text(named["external_id"])) ?? NotShown);
        }
    }

    private static void Thread(JsonObject read)
    {
        if (Child(read, "thread") is { } thread)
        {
            Person(thread);
        }

        foreach (var message in Entries(read, "messages"))
        {
            Put(message, "external_id", MessageName.Of(Text(message["sent_at"])));
            Put(message, "from", Address(Text(message["from"])));
            Addresses(message, "to");
            Addresses(message, "cc");
            Addresses(message, "bcc");
            if (Child(message, "vendor") is { } vendor)
            {
                Put(vendor, "status_code", Address(Text(vendor["status_code"])));
            }
        }
    }

    private static void Threads(JsonObject read)
    {
        foreach (var thread in Entries(read, "items"))
        {
            Person(thread);
        }
    }

    /// <summary>
    /// The person on a thread: the name, and the provider's identifier for them, which may be an address, each where it is
    /// plain. The thread's own identifier is as it is: every thread has one, and a role gives it back to name the thread.
    /// </summary>
    private static void Person(JsonObject thread)
    {
        if (Child(thread, "contact") is { } person)
        {
            Put(person, "external_id", Address(Text(person["external_id"])));
            Put(person, "name", Name(Text(person["name"])));
        }
    }

    /// <summary>The plain entries of a list of addresses, in their order; where the member holds no list, it holds nothing.</summary>
    private static void Addresses(JsonObject message, string member)
    {
        if (message[member] is not JsonArray listed)
        {
            Put(message, member, null);
            return;
        }

        message[member] = new JsonArray([.. listed.Select(entry => Address(Text(entry))).OfType<string>().Select(address => (JsonNode)JsonValue.Create(address))]);
    }

    /// <summary>A copy of a document, changed by <paramref name="plain"/>; nothing where the document is no object.</summary>
    private static JsonObject? Copy(JsonNode? stored, Action<JsonObject> plain)
    {
        if (stored is not JsonObject)
        {
            return null;
        }

        var copy = stored.DeepClone().AsObject();
        plain(copy);
        return copy;
    }

    /// <summary>The object a member holds; where it holds anything else, the member is left holding nothing.</summary>
    private static JsonObject? Child(JsonObject parent, string member)
    {
        if (parent[member] is JsonObject child)
        {
            return child;
        }

        Put(parent, member, null);
        return null;
    }

    /// <summary>The objects a list holds, any other entry taken out of it; where the member holds no list, it is left holding nothing.</summary>
    private static List<JsonObject> Entries(JsonObject parent, string member)
    {
        if (parent[member] is not JsonArray listed)
        {
            Put(parent, member, null);
            return [];
        }

        foreach (var other in listed.Where(entry => entry is not JsonObject).ToList())
        {
            listed.Remove(other);
        }

        return [.. listed.OfType<JsonObject>()];
    }

    /// <summary>Writes a member the document has, in its place; one it does not have is not added.</summary>
    private static void Put(JsonObject parent, string member, string? value)
    {
        if (parent.ContainsKey(member))
        {
            parent[member] = value is null ? null : JsonValue.Create(value);
        }
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    /// <summary>
    /// The letters by Unicode's filing that a name is not given with: the spacing modifier letters, their like among the
    /// Greek, Armenian, N'Ko and Latin letters, the two saltillos and the two letters that carry one beside them, most of
    /// them drawn as an apostrophe, a prime or an accent standing by itself; and the four click letters, drawn as strokes
    /// and an exclamation mark. It is a list and no measure of every script's letters.
    /// </summary>
    private static bool IsDrawnAsASign(Rune letter) => letter.Value is
        (>= 0x01C0 and <= 0x01C3)
        or (>= 0x02B0 and <= 0x02FF)
        or 0x0149 or 0x1E9A
        or 0x0374 or 0x0559
        or 0x07F4 or 0x07F5
        or 0xA788 or 0xA78B or 0xA78C;
}
