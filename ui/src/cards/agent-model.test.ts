import { describe, expect, it } from 'vitest';
import { readAnswer, type AgentFacts } from './answer';
import { agentReport, agentTitle, reviewSentence } from './agent-model';

const days = (values: number[]) =>
    values.map((value, at) => ({ start: new Date(Date.UTC(2026, 9, 31 + at)).toISOString(), value }));

const thirty = (each: (day: number) => number) => days(Array.from({ length: 30 }, (_, day) => each(day)));

const facts = (over: Partial<AgentFacts> = {}): AgentFacts => ({
    campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Fintech CFOs', status: 'active' },
    now: {
        campaign_id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
        people: 40,
        waiting: 2,
        failed: 1,
        working: 3,
        new: 20,
        idle: 4,
        sequence: 9,
        out: 1,
        removed: 0,
        sequence_linked: true,
    },
    month: { contacted: 22, replied: 3, bounced: 1, optedOut: 0 },
    contactedSeries: thirty((day) => day % 3),
    repliedSeries: thirty((day) => (day === 12 ? 1 : 0)),
    interested: 2,
    meetingsBooked: 0,
    modes: { cold: { mode: 'every_message', source: 'default' }, warm: { mode: 'first_message', source: 'campaign' } },
    needs: { approvals: 2, questions: 1, approvalsMore: false, questionsMore: false },
    waiting: [],
    waitingMore: 0,
    ...over,
});

const now = Date.parse('2026-11-29T09:40:00Z');

describe('the Agent report', () => {
    it('heads the card as Desktop does, with the agent named', () => {
        expect(agentTitle(facts())).toBe('Agent: Fintech CFOs');
    });

    it('says the status in the agent list pill and the status card sentence', () => {
        const report = agentReport(facts(), now);
        expect(report.pill).toEqual({ state: 'Active', tone: 'green' });
        expect(report.sentence).toBe('It is active.');
        expect(
            agentReport(facts({ campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'X', status: 'draft' } }), now)
                .sentence,
        ).toBe('It is a draft: none of its work starts until it is started.');
        expect(
            agentReport(facts({ campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'X', status: 'odd' } }), now)
                .pill,
        ).toEqual({
            state: 'odd',
            tone: 'gray',
        });
    });

    it('counts now in the status card words, In the sequence only once one is linked', () => {
        const report = agentReport(facts(), now);
        expect(report.now?.map((count) => [count.label, count.value])).toEqual([
            ['People', 40],
            ['People waiting on you', 2],
            ['Working', 3],
            ['Failed', 1],
            ['In the sequence', 9],
            ['Out', 1],
        ]);
        const unlinked = agentReport(facts({ now: { ...facts().now!, sequence_linked: false } }), now);
        expect(unlinked.now?.map((count) => count.label)).not.toContain('In the sequence');
        expect(agentReport(facts({ now: null }), now).now).toBeNull();
    });

    it('counts the last 30 days in the status card words, Contacted and Replied with their 30 daily points', () => {
        const report = agentReport(facts(), now);
        expect(report.month.map((count) => [count.label, count.value])).toEqual([
            ['Contacted', 22],
            ['Replied', 3],
            ['Bounced', 1],
            ['Opted out', 0],
            ['Interested', 2],
            ['Meetings booked', 0],
        ]);
        expect(report.month[0]!.series).toHaveLength(30);
        expect(report.month[1]!.series?.[12]).toBe(1);
        expect(report.month[2]!.series).toBeNull();
        expect(report.rate).toBe('13.6% reply rate');
        // The count is drawn under Bounced already: the line carries the rate alone.
        expect(report.bounce).toBe('Bounce rate 4.5%');
    });

    it('says bounces with no rate in the Dashboard words', () => {
        const report = agentReport(facts({ month: { contacted: 0, replied: 0, bounced: 2, optedOut: 0 } }), now);
        expect(report.bounce).toBe('Bounce rate: no rate for this period');
        expect(report.rate).toBeNull();
        expect(
            agentReport(facts({ month: { contacted: 0, replied: 0, bounced: 0, optedOut: 0 } }), now).bounce,
        ).toBeNull();
    });

    it('draws a status named like an object member as the runtime gave it, gray', () => {
        const report = agentReport(
            facts({ campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'X', status: 'constructor' } }),
            now,
        );
        expect(report.pill).toEqual({ state: 'constructor', tone: 'gray' });
    });

    it('draws a dash for a count that was not read, never a zero', () => {
        const report = agentReport(facts({ month: null, interested: null, contactedSeries: null }), now);
        expect(report.month.map((count) => count.value)).toEqual([null, null, null, null, null, 0]);
        expect(report.month[0]!.series).toBeNull();
        expect(report.rate).toBeNull();
        expect(report.bounce).toBeNull();
    });

    it('says how messages go in the send-modes words', () => {
        expect(agentReport(facts(), now).modes.map((each) => each.kind)).toHaveLength(2);
        expect(agentReport(facts({ modes: null }), now).modes).toEqual([]);
    });

    it('says what waits in the needs card count line, and offers Review only when something waits', () => {
        const report = agentReport(facts(), now);
        expect(report.needs).toBe('2 approvals and 1 question waiting for your decision.');
        expect(report.review).toBe(true);
        const none = agentReport(
            facts({ needs: { approvals: 0, questions: 0, approvalsMore: false, questionsMore: false } }),
            now,
        );
        expect(none.needs).toBe('Nothing waits for you.');
        expect(none.review).toBe(false);
        const more = agentReport(
            facts({ needs: { approvals: 1000, questions: 0, approvalsMore: true, questionsMore: false } }),
            now,
        );
        expect(more.needs).toBe('1000 or more approvals and 0 questions waiting for your decision.');
        expect(agentReport(facts({ needs: null }), now).needs).toBeNull();
    });

    it('never says nothing waits where a list has a further page, as a report the Agents card cut from one page', () => {
        const cut = agentReport(
            facts({ needs: { approvals: 0, questions: 0, approvalsMore: true, questionsMore: false } }),
            now,
        );
        expect(cut.needs).toBe('0 or more approvals and 0 questions waiting for your decision.');
        expect(cut.review).toBe(true);
    });

    it('lists what waits, questions first, for the pane', () => {
        const report = agentReport(
            facts({
                waiting: [
                    {
                        kind: 'approval',
                        id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        title: null,
                        operation: 'conversation.reply',
                        to: 'Ada',
                        campaign: null,
                        since: null,
                    },
                    {
                        kind: 'question',
                        id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        title: 'Keep Friday?',
                        operation: null,
                        to: null,
                        campaign: null,
                        since: null,
                    },
                ],
                waitingMore: 3,
            }),
            now,
        );
        expect(report.rows.map((row) => [row.kind, row.name])).toEqual([
            ['question', 'Question'],
            ['approval', 'Reply'],
        ]);
        expect(report.rest).toBe(3);
    });

    it('asks the agent, on Review, to show what waits in this agent in the Needs you card', () => {
        expect(reviewSentence('cmp_01ARZ3NDEKTSV4RRFFQ69G5F01')).toBe(
            'Show what waits in the agent cmp_01ARZ3NDEKTSV4RRFFQ69G5F01 in the Needs you card.',
        );
    });
});

