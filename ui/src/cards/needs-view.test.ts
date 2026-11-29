import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView, type View } from './page';

const rows = [
    { kind: 'question', id: 'dec_1', title: 'Keep Friday?', to: null, campaign: { id: 'cmp_1', name: 'Autumn' } },
    {
        kind: 'approval',
        id: 'apr_1',
        operation: 'message.send',
        to: 'Ines Duarte',
        campaign: { id: 'cmp_1', name: 'Autumn' },
    },
    {
        kind: 'approval',
        id: 'apr_2',
        operation: 'conversation.reply',
        to: 'Kai Lindt',
        campaign: { id: 'cmp_1', name: 'Autumn' },
    },
];

const letter = {
    kind: 'approval',
    id: 'apr_1',
    operation: 'message.send',
    reason: 'approval_required',
    campaign: { id: 'cmp_1', name: 'Autumn' },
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
        expect(drawn).toContain('data-args="[&quot;question&quot;,&quot;dec_1&quot;]"');
        expect(drawn).toContain('data-args="[&quot;approval&quot;,&quot;apr_2&quot;]"');
        expect(drawn).not.toContain('data-args="[&quot;approval&quot;,&quot;apr_1&quot;]"');
    });

    it('draws no button in the opened item: the person decides with the strip under the card', () => {
        const opened = page(letter).split('jcards-item')[1]!.split('card-rows')[0]!;
        expect(opened).not.toContain('<button');
    });

    it('opens a question with each option and its detail, read-only', () => {
        const drawn = page({
            kind: 'question',
            id: 'dec_1',
            campaign: { id: 'cmp_1', name: 'Autumn' },
            question: 'Keep Friday?',
            options: [{ label: 'Keep Friday', detail: 'It goes <i>Friday</i>.' }],
            mark: '5ab9ac37e9704973',
        });
        expect(drawn).toContain('<b>Keep Friday</b>');
        expect(drawn).toContain('It goes &lt;i&gt;Friday&lt;/i&gt;.');
        expect(drawn).not.toContain('ui-opt');
    });

    it('says one that is not drawn whole is decided elsewhere', () => {
        expect(page({ ...letter, whole: false, mark: null })).toContain(
            'The card does not show all of this one, so it is decided in Jason Desktop, or in words.',
        );
    });

    it('in the pane lists every row it was given, inline ten at most', () => {
        const many = Array.from({ length: 14 }, (_, at) => ({
            kind: 'approval',
            id: `apr_${at + 10}`,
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

    it('says what became of an item that no longer waits', () => {
        const drawn = page(
            null,
            {},
            {
                settled: { kind: 'approval', id: 'apr_1', status: 'rejected', by: { type: 'human', id: 'ada' } },
            },
        );
        expect(drawn).toContain('This approval no longer waits: it was rejected by ada.');
    });
});
