import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView } from './page';
import { goOf, readyFacts } from './start-model';

const reply = { id: 'reply', name: 'Reply', status: 'valid', listed: true };
const everyMessage = {
    cold: { mode: 'every_message', source: 'default' },
    warm: { mode: 'every_message', source: 'default' },
};
const plan = { who: 'Heads of payments ops', offer: 'A pilot', written_as: 'Ada', channels: 'Email and LinkedIn' };
const noPlan = { who: null, offer: null, written_as: null, channels: null };

const routed = (channel: string) => ({ channel, plugin: reply, usable: true, problems: [], said: null });
const unrouted = (channel: string) => ({
    channel,
    plugin: null,
    usable: null,
    problems: [],
    said: {
        code: 'no_route',
        message: `No route sends 'message.send' on '${channel}'. Write one with route.set.`,
        retryable: false,
        class: null,
    },
});
const account = (name: string, address: string, status: string, vendor: string | null) => ({
    name,
    address,
    status,
    owner: 'own',
    vendor_status: vendor,
});

const answerOf = (over: Record<string, unknown>) =>
    readAnswer({
        card: 'start',
        summary: 'Start.',
        as_of: '2026-11-29T09:41:00Z',
        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Payments ops heads', status: 'draft', said: null },
        plan,
        channels: ['email', 'linkedin'],
        send_modes: everyMessage,
        sending: [routed('email'), routed('linkedin')],
        ready: { provider: { connected: true, name: 'Reply' }, account: true, draft: true },
        accounts: [
            {
                channel: 'email',
                state: 'listed',
                items: [
                    account('Ada', 'ada@example.test', 'active', 'connected'),
                    account('Old box', 'old@example.test', 'disconnected', 'auth_expired'),
                ],
                has_more: false,
                said: null,
            },
            {
                channel: 'linkedin',
                state: 'listed',
                items: [
                    account('Ada on LinkedIn', 'https://www.linkedin.com/in/ada', 'active', 'enabled'),
                    account('Old profile', 'http://linkedin.com/in/old', 'inactive', 'disabled'),
                ],
                has_more: false,
                said: null,
            },
        ],
        accounts_unread: null,
        ...over,
    });

const startOf = (over: Record<string, unknown>) => {
    const answer = answerOf(over);
    if (answer?.card !== 'start') throw new Error('Not a start answer.');
    return answer.start;
};

const page = (over: Record<string, unknown> = {}, canSend = true): string =>
    markupOf(
        pageView({
            answer: answerOf(over),
            failure: null,
            wide: false,
            canExpand: true,
            canSend,
            now: Date.parse('2026-11-29T09:41:00Z'),
            zone: 'UTC',
        }),
    );

const noProvider = {
    sending: [unrouted('email'), unrouted('linkedin')],
    ready: { provider: { connected: false, name: null }, account: false, draft: true },
    accounts: null,
    accounts_unread: 'no_provider',
};

/** Reply as the card names it where plugin.list was not read, or does not list it: by its id alone. */
const unlisted = { id: 'reply', name: null, status: null, listed: false };

/**
 * A route names Reply for both channels, and Reply cannot be used now: not the state before set-up. As the runtime says
 * it for an agent: plugin.list lists Reply unavailable, and the claim refuses with plugin_unavailable.
 */
const unusable = {
    sending: ['email', 'linkedin'].map((channel) => ({
        ...routed(channel),
        plugin: { ...reply, status: 'unavailable' },
        usable: false,
        problems: [
            { code: 'plugin_unavailable', message: 'Plugin reply is installed but unavailable on this machine.' },
        ],
    })),
    ready: { provider: { connected: false, name: null }, account: false, draft: true },
};

/** The same routes for an agent, refused by the claim with the code given, Reply as plugin.list lists it beside that code. */
const unusableFor = (code: string, plugin: Record<string, unknown> = reply) => ({
    ...unusable,
    sending: ['email', 'linkedin'].map((channel) => ({
        ...routed(channel),
        plugin,
        usable: false,
        problems: [{ code, message: 'The runtime says what to fix.' }],
    })),
});

/**
 * The same routes with no agent yet: Reply as plugin.list lists it, with its own problems, which the card cannot use
 * now, held back by its environment where it is unavailable.
 */
const unusableWithNoAgent = (plugin: Record<string, unknown>, problems: { code: string; message: string }[] = []) => ({
    ...unusable,
    campaign: null,
    sending: ['email', 'linkedin'].map((channel) => ({ ...routed(channel), plugin, usable: false, problems })),
});

