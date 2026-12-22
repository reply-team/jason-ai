import type { SubscriptionKind } from '../api/types';

// Facts sent again, followed until they are taken: the runtime says no word of a run's end, so the page asks again. One
// timer, whatever number of kinds were sent again, and a bound on the reads; the page stops it when the visit ends.

/**
 * How long each read waits after the one before it, in milliseconds, while a run may be under way: about two minutes. They
 * begin afresh after a moment a run was to be tried again at.
 */
const waits = [1_000, 2_000, 4_000, 8_000, 15_000, 30_000, 60_000] as const;
/** How long after the moment a run is tried again at the state is read, in milliseconds. */
const afterRetry = 1_000;
/** The most reads made for facts sent again, counted from the last time any were. */
export const mostReads = 30;

/**
 * When to read again: just after the first moment a run is tried again at, where every kind followed waits on one, or
 * where that comes before the next fixed wait; else after that wait; null where there is none left. `step` is the wait to
 * take next time.
 */
export function nextRead(
    kinds: readonly SubscriptionKind[],
    step: number,
    now: number,
): { wait: number; step: number } | null {
    const ahead = kinds
        .map((kind) => Date.parse(kind.in_flight?.retry_at ?? ''))
        .filter((at) => at > now)
        .map((at) => at - now + afterRetry);
    const retried = ahead.length === 0 ? null : { wait: Math.min(...ahead), step: 0 };
    const fixed = waits[step];
    if (retried !== null && (fixed === undefined || ahead.length === kinds.length || retried.wait <= fixed))
        return retried;
    return fixed === undefined ? null : { wait: fixed, step: step + 1 };
}

/** What following needs of the page. */
export interface Rewound {
    /** The subscribed kinds as they were read last. */
    kinds: () => readonly SubscriptionKind[];
    /** Whether the runs of a kind were read as the kind stands: never where that read was refused. */
    runsRead: (kind: SubscriptionKind) => boolean;
    /** Reads the state again; the page says when it is done (`readDone`). */
    read: () => void;
    /** A kind's lines are taken, no run of it is under way, and its runs were read since. */
    ended: (kind: string) => void;
}

/** Follows the kinds whose facts were sent again: each until it ended, all of them until the reads are spent or `stop`. */
export function followRewound(page: Rewound): {
    start: (kind: string) => void;
    readDone: () => void;
    /** Whether a kind is followed: its History is read again once it ended, and not before. */
    follows: (kind: string) => boolean;
    /** Whether the next read is due within so many milliseconds, so the page's quiet read leaves it to this one. */
    dueWithin: (ms: number) => boolean;
    stop: () => void;
} {
    const followed = new Set<string>();
    let timer: ReturnType<typeof setTimeout> | undefined;
    let due = 0;
    let step = 0;
    let reads = 0;
    const stop = () => {
        clearTimeout(timer);
        timer = undefined;
        followed.clear();
    };
    const wait = () => {
        const kinds = page.kinds().filter((each) => followed.has(each.kind));
        const next = reads < mostReads ? nextRead(kinds, step, Date.now()) : null;
        if (next === null) return stop();
        step = next.step;
        due = Date.now() + next.wait;
        timer = setTimeout(() => {
            timer = undefined;
            reads++;
            page.read();
        }, next.wait);
    };
    return {
        start(kind) {
            followed.add(kind);
            clearTimeout(timer);
            step = 0;
            reads = 0;
            wait();
        },
        readDone() {
            if (followed.size === 0) return;
            const kinds = page.kinds();
            for (const kind of [...followed]) {
                const now = kinds.find((each) => each.kind === kind);
                // No plugin is told the kind any more: there is nothing of it to follow.
                if (now === undefined) followed.delete(kind);
                else if (now.lag === 0 && now.in_flight === null && page.runsRead(now)) {
                    followed.delete(kind);
                    page.ended(kind);
                }
            }
            if (followed.size === 0) stop();
            else if (timer === undefined) wait();
        },
        follows: (kind) => followed.has(kind),
        dueWithin: (ms) => timer !== undefined && due - Date.now() <= ms,
        stop,
    };
}
