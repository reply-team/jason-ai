import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView, type View } from './page';

const series = (n: number) =>
    Array.from({ length: n }, (_, day) => ({
        start: new Date(Date.UTC(2026, 9, 31 + day)).toISOString(),
        value: day % 4,
    }));

const agent = (over: Record<string, unknown> = {}) =>
    readAnswer({
        card: 'agent',
        summary: 'Q1 "pipeline" is active.',
        as_of: '2026-11-29T09:41:00Z',
        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Q1 <b>pipeline</b>', status: 'active' },
        send_modes: {
            cold: { mode: 'every_message', source: 'default' },
            warm: { mode: 'every_message', source: 'default' },
        },
        now: {
            people: 12,
            waiting: 2,
            failed: 0,
            working: 2,
            new: 8,
            idle: 1,
            sequence: 0,
            out: 1,
            removed: 0,
            sequence_linked: false,
        },
        last_30_days: {
            contacted: { total: 11, series: series(30) },
            replied: { total: 3, series: series(30), reply_rate: 27.3 },
            bounced: 2,
            opted_out: 0,
            interested: 1,
            meetings_booked: 0,
        },
        waiting: {
            rows: [
                {
                    kind: 'question',
                    id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
                    title: 'Keep <i>Friday</i>?',
                    campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Q1' },
                },
            ],
            not_shown: 0,
            approvals: 0,
            questions: 1,
            approvals_more: false,
            questions_more: false,
        },
        ...over,
    });

const view = (over: Partial<View>): string =>
    markupOf(
        pageView({
            answer: agent(),
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now: Date.parse('2026-11-29T09:41:00Z'),
            zone: 'UTC',
            ...over,
        }),
    );

describe('the Agent report card', () => {
    it('stands the status pill on the title line, as the mockup has it', () => {
        const top = view({}).split('class="ask-h card-top"')[1]!.split('</div>')[0]!;
        expect(top).toContain('<span class="pillc card-state green">Active</span>');
        expect(view({})).not.toContain('class="card-pills"');
    });

    it('heads the card with the agent named, escaped', () => {
        const page = view({});
        expect(page).toContain('<span class="card-head">Agent: Q1 &lt;b&gt;pipeline&lt;/b&gt;</span>');
        expect(page).not.toContain('<b>pipeline');
    });

    it('draws the status pill and sentence, the counts of now and of the last 30 days, and how messages go', () => {
        const page = view({});
        expect(page).toContain('<span class="pillc card-state green">Active</span>');
        expect(page).toContain('It is active.');
        expect(page).toContain('data-count="people"');
        expect(page).toContain('People waiting on you');
        expect(page).toContain('data-count="contacted"');
        expect(page).toContain('Meetings booked');
        expect(page).toContain('27.3% reply rate');
        expect(page).toContain('Bounce rate 18.2%');
        expect(page).not.toContain('2 bounced');
        expect(page).toContain('How messages go');
    });

    it('draws a sparkline of the 30 days beside Contacted and Replied, and none elsewhere', () => {
        const page = view({});
        expect(page.match(/class="jcards-spark"/g)).toHaveLength(2);
        expect(page).toContain('aria-label="Contacted by day"');
    });

    it('draws a dash where a count was not read', () => {
        const page = view({ answer: agent({ now: null, last_30_days: { interested: null } }) });
        expect(page).toContain('dash-none');
        expect(page).not.toContain('data-count="people"');
    });

    it('offers Review on what waits, asking for it with the agent id, only where the host takes a message', () => {
        const page = view({});
        expect(page).toContain('1 question waiting for your decision.');
        expect(page).toContain('data-action="cards.review" data-args="[&quot;cmp_01ARZ3NDEKTSV4RRFFQ69G5F01&quot;]"');
        expect(view({ canSend: false })).not.toContain('cards.review');
        const none = agent({
            waiting: { rows: [], not_shown: 0, approvals: 0, questions: 0 },
        });
        expect(view({ answer: none })).toContain('Nothing waits for you.');
        expect(view({ answer: none })).not.toContain('cards.review');
    });

    it('in the pane, asks for more of this agent items by Review alone, never for every agent', () => {
        const many = agent({
            waiting: {
                rows: [
                    {
                        kind: 'question',
                        id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        title: 'Go?',
                        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Q1 meta' },
                    },
                ],
                not_shown: 4,
                approvals: 0,
                questions: 5,
            },
        });
        const wide = view({ answer: many, wide: true });
        expect(wide).toContain('data-action="cards.review"');
        expect(wide).not.toContain('cards.more');
        // One list called Waiting for your decision, and no row names the agent the card is about.
        expect(wide.match(/aria-label="Waiting for your decision"/g)).toHaveLength(1);
        expect(wide).not.toContain('Q1 meta');
    });

    it('lists what waits, escaped, only in the pane', () => {
        expect(view({})).not.toContain('Keep');
        const wide = view({ wide: true });
        expect(wide).toContain('Keep &lt;i&gt;Friday&lt;/i&gt;?');
        expect(wide).toContain('data-action="cards.open"');
    });
});