describe('1. a person who has not set up yet sees no error', () => {
    it('a draft with no provider: one calm line in place of the accounts, and no refusal anywhere', () => {
        const drawn = page(noProvider);
        expect(drawn).toContain(
            'No provider is connected for this agent yet: connect one with the buttons under this card.',
        );
        expect(drawn).not.toContain('no_route');
        expect(drawn).not.toContain('route.set');
        expect(drawn).not.toContain('retryable');
        expect(drawn).not.toContain('card-problems');
        expect(drawn).not.toContain('role="alert"');
        expect(drawn).toContain('No plugin is routed to send email for this agent.');
    });

    it('a real failure is drawn once when both channels fail alike, its code small, its class not drawn', () => {
        const failed = {
            code: 'unauthorized',
            message: 'The credential does not let the plugin read senders.',
            retryable: false,
            class: 'permanent',
        };
        const drawn = page({
            accounts: [
                { channel: 'email', items: [], said: failed },
                { channel: 'linkedin', items: [], said: failed },
            ],
        });
        expect(drawn.split('The credential does not let the plugin read senders.').length - 1).toBe(1);
        expect(drawn).toContain('<code>unauthorized</code>');
        expect(drawn).not.toContain('Asking again gives the same answer');
        expect(drawn).not.toContain('retryable');
    });
});

describe('2. what is left before Go', () => {
    it('three facts at the top, each with a tick or a dash, the provider by its manifest name', () => {
        expect(readyFacts(startOf({}))).toEqual([
            { done: true, text: 'Reply is connected' },
            { done: true, text: 'An account can send' },
            { done: true, text: 'The draft is on record' },
        ]);
        const drawn = page(noProvider);
        expect(drawn).toContain('Before Go');
        expect(drawn.indexOf('Before Go')).toBeLessThan(drawn.indexOf('Jason’s proposal'));
        expect(drawn).toContain('No provider is connected yet');
        expect(drawn).toContain('No account can send yet');
        expect(drawn).toContain('data-done="false"');
    });

    // Breaks if a route to a plugin that cannot be used now is drawn as no provider connected, which sends the person to
    // connect one over the route there is; or if a cause the route holds is said as the plugin being unusable, which
    // sends the person to repair a plugin that is fine, or a hold of the machine as the route's.
    it('a routed plugin that cannot be used now is said as that, never as no provider; a cause the route holds, as the route', () => {
        expect(readyFacts(startOf(unusable))[0]).toEqual({ done: false, text: 'Reply cannot be used now' });
        const unusableDrawn = page(unusable);
        expect(unusableDrawn).toContain('Reply cannot be used now');
        expect(unusableDrawn).not.toContain('No provider is connected');
        // A hold of the machine as the runtime says it: Reply unavailable in plugin.list, for an agent or with no agent yet,
        // where with none its problem is its environment's; or, plugin.list not read, the claim's plugin_unavailable alone.
        // Breaks if either the plugin's state or that code stops saying the hold.
        for (const held of [
            unusableWithNoAgent({ ...reply, status: 'unavailable' }, [
                { code: 'executable_missing', message: 'The Reply CLI is not installed.' },
            ]),
            unusableFor('plugin_unavailable', { ...reply, status: 'unavailable' }),
        ])
            expect(readyFacts(startOf(held))[0]).toEqual({ done: false, text: 'Reply cannot be used now' });
        expect(readyFacts(startOf(unusableFor('plugin_unavailable', unlisted)))[0]).toEqual({
            done: false,
            text: 'reply cannot be used now',
        });
        for (const held of [
            unusableFor('plugin_operation_unsupported'),
            unusableFor('binding_invalid'),
            unusableFor('contract_incompatible'),
            unusableWithNoAgent({ ...reply, sends: false }),
        ])
            expect(readyFacts(startOf(held))[0]).toEqual({ done: false, text: 'The route to Reply cannot send now' });
        expect(readyFacts(startOf(unusableFor('plugin_not_loaded', unlisted)))[0]).toEqual({
            done: false,
            text: 'The route to reply cannot send now',
        });
        const drawn = page(unusableFor('binding_invalid'));
        expect(drawn).toContain('The route to Reply cannot send now');
        expect(drawn).not.toContain('Reply cannot be used now');
        expect(drawn).not.toContain('No provider is connected');
        // With no agent, the page says why the route cannot send where the plugin does not send messages: never a bare
        // "its state is valid" beside the route that cannot send.
        const notSending = page(unusableWithNoAgent({ ...reply, sends: false }));
        expect(notSending).toContain('The route to Reply cannot send now');
        expect(notSending).toContain('Reply (reply) does not send messages.');
        expect(notSending).not.toContain('its state is valid');
    });
});

