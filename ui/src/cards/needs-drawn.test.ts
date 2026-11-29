import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView } from './page';

// The server gives a letter its mark only where every highlight holding a value is in this file; so for each path
// listed, and each shape of letter that carries it, a value put there must change what the card shows. A path listed
// with no drawing on the page fails here.
const listed = readFileSync(
    join(import.meta.dirname, '..', '..', '..', 'dotnet', 'src', 'Jason.Cli', 'Cards', 'drawn-highlights.txt'),
    'utf8',
)
    .split('\n')
    .map((line) => line.trim())
    .filter((line) => line !== '' && !line.startsWith('#') && !line.startsWith('!'));

/** A new letter on a channel whose plugin offers no follow-up, as the runtime composes `/follows` for every message. */
const newLetter = { work_item: null, operation: null, reference: null, because: 'not_offered' };

/**
 * A letter as the current runtime parks it: the scratch installation's `approval get` of an email that follows an earlier
 * letter, kept as fixed test data beside the server's tests (a .json under ui/ is not allowed).
 */
const read = JSON.parse(
    readFileSync(
        join(
            import.meta.dirname,
            '..',
            '..',
            '..',
            'dotnet',
            'tests',
            'Jason.Cli.Tests',
            'Cards',
            'MarkReads',
            'approval-get-ines.json',
        ),
        'utf8',
    ),
) as { operation: string; preview: Record<string, unknown> & { highlights: Record<string, unknown> } };

const email: Record<string, unknown> = read.preview.highlights;

/** The same letter on LinkedIn, with the /follows the runtime composes where the plugin offers no follow-up there. */
const linkedin: Record<string, unknown> = {
    ...email,
    '/contacts/0/channels/0/value': 'https://example.test/in/ines',
    '/args/channel': 'linkedin',
    '/args/message': { format: 'linkedin_message', body: 'Hi Ines, thanks for your reply.' },
    '/follows': newLetter,
};

const reply = (channel: string): Record<string, unknown> => ({
    '/contacts/0/channels/0/value': channel === 'email' ? 'kai@example.test' : 'https://example.test/in/kai',
    '/args/channel': channel,
    '/args/thread': { external_id: 't_501' },
    '/args/reply_to_message': null,
    '/args/body': 'Thanks Kai.',
});

const shapes: [string, string, Record<string, unknown>][] = [
    ['an email message', read.operation, email],
    ['a LinkedIn message', read.operation, linkedin],
    ['an email reply', 'conversation.reply', reply('email')],
    ['a LinkedIn reply', 'conversation.reply', reply('linkedin')],
];

/** A value at the path the card would show differently, and the words it must show, where they are shown as given. */
const changed: Readonly<Record<string, { value: unknown; shown?: string }>> = {
    '/contacts/0/channels/0/value': { value: 'zz-recipient@example.test', shown: 'zz-recipient@example.test' },
    '/args/channel': { value: 'zz_channel', shown: 'zz_channel' },
    '/args/sender': {
        value: { external_id: 's_zz', address: 'zz-sender@example.test' },
        shown: 'zz-sender@example.test',
    },
    '/args/message': { value: { format: 'email', subject: 'zz-subject', body: 'zz-body' }, shown: 'zz-body' },
    '/args/send_after': { value: '2031-07-04T05:06:00Z' },
    '/follows': { value: { ...newLetter, because: 'asked_new_thread' } },
    '/args/thread': { value: { external_id: 't_zz9' }, shown: 't_zz9' },
    '/args/reply_to_message': { value: { external_id: 'm_zz9' }, shown: 'm_zz9' },
    '/args/body': { value: 'zz-reply-body', shown: 'zz-reply-body' },
};

/**
 * The read's preview kept whole, as the server passes it (without the subject and the summary, which repeat the input),
 * around these highlights.
 */
function previewOf(highlights: Record<string, unknown>): Record<string, unknown> {
    const { subject: _subject, summary: _summary, ...kept } = read.preview;
    void _subject;
    void _summary;
    // The runtime writes the preview's contact from the same reachable address the highlight holds, and the server gives
    // no mark where the two differ (MarkLockTests): so a read the card may decide on holds them equal.
    const contact = kept['contact'] as Record<string, unknown>;
    return {
        ...kept,
        contact: {
            ...contact,
            value: highlights['/contacts/0/channels/0/value'],
            channel: highlights['/args/channel'],
        },
        highlights,
    };
}

function drawn(operation: string, highlights: Record<string, unknown>): string {
    const answer = readAnswer({
        card: 'needs',
        summary: 'One waits.',
        approvals: 1,
        questions: 0,
        rows: [],
        opened: {
            kind: 'approval',
            id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
            operation,
            reason: 'approval_required',
            to: 'Someone',
            preview: previewOf(highlights),
            followed: null,
            whole: true,
            mark: '0123456789abcdef',
        },
    });
    return markupOf(
        pageView({
            answer,
            failure: null,
            wide: false,
            canExpand: false,
            canSend: true,
            now: Date.parse('2026-11-29T10:00:00Z'),
            zone: 'UTC',
        }),
    );
}

describe('every highlight the server counts as drawn', () => {
    it('is changed in at least one shape of letter, so none is listed without a test of its drawing', () => {
        const untested = listed.filter((path) => !shapes.some(([, , highlights]) => Object.hasOwn(highlights, path)));
        expect(untested).toEqual([]);
    });

    it('starts from a letter the current runtime parked, its follows filled in', () => {
        expect(read.operation).toBe('message.send');
        expect(email['/follows']).toMatchObject({ because: 'line_root' });
        expect(typeof (email['/follows'] as { work_item: unknown }).work_item).toBe('string');
    });

    it('is listed in the shared file', () => {
        expect(listed).toContain('/args/thread');
        expect(Object.keys(changed).sort()).toEqual([...listed].sort());
    });

    for (const [shape, operation, highlights] of shapes)
        for (const path of listed.filter((each) => Object.hasOwn(highlights, each)))
            it(`changes what ${shape} shows when ${path} changes`, () => {
                const change = changed[path]!;
                const before = drawn(operation, highlights);
                const after = drawn(operation, { ...highlights, [path]: change.value });
                expect(after).not.toBe(before);
                if (change.shown !== undefined) expect(after).toContain(change.shown);
            });
});
