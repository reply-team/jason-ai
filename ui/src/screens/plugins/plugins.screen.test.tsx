import { readFileSync } from 'node:fs';
import { act as flush, cleanup, fireEvent, render, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../../api/session';
import { Console } from '../../console/console';
import { attention } from '../../console/needs';
import * as consoleCampaigns from '../../console/campaigns';
import { draftsHeld, hostHeld, listHeld, resetPluginsPage } from '../../console/plugins-page';
import { pluginRegistry } from '../../console/plugins-state';
import { chats, clock, lines, streamState, setup, setupError } from '../../console/state';
import { activatePlugins } from '../../platform/plugin';
import { mode } from '../../platform/mode';
import { browserPlugins } from '../../plugins';
import { route } from '../../router';
import { info, patchNotifications } from '../../shell/shell';
import * as classicCampaigns from '../campaigns/store';
import {
    chatDesktop,
    journalLine,
    stubCatalog,
    stubDesktop,
    stubStream,
    type StubDesktop,
    type StubStream,
} from '../../test/desktop';
import type { DesktopPluginCatalog } from '../../platform/desktop';
import { callsBeyondStart, FakeApi, matches, watch } from '../../test/fake-api';
import { fixtures, type FixtureName } from '../../test/fixtures';
import { when } from '../../time/format';
import { agentHeads } from '../../test/agent-head';

// The Plugins page against one recorded story (PluginsScreenExchangesTests): team-chat, a notification plugin named as a
// channel and granted nothing yet, beside crm-notes, a subscriber granted what it asks for, which the release publishes
// newer, and pager-push, which the release publishes and this installation has not installed. The runtime that recorded
// it says each plugin's settings (`config`) and writes a channel's tests, so the page draws the settings and the check
// it offers; neither stand-in declares a setting yet. One story answers as a runtime from before them, without `config`,
// which draws a placeholder in their place. The desktop's package acts and catalog reads are the stand-in's members of
// its seam (`setup.installPlugin` and the rest), answered as a test names in `pluginAnswers`, else as the CLI would. A
// second story is an installation Jason Desktop's old setup cards set up (DesktopCardSettingsTests): the four packages
// the release ships, read from the settings file those cards wrote.

const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();

beforeEach(() => {
    setup.value = null;
    setupError.value = null;
    chats.value = {};
    lines.value = [];
    // The tests under a clock of their own start at one moment: each finds the console's clock moved on by its own ticks.
    clock.value = 0;
    attention.loaded.value = false;
    attention.detail.value = null;
    attention.approvals.value = [];
    attention.questions.value = [];
    consoleCampaigns.campaigns.value = [];
    consoleCampaigns.read.value = false;
    classicCampaigns.shown.value = null;
    resetPluginsPage();
});

afterEach(() => cleanup());

function inDesktop(
    desktop: StubDesktop = chatDesktop(),
    story: 'plugins-page' | 'desktop-cards' | 'desktop-cards-unnamed' | 'settings' = 'plugins-page',
    before: (fake: FakeApi) => void = () => undefined,
): { fake: FakeApi; desktop: StubDesktop; stream: StubStream } {
    mode.value = 'live';
    const fake = new FakeApi()
        .answer('system.info', `system.info/${story}`)
        .answer('approval.list', 'approval.list/empty')
        .answer('decision.list', 'decision.list/empty')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
        .answer('plugin.list', `plugin.list/${story}`)
        .answer('route.list', 'route.list/empty')
        .answer('subscription.list', `subscription.list/${story}`)
        .answer('journal.list', `journal.list/${story}-tested`)
        .answer('ui.tokens', 'ui.tokens/two');
    // The list and a subscriber's own page read the newest run of each kind: crm-notes's three, none yet; History reads
    // a kind's runs whole.
    if (story === 'plugins-page')
        fake.answer(
            'subscription.runs',
            'subscription.runs/plugins-page-sent-latest',
            'subscription.runs/plugins-page-sent',
            'subscription.runs/plugins-page-reply',
            'subscription.runs/plugins-page-suppression',
        );
    before(fake);
    watch(agentHeads(fake));
    activatePlugins(browserPlugins);
    localStorage.clear();
    location.hash = '';
    route.value = { screen: 'attention' };
    session.clear();
    localStorage.setItem(
        'jason.ui.session',
        JSON.stringify({ token: 'tok', token_id: 'uit_1', actor_id: 'ada', instance_id: 'rt_1' }),
    );
    const stream = stubStream();
    render(<Console api={fake} desktop={desktop} stream={stream.stream} />);
    return { fake, desktop, stream };
}

const side = () => within(document.querySelector<HTMLElement>('.side')!);
const menu = () => side().getByRole('navigation', { name: 'Menu' });
const page = () => document.querySelector<HTMLElement>('.plugins-page')!;
const row = (name: string) =>
    within(page())
        .getAllByRole('listitem')
        .find((each) => each.querySelector('.pl-name')?.textContent === name)!;
/** The names of the list's rows, in the order drawn. */
const names = () =>
    [...page().querySelectorAll('.pl-row')].map((each) => each.querySelector('.pl-name')?.textContent ?? '');
/** The list's captions, in the order drawn. */
const groups = () => [...page().querySelectorAll('.pl-group')].map((each) => words(each));
/** A filter's box, by its label. */
const filter = (label: string) =>
    within(within(page()).getByRole('group', { name: 'Show plugins that are' })).getByRole<HTMLInputElement>(
        'checkbox',
        { name: new RegExp(`^${label} \\d+$`) },
    );
const search = () => within(page()).getByRole<HTMLInputElement>('searchbox', { name: 'Search plugins' });
const section = (name: string) => within(page()).getByRole('region', { name });

/** The Plugins row, once the console has read the plugins and drawn its number: the row is drawn again when it comes. */
const pluginsRow = () => within(menu()).getByRole('button', { name: /^Plugins/ });

/** The list, from the sidebar; its row is drawn again as the plugins are read, so it is pressed until the list shows. */
async function listShows(name: string): Promise<void> {
    await waitFor(() => {
        fireEvent.click(pluginsRow());
        expect(row(name)).toBeTruthy();
    });
}

async function openPlugins(): Promise<HTMLElement> {
    await listShows('Team chat');
    expect(within(page()).getByRole('heading', { name: 'Plugins', level: 1 })).toBeTruthy();
    return page();
}

/**
 * Opens a plugin's own page from its row; a row whose one act is Update (a working plugin the release publishes newer)
 * opens nothing, so its page is reached by its address, as Search and a link reach it.
 */
async function openPlugin(name: string, id?: string): Promise<HTMLElement> {
    await openPlugins();
    const opens = within(row(name)).queryByRole('button', { name: /^(Open|Set up|Fix)$/ });
    if (opens !== null) fireEvent.click(opens);
    else route.value = { screen: 'plugins', id: id! };
    await waitFor(() => expect(within(page()).getByRole('heading', { name, level: 1 })).toBeTruthy());
    return page();
}

/** Opens the journal's stream, once the console has asked for it. */
async function streamOpens(stream: StubStream): Promise<void> {
    await waitFor(() => {
        flush(() => stream.open());
        expect(streamState.value.status).toBe('open');
    });
}

describe('the sidebar', () => {
    it('has Plugins after Accounts, with the number of plugins that wait on the person', async () => {
        inDesktop();
        // Team chat, which needs setup, and CRM notes, working, which the release publishes newer.
        await waitFor(() =>
            expect(
                within(menu())
                    .getByRole('button', { name: /^Plugins/ })
                    .querySelector('.count')?.textContent,
            ).toBe('2'),
        );
        expect(pluginsRow().querySelector('.count')?.getAttribute('aria-label')).toBe('2 waiting on you');
        const names = within(menu())
            .getAllByRole('button')
            .map((each) => words(each).replace(/ \d+$/, ''));
        expect(names.slice(names.indexOf('Accounts'))).toEqual(['Accounts', 'Plugins']);
    });
});

describe('the list', () => {
    it('draws one list in groups: what needs the person, what has an update, what is not installed', async () => {
        inDesktop();
        await openPlugins();
        expect(words(page())).toContain(
            'What Jason is connected to. Set up, update, install or remove a plugin from here.',
        );
        expect(names()).toEqual(['Team chat', 'CRM notes', 'pager-push']);
        expect(groups()).toEqual(['Needs you', 'Update available', 'Not installed']);
        const chat = row('Team chat');
        expect(within(chat).getByText('Needs setup')).toBeTruthy();
        expect(words(chat.querySelector('.pl-kind')!)).toBe('Notifications');
        expect(words(chat)).toContain('Left to do: allow it to reach chat.example.org.');
        expect(within(chat).getByRole('button', { name: 'Set up' })).toBeTruthy();
        // A row that waits on the person and has an update offers Update beside its act; this one has none.
        expect(within(chat).queryByRole('button', { name: 'Update' })).toBeNull();
        expect(within(chat).getByRole('button', { name: 'Remove' })).toBeTruthy();
        const crm = row('CRM notes');
        expect(within(crm).getByText('Working')).toBeTruthy();
        expect(within(crm).getByText('Update 1.0.3')).toBeTruthy();
        expect(words(crm.querySelector('.pl-kind')!)).toBe('CRM and data');
        expect(words(crm)).toContain('Writes 3 kinds of facts. Nothing is waiting.');
        expect(
            within(crm)
                .getAllByRole('button')
                .map((each) => words(each)),
        ).toEqual(['CRM notes', 'Update', 'Remove']);
        const pager = row('pager-push');
        expect(words(pager)).toContain('In this version of Jason');
        expect(
            within(pager)
                .getAllByRole('button')
                .map((each) => words(each)),
        ).toEqual(['Install']);
        // The Installed heading's count went with the heading: the filters count instead.
        expect(words(page())).not.toMatch(/needs? you \d|\d needs? you/);
    });

    it('ticks every filter but Coming soon, each with its count, and narrows the list to the ticked ones', async () => {
        inDesktop();
        await openPlugins();
        expect(
            within(within(page()).getByRole('group', { name: 'Show plugins that are' }))
                .getAllByRole('checkbox')
                .map((each) => [words(each.closest('label')!), (each as HTMLInputElement).checked]),
        ).toEqual([
            ['Needs setup 1', true],
            ['Cannot deliver 0', true],
            ['Update available 1', true],
            ['Working 1', true],
            ['Not installed 1', true],
            // The stand-in's catalog says Salesforce is coming soon.
            ['Coming soon 1', false],
        ]);
        // CRM notes works and has an update: it stays while either is ticked.
        fireEvent.click(filter('Working'));
        expect(names()).toEqual(['Team chat', 'CRM notes', 'pager-push']);
        fireEvent.click(filter('Update available'));
        expect(names()).toEqual(['Team chat', 'pager-push']);
        fireEvent.click(filter('Needs setup'));
        fireEvent.click(filter('Not installed'));
        expect(names()).toEqual([]);
        expect(words(page())).toContain('No plugin matches the filters ticked.');
        fireEvent.click(filter('Update available'));
        expect(names()).toEqual(['CRM notes']);
        expect(groups()).toEqual(['Update available']);
    });

    it('says how many more are coming soon, and shows them when pressed, as their filter does', async () => {
        const desktop = chatDesktop();
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() => expect(words(page())).toContain('1 more is coming soon. Show them'));
        expect(names()).not.toContain('Salesforce');
        fireEvent.click(within(page()).getByRole('button', { name: 'Show them' }));
        expect(filter('Coming soon').checked).toBe(true);
        expect(names().at(-1)).toBe('Salesforce');
        expect(groups().at(-1)).toBe('Coming soon');
        const salesforce = row('Salesforce');
        expect(within(salesforce).getByText('Coming soon')).toBeTruthy();
        expect(within(salesforce).queryAllByRole('button')).toEqual([]);
        // Its description is read once it is shown, as the catalog's own list carries none.
        await waitFor(() => expect(words(row('Salesforce'))).toContain('Salesforce, as the catalog describes it.'));
        expect(words(page())).not.toContain('more is coming soon');
        // The choice is kept while the person stays in Plugins, and is the visit's: another screen and back, and Coming
        // soon is unticked again.
        fireEvent.click(within(row('Team chat')).getByRole('button', { name: 'Set up' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'Team chat', level: 1 })).toBeTruthy());
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(filter('Coming soon').checked).toBe(true));
        fireEvent.click(within(menu()).getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(document.querySelector('.plugins-page')).toBeNull());
        await listShows('Team chat');
        await waitFor(() => expect(filter('Coming soon').checked).toBe(false));
        // Kept in memory only: nothing of it is stored.
        for (const store of [localStorage, sessionStorage])
            expect(Object.keys(store).filter((key) => /plugin|filter|search/i.test(key))).toEqual([]);
    });

    it('narrows the list to the rows that hold every word typed, and says so where none does', async () => {
        const { fake } = inDesktop();
        await openPlugins();
        const asked = fake.calls.length;
        fireEvent.input(search(), { target: { value: 'CHAT' } });
        expect(names()).toEqual(['Team chat']);
        // The kind's word finds a row too, and two words must both be found.
        fireEvent.input(search(), { target: { value: 'crm data' } });
        expect(names()).toEqual(['CRM notes']);
        fireEvent.input(search(), { target: { value: 'push' } });
        expect(names()).toEqual(['pager-push']);
        fireEvent.input(search(), { target: { value: 'chat zendesk' } });
        expect(names()).toEqual([]);
        expect(words(page())).toContain('No plugin matches “chat zendesk”.');
        fireEvent.input(search(), { target: { value: '' } });
        expect(names()).toEqual(['Team chat', 'CRM notes', 'pager-push']);
        // Nothing is asked of the runtime while typing.
        expect(fake.calls.length).toBe(asked);
    });

    it('presses each act from a row: Set up opens the page, Update and Install ask the desktop, and the row says so', async () => {
        const desktop = chatDesktop();
        let installed: () => void = () => undefined;
        desktop.pluginAnswers.set('setup.installPlugin', {
            id: 'pager-push',
            version: '1.0.0',
            directory: '~/.jason/plugins/pager-push',
            digest: 'sha256:0000',
            files: 2,
            placed: 'new',
            load: 'activated',
        });
        const install = desktop.setup.installPlugin.bind(desktop.setup);
        desktop.setup.installPlugin = (id: string) =>
            new Promise((resolve) => (installed = () => resolve(install(id)))) as ReturnType<typeof install>;
        inDesktop(desktop);
        await openPlugins();
        fireEvent.click(within(row('pager-push')).getByRole('button', { name: 'Install' }));
        await waitFor(() => expect(words(row('pager-push'))).toContain('Installing…'));
        for (const each of [...within(page()).getAllByRole('button', { name: /^(Install|Update|Remove|Reload)$/ })])
            expect(each.hasAttribute('disabled'), words(each)).toBe(true);
        installed();
        await waitFor(() => expect(words(page())).toContain('Installed.'));
        fireEvent.click(within(row('CRM notes')).getByRole('button', { name: 'Update' }));
        await waitFor(() =>
            expect(
                desktop.calls.filter((each) => each.name === 'setup.updatePlugins').map((each) => each.args),
            ).toEqual([['crm-notes']]),
        );
        await waitFor(() => expect(words(page())).toContain('Updated.'));
        fireEvent.click(within(row('Team chat')).getByRole('button', { name: 'Set up' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'Team chat', level: 1 })).toBeTruthy());
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('CRM notes')).toBeTruthy());
        // The name of an installed plugin opens its page too.
        fireEvent.click(within(row('CRM notes')).getByRole('button', { name: 'CRM notes' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'CRM notes', level: 1 })).toBeTruthy());
    });

    it('removes a plugin from its row behind the same confirmation as its page, and stays on the list', async () => {
        const desktop = chatDesktop();
        inDesktop(desktop);
        await openPlugins();
        fireEvent.click(within(row('CRM notes')).getByRole('button', { name: 'Remove' }));
        const ask = within(row('CRM notes')).getByRole('group', { name: 'Remove CRM notes' });
        expect(words(ask)).toContain('Its settings and what you allowed it stay in Jason’s settings.');
        fireEvent.click(within(ask).getByRole('button', { name: 'Cancel' }));
        expect(within(page()).queryByRole('group', { name: 'Remove CRM notes' })).toBeNull();
        expect(desktop.calls.filter((each) => each.name === 'setup.removePlugin')).toEqual([]);
        fireEvent.click(within(row('CRM notes')).getByRole('button', { name: 'Remove' }));
        fireEvent.click(
            within(within(page()).getByRole('group', { name: 'Remove CRM notes' })).getByRole('button', {
                name: 'Remove',
            }),
        );
        await waitFor(() =>
            expect(desktop.calls.filter((each) => each.name === 'setup.removePlugin').map((each) => each.args)).toEqual(
                [['crm-notes']],
            ),
        );
        await waitFor(() => expect(words(page())).toContain('Removed. Its settings'));
        expect(route.value).toEqual({ screen: 'plugins' });
    });

    it('draws the main act of every row in one column at one width, Update and Remove each in a column after it', async () => {
        const desktop = chatDesktop();
        inDesktop(desktop);
        await openPlugins();
        fireEvent.click(filter('Coming soon'));
        // Every row has the same cells in the same order, an empty one where the row has no such act, so the main act's
        // column is the fourth in each: a coming-soon row leaves all three acts' cells empty.
        const cells = ['pl-who', 'pl-kind', 'pl-what', 'pl-act-main', 'pl-act-second', 'pl-act-remove'];
        for (const each of page().querySelectorAll('.pl-row'))
            expect(
                [...each.children].map((cell) => cell.classList[0]),
                words(each.querySelector('.pl-name')!),
            ).toEqual(cells);
        const acts = (name: string) =>
            [...row(name).querySelectorAll('.pl-act-main, .pl-act-second, .pl-act-remove')].map((cell) => words(cell));
        expect(acts('Team chat')).toEqual(['Set up', '', 'Remove']);
        expect(acts('CRM notes')).toEqual(['Update', '', 'Remove']);
        expect(acts('pager-push')).toEqual(['Install', '', '']);
        expect(acts('Salesforce')).toEqual(['', '', '']);
        // The layout is not drawn by the screen tests' DOM: the rules that hold it are read (plugins.css). One width for
        // the main act, its button filling it, and fixed columns after it, wide or narrow.
        const css = readFileSync('src/console/plugins.css', 'utf8');
        /** The body of the rule whose selector is exactly `.plugins-page <selector>`, in the sheet or in a part of it. */
        const rule = (selector: string, within = css) => {
            const at = within.indexOf(`.plugins-page ${selector} {`);
            return at === -1 ? '' : within.slice(at, within.indexOf('}', at));
        };
        expect(rule('.pl-row')).toMatch(/display: grid/);
        expect(rule('.pl-row')).toMatch(
            /grid-template-columns: minmax\(0, 1fr\) var\(--pl-kind\) var\(--pl-state\) var\(--pl-act\) var\(--pl-second\) var\(--pl-quiet\);/,
        );
        expect(rule('.pl-act-main .btn')).toMatch(/width: 100%/);
        expect(rule('.pl-act-main .btn')).toMatch(/justify-content: center/);
        // The kind stands on one line in a column wide enough for it.
        expect(rule('.pl-kind')).toMatch(/white-space: nowrap/);
        const narrow = css.slice(css.indexOf('@container plugins-list'));
        expect(rule('.pl-row', narrow)).toMatch(
            /grid-template-columns: var\(--pl-act\) var\(--pl-second\) var\(--pl-quiet\)/,
        );
        expect(rule('.pl-list')).toMatch(/container: plugins-list \/ inline-size/);
        // The fixed columns take 648 px with the row's mark, gaps and padding: below this width a row is stacked, so the
        // text beside them always has some 120 px.
        expect(narrow).toMatch(/^@container plugins-list \(max-width: 772px\)/);
        // In a narrow window the parts of a row's text go above the acts, which keep their columns; the tools and the
        // filters wrap.
        for (const part of ['.pl-who', '.pl-kind', '.pl-what']) expect(narrow).toContain(part);
        for (const selector of ['.pl-tools', '.pl-filterline', '.pl-filters'])
            expect(rule(selector), selector).toMatch(/flex-wrap: wrap/);
        expect(rule('.pl-row > .pl-confirm')).toMatch(/grid-column: 1 \/ -1/);
    });

    it('keeps the quiet Update’s column by the whole list, so a search or a filter that hides its row moves no button', async () => {
        inDesktop(chatDesktop(), 'plugins-page', (fake) =>
            fake
                .answerAnyRequest('plugin.list', 'plugin.list/reply-unavailable')
                .answerAnyRequest('system.info', 'system.info/released-plugin-behind'),
        );
        await listShows('Reply');
        const list = () => page().querySelector<HTMLElement>('.pl-list')!;
        const quiet = () => page().querySelectorAll('.pl-act-second .pl-quiet').length;
        // Unavailable, and published newer: Fix, with Update beside it.
        expect(quiet()).toBe(1);
        expect(list().hasAttribute('data-second')).toBe(true);
        fireEvent.input(search(), { target: { value: 'nothing like it' } });
        await waitFor(() => expect(quiet()).toBe(0));
        expect(list().hasAttribute('data-second')).toBe(true);
        fireEvent.input(search(), { target: { value: '' } });
        await waitFor(() => expect(quiet()).toBe(1));
        for (const label of ['Cannot deliver', 'Update available']) fireEvent.click(filter(label));
        await waitFor(() => expect(quiet()).toBe(0));
        expect(list().hasAttribute('data-second')).toBe(true);
    });

    it('keeps no column for the quiet Update where no row of the list has one', async () => {
        inDesktop();
        await openPlugins();
        expect(page().querySelector('.pl-list')!.hasAttribute('data-second')).toBe(false);
        const css = readFileSync('src/console/plugins.css', 'utf8');
        const at = css.indexOf('.pl-list:not([data-second]) .pl-row {');
        expect(at).toBeGreaterThan(-1);
        expect(css.slice(at, css.indexOf('}', at))).toContain('--pl-second: 0px');
    });

    it('keeps a row to its name, its description and one line under them, with the chips alone in their column', async () => {
        const desktop = chatDesktop();
        let installed: () => void = () => undefined;
        const install = desktop.setup.installPlugin.bind(desktop.setup);
        desktop.setup.installPlugin = (id: string) =>
            new Promise((resolve) => (installed = () => resolve(install(id)))) as ReturnType<typeof install>;
        inDesktop(desktop);
        await openPlugins();
        const chips = (name: string) => [...row(name).querySelector('.pl-what')!.children].map((each) => words(each));
        const under = (name: string) => {
            const lines = [...row(name).querySelectorAll<HTMLElement>('.pl-who .pl-line')];
            expect(lines, name).toHaveLength(1);
            // One line, cut where the row has no room: its whole text is its title.
            expect(lines[0]!.title).toBe(words(lines[0]!));
            return lines[0]!;
        };
        expect(chips('Team chat')).toEqual(['Needs setup']);
        expect(words(under('Team chat'))).toBe('Left to do: allow it to reach chat.example.org.');
        expect(under('Team chat').previousElementSibling?.className).toBe('pl-desc');
        expect(chips('CRM notes')).toEqual(['Working', 'Update 1.0.3']);
        expect(words(under('CRM notes'))).toBe('Writes 3 kinds of facts. Nothing is waiting.');
        expect(chips('pager-push')).toEqual([]);
        // Nothing at all in the cell, so a narrow window, which stacks the cells, keeps no line for it (`:empty`).
        expect(row('pager-push').querySelector('.pl-what')!.childNodes).toHaveLength(0);
        expect(words(under('pager-push'))).toBe('In this version of Jason');
        // While an act runs, the same line says so, so the row keeps its height.
        fireEvent.click(within(row('pager-push')).getByRole('button', { name: 'Install' }));
        await waitFor(() => expect(words(under('pager-push'))).toBe('Installing…'));
        expect(under('pager-push').getAttribute('role')).toBe('status');
        installed();
        await waitFor(() => expect(words(under('pager-push'))).toBe('In this version of Jason'));
        const css = readFileSync('src/console/plugins.css', 'utf8');
        const at = css.indexOf('.plugins-page .pl-who .pl-line {');
        expect(at).toBeGreaterThan(-1);
        for (const each of ['white-space: nowrap', 'overflow: hidden', 'text-overflow: ellipsis'])
            expect(css.slice(at, css.indexOf('}', at)), each).toContain(each);
    });

    it('says when the plugins were loaded and that the last reload was accepted, and reloads them', async () => {
        const { fake } = inDesktop();
        fake.answer('plugin.reload', 'plugin.reload/plugins-page');
        await openPlugins();
        expect(words(page())).toContain('2 plugins loaded');
        expect(words(page())).toContain('The last reload was accepted.');
        fireEvent.click(within(page()).getByRole('button', { name: 'Reload' }));
        await waitFor(() => expect(fake.sent('plugin.reload')).toEqual({}));
        await waitFor(() => expect(words(page())).toContain('Reloaded.'));
    });

    it('reads the plugins again after a refused reload, and says each reason in the header', async () => {
        const { fake } = inDesktop();
        fake.answer('plugin.reload', 'plugin.reload/plugins-page-refused').answerAnyRequest('plugin.list', () =>
            fake.sent('plugin.reload') === undefined ? 'plugin.list/plugins-page' : 'plugin.list/plugins-page-refused',
        );
        await openPlugins();
        const lists = callsBeyondStart(fake, 'plugin.list').length;
        fireEvent.click(within(page()).getByRole('button', { name: 'Reload' }));
        await waitFor(() => expect(callsBeyondStart(fake, 'plugin.list').length).toBeGreaterThan(lists));
        await waitFor(() => expect(words(page())).toContain('The last reload was refused'));
        expect(words(page())).not.toContain('The last reload was accepted.');
        const alerts = within(page())
            .getAllByRole('alert')
            .map((each) => words(each));
        expect(alerts.some((each) => each.includes("half-written: 'colour' is not a field"))).toBe(true);
        expect(alerts.some((each) => each.startsWith('The plugin reload was rejected'))).toBe(true);
    });

    it('says after a refused reload that the plugins loaded before it are in force, and after a start with none that nothing is loaded', async () => {
        const { fake } = inDesktop();
        fake.answer('plugin.list', 'plugin.list/plugins-page-refused');
        await openPlugins();
        const line = () =>
            within(page())
                .getAllByRole('alert')
                .map((each) => words(each))
                .find((each) => each.includes('was refused'));
        expect(line()).toMatch(
            /^2 plugins loaded .+\. The last reload was refused, so the plugins loaded before it are still the ones in force:/,
        );
        // A start that refuses one package loads none (PluginStartupTests): the recorded answer with its plugins gone.
        const registry = structuredClone(pluginRegistry.value!);
        registry.plugins = [];
        registry.snapshot.plugin_count = 0;
        registry.last_reload!.source = 'startup';
        flush(() => {
            pluginRegistry.value = registry;
        });
        await waitFor(() => expect(line()).toMatch(/^The last load was refused, and nothing is loaded:/));
        expect(line()).not.toContain('in force');
        expect(line()).toContain("half-written: 'colour' is not a field");
    });

    it('offers what the release publishes with the command, where an earlier desktop carries no package acts', async () => {
        const desktop = chatDesktop();
        for (const name of ['installPlugin', 'updatePlugins', 'removePlugin', 'pluginCatalog', 'pluginInfo'])
            Reflect.deleteProperty(desktop.setup, name);
        inDesktop(desktop);
        await openPlugins();
        const pager = row('pager-push');
        expect(words(pager)).toContain('From a terminal: jason plugin install pager-push');
        expect(within(pager).queryByRole('button', { name: 'Install' })).toBeNull();
        expect(within(page()).queryByRole('button', { name: /Update all/ })).toBeNull();
        // No desktop to remove a package or update one: Remove is not drawn, and CRM notes opens instead.
        expect(within(page()).queryByRole('button', { name: 'Remove' })).toBeNull();
        expect(within(row('CRM notes')).getByRole('button', { name: 'Open' })).toBeTruthy();
        expect(filter('Coming soon').checked).toBe(false);
    });
});

