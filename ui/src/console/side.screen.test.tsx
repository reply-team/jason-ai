import { readFileSync } from 'node:fs';
import { act as flush, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import { session } from '../api/session';
import { activatePlugins } from '../platform/plugin';
import { browserPlugins } from '../plugins';
import { registry } from '../platform/slots';
import { mode, type Mode } from '../platform/mode';
import { parseRoute, route } from '../router';
import * as classicCampaigns from '../screens/campaigns/store';
import { stubDesktop, stubStream, type StubDesktop } from '../test/desktop';
import { inFront, shown } from '../test/area';
import { FakeApi, watch } from '../test/fake-api';
import { styleOf, tokenOf } from '../test/stylesheet';
import * as consoleCampaigns from './campaigns';
import { Console } from './console';
import { Picker } from '../pickers/pickers';
import { attention } from './needs';
import { chats, clock, conversations, feedId, feedUnseen, here } from './state';
import { startDraft } from './start';

// The sidebar: the rows in their order, the number on Needs you, More and what is under it, the two sections AGENTS
// and CHATS with the plus over each, and Settings in the foot. Read against the recorded exchanges of the runtime's own
// tests.

function renderConsole(desktop: StubDesktop = stubDesktop(), where: Mode = 'demo'): StubDesktop {
    mode.value = where;
    const fake = new FakeApi()
        .answer('approval.list', 'approval.list/pending')
        // Needs you reads each approval it lists whole, for its row's Approve.
        .answer('approval.get', 'approval.get/pending-with-preview', 'approval.get/other-pending')
        .answer('decision.list', 'decision.list/pending')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
        .answer('plugin.list', 'plugin.list/none')
        .answer('route.list', 'route.list/empty')
        .answer('ui.tokens', 'ui.tokens/none');
    watch(fake);
    activatePlugins(browserPlugins);
    localStorage.clear();
    location.hash = '';
    route.value = { screen: 'attention' };
    session.clear();
    localStorage.setItem(
        'jason.ui.session',
        JSON.stringify({ token: 'tok', token_id: 'uit_1', actor_id: 'ada', instance_id: 'rt_1' }),
    );
    fake.answer('system.info', 'system.info/with-ui');
    render(<Console api={fake} desktop={desktop} stream={stubStream().stream} />);
    return desktop;
}

const side = () => within(document.querySelector<HTMLElement>('.side')!);
const menu = () => side().getByRole('navigation', { name: 'Menu' });
const calls = (desktop: StubDesktop, name: string) => desktop.calls.filter((each) => each.name === name);
const newChat = () => side().getByRole('button', { name: 'New chat' });
const newAgent = () => side().getByRole('button', { name: 'New agent' });
/** The two sections, AGENTS above CHATS, each its header and its list. */
const sections = () => ({
    agents: side().getByRole('group', { name: 'Agents' }),
    chats: side().getByRole('group', { name: 'Chats' }),
});
const headerOf = (name: string) =>
    Array.from(document.querySelectorAll<HTMLElement>('.side .recent')).find(
        (each) => each.querySelector('.rl')?.textContent === name,
    )!;
const entries = (name: string) => within(side().getByRole('menu', { name })).getAllByRole('menuitem');
const more = () => side().getByRole('button', { name: 'More' });

beforeEach(() => {
    mode.value = 'live';
    feedUnseen.value = false;
    chats.value = {};
    conversations.value = [];
    attention.loaded.value = false;
    attention.approvals.value = [];
    attention.questions.value = [];
    attention.detail.value = null;
    consoleCampaigns.campaigns.value = [];
    consoleCampaigns.read.value = false;
    classicCampaigns.shown.value = null;
});

describe('the sidebar in Live', () => {
    it('draws the brand, Search, Needs you with its count, the Feed, Accounts, Plugins, AGENTS, CHATS and Settings, and nothing else', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        await waitFor(() => expect(attention.loaded.value).toBe(true));
        await waitFor(() => expect(sections().agents).toBeTruthy());
        expect(side().getAllByRole('img', { name: 'Jason Harness', hidden: true }).length).toBeGreaterThan(0);
        // The two wide buttons are gone: each section's plus makes its kind.
        expect(side().queryByRole('button', { name: 'New GTM agent' })).toBeNull();
        expect(document.querySelector('.side .newstack, .side .newbtn')).toBeNull();
        expect(headerOf('Agents').contains(newAgent())).toBe(true);
        expect(headerOf('Chats').contains(newChat())).toBe(true);
        const names = () =>
            within(menu())
                .getAllByRole('button')
                .map((each) => each.textContent?.replace(/\s+/g, ' ').trim().replace(/ \d+$/, ''));
        await waitFor(() =>
            expect(
                within(menu())
                    .getByRole('button', { name: /^Needs you/ })
                    .querySelector('.count')?.textContent,
            ).toBe('4'),
        );
        await waitFor(() => expect(names()).toEqual(['SearchCtrl K', 'Needs you', 'Feed', 'Accounts', 'Plugins']));
        for (const gone of ['More to create', 'Dashboard', 'People', 'Agents', 'More'])
            expect(side().queryByRole('button', { name: gone }), gone).toBeNull();
        expect(sections().chats).toBeTruthy();
        expect(document.querySelector('.sfoot')?.textContent?.trim()).toBe('Settings');
    });

    it('opens the Feed from its row under Needs you, marks the row, and takes the dot of unseen lines away', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const feed = () => within(menu()).getByRole('button', { name: /^Feed/ });
        await waitFor(() => feed());
        flush(() => {
            feedUnseen.value = true;
        });
        expect(within(feed()).getByLabelText('New lines in the Feed')).toBeTruthy();
        expect(feed().querySelector('svg')).not.toBeNull();
        fireEvent.click(feed());
        await waitFor(() => expect(shown()).toBe(`chat:${feedId.value}`));
        await waitFor(() => expect(feed().getAttribute('aria-current')).toBe('true'));
        expect(within(feed()).queryByLabelText('New lines in the Feed')).toBeNull();
        expect(feedUnseen.value).toBe(false);
    });

    it('opens the Accounts screen from its row, as Connect an account did, and marks the row', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const accounts = () => within(menu()).getByRole('button', { name: 'Accounts' });
        expect(accounts().querySelector('svg')).not.toBeNull();
        fireEvent.click(accounts());
        await waitFor(() => expect(route.value.screen).toBe('accounts'));
        expect(inFront()).toBe('page:accounts');
        expect(accounts().getAttribute('aria-current')).toBe('true');
    });

    it('keeps every page it does not draw at its route, and its panels one link away', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        // A page the sidebar does not draw opens at the address its screen registers.
        const address = registry
            .list('screen')
            .find((each) => each.id === 'system')!
            .href();
        flush(() => here().dock.page(parseRoute(address)));
        await waitFor(() => expect(inFront()).toBe('page:system'));
        flush(() => here().dock.show('campaigns'));
        await waitFor(() => expect(inFront()).toBe('Agents'));
        flush(() => here().dock.show('connect'));
        await waitFor(() => expect(inFront()).toBe('Connect'));
    });
});

