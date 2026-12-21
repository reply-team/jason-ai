import { cleanup, fireEvent, render, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { session } from '../../api/session';
import { Console } from '../../console/console';
import { attention } from '../../console/needs';
import * as consoleCampaigns from '../../console/campaigns';
import { resetPluginsPage } from '../../console/plugins-page';
import { chats, lines, setup, setupError } from '../../console/state';
import { activatePlugins } from '../../platform/plugin';
import { mode } from '../../platform/mode';
import { browserPlugins } from '../../plugins';
import { route } from '../../router';
import * as classicCampaigns from '../campaigns/store';
import { chatDesktop, stubStream, type StubDesktop } from '../../test/desktop';
import { callsBeyondStart, FakeApi, watch } from '../../test/fake-api';
import { agentHeads } from '../../test/agent-head';

// The Plugins page against one recorded story (PluginsPageExchangesTests): team-chat, a notification plugin named as a
// channel and granted nothing yet, beside crm-notes, a subscriber granted what it asks for, which the release publishes
// newer, and pager-push, which the release publishes and this installation has not installed.

const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();

beforeEach(() => {
    setup.value = null;
    setupError.value = null;
    chats.value = {};
    lines.value = [];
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

/** A desktop from before the package members: it carries none of them, so the page offers the command instead. */
function olderDesktop(): StubDesktop {
    const desktop = chatDesktop();
    const setup = desktop.setup as unknown as Record<string, unknown>;
    for (const member of ['installPlugin', 'updatePlugins', 'removePlugin', 'pluginCatalog', 'pluginInfo'])
        delete setup[member];
    return desktop;
}

function inDesktop(desktop: StubDesktop = chatDesktop()): { fake: FakeApi; desktop: StubDesktop } {
    mode.value = 'live';
    const fake = new FakeApi()
        .answer('system.info', 'system.info/plugins-page')
        .answer('approval.list', 'approval.list/empty')
        .answer('decision.list', 'decision.list/empty')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
        .answer('plugin.list', 'plugin.list/plugins-page')
        .answer('route.list', 'route.list/empty')
        .answer('subscription.list', 'subscription.list/plugins-page')
        .answer('ui.tokens', 'ui.tokens/two');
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
    render(<Console api={fake} desktop={desktop} stream={stubStream().stream} />);
    return { fake, desktop };
}

const side = () => within(document.querySelector<HTMLElement>('.side')!);
const menu = () => side().getByRole('navigation', { name: 'Menu' });
const page = () => document.querySelector<HTMLElement>('.plugins-page')!;
const row = (name: string) =>
    within(page())
        .getAllByRole('listitem')
        .find((each) => each.querySelector('.pl-name')?.textContent?.trim() === name)!;
const section = (name: string) => within(page()).getByRole('region', { name });

/** The Plugins row, once the console has read the plugins and drawn its number: the row is drawn again when it comes. */
const pluginsRow = () => within(menu()).getByRole('button', { name: /^Plugins/ });

async function openPlugins(): Promise<HTMLElement> {
    await waitFor(() => expect(pluginsRow().querySelector('.count')).not.toBeNull());
    fireEvent.click(pluginsRow());
    await waitFor(() => expect(within(page()).getByRole('heading', { name: 'Plugins', level: 1 })).toBeTruthy());
    await waitFor(() => expect(row('Team chat')).toBeTruthy());
    return page();
}

async function openPlugin(name: string): Promise<HTMLElement> {
    await openPlugins();
    // The name opens the plugin's own page, whatever the row's one act is.
    fireEvent.click(within(row(name)).getByRole('button', { name }));
    await waitFor(() => expect(within(page()).getByRole('heading', { name, level: 1 })).toBeTruthy());
    return page();
}

describe('the sidebar', () => {
    it('has Plugins after Accounts, with the number of plugins that wait on the person', async () => {
        inDesktop();
        await waitFor(() =>
            expect(
                within(menu())
                    .getByRole('button', { name: /^Plugins/ })
                    .querySelector('.count')?.textContent,
            ).toBe('1'),
        );
        const names = within(menu())
            .getAllByRole('button')
            .map((each) => words(each).replace(/ \d+$/, ''));
        expect(names.slice(names.indexOf('Accounts'))).toEqual(['Accounts', 'Plugins']);
    });
});

describe('the list', () => {
    it('puts the plugin that needs setup first, says what it waits on, and marks a newer version', async () => {
        inDesktop();
        await openPlugins();
        const items = within(page())
            .getAllByRole('listitem')
            .map((each) => each.querySelector('.pl-name')?.textContent?.trim());
        expect(items).toEqual(['Team chat', 'CRM notes']);
        const chat = row('Team chat');
        expect(within(chat).getByText('Needs setup')).toBeTruthy();
        expect(words(chat)).toContain('Notifications · 1.0.1');
        expect(words(chat)).toContain('Left to do: allow it to reach chat.example.org.');
        expect(within(chat).getByRole('button', { name: 'Set up' })).toBeTruthy();
        const crm = row('CRM notes');
        expect(within(crm).getByText('Working')).toBeTruthy();
        expect(within(crm).getByText('Update 1.0.3')).toBeTruthy();
        expect(words(crm)).toContain('CRM and data · 1.0.2');
        expect(words(crm)).toContain('Writes 3 kinds of facts. Nothing is waiting.');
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

    it('offers what the release publishes and is not installed, with the command where this desktop cannot install', async () => {
        inDesktop(olderDesktop());
        await openPlugins();
        const catalog = section('From the catalog');
        expect(words(catalog)).toContain('pager-push');
        expect(words(catalog)).toContain('jason plugin install pager-push');
        expect(within(catalog).queryByRole('button', { name: 'Install' })).toBeNull();
        expect(within(page()).queryByRole('button', { name: /Update all/ })).toBeNull();
    });
});

describe('a plugin that needs setup', () => {
    it('lists what it asks for as sentences, and allows a host and takes it back', async () => {
        const { fake } = inDesktop();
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
    });

    it('switches its notifications off and on, and says what its settings and its check wait for', async () => {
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
        expect(words(section('Check'))).toContain('Nothing sent yet.');
        expect(page().querySelector('[data-placeholder="test-message"]')).not.toBeNull();
        expect(page().querySelector('[data-placeholder="settings"]')).not.toBeNull();
    });
});

describe('a plugin that writes facts', () => {
    it('lists each kind it is told about, reads a kind’s runs, and sends earlier facts again behind a confirmation', async () => {
        const { fake } = inDesktop();
        fake.answer('subscription.runs', 'subscription.runs/plugins-page-sent').answer(
            'subscription.rewind',
            'subscription.rewind/plugins-page-sent',
        );
        await openPlugin('CRM notes');
        const writes = section('What it writes');
        const kinds = within(writes)
            .getAllByRole('row')
            .slice(1)
            .map((each) => each.querySelector('td')?.textContent);
        expect(kinds).toEqual(['A reply arrived', 'A message was sent', 'Someone was put on do-not-contact']);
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
        expect(within(ask()).getByRole('button', { name: 'Send again' }).hasAttribute('disabled')).toBe(true);
        expect(callsBeyondStart(fake, 'subscription.rewind')).toEqual([]);
        fireEvent.change(within(ask()).getByLabelText('Which facts'), { target: { value: 'message_sent_observed' } });
        fireEvent.input(within(ask()).getByLabelText('Recorded since'), { target: { value: '2026-10-01' } });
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
        await waitFor(() => expect(words(page())).toContain('Sent again: A message was sent.'));
    });
});

describe('the package acts, where the desktop carries them', () => {
    const catalogOf = {
        catalog: 'store',
        generated_at: null,
        skipped: 0,
        plugins: [
            { id: 'pager-push', name: 'Pager push', state: 'ready' as const, kind: 'notification', tags: [] },
            { id: 'crm-notes', name: 'CRM notes', state: 'ready' as const, kind: 'subscriber', tags: [] },
            { id: 'later-one', name: 'Later one', state: 'coming_soon' as const, kind: 'provider', tags: [] },
        ],
    };

    it('installs from the catalog by the desktop and reads the plugins again', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', catalogOf);
        const { fake } = inDesktop(desktop);
        await openPlugins();
        const catalog = section('From the catalog');
        await waitFor(() => expect(words(catalog)).toContain('Pager push'));
        expect(words(catalog)).not.toContain('CRM notes');
        expect(words(catalog)).toContain('Coming soon: Later one.');
        const lists = callsBeyondStart(fake, 'plugin.list').length;
        fireEvent.click(within(catalog).getByRole('button', { name: 'Install' }));
        await waitFor(() =>
            expect(
                desktop.calls.filter((call) => call.name === 'setup.installPlugin').map((call) => call.args),
            ).toEqual([['pager-push']]),
        );
        await waitFor(() => expect(callsBeyondStart(fake, 'plugin.list').length).toBeGreaterThan(lists));
        expect(within(page()).getByRole('button', { name: 'Update all (1)' })).toBeTruthy();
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
        const catalog = section('From the catalog');
        await waitFor(() => expect(words(catalog)).toContain('Pager push'));
        fireEvent.click(within(catalog).getByRole('button', { name: 'Install' }));
        await waitFor(() => expect(words(page())).toContain('This release does not publish pager-push.'));
    });

    it('stands the release’s own list in for a catalog that cannot be read', async () => {
        const desktop = chatDesktop();
        desktop.pluginAnswers.set('setup.pluginCatalog', {
            error: { code: 'plugin_catalog_unreachable', message: 'The catalog could not be read.', retryable: true },
        });
        inDesktop(desktop);
        await openPlugins();
        const catalog = section('From the catalog');
        await waitFor(() => expect(words(catalog)).toContain('pager-push'));
        expect(within(catalog).getByRole('button', { name: 'Install' })).toBeTruthy();
    });
});