/** A catalog with the release's package, an installed one, one of another source, and seven coming soon. */
const catalogOf: DesktopPluginCatalog = {
    ...stubCatalog,
    plugins: [
        { id: 'pager-push', name: 'Pager push', state: 'ready', kind: 'notification', tags: [] },
        { id: 'crm-notes', name: 'CRM notes', state: 'ready', kind: 'crm', tags: [] },
        { id: 'outside-one', name: 'Outside one', state: 'ready', kind: 'crm', tags: [] },
        ...['Salesforce', 'Gmail', 'Outlook', 'Apollo', 'Google Sheets', 'Zendesk', 'Intercom'].map((name) => ({
            id: name.toLowerCase().replace(' ', '-'),
            name,
            state: 'coming_soon' as const,
            kind: 'crm',
            tags: [],
        })),
    ],
};

/** What `jason plugin info` prints for one package, as the desktop answers it. */
const infoOf = (id: string, name: string, description: string) => ({
    catalog: catalogOf.catalog,
    id,
    name,
    description,
    state: 'ready' as const,
    kind: 'notification',
    author: null,
    source_type: null,
    category: null,
    tags: [],
    version: '1.0.0',
    digest: 'sha256:0000',
    license: 'MIT',
    stars: null,
    repo: null,
    path: null,
    url: null,
    operations: [],
    capabilities: null,
    install_command: `jason plugin install ${id}`,
});

