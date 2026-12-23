using System.Diagnostics;
using Jason.Runtime.Plugins.Subscriptions;

namespace Jason.Runtime.Tests.Plugins.Subscriptions;

/// <summary>
/// A clock that tells the subscription runner's own loop the time apart from everything else: a read made by the loop
/// (<c>ExecuteAsync</c>, whatever it calls) is counted, and answered by the next moment the test held for the loop, or
/// the last one held once those are spent; every other read — a turn's, the test's — and every timer are the
/// <see cref="FixedClock"/> it wraps. So a test sets what each of the loop's next decisions sees of the clock, one read
/// at a time, and no real sleep decides which read lands where.
/// </summary>
internal sealed class LoopReadClock(FixedClock inner) : TimeProvider
{
    private readonly Lock _gate = new();
    private readonly Queue<DateTimeOffset> _held = new();
    private DateTimeOffset? _last;
    private int _loopReads;

    /// <summary>How many times the loop has read the clock.</summary>
    public int LoopReads
    {
        get
        {
            lock (_gate)
            {
                return _loopReads;
            }
        }
    }

    public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

    public override long TimestampFrequency => inner.TimestampFrequency;

    /// <summary>The loop's next reads see these moments, one each, in order; the reads after them see the last.</summary>
    public void HoldLoopReads(params DateTimeOffset[] moments)
    {
        lock (_gate)
        {
            foreach (var moment in moments)
            {
                _held.Enqueue(moment);
            }
        }
    }

    public override DateTimeOffset GetUtcNow()
    {
        if (!ReadByTheLoop())
        {
            return inner.GetUtcNow();
        }

        lock (_gate)
        {
            _loopReads++;
            if (_held.TryDequeue(out var moment))
            {
                _last = moment;
            }

            return _last ?? inner.GetUtcNow();
        }
    }

    public override long GetTimestamp() => inner.GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        inner.CreateTimer(callback, state, dueTime, period);

    /// <summary>
    /// Whether the read is the loop's: its state machine is on the stack. A turn the loop starts runs from a delegate
    /// handed to the thread pool, so a turn's reads never have it there.
    /// </summary>
    private static bool ReadByTheLoop() =>
        new StackTrace(false).GetFrames().Any(frame =>
            frame.GetMethod()?.DeclaringType is { } type
            && type.DeclaringType == typeof(SubscriptionRunner)
            && type.Name.StartsWith("<ExecuteAsync>", StringComparison.Ordinal));
}
