// Pure: how the page follows its frame. It says its own size to the host whenever its box changes, and keeps whether the
// card is taller than the height the host names for the frame, which the line under an opened item reads. The window
// is handed in as two readings, so a Node test drives both.
import type { HostContext } from './bridge';

/** The height the host names for the frame, its limit or its size; null where it names none. */
export function heightLimit(context: HostContext): number | null {
    const dimensions = context['containerDimensions'];
    if (typeof dimensions !== 'object' || dimensions === null) return null;
    const { maxHeight, height } = dimensions as { maxHeight?: unknown; height?: unknown };
    const limit = typeof maxHeight === 'number' ? maxHeight : typeof height === 'number' ? height : null;
    return limit !== null && limit > 0 ? limit : null;
}

export interface Readings {
    context(): HostContext;
    box(): { width: number; height: number };
}

export interface Told {
    /** The page's size, said to the host. */
    size(width: number, height: number): void;
    /** Whether the card is taller than the frame the host names, said where it changes. */
    tall(now: boolean): void;
}

/**
 * The page's follower of its frame: one measure for both moments it may change. A host may name its frame's current
 * height and move it after the page's size was said, so whether the card is taller is measured again when the host's
 * context changes, not only when the card's box does.
 */
export function frameFollower(read: Readings, told: Told): { resized(): void; contextChanged(): void } {
    let said = '';
    let tall = false;
    const measure = () => {
        const box = read.box();
        const size = { width: Math.ceil(box.width), height: Math.ceil(box.height) };
        const key = `${size.width}x${size.height}`;
        if (key !== said) {
            said = key;
            told.size(size.width, size.height);
        }
        const context = read.context();
        const limit = heightLimit(context);
        const over = limit !== null && size.height > limit && context.displayMode !== 'fullscreen';
        if (over !== tall) {
            tall = over;
            told.tall(over);
        }
    };
    return { resized: measure, contextChanged: measure };
}