describe('the list, after its review', () => {
    it('draws a row’s description on one line, cut with an ellipsis, and keeps the whole text in its title', async () => {
        const long = `Sends Jason’s notifications as a push to a phone. ${'It carries a count and where to look. '.repeat(8)}`;
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', catalogOf);
        desktop.pluginAnswers.set('setup.pluginInfo', infoOf('pager-push', 'Pager push', long));
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() => expect(row('Pager push').querySelector('.pl-desc')).not.toBeNull());
        const desc = row('Pager push').querySelector<HTMLElement>('.pl-desc')!;
        expect(desc.getAttribute('title')).toBe(long);
        const css = readFileSync('src/console/plugins.css', 'utf8');
        const at = css.indexOf('.plugins-page .pl-desc {');
        const rule = css.slice(at, css.indexOf('}', at));
        expect(at).toBeGreaterThan(-1);
        for (const each of ['white-space: nowrap', 'overflow: hidden', 'text-overflow: ellipsis'])
            expect(rule, each).toContain(each);
    });

    it('keeps a plugin’s description on its row when it is removed from the list, also with the catalog unreadable', async () => {
        let removed = false;
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', {
            error: {
                code: 'plugin_catalog_unreachable',
                message: 'The plugin catalog could not be reached.',
                retryable: true,
            },
        });
        inDesktop(desktop, 'plugins-page', (fake) =>
            fake
                .answerAnyRequest('plugin.list', () =>
                    removed ? 'plugin.list/none' : 'plugin.list/card-accounts-reply',
                )
                .answerAnyRequest('system.info', () =>
                    removed ? 'system.info/released-plugin-not-installed' : 'system.info/released-plugin-current',
                ),
        );
        await listShows('Reply');
        const told = words(row('Reply').querySelector('.pl-desc')!);
        expect(told).toContain("Jason's canonical provider operations");
        fireEvent.click(within(row('Reply')).getByRole('button', { name: 'Remove' }));
        removed = true;
        fireEvent.click(
            within(within(page()).getByRole('group', { name: 'Remove Reply' })).getByRole('button', { name: 'Remove' }),
        );
        await waitFor(() => expect(groups()).toEqual(['Not installed']));
        const left = page().querySelector<HTMLElement>('.pl-row')!;
        expect(left.dataset['at']).toBe('not_installed');
        expect(words(left.querySelector('.pl-desc')!)).toBe(told);
        // It was known already: nothing is asked of the desktop for it.
        expect(desktop.calls.filter((each) => each.name === 'setup.pluginInfo')).toEqual([]);
    });

    it('describes a removed plugin as the catalog does once it is asked, at the next visit, and as its manifest did until then', async () => {
        let removed = false;
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', {
            ...catalogOf,
            plugins: [{ id: 'reply', name: 'Reply', state: 'ready', kind: 'provider', tags: [] }],
        });
        desktop.pluginAnswers.set('setup.pluginInfo', infoOf('reply', 'Reply', 'Reply, as the catalog describes it.'));
        inDesktop(desktop, 'plugins-page', (fake) =>
            fake
                .answerAnyRequest('plugin.list', () =>
                    removed ? 'plugin.list/none' : 'plugin.list/card-accounts-reply',
                )
                .answerAnyRequest('system.info', () =>
                    removed ? 'system.info/released-plugin-not-installed' : 'system.info/released-plugin-current',
                ),
        );
        await listShows('Reply');
        fireEvent.click(within(row('Reply')).getByRole('button', { name: 'Remove' }));
        removed = true;
        fireEvent.click(
            within(within(page()).getByRole('group', { name: 'Remove Reply' })).getByRole('button', { name: 'Remove' }),
        );
        await waitFor(() => expect(groups()).toEqual(['Not installed']));
        expect(words(row('Reply').querySelector('.pl-desc')!)).toContain("Jason's canonical provider operations");
        flush(() => void (route.value = { screen: 'attention' }));
        await waitFor(() => expect(document.querySelector('.plugins-page')).toBeNull());
        await listShows('Reply');
        await waitFor(() =>
            expect(words(row('Reply').querySelector('.pl-desc')!)).toBe('Reply, as the catalog describes it.'),
        );
        expect(desktop.calls.filter((each) => each.name === 'setup.pluginInfo').map((each) => each.args)).toEqual([
            ['reply'],
        ]);
    });

    it('describes what is not installed on a first visit, also where an act read the plugins again before the visit’s own read ended', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', catalogOf);
        desktop.pluginAnswers.set('setup.pluginInfo', infoOf('pager-push', 'Pager push', 'A push to your phone.'));
        const { fake } = inDesktop(desktop);
        await waitFor(() => expect(pluginsRow().querySelector('.count')).not.toBeNull());
        const answer = fake.hold('system.info');
        await openPlugins();
        fireEvent.click(within(row('CRM notes')).getByRole('button', { name: 'Remove' }));
        fireEvent.click(
            within(within(page()).getByRole('group', { name: 'Remove CRM notes' })).getByRole('button', {
                name: 'Remove',
            }),
        );
        // The removal read the plugins again while the visit's own read still waits for the runtime's report.
        await waitFor(() => expect(callsBeyondStart(fake, 'plugin.list')).toHaveLength(2));
        answer();
        await waitFor(() => expect(row('Pager push')).toBeTruthy());
        await waitFor(() => expect(words(row('Pager push'))).toContain('A push to your phone.'));
    });

    it('draws a package the catalog does not list by its id, with no line of description and nothing asked for one', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', {
            ...catalogOf,
            plugins: catalogOf.plugins.filter((each) => each.id !== 'pager-push'),
        });
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() => expect(words(page())).toContain('more are coming soon'));
        expect(row('pager-push').querySelector('.pl-desc')).toBeNull();
        expect(desktop.calls.filter((each) => each.name === 'setup.pluginInfo')).toEqual([]);
    });

    it('does not carry a Remove confirmation asked on a plugin’s page into the list', async () => {
        inDesktop(chatDesktop());
        await openPlugin('CRM notes', 'crm-notes');
        fireEvent.click(within(page()).getByRole('button', { name: 'Remove' }));
        expect(within(page()).getByRole('group', { name: 'Remove CRM notes' })).toBeTruthy();
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('CRM notes')).toBeTruthy());
        expect(within(page()).queryByRole('group', { name: 'Remove CRM notes' })).toBeNull();
    });

    it('asks the desktop for a description it refused once for the visit, not at every tick', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', catalogOf);
        desktop.pluginAnswers.set('setup.pluginInfo', {
            error: {
                code: 'plugin_catalog_unreachable',
                message: 'The plugin catalog could not be reached.',
                retryable: true,
            },
        });
        inDesktop(desktop);
        await openPlugins();
        const infoCalls = () => desktop.calls.filter((each) => each.name === 'setup.pluginInfo').length;
        await waitFor(() => expect(infoCalls()).toBe(1));
        fireEvent.click(filter('Coming soon'));
        await waitFor(() => expect(infoCalls()).toBe(8));
        fireEvent.click(filter('Coming soon'));
        fireEvent.click(filter('Coming soon'));
        fireEvent.click(within(page()).queryByRole('button', { name: 'Show them' }) ?? filter('Coming soon'));
        for (let each = 0; each < 5; each++) await flush(async () => undefined);
        expect(infoCalls()).toBe(8);
    });

    it('keeps the filters ticked and the search typed while the person stays inside Plugins, by the crumb, the sidebar and Back', async () => {
        inDesktop(chatDesktop());
        await openPlugins();
        for (const each of ['Cannot deliver', 'Update available', 'Working', 'Not installed'])
            fireEvent.click(filter(each));
        fireEvent.input(search(), { target: { value: 'chat' } });
        expect(names()).toEqual(['Team chat']);
        const kept = () => {
            expect(
                within(within(page()).getByRole('group', { name: 'Show plugins that are' }))
                    .getAllByRole('checkbox')
                    .filter((each) => (each as HTMLInputElement).checked)
                    .map((each) => words(each.closest('label')!)),
            ).toEqual(['Needs setup 1']);
            expect(search().value).toBe('chat');
            expect(names()).toEqual(['Team chat']);
        };
        // Set up opens the plugin's page; the crumb comes back.
        fireEvent.click(within(row('Team chat')).getByRole('button', { name: 'Set up' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'Team chat', level: 1 })).toBeTruthy());
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('Team chat')).toBeTruthy());
        kept();
        // The sidebar's Plugins, from a plugin's page.
        fireEvent.click(within(row('Team chat')).getByRole('button', { name: 'Set up' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'Team chat', level: 1 })).toBeTruthy());
        fireEvent.click(pluginsRow());
        await waitFor(() => expect(row('Team chat')).toBeTruthy());
        kept();
        // The browser's Back, from a plugin's page.
        fireEvent.click(within(row('Team chat')).getByRole('button', { name: 'Set up' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'Team chat', level: 1 })).toBeTruthy());
        flush(() => void (route.value = { screen: 'plugins' }));
        await waitFor(() => expect(row('Team chat')).toBeTruthy());
        kept();
        // Another screen of the console ends it.
        fireEvent.click(within(menu()).getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(document.querySelector('.plugins-page')).toBeNull());
        await listShows('Team chat');
        expect(search().value).toBe('');
        expect(filter('Working').checked).toBe(true);
    });

    it('holds neither the search nor the filters once the screen is taken off', async () => {
        inDesktop(chatDesktop());
        await openPlugins();
        expect(listHeld()).toBe(false);
        fireEvent.input(search(), { target: { value: 'chat' } });
        fireEvent.click(filter('Working'));
        expect(listHeld()).toBe(true);
        flush(() => void (session.token.value = null));
        expect(document.querySelector('.plugins-page')).toBeNull();
        expect(listHeld()).toBe(false);
    });

    it('says a coming-soon plugin matches the search where Coming soon is unticked, and counts only those that match', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', {
            ...catalogOf,
            plugins: catalogOf.plugins.map((each) =>
                each.id === 'salesforce' || each.id === 'apollo' ? { ...each, tags: ['sales'] } : each,
            ),
        });
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() => expect(words(page())).toContain('7 more are coming soon. Show them'));
        fireEvent.input(search(), { target: { value: 'gmail' } });
        expect(names()).toEqual([]);
        expect(words(page())).toContain('1 coming-soon plugin matches. Show them');
        expect(words(page())).not.toContain('No plugin matches');
        fireEvent.input(search(), { target: { value: 'sales' } });
        expect(words(page())).toContain('2 coming-soon plugins match. Show them');
        // A match among what is shown: the quiet line counts the hidden rows that match, not all seven.
        fireEvent.input(search(), { target: { value: 'pager' } });
        expect(names()).toEqual(['Pager push']);
        expect(words(page())).not.toContain('coming soon');
        fireEvent.input(search(), { target: { value: 'nothing-of-this-name' } });
        expect(words(page())).toContain('No plugin matches “nothing-of-this-name”.');
        // Shown, they are drawn as their filter draws them.
        fireEvent.input(search(), { target: { value: 'gmail' } });
        fireEvent.click(within(page()).getByRole('button', { name: 'Show them' }));
        expect(names()).toEqual(['Gmail']);
    });

    it('says no plugin is installed where there is nothing installed, nothing in the release and no catalog', async () => {
        const desktop = stubDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', { ...stubCatalog, plugins: [] });
        inDesktop(desktop, 'desktop-cards-unnamed', (fake) => fake.answer('plugin.list', 'plugin.list/none'));
        await waitFor(() => {
            fireEvent.click(pluginsRow());
            expect(page()).not.toBeNull();
            expect(words(page())).toContain('No plugin is installed.');
        });
        expect(words(page())).not.toContain('No plugin matches');
    });
});

describe('the package acts and the catalog, by the desktop', () => {
    it('offers Install only for what the release publishes, with the catalog’s description, and counts what is coming', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', catalogOf);
        desktop.pluginAnswers.set('setup.pluginInfo', {
            catalog: catalogOf.catalog,
            id: 'pager-push',
            name: 'Pager push',
            description: 'Jason’s notifications as a push to your phone.',
            state: 'ready',
            kind: 'notification',
            author: null,
            source_type: null,
            category: null,
            tags: [],
            version: '1.0.0',
            digest: 'sha256:0000',
            license: 'MIT',
            stars: null,
            repo: null,
            path: null,
            url: null,
            operations: [],
            capabilities: null,
            install_command: 'jason plugin install pager-push',
        });
        const { fake } = inDesktop(desktop);
        await openPlugins();
        await waitFor(() =>
            expect(words(row('Pager push'))).toContain('Jason’s notifications as a push to your phone.'),
        );
        expect(words(row('Pager push').querySelector('.pl-kind')!)).toBe('Notifications');
        expect(within(page()).getAllByRole('button', { name: 'Install' })).toHaveLength(1);
        expect(names()).toEqual(['Team chat', 'CRM notes', 'Pager push']);
        expect(words(page())).toContain('7 more are coming soon. Show them');
        // Only what is shown is described: what is coming is read once Coming soon is ticked.
        expect(desktop.calls.filter((each) => each.name === 'setup.pluginInfo').map((each) => each.args)).toEqual([
            ['pager-push'],
        ]);
        fireEvent.click(filter('Coming soon'));
        expect(names().slice(3)).toEqual([
            'Salesforce',
            'Gmail',
            'Outlook',
            'Apollo',
            'Google Sheets',
            'Zendesk',
            'Intercom',
        ]);
        // A package of the catalog this release does not publish is not in the list.
        expect(names()).not.toContain('Outside one');
        await waitFor(() => expect(desktop.calls.filter((each) => each.name === 'setup.pluginInfo')).toHaveLength(8));

        const lists = callsBeyondStart(fake, 'plugin.list').length;
        fireEvent.click(within(row('Pager push')).getByRole('button', { name: 'Install' }));
        await waitFor(() =>
            expect(
                desktop.calls.filter((each) => each.name === 'setup.installPlugin').map((each) => each.args),
            ).toEqual([['pager-push']]),
        );
        await waitFor(() => expect(callsBeyondStart(fake, 'plugin.list').length).toBeGreaterThan(lists));
        await waitFor(() => expect(words(page())).toContain('Installed.'));
        await waitFor(() =>
            expect(desktop.calls.filter((each) => each.name === 'setup.pluginCatalog')).toHaveLength(2),
        );
        expect(within(page()).getByRole('button', { name: 'Update all (1)' })).toBeTruthy();
    });

    it('does not say coming soon of a package the page lists as installed or offers to install', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', {
            ...catalogOf,
            plugins: [
                ...catalogOf.plugins.filter((each) => each.state === 'ready'),
                { id: 'crm-notes', name: 'CRM notes', state: 'coming_soon', kind: 'crm', tags: [] },
                { id: 'pager-push', name: 'Pager push', state: 'coming_soon', kind: 'notification', tags: [] },
                { id: 'salesforce', name: 'Salesforce', state: 'coming_soon', kind: 'crm', tags: [] },
            ],
        });
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() => expect(words(page())).toContain('1 more is coming soon.'));
        fireEvent.click(filter('Coming soon'));
        expect(names()).toEqual(['Team chat', 'CRM notes', 'Pager push', 'Salesforce']);
        expect(groups()).toEqual(['Needs you', 'Update available', 'Not installed', 'Coming soon']);
    });

    it('draws the list with a quiet line where the catalog cannot be read', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', {
            error: {
                code: 'plugin_catalog_unreachable',
                message: 'The plugin catalog could not be reached.',
                retryable: true,
            },
        });
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() =>
            expect(words(page())).toContain(
                'The plugin catalog could not be read just now: The plugin catalog could not be reached.',
            ),
        );
        // What is installed and what the release publishes are still drawn, by the release's id; nothing is coming.
        expect(names()).toEqual(['Team chat', 'CRM notes', 'pager-push']);
        expect(within(row('pager-push')).getByRole('button', { name: 'Install' })).toBeTruthy();
        expect(words(row('CRM notes'))).toContain('Working');
        expect(filter('Coming soon').checked).toBe(false);
        fireEvent.click(filter('Coming soon'));
        expect(names()).toEqual(['Team chat', 'CRM notes', 'pager-push']);
        expect(words(page())).not.toContain('coming soon.');
    });

    it('says a refusal the command printed in its own words', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', catalogOf);
        desktop.pluginAnswers.set('setup.installPlugin', {
            error: {
                code: 'plugin_not_published',
                message: 'This release does not publish pager-push.',
                retryable: false,
            },
        });
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() => expect(row('Pager push')).toBeTruthy());
        fireEvent.click(within(row('Pager push')).getByRole('button', { name: 'Install' }));
        await waitFor(() => expect(words(page())).toContain('This release does not publish pager-push.'));
        expect(words(page())).not.toContain('Installed.');
    });

    it('says a package placed while Jason was not running is loaded at its next start', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', catalogOf);
        desktop.pluginAnswers.set('setup.installPlugin', {
            id: 'pager-push',
            version: '1.0.0',
            directory: '~/.jason/plugins/pager-push',
            digest: 'sha256:0000',
            files: 2,
            placed: 'new',
            load: 'at_next_start',
        });
        inDesktop(desktop);
        await openPlugins();
        await waitFor(() => expect(row('Pager push')).toBeTruthy());
        fireEvent.click(within(row('Pager push')).getByRole('button', { name: 'Install' }));
        await waitFor(() =>
            expect(words(page())).toContain(
                'Installed. Jason was not running: it loads the plugins when it next starts.',
            ),
        );
    });

    it('says a package the update could not bring as a failure, never as updated', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.updatePlugins', {
            release: '0.52.5',
            plugins: [
                {
                    id: 'crm-notes',
                    installed: '1.0.2',
                    published: '1.0.3',
                    state: 'failed',
                    reason: 'the download failed',
                },
            ],
        });
        inDesktop(desktop);
        await openPlugins();
        fireEvent.click(within(page()).getByRole('button', { name: 'Update all (1)' }));
        await waitFor(() => expect(words(page())).toContain('Not updated: crm-notes (the download failed).'));
        expect(words(page())).not.toContain('Updated.');
        expect(desktop.calls.filter((each) => each.name === 'setup.updatePlugins').map((each) => each.args)).toEqual([
            [],
        ]);
    });

    it('says a removal that took the package off as removed, with the runtime’s refusal of the reload beside it', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.removePlugin', {
            id: 'crm-notes',
            directory: '~/.jason/plugins/crm-notes',
            removed: true,
            load: 'rejected',
            error: { code: 'plugin_reload_rejected', message: 'A route names crm-notes.', retryable: false },
        });
        inDesktop(desktop);
        await openPlugin('CRM notes', 'crm-notes');
        fireEvent.click(within(page()).getByRole('button', { name: 'Remove' }));
        const ask = within(page()).getByRole('group', { name: 'Remove CRM notes' });
        fireEvent.click(within(ask).getByRole('button', { name: 'Remove' }));
        await waitFor(() => expect(words(page())).toContain('Removed. Its settings'));
        expect(words(page())).toContain(
            'The runtime did not take the change, so it keeps the plugins it had: A route names crm-notes.',
        );
        expect(route.value).toEqual({ screen: 'plugins' });
    });
});

describe('a plugin that needs setup', () => {
    it('lists what it asks for as sentences, and allows a host and takes it back', async () => {
        const { fake, desktop } = inDesktop();
        fake.answer('plugin.grant', 'plugin.grant/plugins-page-chat-host').answer(
            'plugin.revoke',
            'plugin.revoke/plugins-page-chat-host',
        );
        await openPlugin('Team chat');
        expect(route.value).toEqual({ screen: 'plugins', id: 'team-chat' });
        const access = section('Access');
        const host = within(access)
            .getAllByRole('group')
            .find((each) => words(each).includes('Reach the site chat.example.org'))!;
        expect(within(host).getByText('Not allowed')).toBeTruthy();
        const variable = within(access)
            .getAllByRole('group')
            .find((each) => words(each).includes('TEAM_CHAT_WEBHOOK_ID'))!;
        expect(words(variable)).toContain('Optional');
        fireEvent.click(within(host).getByRole('button', { name: 'Allow' }));
        await waitFor(() =>
            expect(fake.sent('plugin.grant')).toEqual({
                plugin_id: 'team-chat',
                capability: 'http',
                entry: 'chat.example.org',
            }),
        );
        await waitFor(() => expect(within(section('Access')).getAllByText('Allowed').length).toBe(1));
        const allowed = within(section('Access'))
            .getAllByRole('group')
            .find((each) => words(each).includes('Reach the site chat.example.org'))!;
        fireEvent.click(within(allowed).getByRole('button', { name: 'Take back' }));
        await waitFor(() => expect(fake.sent('plugin.revoke')).toEqual(fake.sent('plugin.grant')));
        await waitFor(() => expect(within(section('Access')).queryAllByText('Allowed')).toEqual([]));
        // A grant reads neither the plugins again, since its answer is the registry, nor the catalog.
        expect(desktop.calls.filter((each) => each.name === 'setup.pluginCatalog')).toHaveLength(1);
    });

    it('switches its notifications off and on, says it lists no settings, and offers a test nothing has sent yet', async () => {
        const { fake } = inDesktop();
        fake.answer('notification.disable', 'notification.disable/plugins-page-chat').answer(
            'notification.enable',
            'notification.enable/plugins-page-chat',
        );
        await openPlugin('Team chat');
        const notifications = () => section('Notifications to Team chat');
        const flip = () => within(notifications()).getByRole('switch');
        expect(flip().getAttribute('aria-checked')).toBe('true');
        fireEvent.click(flip());
        await waitFor(() => expect(fake.sent('notification.disable')).toEqual({ channel: 'team-chat' }));
        await waitFor(() => expect(flip().getAttribute('aria-checked')).toBe('false'));
        fireEvent.click(flip());
        await waitFor(() => expect(fake.sent('notification.enable')).toEqual({ channel: 'team-chat' }));
        await waitFor(() => expect(flip().getAttribute('aria-checked')).toBe('true'));
        expect(fake.sent('journal.list')).toEqual({ kind: 'notification_tested', limit: 50 });
        expect(words(section('Check'))).toContain('Nothing sent yet.');
        expect(within(section('Check')).getByRole('button', { name: 'Send a test' }).hasAttribute('disabled')).toBe(
            false,
        );
        expect(words(section('Settings'))).toContain(
            'Team chat does not list its settings. Its guide says which to write in Jason’s settings file.',
        );
        expect(within(page()).queryByRole('region', { name: 'Options' })).toBeNull();
        expect(page().querySelector('[data-placeholder]')).toBeNull();
    });
});

