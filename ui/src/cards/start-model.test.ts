import { describe, expect, it } from 'vitest';
import { readAnswer, type StartFacts } from './answer';
import { accountsView, planRows, recordLines, sendingAccounts, sendingView } from './start-model';

const reply = { id: 'reply', name: 'Reply', status: 'valid', listed: true };

const startOf = (structured: Record<string, unknown>): StartFacts => {
    const answer = readAnswer({ card: 'start', summary: 'Start.', as_of: '2026-11-29T09:41:00Z', ...structured });
    if (answer?.card !== 'start') throw new Error('Not a start answer.');
    return answer.start;
};

const sendingEmail = (over: Record<string, unknown> = {}) => ({
    channel: 'email',
    plugin: reply,
    usable: true,
    problems: [],
    said: null,
    ...over,
});

describe('the Start card read from its answer', () => {
    it("reads the plan, the channels, where each sends and each channel's accounts", () => {
        const start = startOf({
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null },
            plan: { who: 'Heads of sales', offer: 'A pilot', written_as: 'Ada', channels: 'Email' },
            channels: ['email'],
            sending: [sendingEmail({ reply_account: { profile: 'work' } })],
            accounts: [
                {
                    channel: 'email',
                    plugin_id: 'reply',
                    state: 'listed',
                    items: [
                        {
                            name: 'Ada',
                            address: 'ada@example.test',
                            status: 'active',
                            owner: 'own',
                            vendor_status: 'connected',
                        },
                    ],
                    has_more: false,
                    said: null,
                    same_account: true,
                },
            ],
        });
        expect(start.campaign).toEqual({
            id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
            name: 'Spring launch',
            status: 'draft',
        });
        expect(start.plan.writtenAs).toBe('Ada');
        expect(start.sending[0]?.plugin?.name).toBe('Reply');
        expect(start.sending[0]?.replyAccount).toEqual({ profile: 'work' });
        expect(start.accounts?.[0]?.items[0]?.vendorStatus).toBe('connected');
        expect(start.accounts?.[0]?.sameAccount).toBe(true);
    });

    it('reads a field of another type as absent, never as a fact', () => {
        const start = startOf({
            campaign: 7,
            plan: null,
            channels: 'email',
            sending: [{ channel: 3 }],
            accounts: 'none',
        });
        expect(start.campaign).toBeNull();
        expect(start.plan).toEqual({ who: null, offer: null, writtenAs: null, channels: null });
        expect(start.sending).toEqual([]);
        expect(start.accounts).toBeNull();
        // A Reply account of another shape is no account named, and a same_account of another type is not known.
        const odd = startOf({
            sending: [sendingEmail({ reply_account: 'work' }), sendingEmail({ reply_account: { profile: 7 } })],
            accounts: [{ channel: 'email', items: [], same_account: 'yes' }],
        });
        expect(odd.sending.map((each) => each.replyAccount)).toEqual([null, { profile: null }]);
        expect(odd.accounts?.[0]?.sameAccount).toBeNull();
    });
});

