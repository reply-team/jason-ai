// Pure: what the Agent report says of its answer. It is Jason Desktop's status card with numbers: the pill and the
// sentence, the counts of now and of the last thirty days and how messages go are the status card's own words, from its
// models; the reply rate and the bounce line are the Dashboard's; Interested and Meetings booked count as the Results
// tab counts them. Only the sparklines and the sentence Review puts into the composer are the card's own.
import { modesInForce, monthCounts, needsLine, nowCounts, statusSentence, type Count } from '../console/card-model';
import { bounceTile, rateOf } from '../console/dashboard-model';
import { statusPill, type Tone } from '../console/live';
import { t } from '../platform/i18n';
import type { AgentFacts, Point } from './answer';
import { waitingRows, type WaitingLine } from './today-model';

/** One count the card shows: Desktop's word, the runtime's number or null for a dash, and the days behind a sparkline. */
export interface AgentCount {
    key: string;
    label: string;
    value: number | null;
    series: number[] | null;
}

export interface AgentReport {
    pill: { state: string; tone: Tone } | null;
    sentence: string | null;
    /** The counts of now; null where they were not read. */
    now: Count[] | null;
    /** The last 30 days: Contacted and Replied with their days, Bounced, Opted out, Interested, Meetings booked. */
    month: AgentCount[];
    /** "13.6% reply rate"; null where nobody was contacted or the counts were not read. */
    rate: string | null;
    /** "Bounce rate 4.5% · 1 bounced", the Dashboard's tile in a line; null where it says nothing. */
    bounce: string | null;
    modes: { kind: string; mode: string }[];
    /** What waits in this agent, in the needs card's count line; null where it was not read. */
    needs: string | null;
    /** Whether something waits, so Review has something to show. */
    review: boolean;
    rows: WaitingLine[];
    rest: number;
}

/** The card's header, as Desktop's status card heads itself. */
export const agentTitle = (facts: AgentFacts): string => `Agent: ${facts.campaign.name}`;

const values = (points: Point[] | null): number[] | null => (points === null ? null : points.map((each) => each.value));

export function agentReport(facts: AgentFacts, now: number): AgentReport {
    const { month } = facts;
    // The status card's own four counts, its words and order; a read that failed keeps the words and draws dashes.
    const counted = monthCounts({
        campaign_id: facts.campaign.id,
        people: 0,
        added: 0,
        worked_on: 0,
        removed: 0,
        contacted: month?.contacted ?? 0,
        replied: month?.replied ?? 0,
        bounced: month?.bounced ?? 0,
        opted_out: month?.optedOut ?? 0,
    }).map((count): AgentCount => ({
        key: count.key,
        label: count.label,
        value: month === null ? null : count.value,
        series:
            count.key === 'contacted'
                ? values(facts.contactedSeries)
                : count.key === 'replied'
                  ? values(facts.repliedSeries)
                  : null,
    }));
    const results: AgentCount[] = [
        { key: 'interested', label: t('dash.tile.interested'), value: facts.interested, series: null },
        { key: 'meetings_booked', label: t('dash.tile.meetings'), value: facts.meetingsBooked, series: null },
    ];
    const rate = month === null ? null : rateOf(month.replied, month.contacted);
    const tile = month === null ? null : bounceTile(month);
    // The rate alone: the count is drawn already, under Desktop's word. Bounces with no rate say so in the Dashboard's words.
    const bounce =
        tile === null
            ? null
            : tile.value !== null
              ? `${tile.label} ${tile.value}`
              : tile.none !== undefined
                ? `${tile.label}: ${tile.none}`
                : null;
    const needs = facts.needs;
    const waiting = needs === null ? 0 : needs.approvals + needs.questions;
    // A list with a further page is never "nothing": a report the Agents card carries counts one page of every agent's.
    const further = needs !== null && (needs.approvalsMore || needs.questionsMore);
    const { shown, rest } = waitingRows(facts.waiting, facts.waitingMore, now, false);
    return {
        pill: facts.campaign.status === null ? null : statusPill(facts.campaign.status),
        sentence: facts.campaign.status === null ? null : statusSentence(facts.campaign.status),
        now: facts.now === null ? null : nowCounts(facts.now),
        month: [...counted, ...results],
        rate: rate === null ? null : t('dash.rate', { rate }),
        bounce,
        modes: facts.modes === null ? [] : modesInForce(facts.modes),
        needs:
            needs === null
                ? null
                : waiting === 0 && !further
                  ? t('dash.decide.none')
                  : `${needsLine({ count: needs.approvals, more: needs.approvalsMore }, { count: needs.questions, more: needs.questionsMore })}.`,
        review: waiting > 0 || further,
        rows: shown,
        rest,
    };
}

/** What Review puts into the composer: the agent is asked to show what waits in this agent in the Needs you card. */
export const reviewSentence = (campaignId: string): string =>
    `Show what waits in the agent ${campaignId} in the Needs you card.`;
