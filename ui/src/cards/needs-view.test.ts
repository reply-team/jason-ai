import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView, type View } from './page';

const rows = [
    {
        kind: 'question',
        id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
        title: 'Keep Friday?',
        to: null,
        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn' },
    },
    {
        kind: 'approval',
        id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
        operation: 'message.send',
        to: 'Ines Duarte',
        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn' },
    },
    {
        kind: 'approval',
        id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F02',
        operation: 'conversation.reply',
        to: 'Kai Lindt',
        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn' },
    },
];

const letter = {
    kind: 'approval',
    id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
    operation: 'message.send',
    reason: 'approval_required',
    campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn' },
    since: '2026-11-29T09:00:00Z',
    to: 'Ines Duarte',
    preview: {
        contact: { name: 'Ines Duarte', channel: 'email', value: 'ines@example.test' },
        highlights: {
            '/contacts/0/channels/0/value': 'ines@example.test',
            '/args/channel': 'email',
            '/args/sender': { external_id: 's_12', address: 'robin@example.test' },
            '/args/message': {
                format: 'email',
                subject: 'Month-end <script>alert(1)</script>',
                body: 'Hi Ines,\n\n<b>Thursday</b>?\n\nRobin',
            },
            '/follows': null,
        },
    },
    followed: null,
    whole: true,
    mark: '73165c18fc829e9a',
};

const page = (opened: unknown, over: Partial<View> = {}, answer: Record<string, unknown> = {}): string =>
    markupOf(
        pageView({
            answer: readAnswer({
                card: 'needs',
                summary: 'Three wait.',
                as_of: '2026-11-29T10:00:00Z',
                approvals: 2,
                questions: 1,
                approvals_more: false,
                questions_more: false,
                rows,
                not_shown: 0,
                opened,
                decide: { items: [] },
                ...answer,
            }),
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now: Date.parse('2026-11-29T10:00:00Z'),
            zone: 'UTC',
            ...over,
        }),
    );

