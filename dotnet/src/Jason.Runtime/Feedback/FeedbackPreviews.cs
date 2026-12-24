using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Runtime.Feedback;

/// <summary>
/// One item a preview showed, as it would go: the mark that sends it, the kind, the masked title and description, which
/// a send hands over as they are and never masks again, the account it goes under with its binding, or the hand-over,
/// and the day it may be sent within; the files that go with it, as the preview read them, which a send reads again;
/// and the key the provider makes one request by, a digest of what goes.
/// </summary>
internal sealed record FeedbackItem(
    string Mark,
    string Kind,
    string Title,
    string Description,
    FeedbackAccountDto? Account,
    JsonObject? Binding,
    FeedbackHandOverDto? HandOver,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<FeedbackFile> Files,
    string Key);

/// <summary>
/// A previewed item and what became of its sends: the one running, the answer of the one that made a request, or the
/// word that one may have. Read and changed under <see cref="Gate"/> only.
/// </summary>
internal sealed class FeedbackSlot(FeedbackItem item, DateTimeOffset createdAt)
{
    public Lock Gate { get; } = new();

    public FeedbackItem Item { get; } = item;

    public DateTimeOffset CreatedAt { get; } = createdAt;

    public Task<FeedbackSendDto>? Sending { get; set; }

    public FeedbackSendDto? Answer { get; set; }

    public bool Unsettled { get; set; }
}

/// <summary>
/// The previews this runtime showed, held in memory for a day each and at most <see cref="Capacity"/> at once, the oldest
/// given up first, never one being sent, and never within its day one whose send made a request or may have made one: a
/// repeat of that mark is answered from it, or refused as one that may have gone, and never as a mark no preview made,
/// whose advice is to preview the item again. Those are held beyond <see cref="Capacity"/> where they must be, as many as
/// requests a provider made in a day. A mark is known to the runtime that minted it only: after a restart, or once its day
/// is over, a send of it is refused, so a mark is never sent twice, and never sent without the item it showed.
/// </summary>
public sealed class FeedbackPreviews(TimeProvider clock)
{
    public const int Capacity = 64;

    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, FeedbackSlot> _slots = new(StringComparer.Ordinal);

    internal void Add(FeedbackItem item)
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            foreach (var mark in _slots.Where(entry => entry.Value.Item.ExpiresAt <= now && !Busy(entry.Value)).Select(entry => entry.Key).ToList())
            {
                _slots.Remove(mark);
            }

            while (_slots.Count >= Capacity
                && _slots.Values.Where(slot => !Kept(slot)).OrderBy(slot => slot.CreatedAt).FirstOrDefault() is { } oldest)
            {
                _slots.Remove(oldest.Item.Mark);
            }

            _slots[item.Mark] = new FeedbackSlot(item, now);
        }
    }

    /// <summary>The item a mark sends, while its day lasts; or the one a send of it is still running for.</summary>
    internal FeedbackSlot? Find(string mark)
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            return _slots.TryGetValue(mark, out var slot) && (slot.Item.ExpiresAt > now || Busy(slot)) ? slot : null;
        }
    }

    private static bool Busy(FeedbackSlot slot)
    {
        lock (slot.Gate)
        {
            return slot.Sending is not null;
        }
    }

    /// <summary>Whether a slot is being sent, or its send made a request or may have made one.</summary>
    private static bool Kept(FeedbackSlot slot)
    {
        lock (slot.Gate)
        {
            return slot.Sending is not null || slot.Answer is not null || slot.Unsettled;
        }
    }
}