describe('a runtime from before a plugin’s settings', () => {
    it('draws a placeholder where the settings, the options and the test stand, and reads no test', async () => {
        const { fake } = inDesktop();
        fake.answerWithout('plugin.list', 'plugin.list/plugins-page', 'config');
        await openPlugin('Team chat');
        expect(words(section('Check'))).toContain('Nothing sent yet.');
        expect(page().querySelector('[data-placeholder="test-message"]')).not.toBeNull();
        expect(page().querySelector('[data-placeholder="settings"]')).not.toBeNull();
        expect(within(section('Options')).getByText(/does not yet list the options Team chat offers/)).toBeTruthy();
        expect(within(section('Check')).queryByRole('button', { name: 'Send a test' })).toBeNull();
        expect(fake.calls.filter((each) => each.operation === 'journal.list')).toEqual([]);
    });
});

describe('an installation the old desktop cards set up', () => {
    // Up to 0.52 Jason Desktop's Connect cards wrote Slack's, Telegram's and ntfy's token, channel and host, and the journal
    // forwarder's receiver and its host, into the settings file; they never granted the forwarder a journal kind. The page
    // reads that file's installation as the runtime answers it: the three channels as working, the forwarder as waiting on
    // its kinds alone.
    it('reads Slack, Telegram and ntfy as working, and the journal forwarder as needing only its journal kinds', async () => {
        inDesktop(chatDesktop(), 'desktop-cards');
        await listShows('Journal forwarder');
        const items = within(page())
            .getAllByRole('listitem')
            .map((each) => each.querySelector('.pl-name')?.textContent);
        expect(items).toEqual(['Journal forwarder', 'ntfy', 'Slack', 'Telegram']);
        for (const name of ['ntfy', 'Slack', 'Telegram']) {
            expect(within(row(name)).getByText('Working'), name).toBeTruthy();
            expect(words(row(name)), name).not.toContain('Left to do');
        }
        const forwarder = row('Journal forwarder');
        expect(within(forwarder).getByText('Needs setup')).toBeTruthy();
        // One thing left to do, and only that: no setting, no host and no channel.
        expect(words(forwarder.querySelector('.pl-who .pl-line')!)).toMatch(
            /^Left to do: allow it to be told the \d+ kinds of facts it asks for\.$/,
        );
        // The forwarder alone waits: the release publishes none of the four, so none is counted for an update.
        expect(groups()).toEqual(['Needs you', 'Installed']);
        expect(pluginsRow().querySelector('.count')?.textContent).toBe('1');
    });

    it('links a plugin that takes no settings to its guide, in that step as in the header', async () => {
        inDesktop(chatDesktop(), 'desktop-cards');
        await listShows('ntfy');
        fireEvent.click(within(row('ntfy')).getByRole('button', { name: 'Open' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'ntfy', level: 1 })).toBeTruthy());
        const settings = section('Settings');
        expect(words(settings)).toContain('ntfy takes no settings.');
        const guide = 'https://github.com/reply-team/jason-ai/tree/main/plugins/ntfy';
        expect(within(settings).getByRole('link', { name: 'Read the guide' }).getAttribute('href')).toBe(guide);
        expect(
            within(page().querySelector<HTMLElement>('.pl-head')!)
                .getByRole('link', { name: 'Read the guide' })
                .getAttribute('href'),
        ).toBe(guide);
    });
});

describe('a named channel changed from its page', () => {
    // Slack as the old desktop cards named it. The runtime never answers what a binding holds, so the fields open empty.
    const form = () => section('Notifications to Slack');
    const button = (name: string) => within(form()).queryByRole('button', { name });
    const field = () => within(form()).getByLabelText<HTMLInputElement>('Channel (required)');
    const calls = (fake: FakeApi) => fake.calls.filter((each) => each.operation.startsWith('notification.'));

    async function openChange(): Promise<FakeApi> {
        const { fake } = inDesktop(chatDesktop(), 'desktop-cards');
        await listShows('Slack');
        fireEvent.click(within(row('Slack')).getByRole('button', { name: 'Open' }));
        await waitFor(() => expect(button('Change')).toBeTruthy());
        expect(form().querySelector('[data-binding]')).toBeNull();
        fireEvent.click(button('Change')!);
        await waitFor(() => expect(field()).toBeTruthy());
        return fake;
    }

    it('opens the fields empty, says they replace what is set whole, and names the channel again', async () => {
        const fake = await openChange();
        fake.answer('notification.name', 'notification.name/desktop-cards-unnamed-slack');
        expect(field().value).toBe('');
        expect(words(form())).toContain(
            'replaces what the channel is set to now, whole: a field left empty is not kept',
        );
        expect(button('Change')).toBeNull();
        // A test would go where the channel is set to now, not to what is being typed, so it waits for the form.
        const test = () => within(section('Check')).getByRole('button', { name: 'Send a test' });
        expect(test().hasAttribute('disabled')).toBe(true);
        fireEvent.input(field(), { target: { value: '#sales' } });
        fireEvent.click(button('Save')!);
        await waitFor(() =>
            expect(words(page())).toContain('The channel is changed. Send a test to see that it arrives there.'),
        );
        expect(test().hasAttribute('disabled')).toBe(false);
        // One act and no other: the switch is not asked for, so it stands as it stood.
        expect(calls(fake).map((each) => [each.operation, each.body])).toEqual([
            ['notification.name', { channel: 'slack', binding: { channel: '#sales' } }],
        ]);
        expect(form().querySelector('[data-binding]')).toBeNull();
        expect(within(form()).getByRole('switch').getAttribute('aria-checked')).toBe('true');
        fireEvent.click(button('Change')!);
        await waitFor(() => expect(field().value).toBe(''));
    });

    it('does not say Set up of a channel turned off whose binding it does not take', async () => {
        inDesktop(chatDesktop(), 'desktop-cards');
        await listShows('Slack');
        const line = () => words(row('Slack').querySelector('.pl-who .pl-line')!);
        // The recorded report, with Slack's channel turned off and, as the runtime says of a binding it refuses, not ready.
        const report = (over: object) =>
            flush(() => {
                const now = info.value!.notifications!;
                patchNotifications({
                    ...now,
                    channels: now.channels.map((each) => (each.channel === 'slack' ? { ...each, ...over } : each)),
                });
            });
        report({ on: false });
        await waitFor(() => expect(line()).toBe('Set up, and switched off.'));
        report({ readiness: 'binding_invalid', readiness_detail: '/channel required' });
        await waitFor(() =>
            expect(line()).toBe('Switched off, and its channel is named in a way it does not take: /channel required'),
        );
        expect(within(row('Slack')).getByText('Off')).toBeTruthy();
    });

    it('asks nothing on Cancel, and forgets what was typed', async () => {
        const fake = await openChange();
        fireEvent.input(field(), { target: { value: '#sales' } });
        fireEvent.click(button('Cancel')!);
        await waitFor(() => expect(button('Change')).toBeTruthy());
        expect(form().querySelector('[data-binding]')).toBeNull();
        expect(draftsHeld()).toBe(0);
        expect(calls(fake)).toEqual([]);
        fireEvent.click(button('Change')!);
        await waitFor(() => expect(field().value).toBe(''));
    });

    it('keeps the form open with what was typed where the runtime refuses it, and closes it with the visit', async () => {
        const fake = await openChange();
        fake.answerAnyRequest('notification.name', 'notification.name/binding-invalid');
        fireEvent.input(field(), { target: { value: 'not a channel' } });
        fireEvent.click(button('Save')!);
        const { message } = (fixtures['notification.name/binding-invalid'].response as { error: { message: string } })
            .error;
        await waitFor(() => expect(words(within(page()).getByRole('alert'))).toContain(message));
        expect(field().value).toBe('not a channel');
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('Slack')).toBeTruthy());
        fireEvent.click(within(row('Slack')).getByRole('button', { name: 'Open' }));
        await waitFor(() => expect(button('Change')).toBeTruthy());
        expect(form().querySelector('[data-binding]')).toBeNull();
    });
});

describe('an installation the old desktop cards set up, with Slack named as no channel', () => {
    // The same file with Slack's channel taken out (DesktopCardSettingsTests): Slack placed and given its token, never
    // named as a channel, beside the journal forwarder and its three settings.
    const story = () => inDesktop(chatDesktop(), 'desktop-cards-unnamed');

    async function openOwn(name: string, id: string): Promise<void> {
        await listShows(name);
        flush(() => void (route.value = { screen: 'plugins', id }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name, level: 1 })).toBeTruthy());
    }

    it('names Slack as a channel with the channel typed in its form, which its manifest takes as a number or a text', async () => {
        const { fake } = story();
        fake.answer('notification.name', 'notification.name/desktop-cards-unnamed-slack');
        await openOwn('Slack', 'slack');
        const form = () => section('Notifications to Slack');
        // Its label is a person's word; what is sent is the binding's own key.
        const field = () => within(form()).getByLabelText<HTMLInputElement>('Channel (required)');
        fireEvent.input(field(), { target: { value: '#sales' } });
        fireEvent.click(within(form()).getByRole('button', { name: 'Name it as a channel' }));
        await waitFor(() =>
            expect(fake.sent('notification.name')).toEqual({ channel: 'slack', binding: { channel: '#sales' } }),
        );
        await waitFor(() => expect(words(page())).toContain('Named as a channel.'));
        expect(within(form()).getByRole('switch').getAttribute('aria-checked')).toBe('true');
    });

    it('draws a binding field’s own description as its help, and none where the manifest has none', async () => {
        story();
        await openOwn('Slack', 'slack');
        const field = () => within(section('Notifications to Slack')).getByLabelText<HTMLInputElement>(/^Channel/);
        expect(field().hasAttribute('aria-describedby')).toBe(false);
        // No shipped notification plugin describes its binding's fields; the runtime passes the schema on as it is written,
        // so the recorded answer is taken with a description in Slack's.
        const registry = structuredClone(pluginRegistry.value!);
        const schema = registry.plugins.find((each) => each.id === 'slack')!.binding_schema as {
            properties: { channel: { description?: string } };
        };
        schema.properties.channel.description = 'A channel’s name or its id.';
        flush(() => {
            pluginRegistry.value = registry;
        });
        await waitFor(() => expect(field().hasAttribute('aria-describedby')).toBe(true));
        expect(document.getElementById(field().getAttribute('aria-describedby')!)?.textContent).toBe(
            'A channel’s name or its id.',
        );
    });

    it('keeps what is typed in the channel’s form when the page is drawn again', async () => {
        const { fake } = story();
        await openOwn('Slack', 'slack');
        const field = () => within(section('Notifications to Slack')).getByLabelText<HTMLInputElement>(/^Channel/);
        fireEvent.input(field(), { target: { value: '#sales' } });
        const typed = field();
        // Another row's Save, with nothing typed in it, says so: the page is drawn again, the form with it.
        const token = within(section('Settings')).getByRole('group', { name: 'Bot token' });
        fireEvent.click(within(token).getByRole('button', { name: 'Replace' }));
        await waitFor(() => expect(words(page())).toContain('Type a value for Bot token first.'));
        expect(field()).not.toBe(typed);
        expect(field().value).toBe('#sales');
        expect(callsBeyondStart(fake, 'plugin.set_config')).toEqual([]);
    });

    it('keeps a second setting typed, a secret’s too, when the first is saved, and drops both once the person leaves', async () => {
        const { fake } = story();
        fake.answer('plugin.set_config', 'plugin.set_config/desktop-cards-unnamed-forwarder-url');
        await openOwn('Journal forwarder', 'journal-forwarder');
        const group = (label: string) => within(section('Settings')).getByRole('group', { name: label });
        const field = (label: string) => within(group(label)).getByLabelText<HTMLInputElement>(label);
        fireEvent.input(field('Receiver URL'), { target: { value: 'https://hooks.example.com:8443/jason' } });
        fireEvent.input(field('Bearer token'), { target: { value: 'typed-not-saved' } });
        fireEvent.click(within(group('Receiver URL')).getByRole('button', { name: 'Replace' }));
        await waitFor(() =>
            expect(fake.sent('plugin.set_config')).toEqual({
                plugin_id: 'journal-forwarder',
                key: 'url',
                value: 'https://hooks.example.com:8443/jason',
            }),
        );
        await waitFor(() => expect(words(page())).toContain('Receiver URL is saved.'));
        // The saved one's draft goes with its save; the one not saved is still there, and nothing holds it but the page.
        expect(field('Receiver URL').value).toBe('');
        expect(field('Bearer token').value).toBe('typed-not-saved');
        expect(JSON.stringify(localStorage)).not.toContain('typed-not-saved');
        expect(JSON.stringify(sessionStorage)).not.toContain('typed-not-saved');
        expect(location.hash).not.toContain('typed-not-saved');

        // Back to the list and the page again: what was typed is gone.
        fireEvent.input(field('File'), { target: { value: 'C:/forwarded/lines.jsonl' } });
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('Journal forwarder')).toBeTruthy());
        flush(() => void (route.value = { screen: 'plugins', id: 'journal-forwarder' }));
        await waitFor(() =>
            expect(within(page()).getByRole('heading', { name: 'Journal forwarder', level: 1 })).toBeTruthy(),
        );
        expect(field('Bearer token').value).toBe('');
        expect(field('File').value).toBe('');
    });

    it('drops what was typed and not saved when the pairing is lost and the console is shown again at the same address', async () => {
        // A desktop that opens no new chat as the console is shown, so the address stays the plugin's page throughout.
        inDesktop(stubDesktop(), 'desktop-cards-unnamed');
        await openOwn('Journal forwarder', 'journal-forwarder');
        const group = (label: string) => within(section('Settings')).getByRole('group', { name: label });
        const field = (label: string) => within(group(label)).getByLabelText<HTMLInputElement>(label);
        fireEvent.input(field('Bearer token'), { target: { value: 'typed-not-saved' } });
        expect(draftsHeld()).toBe(1);
        // The UI token is refused: the console is taken off for Pair again, and the address does not change. The visit
        // ends there, so what was typed is not kept while nobody is paired.
        flush(() => void (session.token.value = null));
        expect(document.querySelector('.plugins-page')).toBeNull();
        expect(route.value).toEqual({ screen: 'plugins', id: 'journal-forwarder' });
        expect(draftsHeld()).toBe(0);
        // Paired again at the same address. As the console is shown again its page is drawn once from the plugins it still
        // holds, before it forgets them and reads them afresh: every field drawn on the way is caught, even one drawn and
        // taken off again at once, and none may carry what was typed.
        const drawn: string[] = [];
        const caught = (records: MutationRecord[]) => {
            for (const record of records)
                for (const node of record.addedNodes)
                    if (node instanceof Element)
                        for (const input of [node, ...node.querySelectorAll('input')])
                            if (input.matches('input')) drawn.push(input.getAttribute('value') ?? '');
        };
        const watcher = new MutationObserver(caught);
        watcher.observe(document.body, { subtree: true, childList: true });
        flush(() => void (session.token.value = 'tok'));
        expect(route.value).toEqual({ screen: 'plugins', id: 'journal-forwarder' });
        await waitFor(() => expect(words(page())).toContain('Receiver URL'));
        caught(watcher.takeRecords());
        watcher.disconnect();
        expect(drawn.length).toBeGreaterThan(0);
        expect(drawn).not.toContain('typed-not-saved');
        expect(field('Bearer token').value).toBe('');
    });

    it('drops the host typed in the field for one of the person’s own when the pairing is lost and the console is shown again', async () => {
        inDesktop(stubDesktop(), 'desktop-cards-unnamed');
        await openOwn('Journal forwarder', 'journal-forwarder');
        const own = () => within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
        fireEvent.input(within(own()).getByLabelText<HTMLInputElement>('Host'), {
            target: { value: 'pasted.example.org' },
        });
        expect(hostHeld()).toBe(true);
        // Taken off for Pair again: the host goes at once, as a field's draft does, not when the screen is shown again.
        flush(() => void (session.token.value = null));
        expect(document.querySelector('.plugins-page')).toBeNull();
        expect(hostHeld()).toBe(false);
        const drawn: string[] = [];
        const caught = (records: MutationRecord[]) => {
            for (const record of records)
                for (const node of record.addedNodes)
                    if (node instanceof Element)
                        for (const input of [node, ...node.querySelectorAll('input')])
                            if (input.matches('input')) drawn.push(input.getAttribute('value') ?? '');
        };
        const watcher = new MutationObserver(caught);
        watcher.observe(document.body, { subtree: true, childList: true });
        flush(() => void (session.token.value = 'tok'));
        expect(route.value).toEqual({ screen: 'plugins', id: 'journal-forwarder' });
        await waitFor(() => expect(within(own()).getByLabelText<HTMLInputElement>('Host')).toBeTruthy());
        caught(watcher.takeRecords());
        watcher.disconnect();
        expect(drawn.length).toBeGreaterThan(0);
        expect(drawn).not.toContain('pasted.example.org');
        expect(within(own()).getByLabelText<HTMLInputElement>('Host').value).toBe('');
    });

    it('says of a package this release does not publish that a removal cannot be put back from here, and promises no reinstall', async () => {
        // The release that recorded this story publishes no package, so none of the four can be installed from the page.
        const { desktop } = story();
        expect(fixtures['system.info/desktop-cards-unnamed'].response.released_plugins).toEqual([]);
        await openOwn('ntfy', 'ntfy');
        fireEvent.click(within(page()).getByRole('button', { name: 'Remove' }));
        const ask = within(page()).getByRole('group', { name: 'Remove ntfy' });
        expect(words(ask)).toContain('This version of Jason does not publish it, so it cannot be put back from here.');
        expect(words(ask)).not.toMatch(/install it again/);
        fireEvent.click(within(ask).getByRole('button', { name: 'Remove' }));
        await waitFor(() =>
            expect(desktop.calls.filter((each) => each.name === 'setup.removePlugin').map((each) => each.args)).toEqual(
                [['ntfy']],
            ),
        );
        await waitFor(() => expect(words(page())).toContain('Removed. It cannot be put back from here.'));
        expect(words(page())).not.toMatch(/install it again/);
    });

    it('says so when Save is pressed with nothing typed, and sends nothing', async () => {
        const { fake } = story();
        await openOwn('Journal forwarder', 'journal-forwarder');
        const file = within(section('Settings')).getByRole('group', { name: 'File' });
        fireEvent.click(within(file).getByRole('button', { name: 'Save' }));
        await waitFor(() => expect(words(page())).toContain('Type a value for File first.'));
        expect(callsBeyondStart(fake, 'plugin.set_config')).toEqual([]);
    });
});

