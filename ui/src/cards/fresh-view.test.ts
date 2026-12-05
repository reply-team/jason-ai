import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { freshView, freshWindowMs, REVEAL_FRESH } from './fresh-view';

// A card drawn for a fresh result brings itself into view, once: the host owns the conversation's scroll and has no
// way to be asked, so the page does what it can. Never for a result the host hands the page again later, never on a
// move inside the card, never twice in a page's life.

function counted(on = true) {
    let moved = 0;
    const view = freshView(on, () => {
        moved++;
    });
    return { view, moved: () => moved };
}

describe('a card drawn for a fresh result', () => {
    it('is on, with a window of thirty seconds', () => {
        expect(REVEAL_FRESH).toBe(true);
        expect(freshWindowMs).toBe(30_000);
    });

    it('brings itself into view when the first result it draws was read less than thirty seconds ago', () => {
        for (const since of [0, 1, freshWindowMs - 1]) {
            const { view, moved } = counted();
            expect(view.resultDrawn(since)).toBe(true);
            expect(moved()).toBe(1);
        }
    });

    it('never for a result handed again later: read thirty seconds ago or more, with no moment, or a moment ahead', () => {
        for (const since of [freshWindowMs, 600_000, Number.POSITIVE_INFINITY, Number.NaN, -1]) {
            const { view, moved } = counted();
            expect(view.resultDrawn(since)).toBe(false);
            expect(moved()).toBe(0);
        }
    });

    it("never twice in a page's life, and never for a later result, fresh or not", () => {
        const { view, moved } = counted();
        expect(view.resultDrawn(0)).toBe(true);
        expect(view.resultDrawn(0)).toBe(false);
        expect(view.resultDrawn(10)).toBe(false);
        expect(moved()).toBe(1);
        const late = counted();
        expect(late.view.resultDrawn(freshWindowMs)).toBe(false);
        expect(late.view.resultDrawn(0)).toBe(false);
        expect(late.moved()).toBe(0);
    });

    it('never with the switch off', () => {
        const { view, moved } = counted(false);
        expect(view.resultDrawn(0)).toBe(false);
        expect(moved()).toBe(0);
    });

    it('fails soft: a move that throws is let go, and counts as the one move', () => {
        const view = freshView(true, () => {
            throw new Error('no such move');
        });
        expect(() => view.resultDrawn(0)).not.toThrow();
        expect(view.resultDrawn(0)).toBe(false);
    });
});

describe('where the page brings a card into view', () => {
    const main = readFileSync(join(import.meta.dirname, 'main.ts'), 'utf8');

    it('is the tool result alone, by its own read moment, never a move inside the card', () => {
        expect(main.match(/resultDrawn\(/g)).toHaveLength(1);
        expect(main.match(/scrollIntoView\(/g)).toHaveLength(1);
        expect(main).toContain("freshView(REVEAL_FRESH, () => root.scrollIntoView({ block: 'nearest' }))");
        const handler = main.slice(main.indexOf('toolResult:'), main.indexOf('toolCancelled:'));
        expect(handler).toContain('fresh.resultDrawn(sinceRead(resultRead, Date.now()))');
        // A move inside the frame (Open, All agents, a filter) and a cancelled call draw again and bring nothing into view.
        const rest = main.slice(main.indexOf('toolCancelled:'));
        expect(rest).not.toContain('resultDrawn(');
        const show = main.slice(main.indexOf('function show('));
        expect(show).not.toContain('resultDrawn(');
    });
});
