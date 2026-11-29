// Pure: what the Today card says of its answer. The tiles, their lines and trends, the count line and the rows are the
// words Desktop's Dashboard and its chat cards write, taken from their own models; only the sparklines and the
// sentences put into the composer are the card's own.
import { needsLine } from '../console/card-model';
import {
    bounceTile,
    interestedWord,
    meetingBookedWord,
    tilesOf,
    trendOf,
    type Tile,
    type Trend,
} from '../console/dashboard-model';
import { capped } from '../console/card-model';
import { toFeedLine, toFeedRow } from '../console/feed';
import { ageOf, operationWords } from '../console/live';
import { t } from '../platform/i18n';
import type { JournalEntry } from '../api/types';
import type { RecentLine, Series, Total, TodayFacts, WaitingRow } from './answer';

/** A tile as the card draws it: Desktop's tile, and the daily counts behind its sparkline where it has one. */
export type TodayTile = Tile & { series: number[] | null };

const trendOfTotal = (count: Total | null): Trend | null =>
    count?.trend ? trendOf(count.trend.last24h, count.trend.prior24h) : null;

/**
 * The tiles of Today: inline, Needs you, Contacted, Replied and Meetings booked; in the pane, the Dashboard's six. A fact
 * the answer did not carry is a dash, as on the Dashboard, never a zero.
 */
export function todayTiles(facts: TodayFacts, wide: boolean): TodayTile[] {
    const { contacted, replied } = facts;
    const activity =
        contacted && replied
            ? { contacted: contacted.total, replied: replied.total, bounced: facts.bounced ?? 0 }
            : null;
    const categories = [
        ...(facts.interested?.total == null
            ? []
            : [{ category: interestedWord, replies: 0, threads: facts.interested.total }]),
        ...(facts.meetingsBooked?.total == null
            ? []
            : [{ category: meetingBookedWord, replies: 0, threads: facts.meetingsBooked.total }]),
    ];
    const tiles = tilesOf({
        // A list with a further page counts as a floor, "1000+", as the Dashboard writes it.
        approvals: { n: facts.needs?.approvals ?? 0, more: facts.needs?.approvalsMore ?? false },
        questions: { n: facts.needs?.questions ?? 0, more: facts.needs?.questionsMore ?? false },
        ...(facts.needs?.approvalsMore || facts.needs?.questionsMore
            ? { waiting: `${facts.needs.approvals + facts.needs.questions}+` }
            : {}),
        waitingKnown: facts.needs !== null,
        activity,
        replies: { total: { replies: 0, threads: 0, categories } },
        trends: {
            contacted: trendOfTotal(contacted),
            replied: trendOfTotal(replied),
            interested: trendOfTotal(facts.interested),
            meetings: trendOfTotal(facts.meetingsBooked),
        },
    });
    const [needs, contactedTile, repliedTile, interested, meetings, bounce] = tiles as [
        Tile,
        Tile,
        Tile,
        Tile,
        Tile,
        Tile,
    ];
    const plain = (tile: Tile): TodayTile => ({ ...tile, series: null });
    const counted = (tile: Tile, series: Series | null): TodayTile => ({
        ...tile,
        series: series === null ? null : series.series.map((point) => point.value),
    });
    // The reply rate is Desktop's `rateOf` over the two totals, inside `tilesOf`: one source of its rounding.
    const repliedDrawn = counted(repliedTile, replied);
    // Where the bounces were not read, the rate is not known either: the Dashboard's tile for a period with no read.
    const bounceDrawn = facts.bounced === null ? bounceTile(null) : bounce;
    return wide
        ? [
              plain(needs),
              counted(contactedTile, contacted),
              repliedDrawn,
              plain(interested),
              plain(meetings),
              plain(bounceDrawn),
          ]
        : [plain(needs), counted(contactedTile, contacted), repliedDrawn, plain(meetings)];
}

const round = (value: number): number => Math.round(value * 100) / 100;

/**
 * The points of a sparkline in a box `width` by `height`: the first day at the left edge, the last at the right, the
 * highest day at the top and zero on the floor, kept off the edges by half the stroke. Null for fewer than two days.
 */
export function sparkline(values: readonly number[], width: number, height: number): string | null {
    if (values.length < 2) return null;
    const pad = 1.5;
    const high = Math.max(...values);
    const step = (width - 2 * pad) / (values.length - 1);
    return values
        .map((value, at) => {
            const y = height - pad - (high > 0 ? (value / high) * (height - 2 * pad) : 0);
            return `${round(pad + at * step)},${round(y)}`;
        })
        .join(' ');
}

/** The card's first line: what waits, in the needs card's count line; null where the count was not read. */
export function headline(facts: TodayFacts): string | null {
    if (facts.needs === null) return null;
    const { approvals, questions, approvalsMore, questionsMore } = facts.needs;
    if (approvals + questions === 0) return t('dash.decide.none');
    return `${needsLine({ count: approvals, more: approvalsMore }, { count: questions, more: questionsMore })}.`;
}

