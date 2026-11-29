import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { openedLetter } from './needs-model';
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
        expect(view({ refused: true })).toContain('The host did not take that: nothing was put into your message.');
        expect(view({})).not.toContain('The host did not take that');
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
