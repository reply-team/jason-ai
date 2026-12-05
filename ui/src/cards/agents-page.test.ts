import { describe, expect, it } from 'vitest';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView, type View } from './page';

const id = (n: number) => `cmp_01ARZ3NDEKTSV4RRFFQ69G${String(n).padStart(4, '0')}`;

const row = (n: number, status: string, over: Record<string, unknown> = {}) => ({
    id: id(n),
    name: `Agent <b>${n}</b>`,
    project: { id: 'prj_1', name: 'Default <i>ops</i>' },
    status,
    people: 3,
    waiting: n === 1 ? 2 : 0,
    contacted: 1,
    replied: 0,
    ...over,
});

const agents = (over: Record<string, unknown> = {}) =>
    readAnswer({
        card: 'agents',
        summary: '3 agents.',
        as_of: '2026-11-29T09:41:00Z',
        window: { since: '2026-10-31T00:00:00.000Z', until: '2026-11-29T09:41:00.000Z', days: 30 },
        status: null,
        agents: 60,
        agents_more: false,
        waiting: 2,
        contacted: 3,
        replied: 0,
        statuses: [
            { status: 'active', agents: 50 },
            { status: 'paused', agents: 8 },
            { status: 'draft', agents: 2 },
        ],
        rows: [row(1, 'active'), row(2, 'paused'), row(3, 'draft')],
        ...over,
    });

const view = (over: Partial<View> = {}): string =>
    markupOf(
        pageView({
            answer: agents(),
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now: Date.parse('2026-11-29T09:41:00Z'),
            zone: 'UTC',
            ...over,
        }),
    );