/** One row of "Waiting for your decision", as Desktop's needs card lists it. */
export interface WaitingLine {
    kind: WaitingRow['kind'];
    id: string;
    /** "Question", or what the approval asks. */
    name: string;
    /** The question's sentence; null for an approval. */
    question: string | null;
    /** To whom, the agent, and how long it has waited: the parts the answer gave. */
    meta: string[];
}

const given = (parts: readonly (string | null)[]): string[] =>
    parts.filter((part): part is string => part !== null && part !== '');

/** Questions first, then approvals, as Needs you lists them; ten at most, and how many more wait unlisted. */
export function waitingRows(
    rows: readonly WaitingRow[],
    unlisted: number,
    now: number,
    /** Whether a row names its agent: not on a card that is one agent's already. */
    named = true,
    /** In the pane every row given is listed; inline, ten at most. */
    all = false,
): { shown: WaitingLine[]; rest: number } {
    const campaign = (row: WaitingRow): string | null => (named ? (row.campaign?.name ?? null) : null);
    const ordered = [
        ...rows.filter((row) => row.kind === 'question'),
        ...rows.filter((row) => row.kind === 'approval'),
    ];
    const lines = ordered.map((row): WaitingLine =>
        row.kind === 'question'
            ? {
                  kind: row.kind,
                  id: row.id,
                  name: 'Question',
                  question: row.title ?? row.id,
                  meta: given([row.to, campaign(row), row.since === null ? null : ageOf(row.since, now)]),
              }
            : {
                  kind: row.kind,
                  id: row.id,
                  // Named as Desktop's Needs card names it, from the operation in Desktop's own words.
                  name: row.operation === null ? 'Approval' : operationWords(row.operation),
                  question: null,
                  meta: given([row.to, campaign(row), row.since === null ? null : ageOf(row.since, now)]),
              },
    );
    // In the pane every row given is listed; inline, ten at most, as Desktop's cards list them.
    const { shown, rest } = all ? { shown: lines, rest: 0 } : capped(lines);
    return { shown, rest: rest + unlisted };
}

/** What "Open" on a row puts into the composer: the agent is asked to show that item in the Needs you card. */
export const openSentence = (row: Pick<WaitingRow, 'kind' | 'id'>): string =>
    `Show the ${row.kind} ${row.id} in the Needs you card.`;

/** What "More in Needs you" puts into the composer. */
export const moreSentence = (campaign: { id: string; name: string } | null = null): string =>
    campaign === null
        ? 'Show the Needs you card.'
        : `Show the Needs you card for the agent ${campaign.name} (${campaign.id}).`;

/** One line of the pane's recent activity, in the Dashboard's words: what happened, in which agent, when, and by whom. */
export interface RecentRow {
    id: string;
    words: string;
    campaign: string;
    age: string;
    /** Who acted, where the line says it in words: a role's name, or "A person"; null where there is nothing to say. */
    who: string | null;
}

/**
 * Who acted on a line, in words the card can say: the role a role or an attempt acted in, a plugin's own id, or Desktop's
 * word for a person (never their name). An attempt's id, the runtime itself or a line that names no role says nothing.
 */
function whoActed(line: RecentLine): string | null {
    switch (line.actor.type) {
        case 'human':
            return t('modes.doubts.who.person');
        case 'role':
        case 'plugin':
            return line.actor.id;
        case 'attempt':
            return line.actor_role;
        default:
            return null;
    }
}

/** As many lines as the Dashboard's Recent activity shows. */
const recentShown = 6;

/**
 * The pane's recent activity: the newest lines the Dashboard's feed has words for, six at most, worded by the feed's own
 * pure functions exactly as the Dashboard words them; a line the feed does not know is passed over.
 */
export function recentRows(facts: TodayFacts, now: number): RecentRow[] {
    const found: RecentRow[] = [];
    for (const line of facts.recent ?? []) {
        if (found.length === recentShown) break;
        // The line as the API writes one; what the server left out is what the feed never reads.
        const entry: JournalEntry = {
            ...line,
            key: null,
            old: null,
            new: null,
            reason: null,
            contact_id: null,
            contact_name: null,
            work_item_kind: null,
            actor_role: null,
        };
        const handed = toFeedLine(entry);
        if (handed === null) continue;
        const row = toFeedRow(
            {
                kind: 'line',
                journal_kind: handed.kind,
                journal_id: handed.id,
                at: handed.ts,
                campaign_id: handed.campaign_id,
                count: 1,
                ...(handed.work_item_operation ? { operation: handed.work_item_operation } : {}),
                ...(handed.work_item_role ? { role: handed.work_item_role } : {}),
            },
            new Map([[line.campaign_id, line.campaign_name ?? line.campaign_id]]),
            now,
        );
        if (row !== null)
            found.push({ id: row.id, words: row.words, campaign: row.campaign, age: row.age, who: whoActed(line) });
    }
    return found;
}
