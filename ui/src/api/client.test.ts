import { afterEach, describe, expect, it, vi } from 'vitest';
import tooLong from '../../../docs/api/fixtures/campaign.update/new-agent-name-too-long.json';
import { ApiError, HttpApi, Unpaired } from './client';
import { Session } from './session';

// The client against a stand-in fetch: a refusal becomes an ApiError that keeps what the runtime said, its details too.

/** A paired session, as far as the client reads one. */
const paired = { token: { value: 'tok' }, actorId: { value: 'ada' }, clear: () => undefined } as unknown as Session;

/** Answers every request with the recorded refusal of a name longer than the runtime keeps. */
function refusing(): void {
    vi.stubGlobal(
        'fetch',
        async () =>
            new Response(JSON.stringify(tooLong.response), {
                status: tooLong.status,
                headers: { 'content-type': 'application/json' },
            }),
    );
}

afterEach(() => {
    vi.unstubAllGlobals();
});

describe('a token the runtime refuses', () => {
    /** Answers `ok` for `takes` alone, and 401 for any other token, after `before` ran. */
    function taking(takes: string | null, before: () => void = () => undefined): string[] {
        const presented: string[] = [];
        vi.stubGlobal('fetch', async (_url: string, init: { headers: Record<string, string> }) => {
            const token = init.headers['authorization']!.replace('Bearer ', '');
            presented.push(token);
            before();
            return new Response('{"ok":true}', { status: token === takes ? 200 : 401 });
        });
        return presented;
    }

    function holding(token: string): Session {
        const session = new Session();
        session.token.value = token;
        return session;
    }

    it('unpairs the page when it is the token the page holds', async () => {
        const session = holding('old');
        taking(null);
        await expect(new HttpApi(session).call('system.info')).rejects.toBeInstanceOf(Unpaired);
        expect(session.paired.value).toBe(false);
    });

    it('asks again with the token the page was paired with meanwhile, and keeps that pairing', async () => {
        const session = holding('old');
        const presented = taking('new', () => (session.token.value = 'new'));
        await expect(new HttpApi(session).call('system.info')).resolves.toEqual({ ok: true });
        expect(presented).toEqual(['old', 'new']);
        expect(session.token.value).toBe('new');
    });

    it('waits for the pairing under way before it says the page is not paired', async () => {
        const session = holding('old');
        let answer = () => undefined as void;
        session.pairing = new Promise((resolve) => {
            answer = () => {
                session.token.value = 'new';
                resolve();
            };
        });
        const presented = taking('new', () => void setTimeout(answer, 5));
        await expect(new HttpApi(session).call('system.info')).resolves.toEqual({ ok: true });
        expect(presented).toEqual(['old', 'new']);
    });
});

describe('a refusal the runtime answers', () => {
    it('keeps its code, message, retryable, status and the details it names each refused field by', async () => {
        refusing();
        const failure = await new HttpApi(paired)
            .call('campaign.update', { campaign_id: 'cmp_1', name: 'n'.repeat(201) }, 'write')
            .then(
                () => null,
                (error: unknown) => error,
            );
        expect(failure).toBeInstanceOf(ApiError);
        const { code, message, retryable, status, details } = failure as ApiError;
        expect({ code, message, retryable, status, details }).toEqual({
            code: 'validation_failed',
            message: 'Validation failed: name: too_long.',
            retryable: false,
            status: 400,
            details: [{ field: 'name', code: 'too_long', message: 'name must be at most 200 characters.' }],
        });
    });

    it('keeps no details where the runtime named none', async () => {
        vi.stubGlobal(
            'fetch',
            async () =>
                new Response(
                    JSON.stringify({ error: { code: 'campaign_not_found', message: 'No.', retryable: false } }),
                    {
                        status: 404,
                    },
                ),
        );
        const failure = (await new HttpApi(paired)
            .call('campaign.get', { campaign_id: 'cmp_9' })
            .catch((error) => error)) as ApiError;
        expect([failure.code, failure.details]).toEqual(['campaign_not_found', undefined]);
    });
});
