import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView, type View } from './page';

const reply = { id: 'reply', name: 'Reply', status: 'valid', listed: true };

const start = (over: Record<string, unknown> = {}) =>
    readAnswer({
        card: 'start',
        summary: 'Start.',
        as_of: '2026-11-29T09:41:00Z',
        campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null },
        plan: { who: 'Heads of <b>sales</b>', offer: 'A pilot', written_as: 'Ada', channels: 'Email' },
        channels: ['email'],
        sending: [{ channel: 'email', plugin: reply, usable: true, problems: [], said: null }],
        accounts: [
            {
                channel: 'email',
                state: 'listed',
                items: [
                    { name: 'Ada <x>', address: 'ada@example.test', status: 'active', vendor_status: 'connected' },
                    { name: null, address: 'old@example.test', status: 'disconnected', vendor_status: null },
                ],
                has_more: false,
                said: null,
            },
        ],
        ...over,
    });

const view = (over: Partial<View>): string =>
    markupOf(
        pageView({
            answer: start(),
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now: Date.parse('2026-11-29T09:41:00Z'),
            zone: 'UTC',
            ...over,
        }),
    );

describe('the Start card', () => {
    it('draws the proposal in the dashed box, escaped, and the plan card look', () => {
        const page = view({});
        expect(page).toContain('<span class="card-head">Start</span>');
        expect(page).toContain('chat-proposal');
        expect(page).toContain('class="card-ai"');
        expect(page).toContain('<dt>Who</dt>');
        expect(page).toContain('Heads of &lt;b&gt;sales&lt;/b&gt;');
        expect(page).not.toContain('<b>sales');
    });

    it('names the provider by the manifest name, then each channel accounts with Jason status words', () => {
        const page = view({});
        expect(page).toContain('Plugin that sends email: Reply (reply)');
        expect(page).not.toContain('Sends through');
        expect(page).toContain('<span class="acct-chip ready">active</span>');
        expect(page).toContain('<span class="acct-chip ">disconnected</span>');
        expect(page).toContain('At Reply (reply): connected');
        expect(page).toContain('Ada &lt;x&gt;');
    });

    it('under On record now: the draft status and the sending line, then the yes line and Go', () => {
        const page = view({});
        expect(page).toContain('On record now');
        expect(page).toContain('It is a draft: none of its work starts until it is started.');
        expect(page).toContain('It can send this agent’s email now.');
        expect(page).toContain('Every message waits for your yes.');
        expect(page).toContain('data-action="cards.go"');
    });

    it('hides Go where the host takes no message', () => {
        const page = view({ canSend: false });
        expect(page).toContain('Every message waits for your yes.');
        expect(page).not.toContain('cards.go');
    });

    it('draws a failed read of the accounts as its code and its words', () => {
        const page = view({
            answer: start({
                accounts: [
                    {
                        channel: 'email',
                        items: [],
                        said: {
                            code: 'provider_answer_lost',
                            message: 'No answer.',
                            retryable: false,
                            class: 'ambiguous',
                        },
                    },
                ],
            }),
        });
        expect(page).toContain(
            '<code>provider_answer_lost</code> No answer. No answer arrived, and a read changes nothing, so asking again simply reads again.',
        );
        expect(page).not.toContain('final');
    });

    it('with no campaign says accounts are read for an agent, and that none is created yet', () => {
        const page = view({ answer: start({ campaign: null, accounts: null }) });
        expect(page).toContain('Accounts are read for an agent');
        expect(page).toContain('No agent is created yet.');
        expect(page).not.toContain('card-tbl');
    });

    it('with no route says so, with the route own words', () => {
        const page = view({
            answer: start({
                sending: [
                    {
                        channel: 'email',
                        plugin: null,
                        usable: null,
                        problems: [],
                        said: { code: 'no_route', message: 'No route sends it.', retryable: false },
                    },
                ],
            }),
        });
        expect(page).toContain('No plugin is routed to send email for this agent.');
        expect(page).toContain('<code>no_route</code> No route sends it.');
    });
});