describe('the agent answer', () => {
    it('reads the server shape, and a part that failed as null', () => {
        const answer = readAnswer({
            card: 'agent',
            summary: 'Fintech CFOs is active.',
            as_of: '2026-11-29T09:40:00.000Z',
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Fintech CFOs', status: 'active' },
            send_modes: {
                cold: { mode: 'every_message', source: 'default' },
                warm: { mode: 'never', source: 'campaign' },
            },
            now: null,
            last_30_days: {
                contacted: { total: 22, series: [{ start: '2026-10-31T00:00:00.000Z', value: 1 }] },
                replied: { total: 3, series: null, reply_rate: 13.6 },
                bounced: 1,
                opted_out: 0,
                interested: 2,
                meetings_booked: null,
            },
            waiting: {
                rows: [],
                not_shown: 0,
                approvals: 1,
                questions: 0,
                approvals_more: true,
                questions_more: false,
            },
        });
        expect(answer?.card).toBe('agent');
        if (answer?.card !== 'agent') return;
        expect(answer.agent.now).toBeNull();
        expect(answer.agent.month).toEqual({ contacted: 22, replied: 3, bounced: 1, optedOut: 0 });
        expect(answer.agent.contactedSeries).toHaveLength(1);
        expect(answer.agent.repliedSeries).toBeNull();
        expect(answer.agent.meetingsBooked).toBeNull();
        expect(answer.agent.modes?.warm.mode).toBe('never');
        expect(answer.agent.needs).toEqual({ approvals: 1, questions: 0, approvalsMore: true, questionsMore: false });
    });
});