describe('a plugin with a choice among its settings', () => {
    // The settings story (PluginSettingsExchangesTests): CRM sync, a stand-in whose manifest declares a plan tier to be
    // chosen from standard and premium, none chosen yet, beside its token, its region and a switch.
    async function openCrmSync(): Promise<{ fake: FakeApi }> {
        const { fake } = inDesktop(chatDesktop(), 'settings');
        fake.answer('plugin.set_config', 'plugin.set_config/settings-choice');
        await listShows('CRM sync');
        flush(() => void (route.value = { screen: 'plugins', id: 'crm-sync' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'CRM sync', level: 1 })).toBeTruthy());
        return { fake };
    }
    const tier = () => within(section('Options')).getByRole('group', { name: 'Plan tier' });
    const choice = () => within(tier()).getByLabelText<HTMLSelectElement>('Plan tier');

    it('keeps the pick when the page is drawn again, saves the value picked, and drops a pick not saved once the person leaves', async () => {
        const { fake } = await openCrmSync();
        expect(choice().value).toBe('');

        // A pick not saved is gone once the person leaves and comes back.
        fireEvent.input(choice(), { target: { value: 'premium' } });
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('CRM sync')).toBeTruthy());
        flush(() => void (route.value = { screen: 'plugins', id: 'crm-sync' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'CRM sync', level: 1 })).toBeTruthy());
        expect(choice().value).toBe('');

        // Picked again, then the page drawn again by another row's Save with nothing typed: the pick stays.
        fireEvent.input(choice(), { target: { value: 'premium' } });
        const picked = choice();
        const token = within(section('Settings')).getByRole('group', { name: 'API token' });
        fireEvent.click(within(token).getByRole('button', { name: 'Save' }));
        await waitFor(() => expect(words(page())).toContain('Type a value for API token first.'));
        expect(choice()).not.toBe(picked);
        expect(choice().value).toBe('premium');

        // Save writes the value picked, and the page shows the value in force.
        fireEvent.click(within(tier()).getByRole('button', { name: 'Save' }));
        await waitFor(() =>
            expect(fake.sent('plugin.set_config')).toEqual({ plugin_id: 'crm-sync', key: 'tier', value: 'premium' }),
        );
        await waitFor(() => expect(words(page())).toContain('Plan tier is saved.'));
        expect(choice().value).toBe('premium');
        expect(words(tier())).toContain('premium');
    });

    it('shows no value of a choice none was made of, and a Save before one is made says so and sends nothing', async () => {
        const { fake } = await openCrmSync();
        expect(choice().value).toBe('');
        expect(choice().selectedOptions[0]?.textContent?.trim()).toBe('Choose one');
        expect(words(tier())).toContain('Not set');
        fireEvent.click(within(tier()).getByRole('button', { name: 'Save' }));
        await waitFor(() => expect(words(page())).toContain('Choose a value for Plan tier first.'));
        expect(callsBeyondStart(fake, 'plugin.set_config')).toEqual([]);
    });

    it('holds a setting’s field and its Save on one line, the field taking the room left', async () => {
        // A layout is not drawn by the screen tests' DOM: what is checked is that the field and its Save stand together in
        // the element whose rule keeps them on one line and lets the field grow (plugins.css); a browser draws it.
        await openCrmSync();
        for (const [name, label] of [
            ['Settings', 'Region'],
            ['Settings', 'API token'],
            ['Options', 'Plan tier'],
        ] as const) {
            const group = within(section(name)).getByRole('group', { name: label });
            const field = within(group).getByLabelText(label);
            const save = within(group).getByRole('button', { name: /^(Save|Replace)$/ });
            expect(field.parentElement!.classList.contains('pl-field'), label).toBe(true);
            expect(save.parentElement, label).toBe(field.parentElement);
        }
        /** The body of the page's rule for a selector, written alone: empty where there is none. */
        const pluginsCss = readFileSync('src/console/plugins.css', 'utf8');
        const rule = (selector: string) => {
            const at = pluginsCss.indexOf(`.plugins-page ${selector} {`);
            return at < 0 ? '' : pluginsCss.slice(at, pluginsCss.indexOf('}', at));
        };
        expect(rule('.pl-line-row > .pl-field')).toMatch(/flex-wrap: nowrap/);
        expect(rule('.pl-field .inp')).toMatch(/flex: 1 1 auto/);
        expect(rule('.pl-field .btn')).toMatch(/flex: none/);
    });
});

describe('a plugin that writes facts', () => {
    it('says the kinds it is told about as one row of Access, with Take back all', async () => {
        inDesktop();
        await openPlugin('CRM notes', 'crm-notes');
        const access = section('Access');
        const told = within(access)
            .getAllByRole('group')
            .find((each) => words(each).startsWith('Be told about 3 kinds of facts'))!;
        expect(within(told).getByText('Allowed')).toBeTruthy();
        expect(within(told).getByRole('button', { name: 'Take back all' })).toBeTruthy();
        expect(within(told).queryByRole('button', { name: 'Allow all' })).toBeNull();
        expect(words(access)).not.toContain('Be told: A message was sent');
    });

    it('lists each kind it is told about, reads a kind’s runs, and sends one chosen kind’s earlier facts again', async () => {
        const { fake } = inDesktop();
        fake.answer('subscription.rewind', 'subscription.rewind/plugins-page-sent');
        await openPlugin('CRM notes', 'crm-notes');
        const writes = section('What it writes');
        const kinds = within(writes)
            .getAllByRole('row')
            .slice(1)
            .map((each) => each.querySelector('td')?.textContent);
        expect(kinds).toEqual(['A reply arrived', 'A message was sent', 'Someone was put on do-not-contact']);
        expect(within(writes).queryByRole('button', { name: /See all/ })).toBeNull();
        const sent = within(writes)
            .getAllByRole('row')
            .find((each) => words(each).startsWith('A message was sent'))!;
        expect(within(sent).getByText('Up to date')).toBeTruthy();
        fireEvent.click(within(sent).getByRole('button', { name: 'History' }));
        await waitFor(() => expect(fake.sent('subscription.runs')).toEqual({ kind: 'message_sent_observed' }));
        await waitFor(() => expect(words(section('What it writes'))).toContain('No runs yet.'));

        fireEvent.click(within(section('What it writes')).getByRole('button', { name: 'Send earlier facts…' }));
        // The question is drawn again at each choice, so each control is found afresh.
        const ask = () => within(page()).getByRole('group', { name: 'Send earlier facts again' });
        await waitFor(() => ask());
        const which = () => within(ask()).getByLabelText<HTMLSelectElement>('Which facts');
        expect(which().value).toBe('');
        expect(within(which()).queryByRole('option', { name: /Every kind/ })).toBeNull();
        fireEvent.input(within(ask()).getByLabelText('Recorded since'), { target: { value: '2026-10-01' } });
        await waitFor(() =>
            expect((within(ask()).getByLabelText('Recorded since') as HTMLInputElement).value).toBe('2026-10-01'),
        );
        // A day alone sends nothing: the person chooses the kind.
        expect(within(ask()).getByRole('button', { name: 'Send again' }).hasAttribute('disabled')).toBe(true);
        expect(callsBeyondStart(fake, 'subscription.rewind')).toEqual([]);
        fireEvent.change(which(), { target: { value: 'message_sent_observed' } });
        await waitFor(() =>
            expect(within(ask()).getByRole('button', { name: 'Send again' }).hasAttribute('disabled')).toBe(false),
        );
        fireEvent.click(within(ask()).getByRole('button', { name: 'Send again' }));
        await waitFor(() =>
            expect(fake.sent('subscription.rewind')).toEqual({
                kind: 'message_sent_observed',
                since: '2026-10-01T00:00:00Z',
            }),
        );
        expect(callsBeyondStart(fake, 'subscription.rewind')).toHaveLength(1);
        await waitFor(() => expect(words(page())).toContain('Sent again: A message was sent.'));
    });
});