describe('3. Go only where it is true', () => {
    it('a draft that can start: Go names the agent by its id alone, never its name', () => {
        expect(goOf(startOf({}))).toEqual({
            sentence: 'Go: start the agent cmp_01ARZ3NDEKTSV4RRFFQ69G5F01.',
            missing: null,
        });
        expect(page({})).toContain(
            'data-action="cards.go" data-args="[&quot;start&quot;,&quot;cmp_01ARZ3NDEKTSV4RRFFQ69G5F01&quot;]"',
        );
        expect(page({})).not.toContain('Go: start Payments');
    });

    it("no agent yet with a proposal: the proposal's sentence", () => {
        expect(
            goOf(
                startOf({
                    campaign: null,
                    accounts: null,
                    ready: { provider: { connected: true, name: 'Reply' }, account: null, draft: false },
                }),
            ),
        ).toEqual({
            sentence: 'Go: create this agent as proposed.',
            missing: null,
        });
    });

    it('a draft that cannot start yet: no button, one muted line of what is missing', () => {
        expect(goOf(startOf(noProvider))).toEqual({
            sentence: null,
            missing: 'Go waits for a connected provider and an account that can send.',
        });
        const drawn = page(noProvider);
        expect(drawn).not.toContain('cards.go');
        expect(drawn).toContain('Go waits for a connected provider and an account that can send.');
        // A routed plugin that cannot be used now: Go waits for it, never for a provider to be connected.
        expect(goOf(startOf(unusable)).missing).toBe(
            'Go waits for Reply to be usable, and for an account that can send.',
        );
        expect(
            goOf(
                startOf({
                    ...unusable,
                    ready: { provider: { connected: false, name: null }, account: true, draft: true },
                }),
            ).missing,
        ).toBe('Go waits for Reply to be usable.');
        // A cause the route holds: Go waits for a route that can send, never for the plugin to be usable.
        expect(goOf(startOf(unusableFor('plugin_operation_unsupported'))).missing).toBe(
            'Go waits for a route that can send, and for an account that can send.',
        );
        expect(
            goOf(
                startOf({
                    ...unusableFor('binding_invalid'),
                    ready: { provider: { connected: false, name: null }, account: true, draft: true },
                }),
            ).missing,
        ).toBe('Go waits for a route that can send.');
    });

    it('an agent already active: no button and no proposal', () => {
        const drawn = page({
            campaign: {
                id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                name: 'Payments ops heads',
                status: 'active',
                said: null,
            },
        });
        expect(
            goOf(
                startOf({
                    campaign: {
                        id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        name: 'Payments ops heads',
                        status: 'active',
                        said: null,
                    },
                }),
            ),
        ).toEqual({ sentence: null, missing: null });
        expect(drawn).not.toContain('cards.go');
        expect(drawn).not.toContain('Jason’s proposal');
        expect(drawn).not.toContain('Before Go');
    });
});

describe('3b. Go and Before Go belong to two states alone: no agent yet, and a draft', () => {
    for (const status of ['paused', 'archived', 'some_status_added_later']) {
        it(`a ${status} agent draws no Go, no Before Go and no proposal, and Desktop's own sentence for its status`, () => {
            const drawn = page({
                campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Payments ops heads', status, said: null },
            });
            expect(
                goOf(
                    startOf({
                        campaign: {
                            id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                            name: 'Payments ops heads',
                            status,
                            said: null,
                        },
                    }),
                ),
            ).toEqual({
                sentence: null,
                missing: null,
            });
            expect(drawn).not.toContain('cards.go');
            expect(drawn).not.toContain('Go waits');
            expect(drawn).not.toContain('Before Go');
            expect(drawn).not.toContain('Jason’s proposal');
            expect(drawn).toContain('On record now');
            expect(drawn).toContain('<table');
        });
    }

    it('with no agent, the accounts line stands once, as one of the three facts', () => {
        const drawn = page({
            campaign: null,
            accounts: null,
            ready: { provider: { connected: true, name: 'Reply' }, account: null, draft: false },
        });
        expect(drawn.split('Accounts are read').length - 1).toBe(1);
    });

    it('the line of what Go waits for stands apart, where the button would', () => {
        expect(page(noProvider)).toContain('<div class="ask-a jcards-waits-for">');
    });
});

describe('S1. a running agent: On record now first', () => {
    for (const status of ['active', 'paused']) {
        it(`a ${status} agent draws On record now, then the accounts, Sending and How messages go`, () => {
            const drawn = page({
                campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Payments ops heads', status, said: null },
            });
            const order = [
                'On record now',
                '<div class="card-lab">Accounts</div>',
                '<div class="card-lab">Sending</div>',
                'How messages go',
            ].map((mark) => drawn.indexOf(mark));
            expect(order.every((at) => at >= 0)).toBe(true);
            expect([...order].sort((a, b) => a - b)).toEqual(order);
        });
    }

    it('a draft keeps what is left before Go, the proposal and the accounts above On record now', () => {
        const drawn = page({});
        expect(drawn.indexOf('<div class="card-lab">Accounts</div>')).toBeLessThan(drawn.indexOf('On record now'));
    });
});

