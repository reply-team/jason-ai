import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import type { HostContext } from './bridge';
import { frameFollower } from './frame';
import { pageView } from './page';

const ulid = '01ARZ3NDEKTSV4RRFFQ69G5FAV';
const letter = readAnswer({
    card: 'needs',
    summary: 'One waits.',
    approvals: 1,
    questions: 0,
    rows: [],
    opened: {
        kind: 'approval',
        id: `apr_${ulid}`,
        operation: 'message.send',
        reason: 'approval_required',
        to: 'Ines',
        preview: { highlights: { '/args/body': 'Hi Ines.' } },
        followed: null,
        whole: true,
        mark: '0123456789abcdef',
    },
});

const drawn = (tall: boolean) =>
    markupOf(
        pageView({
            answer: letter,
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now: 0,
            zone: 'UTC',
            tall,
        }),
    );

describe('whether the card is taller than the frame the host names', () => {
    it('is measured again when the host context changes, not only when the card resizes', () => {
        let context: HostContext = { containerDimensions: { height: 150 } };
        let tall = false;
        const sizes: string[] = [];
        const follower = frameFollower(
            { context: () => context, box: () => ({ width: 700, height: 400 }) },
            { size: (width, height) => sizes.push(`${width}x${height}`), tall: (now) => (tall = now) },
        );

        follower.resized();
        expect(tall).toBe(true);
        expect(drawn(tall)).toContain('The card is taller than the conversation shows it');

        // The host grows its frame after the size it was told, and says so in its context; the card's box is unchanged.
        context = { containerDimensions: { height: 420 } };
        follower.contextChanged();
        expect(tall).toBe(false);
        expect(drawn(tall)).not.toContain('The card is taller than the conversation shows it');
        expect(sizes).toEqual(['700x400']);
    });

    it('reads a named limit as well as a named height, and nothing in the pane', () => {
        let context: HostContext = { containerDimensions: { maxHeight: 300 } };
        let tall = false;
        const follower = frameFollower(
            { context: () => context, box: () => ({ width: 700, height: 400 }) },
            { size: () => {}, tall: (now) => (tall = now) },
        );
        follower.resized();
        expect(tall).toBe(true);
        context = { containerDimensions: { maxHeight: 300 }, displayMode: 'fullscreen' };
        follower.contextChanged();
        expect(tall).toBe(false);
        context = {};
        follower.contextChanged();
        expect(tall).toBe(false);
    });
});
