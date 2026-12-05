// Pure: what the Agents card says of its answer. Its filters, All first and then each status an agent has in the order
// the answer gives them, each with its count over every agent; its rows, those the answer carried of the filter chosen,
// with the status in the agent list's own word and tone; "50 of N" where a filter counts more agents than the rows
// carried, with More for a status the card can be asked for; and the sentences its buttons put into the composer, fixed
// words and an id or a closed status alone.
import { statusPill, type Tone } from '../console/live';
import type { AgentsFacts } from './answer';

/** The statuses the card can be asked for by name: what `show_agents` takes. */
const askable = ['draft', 'active', 'paused'] as const;

export type Askable = (typeof askable)[number];

/** Whether a value is a status the card can be asked for: a closed word, nothing else. */
export const isAskable = (value: unknown): value is Askable => askable.some((each) => each === value);

/** One filter of the card: its key (`all` or a status), its word and its count, with a plus beyond the list read. */
export interface AgentsFilter {
    key: string;
    label: string;
    count: string;
}

const counted = (n: number, more: boolean): string => `${n}${more ? '+' : ''}`;

/** All, then a filter for each status an agent has, in the answer's order; switching between them makes no call. */
export function agentsFilters(facts: AgentsFacts): AgentsFilter[] {
    return [
        { key: 'all', label: 'All', count: facts.agents === null ? '–' : counted(facts.agents, facts.agentsMore) },
        ...facts.statuses
            .filter((each) => each.status !== 'all')
            .map((each) => ({ key: each.status, label: statusPill(each.status).state, count: String(each.agents) })),
    ];
}

/** The filter drawn as chosen: the one the person chose, else the status the card was asked for, else All. */
export function filterOf(facts: AgentsFacts, chosen: string | null): string {
    const keys = agentsFilters(facts).map((each) => each.key);
    if (chosen !== null && keys.includes(chosen)) return chosen;
    return facts.status !== null && keys.includes(facts.status) ? facts.status : 'all';
}

/** One row as the card draws it. */
export interface AgentsLine {
    id: string;
    name: string;
    project: string | null;
    state: string;
    tone: Tone;
    people: number | null;
    waiting: number | null;
    contacted: number | null;
    replied: number | null;
}

/** The rows of a filter, in the answer's order. */
export function agentsLines(facts: AgentsFacts, filter: string): AgentsLine[] {
    return facts.rows
        .filter((row) => filter === 'all' || row.status === filter)
        .map((row) => {
            const { state, tone } = statusPill(row.status);
            return {
                id: row.id,
                name: row.name,
                project: row.project,
                state,
                tone,
                people: row.people,
                waiting: row.waiting,
                contacted: row.contacted,
                replied: row.replied,
            };
        });
}

/**
 * "4 of 19" where the filter counts more agents than the rows it shows, and the status More asks for, where the card
 * can be asked for that status; All has no status to name, so it has no More.
 */
export function agentsShown(facts: AgentsFacts, filter: string): { line: string | null; more: Askable | null } {
    const shown = agentsLines(facts, filter).length;
    const total =
        filter === 'all' ? facts.agents : (facts.statuses.find((each) => each.status === filter)?.agents ?? null);
    const beyond = filter === 'all' && facts.agentsMore;
    if (total === null || (shown >= total && !beyond)) return { line: null, more: null };
    return {
        line: `${shown} of ${counted(total, beyond)}`,
        more: filter !== 'all' && isAskable(filter) ? filter : null,
    };
}

/** The line under the title, as the picture has it: "19 in all · 19 people wait on you". */
export function agentsHead(facts: AgentsFacts): string {
    if (facts.agents === null) return 'The agents could not be read.';
    const all = `${counted(facts.agents, facts.agentsMore)} in all`;
    if (facts.waiting === null) return all;
    return facts.waiting === 1 ? `${all} · 1 person waits on you` : `${all} · ${facts.waiting} people wait on you`;
}

/** Where Contacted and Replied are drawn, the window they count. */
export const agentsWindow = (facts: AgentsFacts): string => `Contacted and Replied: the last ${facts.days} days`;

/** What More puts into the composer: the Agents card of the status it names, beyond the rows carried. */
export const agentsSentence = (status: Askable): string => `Show the Agents card for the status ${status}.`;

/**
 * What New agent in the Agents card's header puts into the composer: the agents strip's own sentence under the card,
 * word for word, which the skills answer with the set-up that ends at the Start card.
 */
export const newAgentSentence = 'I want a new agent: a new campaign set up with me. Tell me where to begin.';