describe('S2. a route that could not be read is a real failure', () => {
    const failed = { code: 'internal_error', message: 'The routes could not be read.', retryable: true, class: null };
    const unread = {
        sending: ['email', 'linkedin'].map((channel) => ({
            channel,
            plugin: null,
            usable: null,
            problems: [],
            said: failed,
        })),
        ready: { provider: { connected: false, name: null }, account: false, draft: true },
        accounts: null,
        accounts_unread: 'route_unread',
    };

    it('draws its sentence once with its code small, and no line asking to connect a provider', () => {
        const drawn = page(unread);
        expect(drawn.split('The routes could not be read.').length - 1).toBe(1);
        expect(drawn).toContain('<code>internal_error</code>');
        expect(drawn).not.toContain('connect one with the buttons');
        expect(drawn).not.toContain('<div class="card-lab">Accounts</div>');
    });
});

describe('4. the proposal only where plan words were passed', () => {
    it('no plan words: no dashed box; the foot line once, outside the box', () => {
        const drawn = page({ plan: noPlan });
        expect(drawn).not.toContain('card-ai');
        expect(drawn.split('This card creates and sends nothing.').length - 1).toBe(1);
        const withPlan = page({});
        const box = withPlan.slice(withPlan.indexOf('card-ai'), withPlan.indexOf('</dl>'));
        expect(box).not.toContain('This card creates and sends nothing.');
        expect(withPlan.lastIndexOf('This card creates and sends nothing.')).toBeGreaterThan(
            withPlan.indexOf('On record now'),
        );
    });
});

describe('5. how messages go, from the send modes', () => {
    it("every message waits: the Agent report's words, from the modes", () => {
        const drawn = page({});
        expect(drawn).toContain('How messages go');
        expect(drawn).toContain('Every message waits for you');
    });

    it('an automatic mode says so, and the fixed line is gone', () => {
        const drawn = page({
            send_modes: {
                cold: { mode: 'automatic', source: 'preference' },
                warm: { mode: 'every_message', source: 'default' },
            },
        });
        expect(drawn).toContain('Goes automatically');
        expect(drawn).not.toContain('Every message waits for your yes.');
    });
});

describe('6. the account rows', () => {
    it('one grid for both channels, the provider never on a row, the scheme off a link, the provider word only off active', () => {
        const drawn = page({});
        expect(drawn.split('<table').length - 1).toBe(1);
        expect(drawn).not.toContain('At Reply');
        expect(drawn).toContain('www.linkedin.com/in/ada');
        expect(drawn).not.toContain('https://www.linkedin.com');
        expect(drawn).not.toContain('http://linkedin.com');
        expect(drawn).toContain('· auth expired');
        expect(drawn).toContain('· disabled');
        expect(drawn).not.toContain('· connected');
        expect(drawn).not.toContain('· enabled');
        expect(drawn).not.toContain('auth_expired');
    });
});

describe('5b. a failed read of the modes', () => {
    it('draws no sentence of how messages go rather than a guessed one', () => {
        const drawn = page({ send_modes: null });
        expect(drawn).not.toContain('How messages go');
        expect(drawn).not.toContain('Every message waits');
        expect(drawn).not.toContain('could not be read');
    });
});

describe('6. the provider named once', () => {
    it('a draft that can start names it in what is left before Go, and nowhere else', () => {
        const drawn = page({});
        expect(drawn.split('Reply').length - 1).toBe(1);
        expect(drawn).toContain('Reply is connected');
        expect(drawn).toContain('It can send this agent’s email now.');
    });

    it('an agent already running names it once, under Sending, for every channel it sends', () => {
        const drawn = page({
            campaign: {
                id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                name: 'Payments ops heads',
                status: 'active',
                said: null,
            },
        });
        expect(drawn.split('Reply').length - 1).toBe(1);
        expect(drawn).toContain('Plugin that sends email and LinkedIn messages: Reply (reply)');
    });

    it('a draft with no provider draws its calm line under the accounts heading', () => {
        const drawn = page(noProvider);
        expect(drawn).toContain('<div class="card-lab">Accounts</div>');
        expect(drawn.indexOf('<div class="card-lab">Accounts</div>')).toBeLessThan(
            drawn.indexOf('No provider is connected for this agent yet'),
        );
    });
});

describe('7. headings in one style', () => {
    it('On record now is a heading as the others are, not in capitals', () => {
        const drawn = page({});
        expect(drawn).toContain('<div class="card-lab">On record now</div>');
        expect(drawn).not.toContain('card-rec');
    });
});
