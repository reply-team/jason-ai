import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { openedLetter, openedQuestion } from './needs-model';
import { pageView, type View } from './page';
import { accountsView } from './start-model';

const ulid = '01ARZ3NDEKTSV4RRFFQ69G5FAV';
const now = Date.parse('2026-11-29T10:00:00Z');

const letter = {
    kind: 'approval',
    id: `apr_${ulid}`,
    operation: 'message.send',
    reason: 'approval_required',
    campaign: { id: `cmp_${ulid}`, name: 'Autumn' },
    since: '2026-11-29T09:00:00Z',
    to: 'Ines Duarte',
    preview: {
        contact: { name: 'Ines Duarte', channel: 'email', value: 'ines@example.test' },
        highlights: {
            '/contacts/0/channels/0/value': 'ines@example.test',
            '/args/channel': 'email',
            '/args/sender': { external_id: 's_12', address: 'robin@example.test' },
            '/args/message': { format: 'email', subject: 'Month-end', body: 'Hi Ines,\n\nThursday?\n\nRobin' },
        },
    },
    followed: null,
    whole: true,
    mark: '0123456789abcdef',
};

const needs = (opened: unknown, campaign: unknown = null) =>
    readAnswer({
        card: 'needs',
        summary: 'One waits.',
        as_of: '2026-11-29T09:41:00Z',
        approvals: 1,
        questions: 0,
        rows: [],
        opened,
        campaign,
    });

const view = (over: Partial<View>): string =>
    markupOf(
        pageView({
            answer: needs(letter),
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now,
            zone: 'UTC',
            ...over,
        }),
    );

describe('a letter shown whole', () => {
    it('ends with a visible end line, and the line that says where the buttons are stands after it', () => {
        const drawn = view({});
        const body = drawn.indexOf('Thursday?');
        const end = drawn.indexOf('End of the letter.');
        const decide = drawn.indexOf('Decide with the buttons right under this card.');
        expect(body).toBeGreaterThan(0);
        expect(end).toBeGreaterThan(body);
        expect(decide).toBeGreaterThan(end);
    });

    it('says to expand it and read it whole where the card is taller than the host lets it stand', () => {
        const answer = needs(letter);
        if (answer?.card !== 'needs' || answer.needs.opened?.kind !== 'approval') throw new Error('no letter');
        expect(openedLetter(answer.needs.opened, now, 'UTC', false, true).decide).toBe(
            'The card is taller than the conversation shows it: expand it and read the letter whole, then decide with the buttons right under this card.',
        );
        expect(openedLetter(answer.needs.opened, now, 'UTC', false, false).decide).toBe(
            'Decide with the buttons right under this card.',
        );
        expect(view({ tall: true })).toContain('expand it and read the letter whole');
    });
});

describe('a question shown whole', () => {
    const question = {
        kind: 'question',
        id: `dec_${ulid}`,
        campaign: { id: `cmp_${ulid}`, name: 'Autumn' },
        since: '2026-11-29T09:00:00Z',
        to: 'Ines Duarte',
        question: 'Keep the follow-up for Friday?',
        options: [{ label: 'Keep Friday', detail: null }],
        mark: '5ab9ac37e9704973',
    };

    it('says to expand it and read it whole where the card is taller than the host lets it stand', () => {
        const answer = needs(question);
        if (answer?.card !== 'needs' || answer.needs.opened?.kind !== 'question') throw new Error('no question');
        expect(openedQuestion(answer.needs.opened, now, false, true).decide).toBe(
            'The card is taller than the conversation shows it: expand it and read the question whole, then decide with the buttons right under this card.',
        );
        expect(openedQuestion(answer.needs.opened, now, false, false).decide).toBe(
            'Decide with the buttons right under this card.',
        );
        expect(view({ answer: needs(question), tall: true })).toContain('expand it and read the question whole');
    });
});

describe('a long letter in a frame too short for it', () => {
    it('says at its top too that it goes on, above the letter, where the card is taller than the frame', () => {
        const drawn = view({ tall: true });
        const above = drawn.indexOf(
            'This letter is longer than what shows here: scroll, or expand it, to read it whole.',
        );
        expect(above).toBeGreaterThan(0);
        expect(above).toBeLessThan(drawn.indexOf('Thursday?'));
        expect(drawn).toContain('End of the letter.');
        expect(view({})).not.toContain('This letter is longer than what shows here');
    });
});

describe('the header', () => {
    it('holds Refresh and Expand as one group that never splits', () => {
        const group = view({}).split('class="jcards-acts"')[1]!.split('</span>')[0]!;
        expect(group).toContain('cards.refresh');
        expect(group).toContain('cards.expand');
    });
});

describe('Refresh', () => {
    it('stands in the header of each card, asking for that card again by its own id', () => {
        expect(view({})).toContain('data-action="cards.refresh" data-args="[&quot;needs&quot;]"');
        expect(view({ answer: needs(letter, { id: `cmp_${ulid}`, name: 'Autumn', status: 'active' }) })).toContain(
            `data-action="cards.refresh" data-args="[&quot;needs&quot;,&quot;cmp_${ulid}&quot;]"`,
        );
        expect(view({ answer: readAnswer({ card: 'today', summary: 'Today.' }) })).toContain(
            'data-action="cards.refresh" data-args="[&quot;today&quot;]"',
        );
    });

    it('is not drawn where the host takes no message, nor for an agent whose id is not of the runtime shape', () => {
        expect(view({ canSend: false })).not.toContain('cards.refresh');
        expect(view({ answer: needs(letter, { id: 'cmp_1', name: 'Autumn', status: 'active' }) })).not.toContain(
            'cards.refresh',
        );
    });
});

describe('a press the host refused', () => {
    it('is said in one muted line on the card', () => {
        expect(view({ refused: true })).toContain('That did not go through: nothing was added to your message.');
        expect(view({})).not.toContain('That did not go through');
    });
});

describe('a plugin read that failed', () => {
    it('is said by its code and its class in the server own words, never a plugin message', () => {
        const answer = readAnswer({
            card: 'start',
            summary: 'Start.',
            campaign: { id: `cmp_${ulid}`, name: 'Autumn', status: 'draft', said: null },
            accounts: [
                {
                    channel: 'email',
                    state: null,
                    items: [],
                    has_more: false,
                    said: {
                        code: 'rate_limited',
                        retryable: true,
                        class: 'transient',
                        meaning: 'asking again later may work',
                    },
                },
            ],
        });
        if (answer?.card !== 'start') throw new Error('not start');
        expect(accountsView(answer.start).failures).toEqual([
            { code: 'rate_limited', message: 'The accounts could not be read: asking again later may work.' },
        ]);
    });
});
