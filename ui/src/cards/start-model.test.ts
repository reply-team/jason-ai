import { describe, expect, it } from 'vitest';
import { readAnswer, type StartFacts } from './answer';
import { accountsPart, goSentence, planRows, recordLines, sendingLines } from './start-model';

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
            campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null },
            plan: { who: 'Heads of sales', offer: 'A pilot', written_as: 'Ada', channels: 'Email' },
            channels: ['email'],
            sending: [sendingEmail()],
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
                },
            ],
        });
        expect(start.campaign).toEqual({ id: 'cmp_1', name: 'Spring launch', status: 'draft' });
        expect(start.plan.writtenAs).toBe('Ada');
        expect(start.sending[0]?.plugin?.name).toBe('Reply');
        expect(start.accounts?.[0]?.items[0]?.vendorStatus).toBe('connected');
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

    it("a sending line names the plugin by its manifest's name, else by its id", () => {
        expect(
            sendingLines(
                startOf({
                    sending: [sendingEmail({ plugin: { id: 'acme', name: null, status: 'valid', listed: true } })],
                }),
            )[0]?.line,
        ).toBe('Plugin that sends email: acme');
    });

    it("the sending lines: Desktop's words, and the problems the claim would name", () => {
        const campaign = { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null };
        expect(sendingLines(startOf({ campaign, sending: [sendingEmail()] }))).toEqual([
            {
                line: 'Plugin that sends email: Reply (reply)',
                usable: 'It can send this agent’s email now.',
                problems: [],
            },
        ]);
        const problems = [{ code: 'plugin_operation_unsupported', message: 'It does not send.' }];
        expect(sendingLines(startOf({ campaign, sending: [sendingEmail({ usable: false, problems })] }))).toEqual([
            {
                line: 'Plugin that sends email: Reply (reply)',
                usable: 'It cannot send this agent’s email now:',
                problems: [{ code: 'plugin_operation_unsupported', message: 'It does not send.' }],
            },
        ]);
        expect(
            sendingLines(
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
            ),
        ).toEqual([
            {
                line: 'No plugin is routed to send email for this agent.',
                usable: null,
                problems: [{ code: 'no_route', message: 'No route sends message.send on email.' }],
            },
        ]);
        expect(sendingLines(startOf({ sending: [sendingEmail({ plugin: null, channel: 'linkedin' })] }))).toEqual([
            { line: 'No plugin is routed to send LinkedIn messages yet.', usable: null, problems: [] },
        ]);
        expect(
            sendingLines(
                startOf({ sending: [sendingEmail({ usable: false, plugin: { ...reply, status: 'unavailable' } })] }),
            )[0]?.usable,
        ).toBe('Its state: unavailable.');
    });

    it('says there are more accounts than it lists where the provider holds more, as Desktop counts with a plus', () => {
        const start = startOf({
            campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null },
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
        expect(accountsPart(start)![0]!.note).toBe(
            '1+ accounts: the provider holds more accounts than the card lists.',
        );
    });

    it("the accounts: Jason's four status words, active alone in the ready tone, the provider's word beside", () => {
        const start = startOf({
            campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null },
            sending: [sendingEmail()],
            accounts: [
                {
                    channel: 'email',
                    state: 'listed',
                    items: ['active', 'inactive', 'disconnected', 'other'].map((status, at) => ({
                        name: at === 1 ? null : `Box ${at}`,
                        address: `box${at}@example.test`,
                        status,
                        vendor_status: at === 3 ? 'dailyLimitReached' : null,
                    })),
                    has_more: false,
                    said: null,
                },
            ],
        });
        const [email] = accountsPart(start)!;
        expect(email!.heading).toBe('Email');
        expect(email!.rows.map((row) => [row.name, row.address, row.status, row.ready, row.vendor])).toEqual([
            ['Box 0', 'box0@example.test', 'active', true, null],
            [null, 'box1@example.test', 'inactive', false, null],
            ['Box 2', 'box2@example.test', 'disconnected', false, null],
            ['Box 3', 'box3@example.test', 'other', false, 'At Reply (reply): dailyLimitReached'],
        ]);
        expect(email!.note).toBeNull();
    });

    it('no account, a channel not included, and a failed read: each its own line, the failure in its code and class', () => {
        const start = startOf({
            campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null },
            sending: [sendingEmail(), sendingEmail({ channel: 'linkedin' })],
            accounts: [
                { channel: 'email', state: 'listed', items: [], has_more: false, said: null },
                { channel: 'linkedin', state: 'not_included', items: [], has_more: false, said: null },
            ],
        });
        expect(accountsPart(start)!.map((each) => [each.heading, each.note])).toEqual([
            ['Email', 'No accounts'],
            ['LinkedIn', 'LinkedIn is not in this Reply (reply) account’s plan or role, so it lists none.'],
        ]);
        const failed = startOf({
            campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null },
            accounts: [
                {
                    channel: 'email',
                    items: [],
                    said: { code: 'provider_read_failed', message: 'Not read.', retryable: false, class: null },
                },
                {
                    channel: 'linkedin',
                    items: [],
                    said: { code: 'rate_limited', message: 'Later.', retryable: true, class: null },
                },
            ],
        });
        expect(accountsPart(failed)!.map((each) => each.said)).toEqual([
            { code: 'provider_read_failed', message: 'Not read. The runtime marks it not retryable.' },
            { code: 'rate_limited', message: 'Later. The runtime marks it retryable.' },
        ]);
    });

    it("a failure's class, where the contract declares its code, is said in that class's own meaning", () => {
        const failed = (code: string, cls: string, retryable: boolean) =>
            accountsPart(
                startOf({
                    campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null },
                    accounts: [
                        { channel: 'email', items: [], said: { code, message: 'It failed.', retryable, class: cls } },
                    ],
                }),
            )![0]!.said!.message;
        expect(failed('provider_answer_lost', 'ambiguous', false)).toBe(
            'It failed. No answer arrived, and a read changes nothing, so asking again simply reads again.',
        );
        expect(failed('provider_answer_lost', 'ambiguous', false)).not.toContain('final');
        expect(failed('rate_limited', 'transient', true)).toBe('It failed. Asking again later may work.');
        expect(failed('unauthorized', 'permanent', false)).toBe(
            'It failed. Asking again gives the same answer until what it names changes.',
        );
        expect(failed('provider_blocked', 'blocked', false)).toBe(
            'It failed. The provider refuses it until a person clears what it names.',
        );
    });

    it('with no campaign there are no account rows, one plain line instead', () => {
        expect(accountsPart(startOf({ sending: [sendingEmail()] }))).toBeNull();
    });

    it("on record now: the draft's status in Desktop's sentence, or that no agent is created yet", () => {
        expect(
            recordLines(startOf({ campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null } })),
        ).toEqual(['It is a draft: none of its work starts until it is started.']);
        expect(recordLines(startOf({}))).toEqual(['No agent is created yet.']);
    });

    it('Go puts one sentence into the composer, naming the draft where there is one', () => {
        expect(
            goSentence(startOf({ campaign: { id: 'cmp_1', name: 'Spring launch', status: 'draft', said: null } })),
        ).toBe('Go: start cmp_1 as planned.');
        expect(goSentence(startOf({}))).toBe('Go: set up the agent as planned.');
    });
});
