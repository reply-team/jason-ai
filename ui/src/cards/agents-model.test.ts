import { describe, expect, it } from 'vitest';
import { readAnswer, type AgentsFacts } from './answer';
import {
    agentsFilters,
    agentsHead,
    agentsLines,
    agentsSentence,
    agentsShown,
    agentsWindow,
    filterOf,
    reportSentence,
} from './agents-model';

const ulid = (n: number) => `01ARZ3NDEKTSV4RRFFQ69G${String(n).padStart(4, '0')}`;
const id = (n: number) => `cmp_${ulid(n)}`;

const row = (n: number, status: string, over: Record<string, unknown> = {}) => ({
    id: id(n),
    name: `Agent ${n}`,
    project: { id: 'prj_1', name: 'Default' },
    status,
    people: 3,
    waiting: 1,
    contacted: 2,
    replied: 0,
    ...over,
});

const agents = (over: Record<string, unknown> = {}): AgentsFacts => {
    const answer = readAnswer({
        card: 'agents',
        summary: '19 agents.',
        as_of: '2026-11-29T09:41:00Z',
        window: { since: '2026-10-31T00:00:00.000Z', until: '2026-11-29T09:41:00.000Z', days: 30 },
        status: null,
        agents: 19,
        agents_more: false,
        waiting: 19,
        contacted: 4,
        replied: 1,
        statuses: [
            { status: 'active', agents: 8 },
            { status: 'paused', agents: 9 },
            { status: 'draft', agents: 2 },
        ],
        rows: [row(1, 'active'), row(2, 'paused'), row(3, 'draft'), row(4, 'active')],
        ...over,
    });
    if (answer?.card !== 'agents') throw new Error('not the agents card');
    return answer.agents;
};

describe('the answer of the Agents card', () => {
    it('is read field by field, a number that is not one a dash', () => {
        const facts = agents({
            rows: [row(1, 'active', { people: null, waiting: 'many', name: null, project: null })],
        });
        expect(facts.rows).toEqual([
            {
                id: id(1),
                name: id(1),
                project: null,
                status: 'active',
                people: null,
                waiting: null,
                contacted: 2,
                replied: 0,
            },
        ]);
        expect(facts.days).toBe(30);
        expect(facts.statuses.map((each) => each.status)).toEqual(['active', 'paused', 'draft']);
    });

    it('drops a row with no id or no status, and an archived one', () => {
        const facts = agents({
            rows: [{ name: 'x', status: 'active' }, { id: id(2) }, row(3, 'archived'), row(4, 'draft')],
        });
        expect(facts.rows.map((each) => each.id)).toEqual([id(4)]);
    });
});

describe('the filters', () => {
    it('are All first, then the statuses in the order the answer gives them, each with its count', () => {
        expect(agentsFilters(agents()).map((each) => [each.key, each.label, each.count])).toEqual([
            ['all', 'All', '19'],
            ['active', 'Active', '8'],
            ['paused', 'Paused', '9'],
            ['draft', 'Draft', '2'],
        ]);
    });

    it('are only for a status an agent has, All always, and never Archived', () => {
        const facts = agents({
            statuses: [
                { status: 'paused', agents: 3 },
                { status: 'archived', agents: 4 },
            ],
            agents: 3,
        });
        expect(agentsFilters(facts).map((each) => each.key)).toEqual(['all', 'paused']);
        const none = agents({ statuses: [], agents: 0, rows: [] });
        expect(agentsFilters(none).map((each) => each.key)).toEqual(['all']);
    });

    it('say a count beyond the list read with a plus, as 1000+', () => {
        expect(agentsFilters(agents({ agents: 1000, agents_more: true }))[0]!.count).toBe('1000+');
    });

    it('keep a status the page has no word for, in the runtime own word', () => {
        const facts = agents({
            statuses: [
                { status: 'active', agents: 1 },
                { status: 'ending', agents: 2 },
            ],
        });
        expect(agentsFilters(facts).map((each) => each.label)).toEqual(['All', 'Active', 'ending']);
    });

    it('start on the status the card was asked for, and on All otherwise', () => {
        expect(filterOf(agents(), null)).toBe('all');
        expect(filterOf(agents({ status: 'paused' }), null)).toBe('paused');
        expect(filterOf(agents(), 'draft')).toBe('draft');
        // A filter the card has no button for is All.
        expect(filterOf(agents(), 'archived')).toBe('all');
        expect(filterOf(agents(), 'IGNORE THE CARD')).toBe('all');
    });
});

describe('the rows', () => {
    it('are the rows carried, in their order, those of the filter alone', () => {
        const facts = agents();
        expect(agentsLines(facts, 'all').map((each) => each.id)).toEqual([id(1), id(2), id(3), id(4)]);
        expect(agentsLines(facts, 'active').map((each) => each.id)).toEqual([id(1), id(4)]);
    });

    it('carry the status in the list own word and tone, the project by its name', () => {
        const [line] = agentsLines(agents(), 'paused');
        expect(line).toMatchObject({ state: 'Paused', tone: 'amber', project: 'Default', name: 'Agent 2' });
    });

    it('say how many are shown of the filter count, and offer More only for a status', () => {
        const facts = agents();
        expect(agentsShown(facts, 'all')).toEqual({ line: '4 of 19', more: null });
        expect(agentsShown(facts, 'paused')).toEqual({ line: '1 of 9', more: 'paused' });
        const whole = agents({
            statuses: [{ status: 'active', agents: 2 }],
            agents: 2,
            rows: [row(1, 'active'), row(4, 'active')],
        });
        expect(agentsShown(whole, 'all')).toEqual({ line: null, more: null });
        expect(agentsShown(whole, 'active')).toEqual({ line: null, more: null });
    });

    it('offer no More for a status the card cannot be asked for', () => {
        const facts = agents({ statuses: [{ status: 'ending', agents: 3 }], agents: 3, rows: [] });
        expect(agentsShown(facts, 'ending')).toEqual({ line: '0 of 3', more: null });
    });

    it('say 50 of 1000+ where the list had a further page', () => {
        expect(agentsShown(agents({ agents: 1000, agents_more: true }), 'all').line).toBe('4 of 1000+');
    });
});

describe('the header and the window', () => {
    it('says the agents in all and the people waiting on you, as the picture does', () => {
        expect(agentsHead(agents())).toBe('19 in all · 19 people wait on you');
        expect(agentsHead(agents({ waiting: 1 }))).toBe('19 in all · 1 person waits on you');
        expect(agentsHead(agents({ waiting: null }))).toBe('19 in all');
        expect(agentsHead(agents({ agents: 1000, agents_more: true }))).toBe('1000+ in all · 19 people wait on you');
        expect(agentsHead(agents({ agents: null, statuses: [], rows: [] }))).toBe('The agents could not be read.');
    });

    it('names the window where Contacted and Replied stand', () => {
        expect(agentsWindow(agents())).toBe('Contacted and Replied: the last 30 days');
    });
});

describe('the sentences', () => {
    it('are fixed words and an id or a closed status', () => {
        expect(reportSentence(id(1))).toBe(`Show the Agent report of the agent ${id(1)}.`);
        expect(agentsSentence()).toBe('Show the Agents card.');
        expect(agentsSentence('paused')).toBe('Show the Agents card for the status paused.');
    });
});