describe('a shipped subscriber set up from its own page', () => {
    // A third story (SubscriberScreenExchangesTests): HubSpot, its token given and nothing granted, pointed at a stand-in on
    // the loopback, beside Microsoft Teams, named as a channel with nothing set or granted, whose stand-in flow refuses
    // every post. The fake answers the kinds and their runs as the runtime stood after the acts it was sent: before the
    // grants, after each of the three, and, once the test says so, after the run that wrote a note, the one that skipped a
    // phone number and the one that failed; the channels' tests as none until a test was sent, or the grants were made.
    type Ran = 'written' | 'skipped' | 'failed' | null;
    const before = ['before', 'host', 'read', 'kinds'] as const;
    const kindCases: Readonly<Record<string, string>> = {
        message_sent_observed: 'sent',
        provider_send_observed: 'provider-sent',
        message_bounce_observed: 'bounce',
        inbound_reply_observed: 'reply',
        reply_classified: 'verdict',
        suppression_added: 'suppression',
    };

    /**
     * Renders the console on the story. The plugins are answered as granted once `elsewhere` says the grants were made
     * outside the page (the command line, say), else as recorded before the grants; the kinds and their runs as the
     * runtime stood after the acts the fake was sent, or as `ran` says the runs went.
     */
    function inSubscriberStory(
        ran: () => Ran,
        elsewhere: () => boolean = () => false,
        start: { at?: string; before?: (fake: FakeApi) => void } = {},
    ): { fake: FakeApi; stream: StubStream } {
        mode.value = 'live';
        const fake = new FakeApi()
            .answerAnyRequest('system.info', () =>
                elsewhere() ? 'system.info/subscriber-granted' : 'system.info/subscriber',
            )
            .answer('approval.list', 'approval.list/empty')
            .answer('decision.list', 'decision.list/empty')
            .answer('campaign.list', 'campaign.list/screen')
            .answer('campaign.summary', 'campaign.summary/all')
            .answer('route.list', 'route.list/empty')
            .answer(
                'plugin.grant',
                'plugin.grant/subscriber-host',
                'plugin.grant/subscriber-read',
                'plugin.grant/subscriber-kinds',
                'plugin.grant/subscriber-teams-bad-host',
                'plugin.grant/subscriber-teams-host',
            )
            .answer('plugin.set_config', 'plugin.set_config/subscriber-teams-url')
            .answer('notification.test', 'notification.test/subscriber-teams')
            .answer('ui.tokens', 'ui.tokens/two')
            .answerAnyRequest('plugin.list', () =>
                elsewhere() ? 'plugin.list/subscriber-granted' : 'plugin.list/subscriber-before',
            );
        const granted = () =>
            fake.calls.filter(
                (each) =>
                    each.operation === 'plugin.grant' && (each.body as { plugin_id?: string }).plugin_id === 'hubspot',
            ).length;
        const stage = () => ran() ?? (elsewhere() ? 'kinds' : before[granted()]!);
        const recorded = (name: string, body: object): FixtureName | undefined =>
            name in fixtures && matches(fixtures[name as FixtureName].request as object, body)
                ? (name as FixtureName)
                : undefined;
        fake.answerAnyRequest('subscription.list', (body) => recorded(`subscription.list/subscriber-${stage()}`, body));
        // The newest run of a kind, and the one before it where the newest decides nothing, as the list reads them; a
        // kind's runs whole, as its History reads them.
        fake.answerAnyRequest('subscription.runs', (body) => {
            const kind = (body as { kind?: string }).kind ?? '';
            const now = stage();
            const which =
                kind === 'suppression_added' && (now === 'written' || now === 'skipped' || now === 'failed')
                    ? now
                    : kindCases[kind];
            return (
                recorded(`subscription.runs/subscriber-${which}-latest`, body) ??
                recorded(`subscription.runs/subscriber-${which}-earlier`, body) ??
                recorded(`subscription.runs/subscriber-${which}`, body)
            );
        });
        const tested = () => elsewhere() || fake.calls.some((each) => each.operation === 'notification.test');
        fake.answerAnyRequest('journal.list', (body) =>
            recorded(`journal.list/subscriber-${tested() ? 'tested' : 'untested'}`, body),
        );
        start.before?.(fake);
        watch(agentHeads(fake));
        activatePlugins(browserPlugins);
        localStorage.clear();
        location.hash = start.at === undefined ? '' : `#/plugins/${start.at}`;
        route.value = start.at === undefined ? { screen: 'attention' } : { screen: 'plugins', id: start.at };
        session.clear();
        localStorage.setItem(
            'jason.ui.session',
            JSON.stringify({ token: 'tok', token_id: 'uit_1', actor_id: 'ada', instance_id: 'rt_1' }),
        );
        const stream = stubStream();
        // A window that opens on a page of its own is the desktop's, which keeps it; a new chat is not opened over it.
        const desktop = start.at === undefined ? chatDesktop() : stubDesktop();
        render(<Console api={fake} desktop={desktop} stream={stream.stream} />);
        return { fake, stream };
    }

    const kindRow = (fact: string) =>
        within(section('What it writes'))
            .getAllByRole('row')
            .find((each) => each.querySelector('td')?.textContent === fact);
    const cells = (fact: string) => [...kindRow(fact)!.querySelectorAll('td')].map((each) => words(each));
    const recordedAt = when(
        new Date('2026-10-16T09:00:00.000Z'),
        new Date(),
        Intl.DateTimeFormat().resolvedOptions().timeZone,
    );

    /** The list, from the sidebar; its row is drawn again as the plugins are read, so it is pressed until the list shows. */
    async function toList(name: string): Promise<void> {
        await waitFor(() => {
            fireEvent.click(pluginsRow());
            expect(row(name)).toBeTruthy();
        });
    }

    async function openFromList(name: string): Promise<void> {
        await toList(name);
        fireEvent.click(within(row(name)).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name, level: 1 })).toBeTruthy());
    }
    const openHubSpot = () => openFromList('HubSpot');

    /** Back to the list by the page's own link, and a plugin's page again by its row's one act. */
    async function leaveAndOpenAgain(name = 'HubSpot'): Promise<void> {
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row(name)).toBeTruthy());
        fireEvent.click(within(row(name)).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name, level: 1 })).toBeTruthy());
    }

    /** A row of Access, by the words it starts with. */
    const ask = (start: string) =>
        within(section('Access'))
            .getAllByRole('group')
            .find((each) => words(each).startsWith(start))!;
    const teamsHost = 'default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com';
    /** The URL the stand-in flow was saved with, as recorded; its signature is made up. */
    const flowUrl = (fixtures['plugin.set_config/subscriber-teams-url'].request as { value: string }).value;

    it('reads what it writes after the grants made after the page was drawn, and the run that wrote a note and the one that failed', async () => {
        let ran: Ran = null;
        const { fake } = inSubscriberStory(() => ran);
        await openHubSpot();
        expect(words(section('What it writes'))).toContain(
            'It is told about nothing yet: allow it the facts it asks for under Access.',
        );
        fireEvent.click(within(ask('Reach the site 127.0.0.1:61001')).getByRole('button', { name: 'Allow' }));
        await waitFor(() => expect(within(ask('Reach the site 127.0.0.1:61001')).getByText('Allowed')).toBeTruthy());
        fireEvent.click(within(ask('Read contacts and campaigns from Jason')).getByRole('button', { name: 'Allow' }));
        await waitFor(() =>
            expect(within(ask('Read contacts and campaigns from Jason')).getByText('Allowed')).toBeTruthy(),
        );
        fireEvent.click(within(ask('Be told about 6 kinds of facts')).getByRole('button', { name: 'Allow all' }));
        await waitFor(() =>
            expect(fake.sent('plugin.grant')).toEqual({
                plugin_id: 'hubspot',
                capability: 'subscriptions',
                entry: '*',
            }),
        );

        // The page reads the kinds again once the grant answered, and each kind's runs: none yet.
        await waitFor(() => expect(kindRow('Someone was put on do-not-contact')).toBeTruthy());
        expect(
            within(section('What it writes'))
                .getAllByRole('row')
                .slice(1)
                .map((each) => each.querySelector('td')?.textContent),
        ).toHaveLength(6);
        await waitFor(() =>
            expect(cells('Someone was put on do-not-contact').slice(0, 4)).toEqual([
                'Someone was put on do-not-contact',
                'Up to date',
                'Not yet',
                '',
            ]),
        );

        // A person is put on the do-not-contact list and the note is written: the page says so when it is drawn again.
        ran = 'written';
        await leaveAndOpenAgain();
        await waitFor(() =>
            expect(cells('Someone was put on do-not-contact').slice(0, 4)).toEqual([
                'Someone was put on do-not-contact',
                'Up to date',
                recordedAt,
                'written',
            ]),
        );
        expect(cells('A message was sent').slice(2, 4)).toEqual(['Not yet', '']);
        fireEvent.click(within(kindRow('Someone was put on do-not-contact')!).getByRole('button', { name: 'History' }));
        await waitFor(() => expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(1));
        expect(words(within(section('What it writes')).getByRole('listitem'))).toBe(`${recordedAt} · written`);

        // A phone number is skipped, and the next run fails on the token: the row says so, with the code, and History
        // holds every run.
        ran = 'failed';
        await leaveAndOpenAgain();
        await waitFor(() =>
            expect(cells('Someone was put on do-not-contact')[3]).toBe('failed · hubspot_unauthorized'),
        );
        fireEvent.click(within(kindRow('Someone was put on do-not-contact')!).getByRole('button', { name: 'History' }));
        await waitFor(() =>
            expect(
                within(section('What it writes'))
                    .getAllByRole('listitem')
                    .map((each) => words(each)),
            ).toEqual([
                `${recordedAt} · failed · hubspot_unauthorized`,
                `${recordedAt} · skipped · channel_not_email`,
                `${recordedAt} · written`,
            ]),
        );
    });

    it('reads what it writes again when the plugins are read again on a reload the journal says, made elsewhere', async () => {
        let granted = false;
        const { stream } = inSubscriberStory(
            () => null,
            () => granted,
        );
        await openHubSpot();
        expect(words(section('What it writes'))).toContain('It is told about nothing yet');
        // The three grants are made outside the page; their reload is a line of the journal, and the console reads the
        // plugins again on it.
        granted = true;
        flush(() => {
            stream.open();
            stream.send(journalLine({ id: 'jrn_reload', kind: 'plugins_reloaded' }));
        });
        await waitFor(() => expect(kindRow('Someone was put on do-not-contact')).toBeTruthy());
        await waitFor(() => expect(cells('Someone was put on do-not-contact').slice(2, 4)).toEqual(['Not yet', '']));
    });

    it('reads Cannot deliver, with the failure’s code, on its row and its page once its last run failed', async () => {
        inSubscriberStory(
            () => 'failed',
            () => true,
        );
        await toList('HubSpot');
        // The list reads each kind's runs too, so the row says it without the page being opened.
        await waitFor(() => expect(within(row('HubSpot')).getByText('Cannot deliver')).toBeTruthy());
        expect(words(row('HubSpot'))).toContain(
            `The last run on “Someone was put on do-not-contact” failed ${recordedAt}: hubspot_unauthorized`,
        );
        fireEvent.click(within(row('HubSpot')).getByRole('button', { name: 'Fix' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'HubSpot', level: 1 })).toBeTruthy());
        expect(words(within(page()).getByRole('alert'))).toBe(
            `The last run on “Someone was put on do-not-contact” failed ${recordedAt}: hubspot_unauthorized`,
        );
    });

    it('says a run that wrote nothing as the plugin said it, never as written', async () => {
        inSubscriberStory(
            () => 'skipped',
            () => true,
        );
        await openHubSpot();
        await waitFor(() => expect(cells('Someone was put on do-not-contact')[3]).toBe('skipped · channel_not_email'));
        fireEvent.click(within(kindRow('Someone was put on do-not-contact')!).getByRole('button', { name: 'History' }));
        await waitFor(() =>
            expect(
                within(section('What it writes'))
                    .getAllByRole('listitem')
                    .map((each) => words(each)),
            ).toEqual([`${recordedAt} · skipped · channel_not_email`, `${recordedAt} · written`]),
        );
    });

    it('reads the tests, the kinds and the runs on a window opened afresh whose first read of the plugins failed', async () => {
        let reach = () => {};
        const { stream } = inSubscriberStory(
            () => 'failed',
            () => true,
            { at: 'teams', before: (fake) => (reach = fake.unreachable('plugin.list')) },
        );
        await waitFor(() => expect(within(page()).getByText('Reading the plugins…')).toBeTruthy());
        // The runtime answers again; the console reads the plugins when its stream opens.
        reach();
        flush(() => stream.open());
        await waitFor(() =>
            expect(within(page()).getByRole('heading', { name: 'Microsoft Teams', level: 1 })).toBeTruthy(),
        );
        await waitFor(() =>
            expect(words(section('Check'))).toContain(
                `The test sent ${recordedAt} did not arrive: notification_unauthorized`,
            ),
        );
        expect(within(page()).getByText('Cannot deliver')).toBeTruthy();
        route.value = { screen: 'plugins', id: 'hubspot' };
        await waitFor(() =>
            expect(cells('Someone was put on do-not-contact')[3]).toBe('failed · hubspot_unauthorized'),
        );
        expect(cells('A message was sent').slice(2, 4)).toEqual(['Not yet', '']);
    });

    it('sets Teams up from its own page: the URL, then the host of that URL as one of the person’s own, then a test', async () => {
        const { fake } = inSubscriberStory(() => null);
        await toList('Microsoft Teams');
        expect(words(row('Microsoft Teams'))).toContain(
            'Left to do: set Workflow URL and allow it to reach the host it posts to.',
        );
        fireEvent.click(within(row('Microsoft Teams')).getByRole('button', { name: 'Set up' }));
        await waitFor(() =>
            expect(within(page()).getByRole('heading', { name: 'Microsoft Teams', level: 1 })).toBeTruthy(),
        );
        // The declared host is a made-up example: optional, and the step points at a host of the person's own.
        expect(within(ask(`Reach the site ${teamsHost}`)).getByText('Not allowed')).toBeTruthy();
        expect(
            within(ask(`Reach the site ${teamsHost}`)).getByRole('button', { name: 'Allow' }).className,
        ).not.toContain(' p');
        const own = () => within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
        const field = () => within(own()).getByLabelText<HTMLInputElement>('Host');
        expect(words(own())).toContain('Type the host of the address you saved');
        expect(field().value).toBe('');

        const url = within(section('Settings')).getByRole('group', { name: 'Workflow URL' });
        fireEvent.input(within(url).getByLabelText('Workflow URL'), { target: { value: flowUrl } });
        fireEvent.click(within(url).getByRole('button', { name: 'Save' }));
        await waitFor(() =>
            expect(fake.sent('plugin.set_config')).toEqual({ plugin_id: 'teams', key: 'url', value: flowUrl }),
        );
        // The host of what was typed in this visit stands in the field; the URL itself is kept nowhere.
        await waitFor(() => expect(field().value).toBe('127.0.0.1:61002'));
        fireEvent.click(within(own()).getByRole('button', { name: 'Allow' }));
        await waitFor(() =>
            expect(fake.sent('plugin.grant')).toEqual({
                plugin_id: 'teams',
                capability: 'http',
                entry: '127.0.0.1:61002',
            }),
        );
        await waitFor(() =>
            expect(
                within(ask('Reach the site 127.0.0.1:61002')).getByRole('button', { name: 'Take back' }),
            ).toBeTruthy(),
        );
        expect(within(page()).getByText('Working')).toBeTruthy();
        expect(words(section('Access'))).toContain('Complete');

        fireEvent.click(within(section('Check')).getByRole('button', { name: 'Send a test' }));
        await waitFor(() => expect(fake.sent('notification.test')).toEqual({ channel: 'teams' }));
        await waitFor(() => expect(within(page()).getByText('Cannot deliver')).toBeTruthy());

        // A later visit starts with the field empty: the page never reads a saved URL back.
        await leaveAndOpenAgain('Microsoft Teams');
        expect(field().value).toBe('');
    });

    it('follows a channel’s test made elsewhere while the list is open', async () => {
        vi.useFakeTimers({ now: new Date('2026-10-16T09:02:00Z'), shouldAdvanceTime: true });
        try {
            let tested = false;
            inSubscriberStory(
                () => null,
                () => true,
                {
                    before: (fake) =>
                        fake
                            .answerAnyRequest('journal.list', () =>
                                tested ? 'journal.list/subscriber-tested' : 'journal.list/subscriber-untested',
                            )
                            // Each answer an object of its own, as the client reads it.
                            .answerWithout('system.info', 'system.info/subscriber-granted', 'pid'),
                },
            );
            await toList('Microsoft Teams');
            await waitFor(() => expect(within(row('Microsoft Teams')).getByText('Working')).toBeTruthy());
            await vi.advanceTimersByTimeAsync(1_000);
            // Every read answers as it did: nothing is drawn again.
            const drawn = row('Microsoft Teams');
            await vi.advanceTimersByTimeAsync(30_000);
            expect(row('Microsoft Teams')).toBe(drawn);
            tested = true;
            await vi.advanceTimersByTimeAsync(31_000);
            await waitFor(() => expect(within(row('Microsoft Teams')).getByText('Cannot deliver')).toBeTruthy());
        } finally {
            vi.useRealTimers();
        }
    }, 40_000);

    it('keeps the outcome of a test the page sent over an older read of the tests that answers after it', async () => {
        const { fake } = inSubscriberStory(
            () => null,
            () => true,
            { before: (each) => each.answerAnyRequest('journal.list', 'journal.list/subscriber-untested') },
        );
        await openFromList('Microsoft Teams');
        const tests = () => fake.calls.filter((each) => each.operation === 'journal.list').length;
        await new Promise((resolve) => setTimeout(resolve, 100));
        const release = fake.hold('journal.list');
        const before = tests();
        // The console's tick begins the read, the last one the page makes here.
        flush(() => void (clock.value = Date.now()));
        expect(tests()).toBe(before + 1);
        fireEvent.click(within(section('Check')).getByRole('button', { name: 'Send a test' }));
        await waitFor(() => expect(within(page()).getByText('Cannot deliver')).toBeTruthy());
        release();
        await new Promise((resolve) => setTimeout(resolve, 100));
        expect(tests()).toBe(before + 1);
        expect(within(page()).getByText('Cannot deliver')).toBeTruthy();
    });

    it('shows a host of the person’s own refused as the runtime refused it, adding no rule of its own', async () => {
        const { fake } = inSubscriberStory(() => null);
        await openFromList('Microsoft Teams');
        // What is typed is kept for the visit, and the page drawn again as it is typed: each control is found afresh.
        const own = () => within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
        fireEvent.input(within(own()).getByLabelText('Host'), { target: { value: 'https://not a host/' } });
        fireEvent.click(within(own()).getByRole('button', { name: 'Allow' }));
        await waitFor(() =>
            expect(fake.sent('plugin.grant')).toEqual({
                plugin_id: 'teams',
                capability: 'http',
                entry: 'https://not a host/',
            }),
        );
        const refusal = (fixtures['plugin.grant/subscriber-teams-bad-host'].response as { error: { message: string } })
            .error;
        await waitFor(() => expect(words(within(page()).getByRole('alert'))).toContain(refusal.message));
    });

    it('forgets what the last act said once another plugin’s page is shown', async () => {
        inSubscriberStory(() => null);
        await openFromList('Microsoft Teams');
        const url = within(section('Settings')).getByRole('group', { name: 'Workflow URL' });
        fireEvent.input(within(url).getByLabelText('Workflow URL'), { target: { value: flowUrl } });
        fireEvent.click(within(url).getByRole('button', { name: 'Save' }));
        await waitFor(() => expect(words(page())).toContain('Workflow URL is saved. Jason never shows it again.'));
        await leaveAndOpenAgain('HubSpot');
        expect(words(page())).not.toContain('is saved');
    });

    it('drops the host typed in a visit once the person leaves by another screen, and an address saved after they left sets none', async () => {
        const { fake } = inSubscriberStory(() => null);
        await openFromList('Microsoft Teams');
        const own = () => within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
        const field = () => within(own()).getByLabelText<HTMLInputElement>('Host');
        const save = () => {
            const url = within(section('Settings')).getByRole('group', { name: 'Workflow URL' });
            fireEvent.input(within(url).getByLabelText('Workflow URL'), { target: { value: flowUrl } });
            fireEvent.click(within(url).getByRole('button', { name: 'Save' }));
        };
        save();
        await waitFor(() => expect(field().value).toBe('127.0.0.1:61002'));
        // Another screen, then back to Teams by a link: the host is not there again.
        flush(() => void (route.value = { screen: 'attention' }));
        flush(() => void (route.value = { screen: 'plugins', id: 'teams' }));
        await waitFor(() =>
            expect(within(page()).getByRole('heading', { name: 'Microsoft Teams', level: 1 })).toBeTruthy(),
        );
        expect(field().value).toBe('');

        // An address whose save answers after the person went to another plugin's page leaves nothing behind.
        const release = fake.hold('plugin.set_config');
        save();
        await waitFor(() => expect(callsBeyondStart(fake, 'plugin.set_config')).toHaveLength(2));
        flush(() => void (route.value = { screen: 'plugins', id: 'hubspot' }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'HubSpot', level: 1 })).toBeTruthy());
        flush(() => release());
        await new Promise((resolve) => setTimeout(resolve, 50));
        flush(() => void (route.value = { screen: 'plugins', id: 'teams' }));
        await waitFor(() =>
            expect(within(page()).getByRole('heading', { name: 'Microsoft Teams', level: 1 })).toBeTruthy(),
        );
        expect(field().value).toBe('');
        expect(words(page())).not.toContain('is saved');
    });

    it('says what an act did only on the page it was made on: never on the list after Back, nor on a page shown before it answered', async () => {
        const { fake } = inSubscriberStory(() => null);
        await openFromList('Microsoft Teams');
        const save = () => {
            const url = within(section('Settings')).getByRole('group', { name: 'Workflow URL' });
            fireEvent.input(within(url).getByLabelText('Workflow URL'), { target: { value: flowUrl } });
            fireEvent.click(within(url).getByRole('button', { name: 'Save' }));
        };
        save();
        await waitFor(() => expect(words(page())).toContain('Workflow URL is saved. Jason never shows it again.'));
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('HubSpot')).toBeTruthy());
        expect(words(page())).not.toContain('is saved');

        // A refusal, then Back: the list does not say it.
        fireEvent.click(within(row('Microsoft Teams')).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() => expect(section('Access')).toBeTruthy());
        const own = () => within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
        fireEvent.input(within(own()).getByLabelText('Host'), { target: { value: 'https://not a host/' } });
        fireEvent.click(within(own()).getByRole('button', { name: 'Allow' }));
        await waitFor(() => expect(within(page()).getByRole('alert')).toBeTruthy());
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('HubSpot')).toBeTruthy());
        expect(within(page()).queryByRole('alert')).toBeNull();

        // A save that answers once the person has gone Back and opened another plugin's page says nothing there.
        fireEvent.click(within(row('Microsoft Teams')).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() => expect(section('Settings')).toBeTruthy());
        const release = fake.hold('plugin.set_config');
        save();
        await waitFor(() => expect(callsBeyondStart(fake, 'plugin.set_config')).toHaveLength(2));
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('HubSpot')).toBeTruthy());
        fireEvent.click(within(row('HubSpot')).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'HubSpot', level: 1 })).toBeTruthy());
        flush(() => release());
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect(words(page())).not.toContain('is saved');
    });

    it('keeps what it knew of a kind’s runs when reading them fails, and reads them again the next time', async () => {
        let ran: Ran = 'written';
        const { fake } = inSubscriberStory(
            () => ran,
            () => true,
        );
        await openHubSpot();
        await waitFor(() =>
            expect(cells('Someone was put on do-not-contact').slice(2, 4)).toEqual([recordedAt, 'written']),
        );
        ran = 'failed';
        const reach = fake.unreachable('subscription.runs');
        const listed = fake.calls.filter((each) => each.operation === 'subscription.list').length;
        await leaveAndOpenAgain();
        await waitFor(() =>
            expect(fake.calls.filter((each) => each.operation === 'subscription.list').length).toBeGreaterThan(listed),
        );
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect(cells('Someone was put on do-not-contact').slice(2, 4)).toEqual([recordedAt, 'written']);
        expect(within(page()).getByText('Working')).toBeTruthy();
        reach();
        await leaveAndOpenAgain();
        await waitFor(() =>
            expect(cells('Someone was put on do-not-contact')[3]).toBe('failed · hubspot_unauthorized'),
        );
    });

    it('keeps the focus and the text of the field for a host of the person’s own when the page is drawn again', async () => {
        const { stream } = inSubscriberStory(() => null);
        await openFromList('Microsoft Teams');
        const field = () =>
            within(
                within(section('Access')).getByRole('group', { name: 'Allow a host of your own' }),
            ).getByLabelText<HTMLInputElement>('Host');
        const url = within(section('Settings')).getByRole('group', { name: 'Workflow URL' });
        fireEvent.input(within(url).getByLabelText('Workflow URL'), { target: { value: flowUrl } });
        fireEvent.click(within(url).getByRole('button', { name: 'Save' }));
        await waitFor(() => expect(field().value).toBe('127.0.0.1:61002'));
        // The person corrects the host in the field.
        field().focus();
        fireEvent.input(field(), { target: { value: 'prod-12.westus.logic.azure.com' } });
        const typed = field();
        // A load of the plugins said by the journal: the console reads them again, and the page is drawn again.
        flush(() => {
            stream.open();
            stream.send(journalLine({ id: 'jrn_reload', kind: 'plugins_reloaded' }));
        });
        await waitFor(() => expect(field()).not.toBe(typed));
        expect(document.activeElement).toBe(field());
        expect(field().value).toBe('prod-12.westus.logic.azure.com');
    });

    it('counts a subscriber whose last run failed beside Plugins before the Plugins page was ever shown', async () => {
        inSubscriberStory(
            () => 'failed',
            () => true,
        );
        // HubSpot, whose last run failed, and Teams, whose test did not arrive.
        await waitFor(() => expect(pluginsRow().querySelector('.count')?.textContent).toBe('2'));
        expect(document.querySelector('.plugins-page')).toBeNull();
    });

    it('lets a long host wrap in its cell on a plugin’s page, and cuts it in the list’s one line, never under the row’s button', async () => {
        // A layout is not drawn by the screen tests' DOM: what is checked is that the cells carry the class whose rule wraps
        // a word anywhere (plugins.css); a browser draws it.
        inSubscriberStory(() => null);
        await openFromList('Microsoft Teams');
        expect(teamsHost.length).toBeGreaterThanOrEqual(70);
        const declared = ask(`Reach the site ${teamsHost}`);
        expect(declared.firstElementChild!.classList.contains('pl-wrap')).toBe(true);
        const own = within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
        expect(own.firstElementChild!.classList.contains('pl-wrap')).toBe(true);
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('Microsoft Teams')).toBeTruthy());
        for (const name of ['HubSpot', 'Microsoft Teams']) {
            const line = row(name).querySelector<HTMLElement>('.pl-who .pl-line')!;
            expect(line.title, name).toBe(words(line));
        }
    });
});

