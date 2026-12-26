using System.Buffers;
using Jason.Contracts.Json;
using Jason.Runtime.Replies;

namespace Jason.Runtime.Domain;

/// <summary>
/// The name Jason gives a message: <c>at-</c> and the moment it was sent, exactly as the read holds it. It is said here
/// and nowhere else: a run is answered a message by it (<see cref="PlainValues"/>), and a verdict names a reply by it
/// (<see cref="ReadReply"/>), so a role that copies the name out of a read and a verdict that names the read name one
/// reply. No provider knows it.
/// </summary>
public static class MessageName
{
    /// <summary>What the name begins with, before the moment.</summary>
    public const string Prefix = "at-";

    /// <summary>The longest the name may be, the prefix included: what a verdict's <c>message_id</c> is held to.</summary>
    public const int MaxLength = ReplyService.MaxIdentifierLength;

    /// <summary>
    /// What the moment in a name is written with: its digits and signs, and its two letters in either case, as a contract's
    /// <c>date-time</c> has them. The reader of a moment also takes a space between the date and the time; a name does not.
    /// </summary>
    private static readonly SearchValues<char> InAMoment = SearchValues.Create("0123456789-:.+TtZz");

    /// <summary>The name of the message sent at <paramref name="moment"/>; null where that is no moment a name is made of.</summary>
    public static string? Of(string? moment) =>
        IsoMoment.IsWritten(moment) && Fits(moment) && IsOneWord(moment) ? Prefix + moment : null;

    /// <summary>Whether <paramref name="name"/> is a message's name as <see cref="Of"/> makes one.</summary>
    public static bool Is(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith(Prefix, StringComparison.Ordinal) && Of(name[Prefix.Length..]) is not null;
    }

    /// <summary>Whether the name made of <paramref name="moment"/> is no longer than <see cref="MaxLength"/>.</summary>
    internal static bool Fits(string moment) => Prefix.Length + moment.Length <= MaxLength;

    /// <summary>Whether <paramref name="moment"/> is written with a name's characters alone.</summary>
    internal static bool IsOneWord(string moment) => !moment.AsSpan().ContainsAnyExcept(InAMoment);
}
