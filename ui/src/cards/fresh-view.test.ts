import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fitBoundMs, frameFits, freshView, freshWindowMs, REVEAL_FRESH, windowFit, type Fit } from './fresh-view';

// A card drawn for a fresh result brings itself into view, once, after the host has fitted its frame to the card: the
// host owns the conversation's scroll and has no way to be asked, so the page does what it can, at the moment it can
// do it well. Never for a result the host hands the page again later, never on a move inside the card, never twice in a
// page's life.

/** A frame the test fits by hand: each resize is said to the page, and the bound is a timer the test fires. */
function stage(fitsAtFirst = false) {
    let fits = fitsAtFirst;
    const listeners = new Set<() => void>();
    const timers = new Map<number, { ms: number; callback: () => void }>();
    let nextTimer = 1;
    const fit: Fit = {
        fits: () => fits,
        resized(callback) {
            listeners.add(callback);
            return () => listeners.delete(callback);
        },
        after(ms, callback) {
            const id = nextTimer++;
            timers.set(id, { ms, callback });
            return () => timers.delete(id);
        },
    };
    return {
        fit,
        resize(nowFits: boolean) {
            fits = nowFits;
            for (const listener of [...listeners]) listener();
        },
        bound() {
            for (const [id, timer] of [...timers]) {
                timers.delete(id);
                timer.callback();
            }
        },
        waiting: () => listeners.size + timers.size,
        bounds: () => [...timers.values()].map((timer) => timer.ms),
    };
}

function counted(on = true, fitsAtFirst = false) {
    let moved = 0;
    const frame = stage(fitsAtFirst);
    const view = freshView(
        on,
        () => {
            moved++;
        },
        frame.fit,
    );
    return { view, frame, moved: () => moved };
}

