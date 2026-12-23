import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { SubscriptionKind } from '../api/types';
import { followRewound, mostReads, nextRead } from './plugins-rewound';

const start = Date.parse('2026-10-16T09:00:00.000Z');
const at = (seconds: number) => new Date(start + seconds * 1000).toISOString();

const kind = (name: string, over: Partial<SubscriptionKind> = {}): SubscriptionKind => ({
    kind: name,
    chain: ['crm'],
    cursor: null,
    head: 'jrn_1',
    lag: 1,
    waiting_on: [],
    in_flight: null,
    rest_until: null,
    ...over,
});
const retried = (name: string, seconds: number) =>
    kind(name, { in_flight: { run: 'sbr_1', line: 'jrn_1', started_at: at(0), retry_at: at(seconds) } });
const taken = (name: string) => kind(name, { lag: 0 });

beforeEach(() => vi.useFakeTimers({ now: start }));
afterEach(() => vi.useRealTimers());

/** The page as the follow sees it: its kinds by the second each read falls at, and which runs were read. */
function followed(state: (second: number) => SubscriptionKind[], runsRead: (second: number) => boolean = () => true) {
    const reads: number[] = [];
    const ended: string[] = [];
    let kinds = state(0);
    const second = () => (Date.now() - start) / 1000;
    const follow = followRewound({
        kinds: () => kinds,
        runsRead: () => runsRead(second()),
        read: () => {
            reads.push(second());
            kinds = state(second());
            follow.readDone();
        },
        ended: (each) => ended.push(each),
    });
    return { follow, reads, ended };
}

describe('facts sent again, followed until they are taken', () => {
    it('reads just after each moment the run is tried again at, through the runtime’s own retries, and ends with the run', () => {
        // The runtime's defaults: three more tries, 30, 60 and 120 seconds after the one before.
        const { follow, reads, ended } = followed((second) =>
            second < 30
                ? [retried('a', 30)]
                : second < 90
                  ? [retried('a', 90)]
                  : second < 210
                    ? [retried('a', 210)]
                    : [taken('a')],
        );
        follow.start('a');
        vi.advanceTimersByTime(3_600_000);
        expect(reads).toEqual([31, 91, 211]);
        expect(ended).toEqual(['a']);
        expect(vi.getTimerCount()).toBe(0);
    });

    it('follows every kind sent again: one that ends first drops none of the others', () => {
        const { follow, ended } = followed((second) => [
            second < 40 ? retried('a', 40) : taken('a'),
            second < 5 ? kind('b') : taken('b'),
        ]);
        follow.start('a');
        vi.advanceTimersByTime(1_000);
        follow.start('b');
        vi.advanceTimersByTime(20_000);
        expect(ended).toEqual(['b']);
        vi.advanceTimersByTime(60_000);
        expect(ended).toEqual(['b', 'a']);
        expect(vi.getTimerCount()).toBe(0);
    });

    it('does not end on a kind whose runs could not be read', () => {
        const { follow, reads, ended } = followed(
            () => [taken('a')],
            (second) => second > 5,
        );
        follow.start('a');
        vi.advanceTimersByTime(3_600_000);
        expect(reads).toEqual([1, 3, 7]);
        expect(ended).toEqual(['a']);
    });

    it('is bounded, for lines that are never taken as for a run always tried again', () => {
        const waiting = followed(() => [kind('a')]);
        waiting.follow.start('a');
        vi.advanceTimersByTime(3_600_000);
        expect(waiting.reads).toEqual([1, 3, 7, 15, 30, 60, 120]);
        const forever = followed((second) => [retried('a', second + 30)]);
        forever.follow.start('a');
        vi.advanceTimersByTime(24 * 3_600_000);
        expect(forever.reads).toHaveLength(mostReads);
        expect(vi.getTimerCount()).toBe(0);
    });

    it('reads nothing once stopped, a read under way as it stopped included', () => {
        const { follow, reads } = followed(() => [kind('a')]);
        follow.start('a');
        vi.advanceTimersByTime(1_000);
        follow.stop();
        follow.readDone();
        vi.advanceTimersByTime(3_600_000);
        expect(reads).toEqual([1]);
    });

    it('stops where no plugin is told the kind any more', () => {
        const { follow, reads, ended } = followed((second) => (second < 1 ? [kind('a')] : []));
        follow.start('a');
        vi.advanceTimersByTime(3_600_000);
        expect([reads, ended]).toEqual([[1], []]);
    });

    it('waits for a retry only where it comes first or every kind waits on one', () => {
        expect(nextRead([retried('a', 30)], 0, start)).toEqual({ wait: 31_000, step: 0 });
        expect(nextRead([retried('a', 30), kind('b')], 0, start)).toEqual({ wait: 1_000, step: 1 });
        expect(nextRead([retried('a', 30), kind('b')], 6, start)).toEqual({ wait: 31_000, step: 0 });
        // A moment already past is no moment to wait for.
        expect(nextRead([retried('a', -1)], 1, start)).toEqual({ wait: 2_000, step: 2 });
        expect(nextRead([kind('a')], 7, start)).toBeNull();
    });
});
