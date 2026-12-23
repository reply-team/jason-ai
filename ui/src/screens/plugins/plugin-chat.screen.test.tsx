import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { session } from '../../api/session';
import { Console } from '../../console/console';
import { attention } from '../../console/needs';
import * as consoleCampaigns from '../../console/campaigns';
import { resetPluginsPage } from '../../console/plugins-page';
import { chats, lines, setup, setupError } from '../../console/state';
import { activatePlugins } from '../../platform/plugin';
import { mode } from '../../platform/mode';
import type { JasonDesktop } from '../../platform/desktop';
import { browserPlugins } from '../../plugins';
import { route } from '../../router';
import * as classicCampaigns from '../campaigns/store';
import { chatDesktop, stubStream, type StubDesktop } from '../../test/desktop';
import { FakeApi, watch } from '../../test/fake-api';
import { agentHeads } from '../../test/agent-head';

// The Plugins page's chat for finding a plugin, against the page's recorded story (PluginsScreenExchangesTests). The
// button begins a chat about no campaign with the desktop's word `plugin`, and only where the desktop's seam lists that
// word (`chat.begins`): an earlier desktop drops a word it does not take and would make a plain chat, so it draws none.
// The empty chat draws its opening line itself: nothing is sent as the person's.

const opening = "Tell me what you want Jason to work with, and I'll find a plugin for it.";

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

function inDesktop(desktop: StubDesktop = chatDesktop()): StubDesktop {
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
        .answer('journal.list', 'journal.list/plugins-page-tested')
        .answer('ui.tokens', 'ui.tokens/two')
        // A send reads the named preferences, for the line under the message box.
        .answer('preference.list', 'preference.list/set')
        .answer(
            'subscription.runs',
            'subscription.runs/plugins-page-sent-latest',
            'subscription.runs/plugins-page-sent',
            'subscription.runs/plugins-page-reply',
            'subscription.runs/plugins-page-suppression',
        );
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
    return desktop;
}

const page = () => document.querySelector<HTMLElement>('.plugins-page')!;
const pluginsRow = () =>
    within(within(document.querySelector<HTMLElement>('.side')!).getByRole('navigation', { name: 'Menu' })).getByRole(
        'button',
        { name: /^Plugins/ },
    );
const calls = (desktop: StubDesktop, name: string) => desktop.calls.filter((each) => each.name === name);

async function openPlugins(): Promise<HTMLElement> {
    await waitFor(() => expect(pluginsRow().querySelector('.count')).not.toBeNull());
    fireEvent.click(pluginsRow());
    await waitFor(() => expect(within(page()).getByRole('heading', { name: 'Plugins', level: 1 })).toBeTruthy());
    return page();
}

describe('the chat for finding a plugin', () => {
    it('is offered on the Plugins page with its line, and opens a new chat begun with the word plugin that draws its opening line and sends nothing', async () => {
        const desktop = inDesktop();
        const plugins = await openPlugins();
        const button = within(plugins).getByRole('button', { name: 'Find a plugin in a new chat' });
        expect(within(plugins).getByText('Tell Jason what you need and it suggests a plugin.')).toBeTruthy();
        fireEvent.click(button);
        await waitFor(() => expect(screen.getByRole('heading', { name: opening })).toBeTruthy());
        // The console's own new chat at its start names no word; the press names `plugin`, once.
        const created = calls(desktop, 'chat.create').map((each) => each.args);
        expect(created.filter((args) => args.length > 0)).toEqual([[undefined, 'plugin']]);
        expect(created.at(-1)).toEqual([undefined, 'plugin']);
        // Its line at the top says what the chat is for.
        expect(screen.getByText('Chat · finding a plugin').className).toBe('chat-whose');
        // The line is the page's own: no turn ran and no message went as the person's, and none of a plain chat's
        // suggestions stands under it.
        expect(calls(desktop, 'chat.send')).toEqual([]);
        expect(screen.queryByRole('heading', { name: 'What should Jason work on?' })).toBeNull();
        const hero = screen.getByRole('heading', { name: opening }).closest('.hero')!;
        expect(hero.nextElementSibling?.classList.contains('sugs') ?? false).toBe(false);
        // The person's first words are sent as they typed them, and the line gives way to them.
        fireEvent.change(screen.getByRole('textbox', { name: 'Your message' }), {
            target: { value: 'Can Jason post to our Mattermost?' },
        });
        fireEvent.click(screen.getByRole('button', { name: 'Send' }));
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        expect(calls(desktop, 'chat.send')[0]!.args[1]).toBe('Can Jason post to our Mattermost?');
        await waitFor(() => expect(screen.queryByRole('heading', { name: opening })).toBeNull());
    });

    it('stands on the search’s line, after the field, and a search that finds nothing names it', async () => {
        inDesktop();
        const plugins = await openPlugins();
        const tools = plugins.querySelector<HTMLElement>('.pl-tools')!;
        expect([...tools.children].map((each) => each.className)).toEqual(['pl-search', 'pl-find']);
        expect(
            within(tools.querySelector<HTMLElement>('.pl-find')!).getByRole('button', {
                name: 'Find a plugin in a new chat',
            }),
        ).toBeTruthy();
        const search = within(tools).getByRole('searchbox', { name: 'Search plugins' });
        fireEvent.input(search, { target: { value: 'mattermost' } });
        await waitFor(() =>
            expect((page().textContent ?? '').replace(/\s+/g, ' ')).toContain(
                'No plugin matches “mattermost”. Find a plugin in a new chat, and Jason suggests one for what you need.',
            ),
        );
    });

    it('is not offered by a desktop of an earlier version, whose seam names no word of beginning', async () => {
        const desktop = chatDesktop();
        delete (desktop.chat as Partial<JasonDesktop['chat']>).begins;
        inDesktop(desktop);
        const plugins = await openPlugins();
        expect(within(plugins).queryByRole('button', { name: 'Find a plugin in a new chat' })).toBeNull();
        expect(within(plugins).queryByText('Tell Jason what you need and it suggests a plugin.')).toBeNull();
        // Its place stays empty, and a search that finds nothing names no button.
        expect(plugins.querySelector('.pl-find')!.children).toHaveLength(0);
        fireEvent.input(within(plugins).getByRole('searchbox', { name: 'Search plugins' }), {
            target: { value: 'mattermost' },
        });
        await waitFor(() => expect(plugins.textContent).toContain('No plugin matches “mattermost”.'));
        expect(plugins.textContent).not.toContain('Find a plugin in a new chat');
    });

    it('is not offered by a desktop whose words of beginning do not name it', async () => {
        const desktop = chatDesktop();
        (desktop.chat as { begins: readonly string[] }).begins = ['start'];
        inDesktop(desktop);
        const plugins = await openPlugins();
        expect(within(plugins).queryByRole('button', { name: 'Find a plugin in a new chat' })).toBeNull();
    });
});
