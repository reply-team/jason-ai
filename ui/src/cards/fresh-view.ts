// A card drawn for a fresh result brings itself into view, once. The host owns the conversation's scroll, and a card
// whose press is answered by a new card (Refresh, More, Review, Open on a row) may be drawn below the window; the page
// has no way to ask the host to follow, so it does what a page can: it scrolls its own root into view, as the DOM's
// `scrollIntoView` does, which the host may or may not let move its own view. A card answered in text, and a result the
// host hands the page again later (a conversation reopened), are never moved to.
//
// The move waits for the host to fit its frame to the card. At the first draw the frame is still the host's first
// guess, as little as one row, so a move made then is satisfied by that row and the card grows below the window. The
// page says its height to the host, and the host fitting the frame to it is seen inside the page as its own window's
// resize: the first resize after which the window is as tall as the card, or as the height the host names for its
// frame where the card is taller, is the moment. Where none comes within a second the move is made anyway. A card
// that fits the window is then shown whole, and a taller one from its start.

/** The switch: on, the first result a page draws brings the card into view where that result is fresh. */
export const REVEAL_FRESH = true;

/** How long after a result's facts were read, by its own `as_of`, it still counts as fresh. */
export const freshWindowMs = 30_000;

/** How long the page waits for the host to fit the frame to the card before it moves anyway. */
export const fitBoundMs = 1_000;

/** The frame, as the page sees it: whether it holds the card yet, its resizes, and a timer for the bound. */
export interface Fit {
    /** Whether the frame is now as tall as the card, or as the height the host names for it where the card is taller. */
    fits(): boolean;
    /** Calls back on each resize of the frame; hands back the way to stop. */
    resized(callback: () => void): () => void;
    /** Calls back once after the time given; hands back the way to stop. */
    after(ms: number, callback: () => void): () => void;
}

/**
 * Whether a frame of `frameHeight` holds a card of `cardHeight`: as tall as the height the page says (its box rounded
 * up), to a pixel, or as tall as the `limit` the host names for the frame where the card is taller. A frame with no
 * height holds nothing.
 */
export function frameFits(frameHeight: number, cardHeight: number, limit: number | null): boolean {
    if (!(frameHeight > 0)) return false;
    const wanted = Math.min(Math.ceil(cardHeight), limit ?? Number.POSITIVE_INFINITY);
    return frameHeight + 1 >= wanted;
}

/** What of the page's window the frame is read through. */
export interface FrameWindow {
    readonly innerHeight: number;
    addEventListener(type: 'resize', listener: () => void): void;
    removeEventListener(type: 'resize', listener: () => void): void;
    setTimeout(callback: () => void, ms: number): number;
    clearTimeout(id: number): void;
}

/** The frame read through the page's window: its height against the card's box and the height the host names. */
export function windowFit(window: FrameWindow, cardHeight: () => number, limit: () => number | null): Fit {
    return {
        fits: () => frameFits(window.innerHeight, cardHeight(), limit()),
        resized(callback) {
            window.addEventListener('resize', callback);
            return () => window.removeEventListener('resize', callback);
        },
        after(ms, callback) {
            const id = window.setTimeout(callback, ms);
            return () => window.clearTimeout(id);
        },
    };
}

/**
 * The page's one bring-into-view: the first result it draws, and only where that result's facts were read less than
 * thirty seconds ago (`sinceResultMs`, from `sinceRead`), so a result handed again later moves nothing. The move is made
 * once the frame holds the card, or at the bound; `resultDrawn` says whether one is due. A move inside the card while
 * it waits (`cancel`) drops the wait, and no move is made. Never twice in the page's life, and never for a later result.
 * Anything that throws is let go: the card stays where the host drew it, and a bound that cannot be set moves at once.
 */
export function freshView(
    on: boolean,
    move: () => void,
    fit: Fit,
): { resultDrawn: (sinceResultMs: number) => boolean; cancel: () => void } {
    let drawn = false;
    /** The wait is over: the move was made, or a move inside the card dropped it. */
    let settled = false;
    const stops: (() => void)[] = [];
    const stop = (each: () => void) => {
        try {
            each();
        } catch {
            // A listener or timer that cannot be stopped finds the wait already over.
        }
    };
    const settle = () => {
        settled = true;
        stops.splice(0).forEach(stop);
    };
    const bring = () => {
        if (settled) return;
        settle();
        try {
            move();
        } catch {
            // The host would not move: the card stays where it was drawn.
        }
    };
    const holds = () => {
        try {
            return fit.fits();
        } catch {
            return false;
        }
    };
    const wait = (start: () => () => void): boolean => {
        try {
            const each = start();
            if (settled) stop(each);
            else stops.push(each);
            return true;
        } catch {
            return false;
        }
    };
    return {
        resultDrawn(sinceResultMs) {
            if (drawn) return false;
            drawn = true;
            if (!on || !(sinceResultMs >= 0 && sinceResultMs < freshWindowMs)) return false;
            if (holds()) {
                bring();
                return true;
            }
            wait(() =>
                fit.resized(() => {
                    if (holds()) bring();
                }),
            );
            // With no bound to end the wait, the move is made now, as a page with no wait would.
            if (!wait(() => fit.after(fitBoundMs, bring))) bring();
            return true;
        },
        cancel() {
            // Before the first result there is no wait to drop, and that result's own wait is still to come.
            if (drawn) settle();
        },
    };
}
