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
        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null },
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
        // The provider is named once, never on a row; its own word is drawn only beside a status that is not active.
        expect(page).not.toContain('At Reply');
        expect(page).not.toContain('· connected');
        expect(page).toContain('Ada &lt;x&gt;');
    });

    it('under On record now: the draft status and the sending line; with no account ready, no Go', () => {
        const page = view({});
        expect(page).toContain('On record now');
        expect(page).toContain('It is a draft: none of its work starts until it is started.');
        expect(page).toContain('It can send this agent’s email now.');
        // The answer carries no ready facts, so nothing says the draft can start: no button, the line of what is missing.
        expect(page).not.toContain('data-action="cards.go"');
        expect(page).toContain('Go waits for');
    });

    // Breaks if the page does not say which Reply account each channel sends through, or draws a channel's accounts that
    // another account than the sending one holds.
    it('names under Sending the Reply account each channel goes through, escaped, and lists no accounts another account holds', () => {
        const page = view({
            answer: start({
                channels: ['email', 'linkedin'],
                sending: [
                    {
                        channel: 'email',
                        plugin: reply,
                        usable: true,
                        problems: [],
                        said: null,
                        reply_account: { profile: 'work <b>' },
                    },
                    {
                        channel: 'linkedin',
                        plugin: reply,
                        usable: true,
                        problems: [],
                        said: null,
                        reply_account: { profile: 'li' },
                    },
                ],
                accounts: [
                    {
                        channel: 'email',
                        state: 'listed',
                        items: [
                            { name: 'Ada', address: 'ada@example.test', status: 'active', vendor_status: 'connected' },
                        ],
                        has_more: false,
                        said: null,
                        same_account: true,
                    },
                    {
                        channel: 'linkedin',
                        state: 'listed',
                        items: [{ name: 'Not li’s', address: null, status: 'active', vendor_status: null }],
                        has_more: false,
                        said: null,
                        same_account: false,
                    },
                ],
            }),
        });
        expect(page).toContain('This agent’s email goes through Reply account “work &lt;b&gt;”.');
        expect(page).toContain('This agent’s LinkedIn messages go through Reply account “li”.');
        expect(page.indexOf('<div class="card-lab">Sending</div>')).toBeLessThan(page.indexOf('Reply account “li”.'));
        expect(page).toContain(
            'LinkedIn messages go through Reply account “li”, whose LinkedIn accounts are not listed here: Jason Desktop’s Accounts page shows them.',
        );
        expect(page).not.toContain('Not li’s');
        expect(page).not.toContain('work <b>');
    });

    it('hides Go where the host takes no message', () => {
        const ready = { provider: { connected: true, name: 'Reply' }, account: true, draft: true };
        expect(view({ answer: start({ ready }) })).toContain('cards.go');
        expect(view({ answer: start({ ready }), canSend: false })).not.toContain('cards.go');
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
        // The runtime's own sentence with its code small; the class stays in the answer for the model and is not drawn.
        expect(page).toContain('No answer. <code>provider_answer_lost</code>');
        expect(page).not.toContain('asking again');
        expect(page).not.toContain('final');
    });

    it('with no campaign says accounts are read for an agent, and that none is created yet', () => {
        const page = view({ answer: start({ campaign: null, accounts: null }) });
        expect(page).toContain('Accounts are read once there is a draft agent');
        expect(page).toContain('No agent is created yet.');
        expect(page).not.toContain('card-tbl');
    });

    it('with no route says so in one line, and draws no refusal', () => {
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
        // No route is the normal state before set-up: the line stands alone, the refusal is not drawn.
        expect(page).toContain('No plugin is routed to send email for this agent.');
        expect(page).not.toContain('no_route');
    });
});