describe('a subscriber told about every kind', () => {
    // A fourth story (SubscriberScreenExchangesTests, "subscriber-every-kind"): the shipped journal forwarder told about
    // every kind by the star and granted no host, beside the shipped ntfy, granted nothing. Each kind's newest run is
    // answered with one kind's, none: what the test holds is how many reads the page makes, and of what.
    function inEveryKindStory(): { fake: FakeApi; stream: StubStream } {
        mode.value = 'live';
        const newest = (body: object) => {
            const asked = body as { kind?: unknown; limit?: unknown };
            return Object.keys(body).length === 2 && typeof asked.kind === 'string' && asked.limit === 1
                ? ('subscription.runs/subscriber-every-kind' as const)
                : undefined;
        };
        const fake = new FakeApi()
            .answer('system.info', 'system.info/subscriber-every-kind')
            .answer('approval.list', 'approval.list/empty')
            .answer('decision.list', 'decision.list/empty')
            .answer('campaign.list', 'campaign.list/screen')
            .answer('campaign.summary', 'campaign.summary/all')
            .answer('route.list', 'route.list/empty')
            .answer('ui.tokens', 'ui.tokens/two')
            .answer('journal.list', 'journal.list/subscriber-untested')
            .answer('plugin.reload', 'plugin.reload/subscriber-every-kind')
            .answerAnyRequest('plugin.list', 'plugin.list/subscriber-every-kind')
            .answerAnyRequest('subscription.list', 'subscription.list/subscriber-every-kind')
            .answerAnyRequest('subscription.runs', newest);
        watch(agentHeads(fake));
        activatePlugins(browserPlugins);
        localStorage.clear();
        location.hash = '';
        route.value = { screen: 'attention' };
        session.clear();
        localStorage.setItem(
            'jason.ui.session',
            JSON.stringify({ token: 'tok', token_id: 'uit_1', actor_id: 'ada', instance_id: 'rt_1' }),
        );
        const stream = stubStream();
        render(<Console api={fake} desktop={chatDesktop()} stream={stream.stream} />);
        return { fake, stream };
    }
    const kinds = fixtures['subscription.list/subscriber-every-kind'].response.items.length;
    const count = (fake: FakeApi, operation: string) => fake.calls.filter((each) => each.operation === operation);
    const settle = () => new Promise((resolve) => setTimeout(resolve, 50));

    it('reads the newest run of each kind each time the page is shown, and in between only of a kind that moved', async () => {
        const { fake, stream } = inEveryKindStory();
        await streamOpens(stream);
        expect(kinds).toBeGreaterThan(80);
        await waitFor(() => {
            fireEvent.click(pluginsRow());
            expect(row('Journal forwarder')).toBeTruthy();
        });
        await waitFor(() => expect(count(fake, 'subscription.runs').length).toBeGreaterThanOrEqual(kinds));
        await settle();
        let runs = count(fake, 'subscription.runs').length;
        expect(new Set(count(fake, 'subscription.runs').map((each) => (each.body as { kind: string }).kind)).size).toBe(
            kinds,
        );

        // Its own page and the list again: the kinds are read again each time, and one run of each.
        let listed = count(fake, 'subscription.list').length;
        fireEvent.click(within(row('Journal forwarder')).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() =>
            expect(within(page()).getByRole('heading', { name: 'Journal forwarder', level: 1 })).toBeTruthy(),
        );
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('ntfy')).toBeTruthy());
        await waitFor(() => expect(count(fake, 'subscription.list').length).toBe(listed + 2));
        await waitFor(() => expect(count(fake, 'subscription.runs')).toHaveLength(runs + 2 * kinds));
        runs += 2 * kinds;
        await settle();
        // Reload, an act the runtime answers with the plugins: the kinds once more, and still no run.
        listed = count(fake, 'subscription.list').length;
        fireEvent.click(within(page()).getByRole('button', { name: 'Reload' }));
        await waitFor(() => expect(count(fake, 'plugin.reload')).toHaveLength(1));
        await waitFor(() => expect(count(fake, 'subscription.list').length).toBe(listed + 1));
        // A load of the plugins the journal says: the plugins are read again, and still no run.
        const plugins = count(fake, 'plugin.list').length;
        flush(() => {
            stream.send(journalLine({ id: 'jrn_reload', kind: 'plugins_reloaded' }));
        });
        await waitFor(() => expect(count(fake, 'plugin.list').length).toBeGreaterThan(plugins));
        await settle();
        expect(count(fake, 'subscription.runs')).toHaveLength(runs);
        expect(count(fake, 'subscription.list').length).toBeLessThanOrEqual(listed + 2);
    });

    it('reads each kind’s runs once for a showing while the journal’s stream is closed', async () => {
        const { fake } = inEveryKindStory();
        // Each answer an object of its own, as the client reads it, so the console follows each.
        fake.answerWithout('plugin.list', 'plugin.list/subscriber-every-kind', 'pid');
        // The console's own first read of the plugins, on the screen the window opens with.
        await waitFor(() => expect(count(fake, 'subscription.runs')).toHaveLength(kinds));
        await settle();
        const plugins = count(fake, 'plugin.list').length;
        fireEvent.click(pluginsRow());
        await waitFor(() => expect(row('Journal forwarder')).toBeTruthy());
        await waitFor(() => expect(count(fake, 'plugin.list').length).toBeGreaterThan(plugins));
        await settle();
        await settle();
        expect(count(fake, 'subscription.runs')).toHaveLength(2 * kinds);
    });

    it('costs three requests each half minute it stays shown where nothing moved, and one more for a kind sent again', async () => {
        vi.useFakeTimers({ now: new Date('2026-10-16T09:02:00Z'), shouldAdvanceTime: true });
        try {
            const { fake, stream } = inEveryKindStory();
            await streamOpens(stream);
            await listShows('Journal forwarder');
            await waitFor(() => expect(count(fake, 'subscription.runs').length).toBeGreaterThanOrEqual(kinds));
            await vi.advanceTimersByTimeAsync(1_000);
            const since = async (act: () => void): Promise<string[]> => {
                const before = fake.calls.length;
                act();
                await vi.advanceTimersByTimeAsync(30_000);
                return fake.calls
                    .slice(before)
                    .map((each) => each.operation)
                    .filter((each) => /^(system|subscription|journal|plugin|route|notification)\./.test(each))
                    .sort();
            };
            const quiet = ['journal.list', 'subscription.list', 'system.info'];
            expect(await since(() => undefined)).toEqual(quiet);
            const sentAgain = journalLine({
                id: 'jrn_rewound',
                kind: 'subscription_cursor_rewound',
                key: 'suppression_added',
            });
            expect(await since(() => flush(() => stream.send(sentAgain)))).toEqual(
                [...quiet, 'subscription.runs'].sort(),
            );
            expect(fake.sent('subscription.runs')).toEqual({ kind: 'suppression_added', limit: 1 });
            expect(await since(() => undefined)).toEqual(quiet);
        } finally {
            vi.useRealTimers();
        }
    }, 40_000);

    it('reads the runs of a page shown while an earlier read is under way, which had kept what it held', async () => {
        const { fake, stream } = inEveryKindStory();
        await streamOpens(stream);
        await listShows('Journal forwarder');
        await waitFor(() => expect(count(fake, 'subscription.runs').length).toBeGreaterThanOrEqual(kinds));
        await settle();
        flush(() =>
            stream.send(
                journalLine({ id: 'jrn_rewound', kind: 'subscription_cursor_rewound', key: 'suppression_added' }),
            ),
        );
        const release = fake.hold('subscription.runs');
        const runs = count(fake, 'subscription.runs').length;
        flush(() => void (clock.value = Date.now()));
        await waitFor(() => expect(count(fake, 'subscription.runs')).toHaveLength(runs + 1));
        fireEvent.click(within(row('Journal forwarder')).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() =>
            expect(within(page()).getByRole('heading', { name: 'Journal forwarder', level: 1 })).toBeTruthy(),
        );
        release();
        await settle();
        expect(count(fake, 'subscription.runs').length).toBeGreaterThanOrEqual(runs + kinds);
    });

    it('says a plugin that takes no settings needs a host in its own words, never in the words of an address saved', async () => {
        inEveryKindStory();
        await waitFor(() => {
            fireEvent.click(pluginsRow());
            expect(row('ntfy')).toBeTruthy();
        });
        expect(words(row('ntfy'))).toContain('allow it to reach ntfy.sh or a server of your own');
        expect(words(row('ntfy'))).not.toContain('the host it posts to');
        // The forwarder takes its receiver's address as a setting: its words are those of an address saved.
        expect(words(row('Journal forwarder'))).toContain('allow it to reach the host it posts to');
        fireEvent.click(within(row('ntfy')).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name: 'ntfy', level: 1 })).toBeTruthy());
        const own = within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
        expect(words(own)).toContain('For a server of your own, type its host');
        expect(words(own)).not.toContain('the address you saved');
    });
});