describe('a card drawn for a fresh result', () => {
    it('is on, with a window of thirty seconds and a bound of one second on the wait for the frame', () => {
        expect(REVEAL_FRESH).toBe(true);
        expect(freshWindowMs).toBe(30_000);
        expect(fitBoundMs).toBe(1_000);
    });

    it('waits for the host to fit the frame to the card, then brings it into view once', () => {
        for (const since of [0, 1, freshWindowMs - 1]) {
            const { view, frame, moved } = counted();
            expect(view.resultDrawn(since)).toBe(true);
            expect(moved()).toBe(0);
            expect(frame.bounds()).toEqual([fitBoundMs]);
            // A resize that leaves the frame shorter than the card is not the fit.
            frame.resize(false);
            expect(moved()).toBe(0);
            frame.resize(true);
            expect(moved()).toBe(1);
            // Nothing is left waiting: no later resize and no bound moves it again.
            expect(frame.waiting()).toBe(0);
            frame.resize(true);
            frame.bound();
            expect(moved()).toBe(1);
        }
    });

    it('brings it into view at once where the frame already holds the card when it is drawn', () => {
        const { view, frame, moved } = counted(true, true);
        expect(view.resultDrawn(0)).toBe(true);
        expect(moved()).toBe(1);
        expect(frame.waiting()).toBe(0);
    });

    it('brings it into view once at the bound where no fit came within it', () => {
        const { view, frame, moved } = counted();
        expect(view.resultDrawn(0)).toBe(true);
        frame.resize(false);
        expect(moved()).toBe(0);
        frame.bound();
        expect(moved()).toBe(1);
        expect(frame.waiting()).toBe(0);
        frame.resize(true);
        expect(moved()).toBe(1);
    });

    it('never for a result handed again later: read thirty seconds ago or more, with no moment, or a moment ahead', () => {
        for (const since of [freshWindowMs, 600_000, Number.POSITIVE_INFINITY, Number.NaN, -1]) {
            const { view, frame, moved } = counted();
            expect(view.resultDrawn(since)).toBe(false);
            expect(frame.waiting()).toBe(0);
            frame.resize(true);
            frame.bound();
            expect(moved()).toBe(0);
        }
    });

    it("never twice in a page's life, and never for a later result, fresh or not", () => {
        const { view, frame, moved } = counted();
        expect(view.resultDrawn(0)).toBe(true);
        expect(view.resultDrawn(0)).toBe(false);
        frame.resize(true);
        expect(view.resultDrawn(10)).toBe(false);
        frame.resize(true);
        frame.bound();
        expect(moved()).toBe(1);
        const late = counted();
        expect(late.view.resultDrawn(freshWindowMs)).toBe(false);
        expect(late.view.resultDrawn(0)).toBe(false);
        late.frame.resize(true);
        late.frame.bound();
        expect(late.moved()).toBe(0);
    });

    it('never after a move inside the card while it waits: the wait is dropped, and nothing is left waiting', () => {
        const { view, frame, moved } = counted();
        expect(view.resultDrawn(0)).toBe(true);
        view.cancel();
        expect(frame.waiting()).toBe(0);
        frame.resize(true);
        frame.bound();
        expect(moved()).toBe(0);
        expect(view.resultDrawn(0)).toBe(false);
        expect(moved()).toBe(0);
    });

    it('a move inside the card before the first result, or after the card was brought into view, changes nothing', () => {
        const { view, frame, moved } = counted();
        view.cancel();
        expect(view.resultDrawn(0)).toBe(true);
        frame.resize(true);
        expect(moved()).toBe(1);
        view.cancel();
        expect(moved()).toBe(1);
        expect(frame.waiting()).toBe(0);
    });

    it('never with the switch off', () => {
        const { view, frame, moved } = counted(false, true);
        expect(view.resultDrawn(0)).toBe(false);
        expect(frame.waiting()).toBe(0);
        frame.resize(true);
        frame.bound();
        expect(moved()).toBe(0);
    });

    it('fails soft: a move that throws is let go, and counts as the one move', () => {
        let tries = 0;
        const frame = stage();
        const view = freshView(
            true,
            () => {
                tries++;
                throw new Error('no such move');
            },
            frame.fit,
        );
        expect(view.resultDrawn(0)).toBe(true);
        expect(() => frame.resize(true)).not.toThrow();
        expect(tries).toBe(1);
        expect(frame.waiting()).toBe(0);
        expect(() => frame.bound()).not.toThrow();
        expect(view.resultDrawn(0)).toBe(false);
        expect(tries).toBe(1);
    });

    it('fails soft: a frame it cannot read, listen to or time moves the card at once, as a page with no wait would', () => {
        let moved = 0;
        const blind: Fit = {
            fits: () => {
                throw new Error('no window');
            },
            resized: () => {
                throw new Error('no window');
            },
            after: () => {
                throw new Error('no timer');
            },
        };
        const view = freshView(
            true,
            () => {
                moved++;
            },
            blind,
        );
        expect(() => view.resultDrawn(0)).not.toThrow();
        expect(moved).toBe(1);
    });

    it('fails soft: a bound that cannot be set moves the card at once and leaves no listener behind', () => {
        let moved = 0;
        const frame = stage();
        const untimed: Fit = {
            ...frame.fit,
            after: () => {
                throw new Error('no timer');
            },
        };
        const view = freshView(
            true,
            () => {
                moved++;
            },
            untimed,
        );
        expect(view.resultDrawn(0)).toBe(true);
        expect(moved).toBe(1);
        expect(frame.waiting()).toBe(0);
        frame.resize(true);
        expect(moved).toBe(1);
    });
});

describe('when the frame holds the card', () => {
    it('is when the frame is as tall as the height the page said, to a pixel', () => {
        expect(frameFits(400, 400, null)).toBe(true);
        expect(frameFits(399, 399.4, null)).toBe(true);
        expect(frameFits(420, 400, null)).toBe(true);
        expect(frameFits(399, 400, null)).toBe(true);
        expect(frameFits(398, 400, null)).toBe(false);
        expect(frameFits(24, 400, null)).toBe(false);
    });

    it('is when the frame reached the height the host names for it, for a card taller than that', () => {
        expect(frameFits(600, 1500, 600)).toBe(true);
        expect(frameFits(300, 1500, 600)).toBe(false);
    });

    it('is never for a frame with no height', () => {
        expect(frameFits(0, 0, null)).toBe(false);
    });
});