describe('the words of the Start card', () => {
    it("the proposal: the model's words under Desktop's labels, a row only where words were given", () => {
        const start = startOf({ plan: { who: 'Heads of sales', offer: null, written_as: 'Ada', channels: 'Email' } });
        expect(planRows(start)).toEqual([
            ['Who', 'Heads of sales'],
            ['Written as', 'Ada'],
            ['Channels', 'Email'],
        ]);
    });

    it("Sending names a plugin by its manifest's name, else by its id, once for every channel it sends", () => {
        const acme = { id: 'acme', name: null, status: 'valid', listed: true };
        expect(
            sendingView(
                startOf({
                    campaign: {
                        id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        name: 'Spring launch',
                        status: 'active',
                        said: null,
                    },
                    sending: [sendingEmail({ plugin: acme }), sendingEmail({ channel: 'linkedin', plugin: acme })],
                }),
            ).through,
        ).toEqual(['Plugin that sends email and LinkedIn messages: acme']);
    });

    it("the sending lines: Desktop's words, and the problems the claim would name", () => {
        const campaign = { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null };
        const connected = { provider: { connected: true, name: 'Reply' }, account: true, draft: true };
        // What is left before Go names the provider already: Sending does not name it again.
        expect(sendingView(startOf({ campaign, ready: connected, sending: [sendingEmail()] }))).toEqual({
            through: [],
            lines: [{ text: 'It can send this agent’s email now.', problems: [] }],
        });
        const problems = [{ code: 'plugin_operation_unsupported', message: 'It does not send.' }];
        expect(sendingView(startOf({ campaign, sending: [sendingEmail({ usable: false, problems })] }))).toEqual({
            through: ['Plugin that sends email: Reply (reply)'],
            lines: [{ text: 'It cannot send this agent’s email now:', problems }],
        });
        // No route is the state before set-up, not a failure: the line stands alone, with no bullet repeating it.
        expect(
            sendingView(
                startOf({
                    campaign,
                    sending: [
                        sendingEmail({
                            plugin: null,
                            said: {
                                code: 'no_route',
                                message: 'No route sends message.send on email.',
                                retryable: false,
                            },
                        }),
                    ],
                }),
            ).lines,
        ).toEqual([{ text: 'No plugin is routed to send email for this agent.', problems: [] }]);
        // A route read that failed for another reason is said in the runtime's own words.
        expect(
            sendingView(
                startOf({
                    campaign,
                    sending: [
                        sendingEmail({
                            plugin: null,
                            said: { code: 'internal_error', message: 'Refused.', retryable: true },
                        }),
                    ],
                }),
            ).lines,
        ).toEqual([
            {
                text: 'No plugin is routed to send email for this agent.',
                problems: [{ code: 'internal_error', message: 'Refused.' }],
            },
        ]);
        expect(
            sendingView(
                startOf({ sending: [sendingEmail({ usable: false, plugin: { ...reply, status: 'unavailable' } })] }),
            ).lines,
        ).toEqual([{ text: 'Reply (reply): its state is unavailable.', problems: [] }]);
    });

    // Breaks if a route that names no profile is said as a profile the card guessed, or as no Reply account at all, or if a
    // channel routed to another plugin is given a Reply account.
    it('Sending names the Reply account each channel goes through: its profile, the Reply CLI’s current one where the route names none, none for another plugin', () => {
        const campaign = { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null };
        const acme = { id: 'acme', name: null, status: 'valid', listed: true };
        expect(
            sendingAccounts(
                startOf({
                    campaign,
                    sending: [
                        sendingEmail({ reply_account: { profile: 'work' } }),
                        sendingEmail({ channel: 'linkedin', reply_account: { profile: 'work' } }),
                    ],
                }),
            ),
        ).toEqual(['This agent’s email and LinkedIn messages go through Reply account “work”.']);
        expect(
            sendingAccounts(
                startOf({
                    campaign,
                    sending: [
                        sendingEmail({ reply_account: { profile: null } }),
                        sendingEmail({ channel: 'linkedin', plugin: acme, reply_account: null }),
                    ],
                }),
            ),
        ).toEqual(['This agent’s email goes through whichever Reply account the Reply CLI is set to.']);
        expect(
            sendingAccounts(
                startOf({
                    sending: [
                        sendingEmail({ reply_account: { profile: 'work' } }),
                        sendingEmail({ channel: 'linkedin', reply_account: { profile: 'li' } }),
                    ],
                }),
            ),
        ).toEqual([
            'A new agent’s email goes through Reply account “work”.',
            'A new agent’s LinkedIn messages go through Reply account “li”.',
        ]);
        // The name as Jason Desktop's Accounts page draws it: plain text, cut to 40 characters.
        expect(
            sendingAccounts(
                startOf({
                    campaign,
                    sending: [sendingEmail({ reply_account: { profile: `Sales\u0007${'x'.repeat(50)}` } })],
                }),
            ),
        ).toEqual([`This agent’s email goes through Reply account “Sales ${'x'.repeat(34)}…”.`]);
    });

    // Breaks if a channel whose messages another account sends lists the sender list's own accounts as its own, or says it
    // has none.
    it('a channel whose messages go through another account than the list was read through lists none, and says where they are shown', () => {
        const acme = { id: 'acme', name: 'Acme', status: 'valid', listed: true };
        const linkedin = {
            channel: 'linkedin',
            state: 'listed',
            items: [{ name: 'Ada on LinkedIn', address: null, status: 'active', vendor_status: 'enabled' }],
            has_more: false,
            said: null,
            same_account: false,
        };
        const start = startOf({
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null },
            sending: [
                sendingEmail({ reply_account: { profile: 'work' } }),
                sendingEmail({ channel: 'linkedin', reply_account: { profile: 'li' } }),
            ],
            accounts: [
                {
                    channel: 'email',
                    state: 'listed',
                    items: [{ name: 'Ada', address: 'ada@example.test', status: 'active', vendor_status: null }],
                    has_more: false,
                    said: null,
                    same_account: true,
                },
                linkedin,
            ],
        });
        const view = accountsView(start);
        expect(view.rows.map((row) => row.channel)).toEqual(['Email']);
        expect(view.notes).toEqual([
            'LinkedIn messages go through Reply account “li”, whose LinkedIn accounts are not listed here: Jason Desktop’s Accounts page shows them.',
        ]);
        expect(
            accountsView(
                startOf({
                    campaign: {
                        id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        name: 'Spring launch',
                        status: 'draft',
                        said: null,
                    },
                    sending: [
                        sendingEmail({ reply_account: { profile: null } }),
                        sendingEmail({ channel: 'linkedin', plugin: acme, reply_account: null }),
                    ],
                    accounts: [
                        { channel: 'email', state: null, items: [], has_more: false, said: null, same_account: false },
                        linkedin,
                    ],
                }),
            ).notes,
        ).toEqual([
            'Email goes through whichever Reply account the Reply CLI is set to, whose mailboxes are not listed here: Jason Desktop’s Accounts page shows them.',
            'LinkedIn messages go through Acme (acme), whose LinkedIn accounts are not listed here.',
        ]);
    });

    it('says there are more accounts than it lists where the provider holds more, as Desktop counts with a plus', () => {
        const start = startOf({
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null },
            sending: [sendingEmail()],
            accounts: [
                {
                    channel: 'email',
                    state: 'listed',
                    items: [{ name: 'Box', address: 'box@example.test', status: 'active', vendor_status: null }],
                    has_more: true,
                    said: null,
                },
            ],
        });
        expect(accountsView(start).notes).toEqual(['Email: 1+ accounts; the provider holds more than the card lists.']);
    });

    it("the accounts: Jason's four status words, active alone in the ready tone, the provider's word only off active", () => {
        const start = startOf({
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null },
            sending: [sendingEmail()],
            accounts: [
                {
                    channel: 'email',
                    state: 'listed',
                    items: ['active', 'inactive', 'disconnected', 'other'].map((status, at) => ({
                        name: at === 1 ? null : `Box ${at}`,
                        address: `box${at}@example.test`,
                        status,
                        vendor_status: at === 0 ? 'connected' : at === 3 ? 'daily_limit_reached' : null,
                    })),
                    has_more: false,
                    said: null,
                },
            ],
        });
        expect(
            accountsView(start).rows.map((row) => [row.channel, row.name, row.status, row.ready, row.vendor]),
        ).toEqual([
            ['Email', 'Box 0', 'active', true, null],
            ['Email', null, 'inactive', false, null],
            ['Email', 'Box 2', 'disconnected', false, null],
            ['Email', 'Box 3', 'other', false, 'daily limit reached'],
        ]);
    });

    it('no account and a channel not included: each its own line, never a failure', () => {
        const start = startOf({
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null },
            sending: [sendingEmail(), sendingEmail({ channel: 'linkedin' })],
            accounts: [
                { channel: 'email', state: 'listed', items: [], has_more: false, said: null },
                { channel: 'linkedin', state: 'not_included', items: [], has_more: false, said: null },
            ],
        });
        const view = accountsView(start);
        expect(view.notes).toEqual([
            'Email: No accounts',
            'LinkedIn is not in the provider account’s plan or role, so it lists none.',
        ]);
        expect(view.failures).toEqual([]);
    });

    it('failures that differ are each drawn, in the runtime sentence and code alone', () => {
        const failed = startOf({
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring launch', status: 'draft', said: null },
            accounts: [
                {
                    channel: 'email',
                    items: [],
                    said: { code: 'provider_read_failed', message: 'Not read.', retryable: false, class: null },
                },
                {
                    channel: 'linkedin',
                    items: [],
                    said: { code: 'rate_limited', message: 'Later.', retryable: true, class: 'transient' },
                },
            ],
        });
        expect(accountsView(failed).failures).toEqual([
            { code: 'provider_read_failed', message: 'Not read.' },
            { code: 'rate_limited', message: 'Later.' },
        ]);
    });

    it('with no campaign there are no account rows, one plain line instead', () => {
        expect(accountsView(startOf({ sending: [sendingEmail()] })).line).toBe(
            'Accounts are read for an agent: once a draft agent exists, its accounts show here.',
        );
    });

    it("on record now: the draft's status in Desktop's sentence, or that no agent is created yet", () => {
        expect(
            recordLines(
                startOf({
                    campaign: {
                        id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        name: 'Spring launch',
                        status: 'draft',
                        said: null,
                    },
                }),
            ),
        ).toEqual(['It is a draft: none of its work starts until it is started.']);
        expect(recordLines(startOf({}))).toEqual(['No agent is created yet.']);
    });
});