describe('two subscribers told one kind', () => {
    // A fifth story (SubscriberScreenExchangesTests, "shared-chain"): HubSpot, set up, and after it in one kind's chain the
    // journal forwarder, set up to write a file alone, in a folder allowed to it, with no host. The fake answers the kind
    // and its runs as the runtime stood at each stage: before any run; with HubSpot's handler done and the forwarder's
    // receiver away, so the run is to be tried again; once the receiver refused the line; and once the line was sent again.
    type Stage = '' | '-retrying' | '-failed' | '-sent' | '-removed';

    function inSharedStory(stage: () => Stage, addressed = true): { fake: FakeApi; stream: StubStream } {
        mode.value = 'live';
        const runs = (body: object): FixtureName | undefined =>
            (
                [
                    `subscription.runs/shared-chain${stage()}`,
                    `subscription.runs/shared-chain${stage()}-latest`,
                    `subscription.runs/shared-chain${stage()}-earlier`,
                ] as FixtureName[]
            ).find((name) => name in fixtures && matches(fixtures[name].request as object, body));
        const fake = new FakeApi()
            .answer('system.info', 'system.info/shared-chain')
            .answer('approval.list', 'approval.list/empty')
            .answer('decision.list', 'decision.list/empty')
            .answer('campaign.list', 'campaign.list/screen')
            .answer('campaign.summary', 'campaign.summary/all')
            .answer('route.list', 'route.list/empty')
            .answer('ui.tokens', 'ui.tokens/two')
            .answer('plugin.set_config', 'plugin.set_config/shared-chain-url')
            .answer('plugin.grant', 'plugin.grant/shared-chain-host')
            .answer('subscription.rewind', 'subscription.rewind/shared-chain')
            .answerAnyRequest('plugin.list', () =>
                stage() === '-removed'
                    ? 'plugin.list/shared-chain-removed'
                    : addressed
                      ? 'plugin.list/shared-chain-granted'
                      : 'plugin.list/shared-chain',
            )
            .answerAnyRequest('subscription.list', () => `subscription.list/shared-chain${stage()}` as FixtureName)
            .answerAnyRequest('subscription.runs', runs);
        watch(agentHeads(fake));
        activatePlugins(browserPlugins);
        localStorage.clear();
        location.hash = '';
        route.value = { screen: 'attention' };
        session.clear();
        localStorage.setItem(
            'jason.ui.session',
            JSON.stringify({ token: 'tok', token_id: 'uit_1', actor_id: 'ada', instance_id: 'rt_1' }),
        );
        const stream = stubStream();
        render(<Console api={fake} desktop={chatDesktop()} stream={stream.stream} />);
        return { fake, stream };
    }

    const fact = 'Someone was put on do-not-contact';
    const told = () =>
        within(section('What it writes'))
            .getAllByRole('row')
            .find((each) => each.querySelector('td')?.textContent === fact)!;
    const cells = () => [...told().querySelectorAll('td')].map((each) => words(each));
    const listed = (fake: FakeApi) => fake.calls.filter((each) => each.operation === 'subscription.list').length;
    const own = () => within(section('Access')).getByRole('group', { name: 'Allow a host of your own' });
    const stateWord = () => page().querySelector('.pl-title .pillc')!.textContent;

    async function open(name: string): Promise<void> {
        await listShows(name);
        fireEvent.click(within(row(name)).getByRole('button', { name: /^(Open|Set up|Fix)$/ }));
        await waitFor(() => expect(within(page()).getByRole('heading', { name, level: 1 })).toBeTruthy());
    }

    it('reads a forwarder that writes a file alone as set up, and asks for a host once it is given an address', async () => {
        const { fake } = inSharedStory(() => '', false);
        await listShows('Journal forwarder');
        expect(within(row('Journal forwarder')).getByText('Working')).toBeTruthy();
        await open('Journal forwarder');
        expect(words(section('Access'))).toContain('Complete');
        expect(words(own())).toContain('Only where it posts to an address: a file it writes needs no host.');
        expect(within(own()).getByText('Not allowed').className).toContain('gray');
        expect(within(own()).getByRole('button', { name: 'Allow' }).className).not.toContain(' p');

        const { value } = fixtures['plugin.set_config/shared-chain-url'].request;
        const url = within(section('Settings')).getByRole('group', { name: 'Receiver URL' });
        fireEvent.input(within(url).getByLabelText('Receiver URL'), { target: { value } });
        fireEvent.click(within(url).getByRole('button', { name: 'Save' }));
        await waitFor(() => expect(stateWord()).toBe('Needs setup'));
        expect(words(own())).not.toContain('Only where it posts to an address');
        expect(within(own()).getByText('Not allowed').className).toContain('amber');
        fireEvent.click(within(own()).getByRole('button', { name: 'Allow' }));
        await waitFor(() => expect(fake.sent('plugin.grant')).toMatchObject({ plugin_id: 'journal-forwarder' }));
        await waitFor(() => expect(stateWord()).toBe('Working'));
    });

    it('says on HubSpot’s page whose failure holds a line, and on the forwarder’s that it is its own', async () => {
        inSharedStory(() => '-retrying');
        await listShows('Journal forwarder');
        await waitFor(() => expect(within(row('Journal forwarder')).getByText('Cannot deliver')).toBeTruthy());
        expect(within(row('HubSpot')).getByText('Working')).toBeTruthy();
        // Its row says it too, where it would say what it writes.
        expect(words(row('HubSpot').querySelector('.pl-who .pl-line')!)).toContain(
            'failed in Journal forwarder, a plugin told the same facts',
        );
        await open('HubSpot');
        expect(cells()[1]).toBe('Held by Journal forwarder');
        expect(told().querySelector('.pillc')!.className).not.toContain('red');
        expect(words(page())).toContain('failed in Journal forwarder, a plugin told the same facts');
        await open('Journal forwarder');
        expect(cells()[1]).toBe('Tried again');
    });

    it('never says failed on HubSpot’s page of a run the forwarder failed, its History included', async () => {
        inSharedStory(() => '-failed');
        await listShows('HubSpot');
        await waitFor(() => expect(within(row('Journal forwarder')).getByText('Cannot deliver')).toBeTruthy());
        expect(within(row('HubSpot')).getByText('Working')).toBeTruthy();
        await open('HubSpot');
        await waitFor(() => expect(cells()[3]).toBe('written'));
        fireEvent.click(within(told()).getByRole('button', { name: 'History' }));
        await waitFor(() => expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(1));
        expect(words(within(section('What it writes')).getByRole('listitem'))).toContain('written');
        expect(words(section('What it writes'))).not.toContain('failed');
        expect(words(section('What it writes'))).not.toContain('stopped');
        await open('Journal forwarder');
        await waitFor(() => expect(cells()[3]).toBe('failed · forwarder_refused'));
    });

    it('does not blame HubSpot for a run the forwarder failed, once the forwarder is removed', async () => {
        inSharedStory(() => '-removed');
        await listShows('HubSpot');
        await waitFor(() => expect(words(row('HubSpot'))).toContain('failed in journal-forwarder'));
        expect(within(row('HubSpot')).getByText('Working')).toBeTruthy();
        expect(pluginsRow().querySelector('.count')).toBeNull();
        await open('HubSpot');
        expect(cells()[1]).toBe('Held by journal-forwarder');
    });

    /** Sends the kind's earlier facts again from the page shown. */
    async function sendAgain(fake: FakeApi): Promise<void> {
        fireEvent.click(within(section('What it writes')).getByRole('button', { name: 'Send earlier facts…' }));
        const ask = () => within(page()).getByRole('group', { name: 'Send earlier facts again' });
        await waitFor(() => ask());
        fireEvent.change(within(ask()).getByLabelText('Which facts'), { target: { value: 'suppression_added' } });
        fireEvent.input(within(ask()).getByLabelText('Recorded since'), { target: { value: '2026-10-01' } });
        const send = () => within(ask()).getByRole('button', { name: 'Send again' });
        await waitFor(() => expect(send().hasAttribute('disabled')).toBe(false));
        fireEvent.click(send());
        await waitFor(() => expect(fake.sent('subscription.rewind')).toMatchObject({ kind: 'suppression_added' }));
        await waitFor(() => expect(words(page())).toContain(`Sent again: ${fact}.`));
    }

    it('reads the state again once the facts sent again were taken, and then reads no more', async () => {
        let stage: Stage = '-failed';
        const { fake } = inSharedStory(() => stage);
        await open('Journal forwarder');
        await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
        fireEvent.click(within(told()).getByRole('button', { name: 'History' }));
        await waitFor(() => expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(1));
        // The kind reads as it did before the act once its line was taken again: its cursor stands where it stood.
        stage = '-sent';
        await sendAgain(fake);
        await waitFor(() => expect(stateWord()).toBe('Working'), { timeout: 4000 });
        expect(cells().slice(1, 4)).toEqual(['Up to date', expect.any(String), 'written']);
        // The History open on it holds the new run too, and nothing is read once the run ended.
        await waitFor(() => expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(2), {
            timeout: 4000,
        });
        const before = listed(fake);
        await new Promise((resolve) => setTimeout(resolve, 4500));
        expect(listed(fake)).toBe(before);
    }, 20_000);

    it('follows a run that ends long after the facts were sent, past the moment it was tried again at', async () => {
        // The recorded run is tried again at 09:00:30; it ends more than two minutes after the act.
        vi.useFakeTimers({ now: new Date('2026-10-16T09:00:05Z'), shouldAdvanceTime: true });
        try {
            let stage: Stage = '-retrying';
            const { fake } = inSharedStory(() => stage);
            await open('Journal forwarder');
            await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
            await sendAgain(fake);
            await vi.advanceTimersByTimeAsync(130_000);
            expect(stateWord()).toBe('Cannot deliver');
            stage = '-sent';
            await vi.advanceTimersByTimeAsync(60_000);
            await waitFor(() => expect(stateWord()).toBe('Working'));
            expect(cells()[3]).toBe('written');
        } finally {
            vi.useRealTimers();
        }
    }, 20_000);

    it('keeps following where the runs were refused once, and leaves the History open as it was, with no alert', async () => {
        let stage: Stage = '-failed';
        const { fake } = inSharedStory(() => stage);
        await open('Journal forwarder');
        await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
        fireEvent.click(within(told()).getByRole('button', { name: 'History' }));
        await waitFor(() => expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(1));
        const back = fake.unreachable('subscription.runs');
        stage = '-sent';
        const before = listed(fake);
        await sendAgain(fake);
        await waitFor(() => expect(listed(fake)).toBe(before + 1), { timeout: 4000 });
        await new Promise((resolve) => setTimeout(resolve, 100));
        expect(stateWord()).toBe('Cannot deliver');
        back();
        // The newest run is read again; the History's own read is still refused, which nobody pressed. The alert left is
        // the page's own, of the failure its state word stood for, and goes with it.
        fake.unreachable('subscription.runs', (body) => !('limit' in body));
        await waitFor(() => expect(stateWord()).toBe('Working'), { timeout: 6000 });
        await waitFor(
            () =>
                expect(
                    fake.calls.filter((each) => each.operation === 'subscription.runs' && !('limit' in each.body)),
                ).toHaveLength(2),
            { timeout: 6000 },
        );
        await new Promise((resolve) => setTimeout(resolve, 100));
        expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(1);
        expect(within(page()).queryByRole('alert')).toBeNull();
    }, 20_000);

    it('reads nothing more for facts sent again once the person leaves the page', async () => {
        const { fake } = inSharedStory(() => '-retrying');
        await open('Journal forwarder');
        await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
        await sendAgain(fake);
        fireEvent.click(within(page()).getByRole('button', { name: 'Plugins' }));
        await waitFor(() => expect(row('HubSpot')).toBeTruthy());
        await new Promise((resolve) => setTimeout(resolve, 100));
        const before = listed(fake);
        await new Promise((resolve) => setTimeout(resolve, 3500));
        expect(listed(fake)).toBe(before);
    }, 20_000);

    /** The console under a clock the test moves, its journal's stream open; the runs answered by the stage of the moment. */
    async function onTheClock(
        first: Stage,
        story: (at: { fake: FakeApi; stream: StubStream; stage: (next: Stage) => void }) => Promise<void>,
        streamed = true,
    ): Promise<void> {
        vi.useFakeTimers({ now: new Date('2026-10-16T09:02:00Z'), shouldAdvanceTime: true });
        try {
            let stage = first;
            const { fake, stream } = inSharedStory(() => stage);
            if (streamed) await streamOpens(stream);
            await story({ fake, stream, stage: (next) => (stage = next) });
        } finally {
            vi.useRealTimers();
        }
    }
    /** The person's rewind of the kind, made outside the page, as the journal says it. */
    const rewoundElsewhere = (stream: StubStream, id = 'jrn_rewound') =>
        flush(() => stream.send(journalLine({ id, kind: 'subscription_cursor_rewound', key: 'suppression_added' })));
    const pass = (ms: number) => flush(async () => void (await vi.advanceTimersByTimeAsync(ms)));
    const chip = (name: string) => row(name).querySelector('.pillc')!.textContent;
    const lineAt = (name: string) => words(row(name).querySelector('.pl-who .pl-line')!);
    const asked = (fake: FakeApi, operation: string) =>
        fake.calls.filter((each) => each.operation === operation).length;

    it('follows a chain on the open list, mended and failed again outside the page, though the kind reads as it did', async () => {
        // The kind's record is the same before the failed run, after it and once its line was taken again.
        const record = (name: FixtureName) => fixtures[name].response;
        expect(record('subscription.list/shared-chain-sent')).toEqual(record('subscription.list/shared-chain-failed'));
        await onTheClock('-failed', async ({ stream, stage }) => {
            await listShows('Journal forwarder');
            await waitFor(() => expect(chip('Journal forwarder')).toBe('Cannot deliver'));
            stage('-sent');
            rewoundElsewhere(stream);
            await pass(31_000);
            await waitFor(() => expect(chip('Journal forwarder')).toBe('Working'));
            stage('-failed');
            rewoundElsewhere(stream, 'jrn_rewound_again');
            await pass(31_000);
            await waitFor(() => expect(chip('Journal forwarder')).toBe('Cannot deliver'));
        });
    }, 40_000);

    it('follows it as well while the journal’s stream is closed, which would have said the rewind', async () => {
        await onTheClock(
            '-failed',
            async ({ stage }) => {
                await open('Journal forwarder');
                await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
                stage('-sent');
                await pass(31_000);
                await waitFor(() => expect(stateWord()).toBe('Working'));
                expect(cells()[3]).toBe('written');
            },
            false,
        );
    }, 40_000);

    it('reads the runs again once the stream first opens, which says nothing of a rewind made before it', async () => {
        await onTheClock(
            '-failed',
            async ({ stream, stage }) => {
                await listShows('Journal forwarder');
                await waitFor(() => expect(chip('Journal forwarder')).toBe('Cannot deliver'));
                stage('-sent');
                await streamOpens(stream);
                await pass(31_000);
                await waitFor(() => expect(chip('Journal forwarder')).toBe('Working'));
            },
            false,
        );
    }, 40_000);

    it('reads the runs again each time the list or a plugin’s page is shown, never from what it held before', async () => {
        await onTheClock('-failed', async ({ fake, stage }) => {
            await listShows('Journal forwarder');
            await waitFor(() => expect(chip('Journal forwarder')).toBe('Cannot deliver'));
            // Another screen of the console, and back, with nothing said of what happened meanwhile.
            fireEvent.click(within(menu()).getByRole('button', { name: 'Accounts' }));
            await waitFor(() => expect(document.querySelector('.plugins-page')).toBeNull());
            stage('-sent');
            await listShows('Journal forwarder');
            await waitFor(() => expect(chip('Journal forwarder')).toBe('Working'));
            stage('-failed');
            const told = asked(fake, 'system.info');
            await open('Journal forwarder');
            await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
            expect(asked(fake, 'system.info')).toBeGreaterThan(told);
        });
    }, 40_000);

    it('reads nothing while the window is hidden, nor after the page is left', async () => {
        const visible = vi.spyOn(document, 'visibilityState', 'get');
        try {
            await onTheClock('-failed', async ({ fake, stream, stage }) => {
                await listShows('Journal forwarder');
                await waitFor(() => expect(chip('Journal forwarder')).toBe('Cannot deliver'));
                await pass(100);
                visible.mockReturnValue('hidden');
                stage('-sent');
                rewoundElsewhere(stream);
                let before = listed(fake);
                await pass(95_000);
                expect(listed(fake)).toBe(before);
                visible.mockReturnValue('visible');
                await pass(31_000);
                expect(listed(fake)).toBe(before + 1);
                await waitFor(() => expect(chip('Journal forwarder')).toBe('Working'));
                fireEvent.click(within(menu()).getByRole('button', { name: 'Accounts' }));
                await waitFor(() => expect(document.querySelector('.plugins-page')).toBeNull());
                before = listed(fake);
                await pass(95_000);
                expect(listed(fake)).toBe(before);
            });
        } finally {
            visible.mockRestore();
        }
    }, 40_000);

    it('draws nothing again where nothing changed, and keeps what the person opened, typed and focused where it did', async () => {
        await onTheClock('-failed', async ({ fake, stream, stage }) => {
            await open('Journal forwarder');
            await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
            fireEvent.click(within(told()).getByRole('button', { name: 'History' }));
            await waitFor(() => expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(1));
            fireEvent.click(within(section('What it writes')).getByRole('button', { name: 'Send earlier facts…' }));
            const ask = () => within(page()).getByRole('group', { name: 'Send earlier facts again' });
            await waitFor(() => ask());
            fireEvent.input(within(ask()).getByLabelText('Recorded since'), { target: { value: '2026-10-01' } });
            const field = () => within(own()).getByRole<HTMLInputElement>('textbox');
            field().focus();
            fireEvent.input(field(), { target: { value: 'hooks.example.org' } });
            await pass(100);

            const drawn = page().querySelector('.pl-title')!;
            let before = listed(fake);
            await pass(31_000);
            expect(listed(fake)).toBe(before + 1);
            expect(page().querySelector('.pl-title')).toBe(drawn);

            stage('-sent');
            rewoundElsewhere(stream);
            before = listed(fake);
            await pass(31_000);
            expect(listed(fake)).toBe(before + 1);
            await waitFor(() => expect(stateWord()).toBe('Working'));
            expect(within(page()).queryByRole('alert')).toBeNull();
            expect((within(ask()).getByLabelText('Recorded since') as HTMLInputElement).value).toBe('2026-10-01');
            expect(field().value).toBe('hooks.example.org');
            expect(document.activeElement).toBe(field());
            // The History left open holds the new run too, and a read of it that is refused closes nothing.
            await waitFor(() => expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(2));
            stage('-failed');
            fake.unreachable('subscription.runs', (body) => !('limit' in body));
            rewoundElsewhere(stream, 'jrn_rewound_again');
            await pass(31_000);
            await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
            expect(within(section('What it writes')).getAllByRole('listitem')).toHaveLength(2);
            expect(words(page())).not.toContain('Failed to fetch');
        });
    }, 40_000);

    it('reads a History left open again after a read of it was refused, though its kind moved no more', async () => {
        await onTheClock('-failed', async ({ fake, stream, stage }) => {
            await open('Journal forwarder');
            await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
            fireEvent.click(within(told()).getByRole('button', { name: 'History' }));
            const held = () => within(section('What it writes')).getAllByRole('listitem').length;
            await waitFor(() => expect(held()).toBe(1));
            stage('-sent');
            const back = fake.unreachable('subscription.runs', (body) => !('limit' in body));
            rewoundElsewhere(stream);
            await pass(31_000);
            await waitFor(() => expect(stateWord()).toBe('Working'));
            expect(held()).toBe(1);
            back();
            await pass(31_000);
            await waitFor(() => expect(held()).toBe(2));
            // Once it holds them it is read no more.
            const whole = () =>
                fake.calls.filter((each) => each.operation === 'subscription.runs' && !('limit' in each.body)).length;
            const before = whole();
            await pass(31_000);
            expect(whole()).toBe(before);
        });
    }, 40_000);

    it('waits while a date is being picked, whose half would be lost where the page is drawn again', async () => {
        await onTheClock('-failed', async ({ fake }) => {
            await open('Journal forwarder');
            await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
            fireEvent.click(within(section('What it writes')).getByRole('button', { name: 'Send earlier facts…' }));
            const since = () => within(page()).getByLabelText<HTMLInputElement>('Recorded since');
            await waitFor(() => since());
            since().focus();
            await pass(100);
            const before = listed(fake);
            await pass(65_000);
            expect(listed(fake)).toBe(before);
            since().blur();
            await pass(31_000);
            expect(listed(fake)).toBe(before + 1);
        });
    }, 40_000);

    it('adds no read of its own while the page follows facts sent again', async () => {
        await onTheClock('-failed', async ({ fake, stage }) => {
            await open('Journal forwarder');
            await waitFor(() => expect(stateWord()).toBe('Cannot deliver'));
            stage('-retrying');
            await pass(5_000);
            await sendAgain(fake);
            const before = listed(fake);
            // The follow's own reads, 1, 3, 7, 15 and 30 s after the act: the console's tick falls among them.
            await pass(29_000);
            expect(listed(fake)).toBe(before + 4);
        });
    }, 40_000);

    it('says nothing of another plugin’s failure on the row of a plugin that did its part, before or after a later run', async () => {
        await onTheClock('-failed', async ({ stream, stage }) => {
            await listShows('HubSpot');
            await waitFor(() => expect(chip('Journal forwarder')).toBe('Cannot deliver'));
            await waitFor(() =>
                expect(lineAt('HubSpot')).toMatch(/^Writes \d+ kinds? of facts\. Nothing is waiting\.$/),
            );
            expect(row('HubSpot').querySelector<HTMLElement>('.pl-line')!.title).toBe(lineAt('HubSpot'));
            expect(chip('HubSpot')).toBe('Working');
            // Only the plugin that failed waits on the person.
            expect(pluginsRow().querySelector('.count')?.textContent).toBe('1');
            stage('-sent');
            rewoundElsewhere(stream);
            await pass(31_000);
            await waitFor(() =>
                expect(lineAt('HubSpot')).toMatch(/^Writes \d+ kinds? of facts\. Nothing is waiting\.$/),
            );
        });
    }, 40_000);

    it('counts on its row the kinds a plugin was allowed, not the ones its manifest asks for', async () => {
        inSharedStory(() => '-sent');
        await listShows('Journal forwarder');
        await waitFor(() => expect(lineAt('Journal forwarder')).toBe('Writes 1 kind of facts. Nothing is waiting.'));
    });
});
