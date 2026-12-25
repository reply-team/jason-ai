using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts;
using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Contracts.Json;
using Jason.Runtime.Journal;

namespace Jason.Runtime.Domain;

/// <summary>
/// The form a run is answered a message, an address and a name in, said here and nowhere else: a message is named by its
/// moment, and an address or a name is given where it is written plainly. It holds for a work item's read of a
/// conversation, for the do-not-contact register, and for the journal's lines about the register and about a verdict. An
/// answer to a run takes this form as it is written (<see cref="Api.RunAnswers"/>), and a launched run's envelope as the
/// claim composes it (<see cref="Dispatch.Resumptions"/>); everybody else is answered what is stored.
/// </summary>
/// <remarks>
/// Every function is pure and answers with a value of its own: the result, the entry or the line it is given stays as it
/// was, so nothing stored is ever changed by being read. What it answers satisfies the contract the value was stored
/// under. Where a read holds, in the place of one of these values, something its contract does not publish there, the
/// answer holds nothing in that place.
/// </remarks>
public static class PlainValues
{
    /// <summary>What a message's name begins with, before the moment it was sent. The name is Jason's own: no provider knows it.</summary>
    public const string MomentPrefix = "at-";

    /// <summary>What stands for a value of the register that is not written plainly, since an entry always has a value.</summary>
    public const string NotShown = "not_shown";

    private const string ConversationGet = "conversation.get";

    private const string ConversationList = "conversation.list";

    private const string LettersDigitsAndSigns = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-+@";

    private static readonly SearchValues<char> InAnAddress = SearchValues.Create(LettersDigitsAndSigns);

    private static readonly SearchValues<char> InAProfile = SearchValues.Create(LettersDigitsAndSigns + ":/");

    /// <summary>A message's name: <see cref="MomentPrefix"/> and the moment it was sent, exactly as it is stored; null where it has none.</summary>
    public static string? MessageAt(string? moment) => IsoMoment.IsWritten(moment) ? MomentPrefix + moment : null;

    /// <summary>Whether <paramref name="name"/> is a message's name as <see cref="MessageAt"/> makes one.</summary>
    public static bool IsMessageAt(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith(MomentPrefix, StringComparison.Ordinal) && IsoMoment.IsWritten(name[MomentPrefix.Length..]);
    }

    /// <summary>An address as it is, where it is ASCII letters, digits and <c>. _ - + @</c> alone; null otherwise.</summary>
    public static string? Address(string? value) => value.AsSpan().ContainsAnyExcept(InAnAddress) ? null : value;

    /// <summary>
    /// A name as it is, where it is letters of any script, spaces (U+0020), hyphens and dots alone; null otherwise. A
    /// letter's own marks, an accent written after it or a vowel sign, are part of it. An apostrophe is neither a letter
    /// nor one of the three signs, and nor is a letter drawn as one; a character nobody sees is none either.
    /// </summary>
    public static string? Name(string? value)
    {
        if (value is null || HiddenText.SeenIn(value).Seen.Length != value.Length)
        {
            return null;
        }

        var marked = false;
        foreach (var rune in value.EnumerateRunes())
        {
            var mark = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
            var letter = Rune.IsLetter(rune) && !IsDrawnAsAnApostrophe(rune);
            if (!(letter || (mark && marked) || rune.Value is ' ' or '-' or '.'))
            {
                return null;
            }

            // What a mark may follow: a letter or another mark.
            marked = letter || mark;
        }

        return value;
    }

    /// <summary>
    /// A value of the register as it is, where it is plain as an address is, a LinkedIn profile's with its <c>:</c> and
    /// <c>/</c> besides; <see cref="NotShown"/> otherwise.
    /// </summary>
    public static string Registered(string? channel, string value)
    {
        var plain = string.Equals(channel, ChannelRules.LinkedIn, StringComparison.Ordinal) ? InAProfile : InAnAddress;
        return value.AsSpan().ContainsAnyExcept(plain) ? NotShown : value;
    }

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
    /// A work item, its result in the plain form. An attempt at a conversation read is told by its code and its message:
    /// the answer its contract refused and the trace, either of which may hold what the provider answered, are left out.
    /// Any other item is itself.
    /// </summary>
    public static WorkItemDto Of(WorkItemDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Operation is ConversationGet or ConversationList
            ? item with { Result = Result(item.Operation, item.Result), Attempts = item.Attempts is { } attempts ? [.. attempts.Select(Of)] : null }
            : item;
    }

    /// <summary>
    /// A line of the journal: one that puts a value on the register or takes it off shows the value as the register does,
    /// and a verdict's keeps the name it was recorded with, by which the verdict is found, where that is a moment's
    /// (<see cref="IsMessageAt"/>) or plain as an address is, and names its reply by the moment it came otherwise. Any other
    /// line is itself.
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
                New = Copy(line.New, said => Put(said, "message_id", Text(said["message_id"]) is { } name && (IsMessageAt(name) || Address(name) is not null) ? name : MessageAt(Text(said["message_at"])) ?? NotShown)),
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

    private static AttemptDto Of(AttemptDto attempt) => attempt with
    {
        Error = attempt.Error is { Trace: not null } error ? error with { Trace = null } : attempt.Error,
        Provenance = attempt.Provenance is { RejectedResult: not null } provenance ? provenance with { RejectedResult = null } : attempt.Provenance,
    };

    private static void Thread(JsonObject read)
    {
        if (Child(read, "thread") is { } thread)
        {
            Person(thread);
        }

        foreach (var message in Entries(read, "messages"))
        {
            Put(message, "external_id", MessageAt(Text(message["sent_at"])));
            Put(message, "from", Address(Text(message["from"])));
            Addresses(message, "to");
            Addresses(message, "cc");
            Addresses(message, "bcc");
        }
    }

    private static void Threads(JsonObject read)
    {
        foreach (var thread in Entries(read, "items"))
        {
            Person(thread);
        }
    }

    /// <summary>The person on a thread: the name, where it is plain. The provider's identifier for them is as it is.</summary>
    private static void Person(JsonObject thread)
    {
        if (Child(thread, "contact") is { } person)
        {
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
    /// The letters by Unicode's filing that are drawn as an apostrophe, a prime or an accent standing by itself, or that
    /// carry one beside them: the spacing modifier letters, their like among the Greek, Armenian, N'Ko and Latin letters,
    /// the two saltillos, and the two letters with one.
    /// </summary>
    private static bool IsDrawnAsAnApostrophe(Rune letter) => letter.Value is
        (>= 0x02B0 and <= 0x02FF)
        or 0x0149 or 0x1E9A
        or 0x0374 or 0x0559
        or 0x07F4 or 0x07F5
        or 0xA788 or 0xA78B or 0xA78C;
}