describe('the sidebar', () => {
    it('lists Search, Dashboard, Needs you, Feed, People, Agents, Accounts, Plugins and More in that order, then AGENTS and CHATS, with Settings in the foot', async () => {
        renderConsole();
        await waitFor(() => within(menu()).getByRole('button', { name: /^Feed/ }));
        const names = within(menu())
            .getAllByRole('button')
            .map((each) => each.textContent?.replace(/\s+/g, ' ').trim().replace(/ \d+$/, ''));
        // Search comes first, with the name of its key beside it.
        expect(names).toEqual([
            'SearchCtrl K',
            'Dashboard',
            'Needs you',
            'Feed',
            'People',
            'Agents',
            'Accounts',
            'Plugins',
            'More',
        ]);
        // The two groups are gone; the demo draws the same two sections as Live, AGENTS above CHATS, each under its
        // header.
        expect(side().queryByRole('navigation', { name: 'Console' })).toBeNull();
        expect(side().queryByRole('navigation', { name: 'Pages' })).toBeNull();
        const { agents, chats } = sections();
        const after = (one: Node, two: Node) =>
            (one.compareDocumentPosition(two) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0;
        expect(after(menu(), headerOf('Agents'))).toBe(true);
        expect(after(headerOf('Agents'), agents)).toBe(true);
        expect(after(agents, headerOf('Chats'))).toBe(true);
        expect(after(headerOf('Chats'), chats)).toBe(true);
        // The foot holds Settings alone.
        const settings = side().getByRole('button', { name: 'Settings' });
        const version = document.querySelector<HTMLElement>('.sfoot')!;
        expect(version.textContent?.trim()).toBe('Settings');
        expect(version.contains(settings)).toBe(true);
    });

    it('asks the desktop for an agent from the plus over AGENTS, and makes no chat and opens nothing when the desktop refuses', async () => {
        const desktop = renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        fireEvent.click(side().getByRole('button', { name: 'Agents' }));
        await waitFor(() => expect(inFront()).toBe('Agents'));
        // The desktop refuses, so the click opens nothing: where the agent opens is the agent's own test's.
        desktop.refuse.set(
            'chat.createAgent',
            'Jason is not running. Start it with jason runtime start in a terminal, then try again.',
        );
        fireEvent.click(newAgent());
        const alert = await waitFor(() => side().getByRole('alert'));
        expect(alert.textContent).toContain('Jason is not running.');
        // A click while the failure stands is that click again, and so is one after the line is closed: the click is
        // forgotten only once a click made its agent.
        fireEvent.click(newAgent());
        await waitFor(() => expect(calls(desktop, 'chat.createAgent')).toHaveLength(2));
        fireEvent.click(within(await waitFor(() => side().getByRole('alert'))).getByRole('button', { name: 'Close' }));
        fireEvent.click(newAgent());
        await waitFor(() => expect(calls(desktop, 'chat.createAgent')).toHaveLength(3));
        const [first, second, third] = calls(desktop, 'chat.createAgent').map((each) => each.args);
        expect(first).toEqual([
            expect.stringMatching(/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/),
        ]);
        expect(second).toEqual(first);
        expect(third).toEqual(first);
        expect(inFront()).toBe('Agents');
        expect(calls(desktop, 'chat.create')).toEqual([]);
    });

    it('draws a plus at the right of each section’s header, New agent after the filter and New chat alone, with no menu to create', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const agentsTools = headerOf('Agents').querySelector<HTMLElement>('.rtools')!;
        expect(
            Array.from(agentsTools.querySelectorAll('button')).map((each) => each.getAttribute('aria-label')),
        ).toEqual(['Filter', 'New agent']);
        expect(Array.from(headerOf('Chats').querySelectorAll('button'))).toEqual([newChat()]);
        for (const plus of [newAgent(), newChat()]) {
            expect(plus.querySelector('svg')).not.toBeNull();
            expect(plus.getAttribute('aria-haspopup')).toBeNull();
            expect(plus.getAttribute('title')).toBe(plus.getAttribute('aria-label'));
        }
        expect(side().queryByRole('button', { name: 'More to create' })).toBeNull();
        expect(side().queryByRole('menu', { name: 'Create' })).toBeNull();
        // Both come after Search, in their sections.
        const menuStart = within(menu()).getByRole('button', { name: /^Search/ });
        expect(menuStart.compareDocumentPosition(newAgent()) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    });

    it('makes a chat directly from New chat, without bringing Start forward', async () => {
        const desktop = renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        fireEvent.click(side().getByRole('button', { name: 'Agents' }));
        await waitFor(() => expect(inFront()).toBe('Agents'));
        fireEvent.click(newChat());
        await waitFor(() => expect(calls(desktop, 'chat.create')).toHaveLength(1));
        // The plus makes a plain chat about no agent: nothing marks it begun from Start.
        expect(calls(desktop, 'chat.create')[0]!.args).toEqual([]);
        await waitFor(() => expect(shown()).toMatch(/^chat:/));
    });

    it('shows no number on Needs you while nothing waits, and the count of approvals and questions when something does', async () => {
        renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const needs = () => within(menu()).getByRole('button', { name: /^Needs you/ });
        await waitFor(() => expect(attention.loaded.value).toBe(true));
        // The recorded pending lists: two approvals and two questions.
        expect(attention.approvals.value).toHaveLength(2);
        await waitFor(() => expect(needs().querySelector('.count')?.textContent).toBe('4'));
        // Two approvals and one question: three.
        flush(() => {
            attention.questions.value = attention.questions.value.slice(0, 1);
        });
        await waitFor(() => expect(needs().querySelector('.count')?.textContent).toBe('3'));
        expect(needs().querySelector('.count')?.getAttribute('aria-label')).toBe('3 waiting');
        expect(within(menu()).getByRole('button', { name: 'Needs you 3 waiting' })).toBeTruthy();
        // Nothing waits: no number.
        flush(() => {
            attention.approvals.value = [];
            attention.questions.value = [];
        });
        await waitFor(() => expect(needs().querySelector('.count')).toBeNull());
    });

    it('holds Performance, Activity, Work items, Connect and System under More, and shows More active while one is in front', async () => {
        renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        expect(more().getAttribute('aria-current')).toBeNull();
        fireEvent.click(more());
        const titles = entries('More').map((each) => each.querySelector('.mt')?.textContent);
        expect(titles).toEqual(['Performance', 'Activity', 'Work items', 'Connect', 'System']);
        for (const each of entries('More')) expect(each.querySelector('.ms')?.textContent?.length).toBeGreaterThan(0);

        fireEvent.click(entries('More')[1]!);
        await waitFor(() => expect(inFront()).toBe('Activity'));
        expect(side().queryByRole('menu')).toBeNull();
        expect(more().getAttribute('aria-current')).toBe('true');

        fireEvent.click(side().getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(inFront()).toBe('Needs you'));
        expect(more().getAttribute('aria-current')).toBeNull();

        fireEvent.click(more());
        fireEvent.click(entries('More')[3]!);
        await waitFor(() => expect(inFront()).toBe('Connect'));
        expect(more().getAttribute('aria-current')).toBe('true');

        // Leaving Connect for another panel makes More inactive again.
        fireEvent.click(side().getByRole('button', { name: 'Agents' }));
        await waitFor(() => expect(inFront()).toBe('Agents'));
        expect(more().getAttribute('aria-current')).toBeNull();
    });

    it('makes More inactive again once Activity or Connect is left for Needs you or the Feed', async () => {
        renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        fireEvent.click(more());
        fireEvent.click(entries('More')[1]!);
        await waitFor(() => expect(inFront()).toBe('Activity'));
        expect(more().getAttribute('aria-current')).toBe('true');
        fireEvent.click(side().getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(inFront()).toBe('Needs you'));
        expect(more().getAttribute('aria-current')).toBeNull();
        fireEvent.click(more());
        fireEvent.click(entries('More')[3]!);
        await waitFor(() => expect(inFront()).toBe('Connect'));
        expect(more().getAttribute('aria-current')).toBe('true');
        fireEvent.click(side().getByRole('button', { name: 'Agents' }));
        await waitFor(() => expect(inFront()).toBe('Agents'));
        expect(more().getAttribute('aria-current')).toBeNull();
    });

    it('still reaches every screen it reached before: a panel in front, a page at the address its registered screen gives', async () => {
        renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const addressOf = (id: string) =>
            registry
                .list('screen')
                .find((each) => each.id === id)!
                .href();
        const argsOf = (button: HTMLElement) => JSON.parse(button.dataset['args']!) as unknown[];
        // The pages: each row and each entry of More carries the address the screen itself registers.
        const row = (name: string) => side().getByRole('button', { name });
        expect(argsOf(row('People'))).toEqual([addressOf('people')]);
        expect(argsOf(row('Accounts'))).toEqual([addressOf('accounts')]);
        expect(argsOf(row('Settings'))).toEqual([addressOf('settings')]);
        fireEvent.click(more());
        expect(entries('More').map((each) => argsOf(each))).toEqual([
            [addressOf('performance')],
            ['activity'],
            [addressOf('workitems')],
            ['connect'],
            [addressOf('system')],
        ]);
        fireEvent.click(more());
        // The panels of the console's own.
        fireEvent.click(side().getByRole('button', { name: 'Agents' }));
        await waitFor(() => expect(inFront()).toBe('Agents'));
        fireEvent.click(more());
        fireEvent.click(entries('More')[1]!);
        await waitFor(() => expect(inFront()).toBe('Activity'));
        fireEvent.click(more());
        fireEvent.click(entries('More')[3]!);
        await waitFor(() => expect(inFront()).toBe('Connect'));
        fireEvent.click(side().getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(inFront()).toBe('Needs you'));
    });
});

describe('the sidebar’s look', () => {
    /** The console drawn, and what waits read: the sidebar is painted afresh no more. */
    const settled = async () => {
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        await waitFor(() => expect(attention.loaded.value).toBe(true));
        await waitFor(() => sections());
    };

    it('is 284 px wide, and marks the row in front bold on the hover ground', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const aside = document.querySelector<HTMLElement>('.jc-console .side')!;
        expect(styleOf(aside)).toMatchObject({ width: '284px', flex: '0 0 284px', background: 'var(--side-bg)' });
        fireEvent.click(within(menu()).getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(inFront()).toBe('Needs you'));
        const needs = within(menu()).getByRole('button', { name: /^Needs you/ });
        expect(needs.getAttribute('aria-current')).toBe('true');
        expect(styleOf(needs)).toMatchObject({ background: 'var(--sel)', 'font-weight': '500' });
        expect(styleOf(within(menu()).getByRole('button', { name: /^Search/ }))['font-weight']).toBeUndefined();
    });

    it('counts what waits on Needs you in red with white figures, and an agent’s in amber', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const count = await waitFor(() => {
            const found = within(menu())
                .getByRole('button', { name: /^Needs you/ })
                .querySelector('.count');
            expect(found).not.toBeNull();
            return found!;
        });
        expect(styleOf(count)).toMatchObject({
            background: 'var(--count-bg)',
            color: '#fff',
            'font-size': '11px',
            'font-weight': '700',
            'border-radius': '9px',
            'line-height': '17px',
        });
        const row = document.createElement('button');
        row.className = 'item recent-row';
        row.innerHTML = '<span class="count">1</span>';
        document.querySelector('.jc-console .side [role="group"][aria-label="Agents"]')!.append(row);
        expect(styleOf(row.querySelector('.count')!)).toMatchObject({
            background: 'var(--amber-2)',
            color: 'var(--amber)',
            'font-weight': '700',
        });
    });

    it('draws Needs you as a check in a circle, Settings as a cog, and Recent’s filter as two sliders', async () => {
        renderConsole(stubDesktop(), 'live');
        await settled();
        // Each icon's lines, in the order the icon table draws them.
        const drawn = (icon: Element) =>
            [...icon.children].map((each) =>
                each.tagName === 'circle'
                    ? `circle ${each.getAttribute('cx')},${each.getAttribute('cy')} r${each.getAttribute('r')}`
                    : `path ${each.getAttribute('d')}`,
            );
        const needs = within(menu()).getByRole('button', { name: /^Needs you/ });
        expect(drawn(needs.querySelector('svg')!)).toEqual(['circle 12,12 r10', 'path M8.5 11.8l2.6 2.6 4.6-5']);
        const settings = side().getByRole('button', { name: 'Settings' });
        expect(drawn(settings.querySelector('svg')!)).toEqual([
            'path M9.6 4.4L10.4 1.5L13.6 1.5L14.4 4.4L15.7 4.9L18.3 3.5L20.5 5.7L19.1 8.3L19.6 9.6L22.5 10.4L22.5 13.6' +
                'L19.6 14.4L19.1 15.7L20.5 18.3L18.3 20.5L15.7 19.1L14.4 19.6L13.6 22.5L10.4 22.5L9.6 19.6L8.3 19.1' +
                'L5.7 20.5L3.5 18.3L4.9 15.7L4.4 14.4L1.5 13.6L1.5 10.4L4.4 9.6L4.9 8.3L3.5 5.7L5.7 3.5L8.3 4.9z',
            'circle 12,12 r3.5',
        ]);
        const filter = side().getByRole('button', { name: 'Filter' });
        expect(drawn(filter.querySelector('svg')!)).toEqual([
            'path M4 7h10M18 7h2M4 17h2M10 17h10',
            'circle 16,7 r2',
            'circle 8,17 r2',
        ]);
    });

    it('gives the count on Needs you a ground its white figures read on, in the light theme and both dark ones', async () => {
        renderConsole(stubDesktop(), 'live');
        // The sidebar is painted afresh as what it shows changes: the count's style is read while it is drawn.
        const style = await waitFor(() => {
            const found = within(menu())
                .getByRole('button', { name: /^Needs you/ })
                .querySelector('.count');
            expect(found).not.toBeNull();
            const read = styleOf(found!);
            expect(read.background).toBeDefined();
            return read;
        });
        // Each dark theme's tokens, read from the file: the one the system asks for sits under `@media`, which the
        // cascade reader leaves out. The run starts in ui/.
        const sheet = readFileSync('src/console/console.css', 'utf8').replace(/[/][*][^]*?[*][/]/g, '');
        const darkTokens = (head: string) => {
            const at = sheet.indexOf(head + ' {');
            expect(at, head).toBeGreaterThanOrEqual(0);
            const body = sheet.slice(sheet.indexOf('{', at) + 1, sheet.indexOf('}', at));
            return Object.fromEntries(
                [...body.matchAll(/(--[\w-]+)\s*:\s*([^;]+);/g)].map((each) => [each[1]!, each[2]!.trim()]),
            );
        };
        const system = darkTokens("    :root:not([data-theme='light']) .jc-console");
        const chosen = darkTokens(":root[data-theme='dark'] .jc-console");
        // The dark theme is the same whether the system or the person chose it, the strip's tokens included.
        expect(system).toEqual(chosen);
        const resolve = (value: string, dark: Record<string, string>): string => {
            const named = /^var\((--[\w-]+)\)$/.exec(value);
            return named ? resolve(dark[named[1]!] ?? tokenOf(named[1]!) ?? '', dark) : value;
        };
        const luminance = (hex: string) => {
            const six = hex.length === 4 ? [...hex.slice(1)].map((c) => c + c).join('') : hex.slice(1);
            const [r, g, b] = [0, 2, 4].map((at) => {
                const c = parseInt(six.slice(at, at + 2), 16) / 255;
                return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
            });
            return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!;
        };
        for (const [theme, dark] of [
            ['light', {}],
            ['dark', chosen],
        ] as const) {
            const ground = resolve(style.background!, dark);
            const figures = resolve(style.color!, dark);
            expect([ground, figures], theme).toEqual([
                expect.stringMatching(/^#([0-9a-f]{3}|[0-9a-f]{6})$/i),
                expect.stringMatching(/^#([0-9a-f]{3}|[0-9a-f]{6})$/i),
            ]);
            const [hi, lo] = [luminance(ground), luminance(figures)].sort((x, y) => y - x);
            expect((hi! + 0.05) / (lo! + 0.05), theme).toBeGreaterThanOrEqual(4.5);
        }
    });

    it('heads the sidebar with the mark and the wordmark at the brand’s height', async () => {
        renderConsole(stubDesktop(), 'live');
        await settled();
        // The sidebar is painted afresh as what it shows changes: each element is read once it has settled.
        const brand = document.querySelector<HTMLElement>('.jc-console .side .brand')!;
        expect(styleOf(brand)).toMatchObject({ padding: '18px 18px 12px' });
        expect(styleOf(brand.querySelector('.mark')!)).toMatchObject({ width: '20px', height: '20px' });
        expect(styleOf(brand.querySelector('.wordmark.light')!)).toMatchObject({ height: '19px' });
    });

    it('draws each plus as the header’s small bordered square, where the filter stays quiet', async () => {
        renderConsole(stubDesktop(), 'live');
        await settled();
        for (const each of [newAgent(), newChat()])
            expect(styleOf(each), each.getAttribute('aria-label') ?? '').toMatchObject({
                width: '16px',
                height: '16px',
                'border-radius': '5px',
                border: '1px solid color-mix(in srgb, var(--accent) var(--plus-edge), var(--side-bg))',
                background: 'color-mix(in srgb, var(--accent) var(--plus-tint), var(--side-bg))',
                color: 'var(--accent-text)',
            });
        // The tint is a percentage of the accent that each theme sets, and a hover or a disabled plus reads the same way,
        // so neither can be beaten by a theme's rest rule: hover is stronger than rest, and disabled has none.
        const root = styleOf(document.querySelector<HTMLElement>('.jc-console')!);
        expect([root['--plus-tint'], root['--plus-edge'], root['--plus-tint-hover']]).toEqual(['14%', '38%', '26%']);
        // Each dark theme (the one chosen and the system's) sets the three, stronger on hover than at rest; the stylesheet
        // is read as text because the harness reads no rule under @media or a :root selector.
        const text = readFileSync('src/console/console.css', 'utf8');
        for (const head of [":root[data-theme='dark'] .jc-console", ":root:not([data-theme='light']) .jc-console"]) {
            const body = ['--plus-tint: 20%;', '--plus-edge: 45%;', '--plus-tint-hover: 32%;'];
            expect(text.replace(/\s+/g, ' ').includes(`${head} { ${body.join(' ')} }`), head).toBe(true);
        }
        const rule = (selector: string) => styleOf({ matches: (each: string) => each === selector } as never);
        expect(rule('.jc-console .rbtn.plus:hover')).toMatchObject({
            background: 'color-mix(in srgb, var(--accent) var(--plus-tint-hover), var(--side-bg))',
            'border-color': 'var(--accent)',
        });
        expect(rule('.jc-console .rbtn.plus[disabled]')).toMatchObject({ background: 'none', color: 'var(--faint)' });
        // Neither is marked: a plus makes its kind, it brings no page forward.
        expect(newAgent().getAttribute('aria-current')).toBeNull();
        expect(newChat().getAttribute('aria-current')).toBeNull();
    });

    it('draws each plus at the filter’s size and weight, its cross on the square’s centre', async () => {
        renderConsole(stubDesktop(), 'live');
        await settled();
        const px = (value: string | null | undefined): number => Number(/^([\d.]+)(px)?$/.exec(value ?? '')?.[1]);
        const filter = document.querySelector<SVGElement>('.jc-console .recent .rbtn:not(.plus) svg')!;
        for (const button of [newAgent(), newChat()]) {
            const name = button.getAttribute('aria-label') ?? '';
            const box = styleOf(button);
            const glyph = button.querySelector<SVGElement>('svg')!;
            const drawn = styleOf(glyph);
            // The square: its border inside its size, no padding of the browser's own, its one child on both centres.
            expect(box, name).toMatchObject({
                'box-sizing': 'border-box',
                padding: '0',
                border: expect.stringMatching(/^1px solid /),
                display: 'flex',
                'align-items': 'center',
                'justify-content': 'center',
            });
            const side = px(box.width);
            expect(px(box.height), name).toBe(side);
            // The glyph is the size its markup says, which the stylesheet does not override.
            const size = px(glyph.getAttribute('width'));
            expect(px(glyph.getAttribute('height')), name).toBe(size);
            expect(drawn.width ?? glyph.getAttribute('width'), name).toBe(String(size));
            expect(drawn.height ?? glyph.getAttribute('height'), name).toBe(String(size));
            expect(drawn.flex, name).toBe('none');
            // The cross, on a 24-unit grid: two arms of the same length crossing at the grid's centre, so it is centred
            // in its icon, and the icon is centred in the square.
            expect(glyph.getAttribute('viewBox'), name).toBe('0 0 24 24');
            const arms = [...glyph.querySelectorAll('path')].map((each) => each.getAttribute('d')).join('');
            const [, x, y1, run, x1, y, across] = /^M(\d+) (\d+)v(\d+)M(\d+) (\d+)h(\d+)$/.exec(arms)!.map(Number);
            expect([x, y, y1! + run! / 2, x1! + across! / 2, run], name).toEqual([12, 12, 12, 12, across]);
            // The icon is the square's own size, so the two share one origin and one size and a scale's rounding moves
            // both alike. At 150% a button's own padding (1px 6px) and a 22px icon in a 20px square left the icon's origin
            // a half device pixel off the square's, which is what put the cross off the centre.
            expect(size, name).toBe(side);
            // Smaller than the 20px square and the 22px icon it replaced, and no larger than the filter's own button.
            expect(side, name).toBeLessThanOrEqual(16);
            // The margins keep the 20px square's place, 5px after the filter: the CHATS header keeps its height, the
            // filter does not move, and the square's right edge stays on the rows' right edge.
            const [top, right, bottom, left] = (box.margin ?? '').split(' ').map(px);
            expect([side + top! + bottom!, side + left! + right!, right], name).toEqual([20, 25, 0]);
            expect(size, name).toBeLessThan(22);
            // The stroke is the filter's in pixels: the filter's 2 units of 24 at its size, the plus's units at its size.
            const filterStroke = (2 * px(filter.getAttribute('width'))) / 24;
            const stroke = (Number(drawn['stroke-width'] ?? glyph.getAttribute('stroke-width')) * size) / 24;
            expect(stroke, name).toBeCloseTo(filterStroke, 3);
            // The cross spans what the filter's lines span: 14 units of the plus at its size, 16 of the filter's at 14.
            expect((run! * size) / 24, name).toBeCloseTo((16 * px(filter.getAttribute('width'))) / 24, 3);
        }
    });

    it('shows a row’s three dots on hover and on focus alone, over the row’s right end', async () => {
        renderConsole(stubDesktop(), 'live');
        await settled();
        const dots = document.querySelector<HTMLElement>('.jc-console .side .rdots');
        const rule = (selector: string) => styleOf({ matches: (each: string) => each === selector } as never);
        expect(dots === null || dots.closest('.rrow') !== null).toBe(true);
        expect(rule('.jc-console .rdots')).toMatchObject({ position: 'absolute', opacity: '0' });
        expect(rule('.jc-console .rrow:hover .rdots')).toMatchObject({ opacity: '1' });
        expect(rule('.jc-console .rrow:has(:focus-visible) .rdots')).toMatchObject({ opacity: '1' });
        // A row selected by a click keeps focus, which is not keyboard focus: :focus-within must not show the dots.
        expect(rule('.jc-console .rrow:focus-within .rdots').opacity).toBeUndefined();
        // :has() has a rule of its own, so an engine without it still shows the dots on hover and while the menu is open.
        expect(rule('.jc-console .rrow.menu-open .rdots')).toMatchObject({ opacity: '1' });
        // A row with no age keeps the dots' room, so they never cover an amber count; a busy plus looks off.
        expect(rule('.jc-console .recent-row .t:empty')).toMatchObject({ flex: 'none', width: '22px' });
        expect(rule('.jc-console .rbtn[disabled]')).toMatchObject({ color: 'var(--faint)', cursor: 'default' });
    });

    it('leaves the caret of a filter inside the console as it was: no border, no fill', () => {
        const { container } = render(
            <div className="jc-console">
                <Picker label="All campaigns" options={[{ value: null, label: 'All campaigns' }]} onPick={() => {}} />
            </div>,
        );
        const filter = styleOf(container.querySelector('.caret')!);
        expect(filter.border).toBe('0');
        expect(filter.background).toBe('none');
        expect(filter['border-radius']).toBeUndefined();
        expect(filter['box-shadow']).toBeUndefined();
    });

    it('heads AGENTS and CHATS quietly, scrolls the rows, and keeps Settings at the foot of the window', async () => {
        renderConsole(stubDesktop(), 'live');
        await waitFor(() => sections());
        const header = headerOf('Agents');
        expect(styleOf(header)).toMatchObject({
            padding: '14px 10px 4px',
            color: 'var(--faint)',
            'font-size': '13px',
            'font-weight': '400',
        });
        const body = document.querySelector<HTMLElement>('.jc-console .side .side-body')!;
        expect(styleOf(body)).toMatchObject({ display: 'flex', 'flex-direction': 'column', flex: '1' });
        const scroll = body.querySelector<HTMLElement>(':scope > .sscroll')!;
        expect(styleOf(scroll)).toMatchObject({ flex: '1', 'overflow-y': 'auto', padding: '0 8px 10px' });
        expect(scroll.contains(menu())).toBe(true);
        expect(scroll.contains(sections().agents)).toBe(true);
        expect(scroll.contains(sections().chats)).toBe(true);
        expect(body.lastElementChild?.classList.contains('sfoot')).toBe(true);
    });
});

describe('the sidebar in the Mac desktop’s window, which has no title bar', () => {
    const mac = () => Object.assign(stubDesktop(), { platform: 'darwin' as const });
    const band = () => document.querySelector<HTMLElement>('.jc-console > .title-drag');

    it('leaves the window’s buttons 26 px over the sidebar and drags the window by a 284 x 26 band there', async () => {
        renderConsole(mac(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const root = document.querySelector<HTMLElement>('.jc-console')!;
        expect(root.classList.contains('desktop-mac')).toBe(true);
        expect(styleOf(document.querySelector('.jc-console .side')!)).toMatchObject({ 'padding-top': '26px' });
        expect(band()).not.toBeNull();
        expect(band()!.getAttribute('aria-hidden')).toBe('true');
        expect(band()!.childElementCount).toBe(0);
        expect(styleOf(band()!)).toMatchObject({
            position: 'fixed',
            top: '0',
            left: '0',
            width: '284px',
            height: '26px',
            '-webkit-app-region': 'drag',
        });
        // The strip beside it is the rest of the window's drag region.
        expect(styleOf(screen.getByRole('region', { name: 'Mode bar' }))['-webkit-app-region']).toBe('drag');
    });

    it('keeps whatever floats over the drag regions out of them: menus, the palette and dialogs', async () => {
        renderConsole(mac(), 'demo');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        fireEvent.click(more());
        const floating = [
            side().getByRole('menu', { name: 'More' }),
            document.querySelector('.jc-console .menu-away')!,
        ];
        for (const each of floating) expect(styleOf(each)['-webkit-app-region'], each.className).toBe('no-drag');
        for (const name of ['palette-away', 'palette', 'overlay', 'dialog', 'act-dialog']) {
            const made = document.createElement('div');
            made.className = name;
            document.querySelector('.jc-console .area')!.append(made);
            expect(styleOf(made)['-webkit-app-region'], name).toBe('no-drag');
        }
    });

    it('draws no band on Windows or Linux, whose buttons stand over the strip', async () => {
        for (const platform of ['win32', 'linux'] as const) {
            renderConsole(Object.assign(stubDesktop(), { platform }), 'live');
            await screen.findByRole('heading', { name: 'Who do you want to reach?' });
            expect(document.querySelector('.jc-console')!.classList.contains('desktop-mac')).toBe(false);
            expect(band()).toBeNull();
            cleanup();
        }
    });
});

describe('the sidebar where the window is narrow', () => {
    it('puts the drawer away for an act of a row menu that shows something in the area, as the row itself does', async () => {
        const desktop = stubDesktop();
        desktop.keep({ id: 'conv_01JDKEPT0000000000000000M1', title: 'Mailboxes' });
        renderConsole(desktop);
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const aside = () => document.querySelector<HTMLElement>('.jc-console .side')!;
        fireEvent.click(screen.getByRole('button', { name: 'Sidebar' }));
        fireEvent.click(await waitFor(() => side().getByRole('button', { name: 'More for Mailboxes' })));
        const opened = await screen.findByRole('menu', { name: 'Mailboxes' });
        expect(aside().classList.contains('open')).toBe(true);
        fireEvent.click(within(opened).getByRole('menuitem', { name: 'Open' }));
        await waitFor(() => expect(aside().classList.contains('open')).toBe(false));
        await waitFor(() => expect(shown()).toBe('chat:conv_01JDKEPT0000000000000000M1'));
    });

    it('keeps the drawer open for a rename from a row menu, with the field in place in it and focused', async () => {
        const desktop = stubDesktop();
        desktop.keep({ id: 'conv_01JDKEPT0000000000000000M1', title: 'Mailboxes' });
        renderConsole(desktop);
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const aside = () => document.querySelector<HTMLElement>('.jc-console .side')!;
        fireEvent.click(screen.getByRole('button', { name: 'Sidebar' }));
        fireEvent.click(await waitFor(() => side().getByRole('button', { name: 'More for Mailboxes' })));
        const opened = await screen.findByRole('menu', { name: 'Mailboxes' });
        fireEvent.click(within(opened).getByRole('menuitem', { name: 'Rename conversation' }));
        const field = await waitFor(() => side().getByRole('textbox', { name: 'Conversation name' }));
        expect(aside().classList.contains('open')).toBe(true);
        expect(aside().contains(field)).toBe(true);
        expect(document.activeElement).toBe(field);
        // Escape in the field closes the field alone: the drawer stays open, with the focus back on the row.
        fireEvent.keyDown(field, { key: 'Escape' });
        await waitFor(() => expect(side().queryByRole('textbox')).toBeNull());
        expect(aside().classList.contains('open')).toBe(true);
        expect(document.activeElement).toBe(side().getByRole('button', { name: 'Mailboxes' }));
    });

    it('keeps the drawer open for a row menu its three dots open, and Escape gives the focus back inside it', async () => {
        renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const aside = () => document.querySelector<HTMLElement>('.jc-console .side')!;
        fireEvent.click(screen.getByRole('button', { name: 'Sidebar' }));
        const dots = await waitFor(() => side().getByRole('button', { name: 'More for Spring' }));
        fireEvent.click(dots);
        const opened = await screen.findByRole('menu', { name: 'Spring' });
        expect(aside().classList.contains('open')).toBe(true);
        expect(aside().contains(side().getByRole('button', { name: 'Spring' }))).toBe(true);
        fireEvent.keyDown(opened, { key: 'Escape' });
        await waitFor(() => expect(screen.queryByRole('menu', { name: 'Spring' })).toBeNull());
        expect(aside().classList.contains('open')).toBe(true);
        expect(aside().contains(document.activeElement)).toBe(true);
        expect(document.activeElement).toBe(side().getByRole('button', { name: 'More for Spring' }));
    });

    it("is brought over the area by the strip's button and put away by a choice in it or a tap beside it", async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const aside = () => document.querySelector<HTMLElement>('.jc-console .side')!;
        const button = () => screen.getByRole('button', { name: 'Sidebar' });
        expect(aside().classList.contains('open')).toBe(false);
        expect(button().getAttribute('aria-expanded')).toBe('false');
        expect(document.querySelector('.side-away')).toBeNull();
        fireEvent.click(button());
        expect(aside().classList.contains('open')).toBe(true);
        expect(button().getAttribute('aria-expanded')).toBe('true');
        fireEvent.click(document.querySelector('.side-away')!);
        expect(aside().classList.contains('open')).toBe(false);
        fireEvent.click(button());
        fireEvent.click(within(menu()).getByRole('button', { name: /^Needs you/ }));
        expect(aside().classList.contains('open')).toBe(false);
    });

    it('takes the focus when opened, makes the page behind unreachable, and Escape puts it away and gives the focus back', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const area = () => document.querySelector<HTMLElement>('.jc-console .mainc > .area')!;
        const button = screen.getByRole('button', { name: 'Sidebar' });
        expect(area().hasAttribute('inert')).toBe(false);
        fireEvent.click(button);
        expect(area().hasAttribute('inert')).toBe(true);
        expect(document.querySelector('.jc-console .side')!.contains(document.activeElement)).toBe(true);
        fireEvent.keyDown(window, { key: 'Escape' });
        expect(document.querySelector('.jc-console .side')!.classList.contains('open')).toBe(false);
        expect(area().hasAttribute('inert')).toBe(false);
        expect(document.activeElement).toBe(button);
    });

    it('leaves nothing standing when the window grows past the narrow edge with it open', async () => {
        const listeners = new Set<() => void>();
        const list = {
            matches: false,
            addEventListener: (_: string, fn: () => void) => listeners.add(fn),
            removeEventListener: (_: string, fn: () => void) => listeners.delete(fn),
        };
        const original = window.matchMedia;
        window.matchMedia = (() => list) as unknown as typeof window.matchMedia;
        try {
            renderConsole(stubDesktop(), 'live');
            await screen.findByRole('heading', { name: 'Who do you want to reach?' });
            fireEvent.click(screen.getByRole('button', { name: 'Sidebar' }));
            expect(document.querySelector('.jc-console .side')!.classList.contains('open')).toBe(true);
            flush(() => {
                list.matches = true;
                for (const fn of [...listeners]) fn();
            });
            expect(document.querySelector('.jc-console .side')!.classList.contains('open')).toBe(false);
            expect(document.querySelector('.jc-console .mainc > .area')!.hasAttribute('inert')).toBe(false);
        } finally {
            window.matchMedia = original;
        }
    });
});

describe('All agents under AGENTS', () => {
    it('keeps the focus when the sidebar is painted again, in the Demo', async () => {
        renderConsole();
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const all = () => within(sections().agents).getByRole('button', { name: 'All agents' });
        await waitFor(() => all());
        all().focus();
        flush(() => {
            clock.value += 60_000;
        });
        expect(document.activeElement).toBe(all());
    });
});

describe('the strip in the Windows and Linux desktop’s window, whose caption buttons stand over its right end', () => {
    const overlaid = ['win32', 'linux'] as const;
    const on = (platform: (typeof overlaid)[number]) => Object.assign(stubDesktop(), { platform });
    const strip = () => screen.getByRole('region', { name: 'Mode bar' });

    it('leaves the buttons’ width and the desktop’s band free at its right, read from the overlay’s own geometry', async () => {
        for (const platform of overlaid) {
            renderConsole(on(platform), 'live');
            await screen.findByRole('heading', { name: 'Who do you want to reach?' });
            const root = document.querySelector<HTMLElement>('.jc-console')!;
            expect(root.classList.contains('desktop-overlay'), platform).toBe(true);
            expect(root.classList.contains('desktop-mac')).toBe(false);
            // The free title bar area ends where the buttons begin; the desktop's band is 40 px left of them.
            expect(styleOf(strip())).toMatchObject({
                'padding-right':
                    'calc(12px + 40px + 100vw - env(titlebar-area-x, 0px) - env(titlebar-area-width, 100vw))',
                '-webkit-app-region': 'drag',
            });
            // Nothing is kept over the sidebar: the buttons are at the window's right, not its left.
            expect(styleOf(document.querySelector('.jc-console .side')!)['padding-top']).toBeUndefined();
            expect(document.querySelector('.jc-console > .title-drag')).toBeNull();
            cleanup();
        }
    });

    it('keeps Open in and the Demo | Live switch clickable inside the strip that drags the window', async () => {
        for (const platform of overlaid) {
            renderConsole(on(platform), 'demo');
            await waitFor(() => expect(strip()).not.toBeNull());
            const switches = within(strip()).getByRole('group', { name: 'Data' });
            expect(styleOf(switches)['-webkit-app-region'], platform).toBe('no-drag');
            for (const button of within(switches).getAllByRole('button'))
                expect(styleOf(button)['-webkit-app-region']).toBe('no-drag');
            const slot = strip().querySelector<HTMLElement>('[data-slot="open-in"]')!;
            const made = document.createElement('button');
            slot.append(made);
            expect(styleOf(made)['-webkit-app-region']).toBe('no-drag');
            cleanup();
        }
    });

    it('leaves nothing in the Mac’s window', async () => {
        renderConsole(Object.assign(stubDesktop(), { platform: 'darwin' as const }), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        expect(document.querySelector('.jc-console')!.classList.contains('desktop-overlay')).toBe(false);
    });
});

describe('Jason’s mark at the top of the sidebar', () => {
    /** The mark and the wordmark: one button, named for the page it leads to. */
    const brand = () => side().getByRole('button', { name: 'Start' });
    const box = () => screen.getByRole<HTMLTextAreaElement>('textbox', { name: 'Who do you want to reach?' });

    beforeEach(() => {
        startDraft.value = '';
    });

    it('shows Start again, with the words typed there and not sent, and leaves the Alpha badge out of the button', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        fireEvent.change(box(), { target: { value: 'CFOs of logistics firms in Ohio' } });
        fireEvent.click(within(menu()).getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(inFront()).toBe('Needs you'));
        fireEvent.click(brand());
        await waitFor(() => expect(shown()).toBe('start'));
        expect(box().value).toBe('CFOs of logistics firms in Ohio');
        // The button holds the mark and both wordmarks; the badge stands beside it, in the brand's strip.
        const button = brand();
        expect(button.getAttribute('type')).toBe('button');
        expect(button.querySelector('.mark')).not.toBeNull();
        expect(button.querySelector('.wordmark.light')).not.toBeNull();
        expect(button.querySelector('.wordmark.dark')).not.toBeNull();
        const alpha = document.querySelector<HTMLElement>('.jc-console .side .brand .alpha')!;
        expect(alpha.textContent).toBe('Alpha');
        expect(button.contains(alpha)).toBe(false);
        expect(alpha.closest('button')).toBeNull();
        expect(alpha.parentElement).toBe(button.parentElement);
        // Start has no row: nothing marks the mark as where the area stands.
        expect(button.hasAttribute('aria-current')).toBe(false);
    });

    it('closes nothing: a chat left is still drawn and in its row, and a page gives way to Start at the chat’s address', async () => {
        const desktop = stubDesktop();
        desktop.keep({ id: 'conv_01JDKEPT0000000000000000X2', title: 'Autumn' });
        renderConsole(desktop);
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const row = () => within(sections().chats).getByRole('button', { name: 'Autumn' });
        fireEvent.click(await waitFor(row));
        await waitFor(() => expect(shown()).toBe('chat:conv_01JDKEPT0000000000000000X2'));
        fireEvent.click(brand());
        await waitFor(() => expect(shown()).toBe('start'));
        // The chat is only not chosen: its pane is held as it was left, and its row is in CHATS, where it opens again.
        expect(
            document.querySelector('.area > .pane[data-pane="chat:conv_01JDKEPT0000000000000000X2"]'),
        ).not.toBeNull();
        fireEvent.click(row());
        await waitFor(() => expect(shown()).toBe('chat:conv_01JDKEPT0000000000000000X2'));
        expect(calls(desktop, 'chat.remove')).toEqual([]);
        expect(calls(desktop, 'chat.stop')).toEqual([]);
        fireEvent.click(side().getByRole('button', { name: 'Settings' }));
        await waitFor(() => expect(inFront()).toBe('page:settings'));
        fireEvent.click(brand());
        await waitFor(() => expect(shown()).toBe('start'));
        expect(route.value.screen).toBe('chat');
        // The Demo stays the Demo: the mark shows the Demo's own Start and asks the desktop for no other mode.
        expect(mode.value).toBe('demo');
        expect(calls(desktop, 'mode.set')).toEqual([]);
    });

    it('changes nothing at rest: no ground, border or padding of its own, the pointer and the focus ring the rows have, and no hover', async () => {
        renderConsole(stubDesktop(), 'live');
        await screen.findByRole('heading', { name: 'Who do you want to reach?' });
        const button = brand();
        expect(styleOf(button)).toMatchObject({
            display: 'flex',
            'align-items': 'center',
            gap: '6px',
            padding: '0',
            border: '0',
            background: 'none',
            cursor: 'pointer',
        });
        // The ring is the console's one, for every control; nothing takes it off the mark.
        expect(styleOf(button)['outline']).toBeUndefined();
        const css = readFileSync('src/console/console.css', 'utf8');
        expect(css).toContain(
            '.jc-console :focus-visible {\n    box-shadow: none;\n    outline: 2px solid var(--teal);',
        );
        const hovers = css
            .replace(/[/][*][^]*?[*][/]/g, '')
            .split('}')
            .map((rule) => rule.slice(0, rule.indexOf('{')))
            .filter((head) => head.includes('.brand') && /:hover|:active|aria-current/.test(head));
        expect(hovers).toEqual([]);
        // Where the Mac's window has its buttons, the band is the sidebar's top 26 px; the brand starts below it, so the
        // mark is in no drag region and needs no no-drag of its own.
        expect(styleOf(button)['-webkit-app-region']).toBeUndefined();
    });
});