describe('the Needs you card', () => {
    it('heads itself and counts what waits in Desktop words', () => {
        const drawn = page(null);
        expect(drawn).toContain('<span class="card-head">Waiting for your decision</span>');
        expect(drawn).toContain('2 approvals and 1 question waiting for your decision');
    });

    it('draws the opened letter whole, escaped, with its line breaks kept for the page to show', () => {
        const drawn = page(letter);
        expect(drawn).toContain('Month-end &lt;script&gt;alert(1)&lt;/script&gt;');
        expect(drawn).toContain('Hi Ines,\n\n&lt;b&gt;Thursday&lt;/b&gt;?\n\nRobin');
        expect(drawn).toContain('class="said waiting-body jcards-body"');
        expect(drawn).not.toContain('<script');
        expect(drawn).toContain('Decide with the buttons right under this card.');
    });

    it('lists every other item as a row with Open, and never the opened one again', () => {
        const drawn = page(letter);
        expect(drawn).toContain('data-args="[&quot;question&quot;,&quot;dec_01ARZ3NDEKTSV4RRFFQ69G5F01&quot;]"');
        expect(drawn).toContain('data-args="[&quot;approval&quot;,&quot;apr_01ARZ3NDEKTSV4RRFFQ69G5F02&quot;]"');
        expect(drawn).not.toContain('data-args="[&quot;approval&quot;,&quot;apr_01ARZ3NDEKTSV4RRFFQ69G5F01&quot;]"');
    });

    it('draws no button in the opened item: the person decides with the strip under the card', () => {
        const opened = page(letter).split('jcards-item')[1]!.split('card-rows')[0]!;
        expect(opened).not.toContain('<button');
    });

    it('opens a question with each option and its detail, read-only', () => {
        const drawn = page({
            kind: 'question',
            id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn' },
            question: 'Keep Friday?',
            options: [{ label: 'Keep Friday', detail: 'It goes <i>Friday</i>.' }],
            mark: '5ab9ac37e9704973',
        });
        expect(drawn).toContain('<b>Keep Friday</b>');
        expect(drawn).toContain('It goes &lt;i&gt;Friday&lt;/i&gt;.');
        expect(drawn).not.toContain('ui-opt');
    });

    it('in the pane points at the buttons under the card row, not under the card', () => {
        const drawn = page(letter, { wide: true });
        expect(drawn).toContain('Decide with the buttons under this card&#39;s row in the conversation.');
        expect(drawn).not.toContain('right under this card');
    });

    it('says one that is not drawn whole is decided elsewhere', () => {
        expect(page({ ...letter, whole: false, mark: null })).toContain(
            'The card does not show all of this one, so it is decided in Jason Desktop, or in words.',
        );
    });

    it('in the pane lists every row it was given, inline ten at most', () => {
        const many = Array.from({ length: 14 }, (_, at) => ({
            kind: 'approval',
            id: `apr_01ARZ3NDEKTSV4RRFFQ69G5F${at + 10}`,
            operation: 'message.send',
            to: 'Someone',
        }));
        const inline = page(null, {}, { rows: many });
        const pane = page(null, { wide: true }, { rows: many });
        expect(inline.match(/cards\.open/g)).toHaveLength(10);
        expect(inline).toContain('More in Needs you');
        expect(pane.match(/cards\.open/g)).toHaveLength(14);
        expect(pane).not.toContain('More in Needs you');
    });

    it('puts each labelled line of the letter on the card with its words', () => {
        const drawn = page({
            ...letter,
            preview: {
                ...letter.preview,
                highlights: {
                    ...letter.preview.highlights,
                    '/args/send_after': '2026-12-01T09:00:00Z',
                    '/follows': { work_item: null, because: 'asked_new_thread' },
                },
            },
        });
        for (const [label, words] of [
            ['To', 'Ines Duarte, ines@example.test'],
            ['From', 'robin@example.test'],
            ['Channel', 'Email'],
            ['Follows', 'A new letter, as asked.'],
            ['Not before', '1 Dec, 09:00'],
        ])
            expect(drawn).toContain(`<b>${label}</b> <span>${words}</span>`);
    });

    it('puts the reviewers doubts on the card in Desktop words, with their own sentence', () => {
        const drawn = page({
            ...letter,
            preview: {
                ...letter.preview,
                doubts: [
                    {
                        source: 'ask_person',
                        by: { type: 'role', id: 'writer' },
                        role: null,
                        code: 'sensitive_topic',
                        note: 'She asked about the price.',
                        line: null,
                    },
                ],
            },
        });
        expect(drawn).toContain('Why this message was flagged');
        expect(drawn).toContain('It touches a price, a contract, a legal matter or a complaint.');
        expect(drawn).toContain('She asked about the price.');
    });

    it('says the subject of a follow-up is not sent', () => {
        const drawn = page({
            ...letter,
            preview: {
                ...letter.preview,
                highlights: { ...letter.preview.highlights, '/follows': { work_item: 'wi_1', because: 'line_root' } },
            },
            followed: { subject: 'Notes from the meetup', at: '2026-11-27T09:00:00Z' },
        });
        expect(drawn).toContain('Subject (not sent)');
        expect(drawn).toContain('Notes from the meetup');
    });

    it('puts the facts of the act on the card', () => {
        const drawn = page({ ...letter, preview: { ...letter.preview, reach: { value: 'one_person' } } });
        expect(drawn).toContain('class="needs-facts"');
        expect(drawn.split('class="needs-facts"')[1]).toMatch(/one|person/i);
    });

    it('on a card asked for one agent, More asks for that agent by its id alone', () => {
        const many = Array.from({ length: 12 }, (_, at) => ({
            kind: 'approval',
            id: `apr_01ARZ3NDEKTSV4RRFFQ69G5F${at + 10}`,
            operation: 'message.send',
            to: 'Someone',
        }));
        const drawn = page(
            null,
            {},
            { rows: many, campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn', status: 'active' } },
        );
        // The agent by its id alone: its name never travels with the press.
        expect(drawn).toContain('data-action="cards.more" data-args="[&quot;cmp_01ARZ3NDEKTSV4RRFFQ69G5F01&quot;]"');
    });

    it('says why a LinkedIn message is a new letter, in Desktop words for its because', () => {
        const drawn = page({
            ...letter,
            preview: {
                ...letter.preview,
                highlights: {
                    ...letter.preview.highlights,
                    '/contacts/0/channels/0/value': 'https://example.test/in/ines',
                    '/args/channel': 'linkedin',
                    '/args/message': { format: 'linkedin_message', body: 'Hi Ines.' },
                    '/follows': { work_item: null, operation: null, reference: null, because: 'not_offered' },
                },
            },
        });
        expect(drawn).toContain(
            '<b>Follows</b> <span>A new letter: this provider&#39;s plugin does not offer a reply in a thread on this channel.</span>',
        );
    });

    it('says what became of an item that no longer waits', () => {
        const drawn = page(
            null,
            {},
            {
                settled: {
                    kind: 'approval',
                    id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
                    status: 'rejected',
                    by: { type: 'human', id: 'ada' },
                },
            },
        );
        expect(drawn).toContain('This approval no longer waits: it was rejected by ada.');
    });
});