describe('the page window as the frame', () => {
    function page(innerHeight: number) {
        const listeners = new Set<() => void>();
        const timers = new Map<number, () => void>();
        let next = 1;
        const window = {
            innerHeight,
            addEventListener: (_: 'resize', listener: () => void) => void listeners.add(listener),
            removeEventListener: (_: 'resize', listener: () => void) => void listeners.delete(listener),
            setTimeout: (callback: () => void) => {
                const id = next++;
                timers.set(id, callback);
                return id;
            },
            clearTimeout: (id: number) => void timers.delete(id),
        };
        return { window, listeners, timers };
    }

    it("reads the window's height against the card's and the host's, and hands back the way to stop", () => {
        const { window, listeners, timers } = page(24);
        const fit = windowFit(
            window,
            () => 400,
            () => null,
        );
        expect(fit.fits()).toBe(false);
        window.innerHeight = 400;
        expect(fit.fits()).toBe(true);
        const stopListening = fit.resized(() => {});
        const stopTimer = fit.after(fitBoundMs, () => {});
        expect(listeners.size).toBe(1);
        expect(timers.size).toBe(1);
        stopListening();
        stopTimer();
        expect(listeners.size).toBe(0);
        expect(timers.size).toBe(0);
    });

    it('holds a card taller than the height the host names once the window reached that height', () => {
        const { window } = page(300);
        const fit = windowFit(
            window,
            () => 1500,
            () => 600,
        );
        expect(fit.fits()).toBe(false);
        window.innerHeight = 600;
        expect(fit.fits()).toBe(true);
    });
});

describe('where the page brings a card into view', () => {
    const main = readFileSync(join(import.meta.dirname, 'main.ts'), 'utf8');

    it('is the tool result alone, by its own read moment, after the frame is fitted, never a move inside the card', () => {
        expect(main.match(/resultDrawn\(/g)).toHaveLength(1);
        expect(main.match(/scrollIntoView\(/g)).toHaveLength(1);
        expect(main).toMatch(
            /freshView\(\s*REVEAL_FRESH,\s*\(\) => root\.scrollIntoView\(\{ block: 'nearest' \}\),\s*windowFit\(\s*window,/,
        );
        const handler = main.slice(main.indexOf('toolResult:'), main.indexOf('toolCancelled:'));
        expect(handler).toContain('fresh.resultDrawn(sinceRead(resultRead, Date.now()))');
        // A move inside the frame (Open, All agents, a filter) and a cancelled call draw again and bring nothing into view.
        const rest = main.slice(main.indexOf('toolCancelled:'));
        expect(rest).not.toContain('resultDrawn(');
        const show = main.slice(main.indexOf('function show('));
        expect(show).not.toContain('resultDrawn(');
    });

    it('drops a wait still pending on every move inside the card: each press, a cancelled call, a later result, a view shown', () => {
        expect(main).toContain(
            'define(name, (args) => {\n        fresh.cancel();\n        return press(args);\n    });',
        );
        const cancelled = main.slice(main.indexOf('toolCancelled:'), main.indexOf('context:'));
        expect(cancelled).toContain('fresh.cancel();');
        const handler = main.slice(main.indexOf('toolResult:'), main.indexOf('toolCancelled:'));
        expect(handler.indexOf('fresh.cancel();')).toBeGreaterThan(-1);
        expect(handler.indexOf('fresh.cancel();')).toBeLessThan(handler.indexOf('fresh.resultDrawn('));
        const show = main.slice(main.indexOf('function show('), main.indexOf('for (const [name, press]'));
        expect(show).toContain('fresh.cancel();');
    });
});