describe('the Agents card', () => {
    it('is headed Agents, with the agents in all and the people waiting on you under it', () => {
        const page = view();
        expect(page).toContain('<span class="card-head">Agents</span>');
        expect(page).toContain('60 in all · 2 people wait on you');
    });

    it('draws a filter for All and each status an agent has, in the answer order, with counts', () => {
        const filters = [...view().matchAll(/data-filter="([^"]+)"/g)].map(([, key]) => key);
        expect(filters).toEqual(['all', 'active', 'paused', 'draft']);
        expect(view()).toMatch(/aria-pressed="true"\s+data-filter="all"/);
    });

    it('switches a filter inside the card: a press names the filter, never a sentence', () => {
        expect(view()).toContain('data-action="cards.filter" data-args="[&quot;paused&quot;]"');
        const paused = view({ filter: 'paused' });
        expect(paused).toMatch(/aria-pressed="true"\s+data-filter="paused"/);
        expect(paused).toContain(`data-id="${id(2)}"`);
        expect(paused).not.toContain(`data-id="${id(1)}"`);
    });

    it('draws a row per agent with its project, status and numbers, every name escaped', () => {
        const page = view();
        expect(page).toContain('Agent &lt;b&gt;1&lt;/b&gt;');
        expect(page).toContain('Default &lt;i&gt;ops&lt;/i&gt;');
        expect(page).not.toContain('<b>1</b>');
        expect(page).toContain('Paused');
        // Waiting on you is the number that stands out where it is more than none.
        expect(page).toMatch(/<td class="jcards-num jcards-waiting">\s*<b>2<\/b>\s*<\/td>/);
    });

    it('says the window where Contacted and Replied stand', () => {
        const page = view();
        expect(page).toContain('Contacted and Replied: the last 30 days');
        expect(page).toContain('>Contacted<');
        expect(page).toContain('>Replied<');
    });

    it('draws a dash where a number was not read', () => {
        const page = view({ answer: agents({ rows: [row(1, 'active', { people: null, contacted: null })] }) });
        expect(page.match(/class="dash-none"/g)?.length).toBe(2);
    });

    it('offers Open on a row whose report is carried, by its id, whether or not the host takes a message', () => {
        const carried = new Set([id(1)]);
        expect(view({ carried })).toContain(`data-action="cards.report" data-args="[&quot;${id(1)}&quot;]"`);
        expect(view({ carried })).not.toContain(`[&quot;${id(2)}&quot;]`);
        expect(view({ carried, canSend: false })).toContain('cards.report');
        const odd = view({
            carried: new Set(['cmp_1']),
            answer: agents({ rows: [row(1, 'active', { id: 'cmp_1' })] }),
        });
        expect(odd).not.toContain('cards.report');
    });

    it('offers Open on every row where the host runs the server tools, and on none where no report is carried', () => {
        expect(view({ serverTools: true }).match(/data-action="cards\.report"/g)?.length).toBe(3);
        // A host that drops _meta and runs no tools for the page: the rows stand, with no Open.
        const page = view();
        expect(page).not.toContain('cards.report');
        expect(page).toContain(`data-id="${id(1)}"`);
    });

    it('says 3 of 60 for All and offers no More there, as All names no status', () => {
        const page = view();
        expect(page).toContain('3 of 60');
        expect(page).not.toContain('cards.agents');
    });

    it('says 1 of 8 for a status and offers More, asking for the Agents card of that status', () => {
        const page = view({ filter: 'paused' });
        expect(page).toContain('1 of 8');
        expect(page).toContain('data-action="cards.agents" data-args="[&quot;paused&quot;]"');
        expect(view({ filter: 'paused', canSend: false })).not.toContain('cards.agents');
    });

    it('starts on the status it was asked for', () => {
        const page = view({ answer: agents({ status: 'paused' }) });
        expect(page).toMatch(/aria-pressed="true"\s+data-filter="paused"/);
    });

    it("has New agent and Refresh in its header, the agents strip's two sentences, whatever status it shows", () => {
        for (const page of [view(), view({ answer: agents({ status: 'paused' }) }), view({ filter: 'draft' })]) {
            const head = page.slice(page.indexOf('card-top'), page.indexOf('</div>', page.indexOf('card-top')));
            expect(head).toMatch(
                /<button class="btn sm card-read" type="button" data-action="cards\.new">\s*New agent\s*<\/button>/,
            );
            expect(head).toContain('data-action="cards.refresh" data-args="[&quot;agents&quot;]"');
            expect(head.indexOf('cards.new')).toBeLessThan(head.indexOf('cards.refresh'));
        }
    });

    it('draws neither where the host takes no message', () => {
        const page = view({ canSend: false });
        expect(page).not.toContain('cards.new');
        expect(page).not.toContain('cards.refresh');
    });

    it('draws Refresh alone on a card that could not be read', () => {
        const page = view({
            answer: readAnswer({ card: 'agents', error: { code: 'runtime_unreachable', message: 'x' } }),
        });
        expect(page).not.toContain('cards.new');
        expect(page).toContain('data-action="cards.refresh" data-args="[&quot;agents&quot;]"');
    });

    it('says 1000+ where the list had a further page', () => {
        const page = view({ answer: agents({ agents: 1000, agents_more: true }) });
        expect(page).toContain('1000+ in all');
        expect(page).toContain('3 of 1000+');
    });

    it('says so where there is no agent yet, or the list could not be read', () => {
        expect(view({ answer: agents({ agents: 0, statuses: [], rows: [], waiting: 0 }) })).toContain('No agents yet.');
        expect(view({ answer: agents({ agents: null, statuses: [], rows: [] }) })).toContain(
            'The agents could not be read.',
        );
    });

    it('draws no New test agent button', () => {
        expect(view()).not.toMatch(/New test agent/i);
    });
});

describe('All agents on the Agent report', () => {
    const report = readAnswer({
        card: 'agent',
        summary: 'The agent is active.',
        as_of: '2026-11-29T09:30:00.000Z',
        campaign: { id: id(1), name: 'Q1', status: 'active' },
    });

    it('stands above the report and moves to the list inside the card, with no argument', () => {
        const page = view({ answer: report, canList: true });
        const back = page.indexOf('data-action="cards.list"');
        expect(back).toBeGreaterThan(0);
        expect(back).toBeLessThan(page.indexOf('class="ask-h card-top"'));
        expect(page).toContain('← All agents');
        expect(page).not.toMatch(/data-action="cards\.list" data-args/);
        expect(page).not.toContain('cards.agents');
    });

    it('is drawn where the list can be shown, whether or not the host takes a message, and nowhere else', () => {
        expect(view({ answer: report, canList: true, canSend: false })).toContain('All agents');
        expect(view({ answer: report })).not.toContain('All agents');
        expect(view({ canList: true })).not.toContain('All agents');
    });

    it('says a report opened from the list is as of the list read, with its moment', () => {
        const page = view({ answer: report, canList: true, asOfList: '2026-11-29T09:30:00.000Z' });
        expect(page).toMatch(/class="meta jcards-asof-list"[^>]*>\s*As of [^<]*, when the list was read\.\s*</);
        // The line stands for the head's own "As of": the moment is said once.
        expect(page).not.toContain('card-asof"');
        expect(view({ answer: report, canList: true })).not.toContain('when the list was read');
    });
});
