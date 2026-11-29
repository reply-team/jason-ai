import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { Bridge } from './bridge';
import { pageView, type View } from './page';

const today = (over: Record<string, unknown> = {}) =>
    readAnswer({
        card: 'today',
        summary: 'One question waits.',
        as_of: '2026-11-29T09:41:00Z',
        needs: { approvals: 0, questions: 1 },
        contacted: { total: 4, series: [], trend: null },
        replied: { total: 1, series: [], trend: null },
        waiting: {
            rows: [
                {
                    kind: 'question',
                    id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
                    title: 'Send <img src=x onerror=alert(1)> now?',
                    campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Q1 "pipeline"' },
                    since: '2026-11-29T09:00:00Z',
                },
            ],
            more: 0,
        },
        ...over,
    });

const view = (over: Partial<View>): string =>
    markupOf(
        pageView({
            answer: today(),
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now: Date.parse('2026-11-29T09:41:00Z'),
            zone: 'UTC',
            ...over,
        }),
    );

describe('the page', () => {
    it('escapes what a prospect or an agent wrote', () => {
        const page = view({});
        expect(page).toContain('Send &lt;img src=x onerror=alert(1)&gt; now?');
        expect(page).toContain('Q1 &quot;pipeline&quot;');
        expect(page).not.toContain('<img');
    });

    it('heads the card with its name and the minute of its read', () => {
        const page = view({});
        expect(page).toContain('<span class="card-head">Today</span>');
        expect(page).toContain('As of 09:41');
    });

    it('offers Expand only where the host offers the pane, and not once in it', () => {
        expect(view({})).toContain('data-action="cards.expand"');
        expect(view({ canExpand: false })).not.toContain('cards.expand');
        expect(view({ wide: true })).not.toContain('cards.expand');
    });

    it('opens a row by asking for it, with the row kind and id as its arguments', () => {
        expect(view({})).toContain(
            'data-action="cards.open" data-args="[&quot;question&quot;,&quot;dec_01ARZ3NDEKTSV4RRFFQ69G5F01&quot;]"',
        );
    });

    it('draws no button that only puts a sentence into the composer where the host takes no message', () => {
        const more = today({
            waiting: { rows: [{ kind: 'question', id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01', title: 'Go?' }], not_shown: 4 },
        });
        expect(view({ answer: more })).toContain('cards.more');
        const page = view({ answer: more, canSend: false });
        expect(page).toContain('Go?');
        expect(page).not.toContain('cards.open');
        expect(page).not.toContain('cards.more');
    });

    it('keeps Open and More in the Code tab, whose capabilities name message', async () => {
        let receive: (message: unknown) => void = () => {};
        const bridge = new Bridge({ post: () => {}, listen: (handler) => (receive = handler) }, {});
        const starting = bridge.start();
        receive({
            jsonrpc: '2.0',
            id: 1,
            result: {
                hostCapabilities: {
                    openLinks: {},
                    serverResources: {},
                    logging: {},
                    sandbox: { csp: { connectDomains: [] } },
                    updateModelContext: { text: {}, image: {} },
                    message: { text: {} },
                },
                hostContext: { theme: 'dark' },
            },
        });
        await starting;
        const more = today({
            waiting: { rows: [{ kind: 'question', id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01', title: 'Go?' }], not_shown: 4 },
        });
        const page = view({ answer: more, canSend: bridge.takesMessages() });
        expect(page).toContain('cards.open');
        expect(page).toContain('cards.more');
    });

    it('says a refusal as the runtime code and its words, and offers no Expand', () => {
        const page = view({
            answer: readAnswer({
                card: 'today',
                summary: 'Jason is not running.',
                error: { code: 'runtime_unreachable', message: 'Jason is not running on this computer.' },
            }),
        });
        expect(page).toContain('<code>runtime_unreachable</code> Jason is not running on this computer.');
        expect(page).not.toContain('cards.expand');
        expect(page).not.toContain('dash-tile');
    });

    it('says what the host said where no card came', () => {
        const page = view({ answer: null, failure: { code: null, message: 'The call was cancelled.' } });
        expect(page).toContain('The call was cancelled.');
        expect(page).not.toContain('<code>');
    });

    it('shows the recent activity in the pane only, with an agent named as text', () => {
        const recent = [
            {
                id: 'jrn_1',
                ts: '2026-11-29T09:00:00Z',
                kind: 'approval_requested',
                campaign_id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                campaign_name: 'Q1 <b>x</b>',
                work_item_id: 'wi_1',
                work_item_operation: null,
                work_item_role: null,
                actor: { type: 'runtime', id: null },
            },
        ];
        expect(view({ answer: today({ recent }), wide: true })).toContain('Recent activity');
        expect(view({ answer: today({ recent }), wide: true })).toContain('Q1 &lt;b&gt;x&lt;/b&gt;');
        expect(view({ answer: today({ recent }), wide: false })).not.toContain('Recent activity');
    });

    it('says under the accounts it lists that the provider holds more', () => {
        const drawn = view({
            answer: readAnswer({
                card: 'start',
                summary: 'Start.',
                campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Spring', status: 'draft', said: null },
                accounts: [
                    {
                        channel: 'email',
                        state: 'listed',
                        items: [{ name: 'Box', address: 'box@example.test', status: 'active', vendor_status: null }],
                        has_more: true,
                        said: null,
                    },
                ],
            }),
        });
        expect(drawn).toContain('Email: 1+ accounts; the provider holds more than the card lists.');
    });

    it('draws a recent line with nothing to say of who acted as the event, the agent and the time alone', () => {
        const recent = [
            {
                id: 'jrn_1',
                ts: '2026-11-29T09:00:00Z',
                kind: 'decision_raised',
                campaign_id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
                campaign_name: 'Q1',
                work_item_id: 'wi_1',
                work_item_operation: null,
                work_item_role: null,
                actor: { type: 'attempt', id: 'att_01XYZ' },
                actor_role: 'writer',
            },
        ];
        const drawn = view({ answer: today({ recent }), wide: true });
        expect(drawn).not.toContain('att_01XYZ');
        expect(drawn).not.toContain('writer');
        expect(drawn).not.toContain('system');
        expect(drawn).toMatch(/<div class="meta">41 min<\/div>/);
    });

    it('reads until the result comes', () => {
        expect(view({ answer: null })).toContain('Reading...');
    });
});
