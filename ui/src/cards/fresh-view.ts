// A card drawn for a fresh result brings itself into view, once. The host owns the conversation's scroll, and a card
// whose press is answered by a new card (Refresh, More, Review, Open on a row) may be drawn below the window; the page
// has no way to ask the host to follow, so it does what a page can: it scrolls its own root into view, as the DOM's
// `scrollIntoView` does, which the host may or may not let move its own view. A card answered in text, and a result the
// host hands the page again later (a conversation reopened), are never moved to.

/** The switch: on, the first result a page draws brings the card into view where that result is fresh. */
export const REVEAL_FRESH = true;

/** How long after a result's facts were read, by its own `as_of`, it still counts as fresh. */
export const freshWindowMs = 30_000;

/**
 * The page's one bring-into-view: the first result it draws, and only where that result's facts were read less than
 * thirty seconds ago (`sinceResultMs`, from `sinceRead`), so a result handed again later moves nothing. Never twice in
 * the page's life, and never for a later result. A move that throws is let go: the card stays where the host drew it.
 */
export function freshView(on: boolean, move: () => void): { resultDrawn: (sinceResultMs: number) => boolean } {
    let drawn = false;
    return {
        resultDrawn(sinceResultMs) {
            if (drawn) return false;
            drawn = true;
            if (!on || !(sinceResultMs >= 0 && sinceResultMs < freshWindowMs)) return false;
            try {
                move();
            } catch {
                return false;
            }
            return true;
        },
    };
}
