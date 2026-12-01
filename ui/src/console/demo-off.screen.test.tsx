import { act as flush, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { session } from '../api/session';
import type { DesktopSetup } from '../platform/desktop';
import { loadMode, mode, modeRefusal, modeUnopened } from '../platform/mode';
import { activatePlugins } from '../platform/plugin';
import { registry } from '../platform/slots';
import { browserPlugins } from '../plugins';
import { parseRoute, route } from '../router';
import * as classicCampaigns from '../screens/campaigns/store';
import {
    chatDesktop,
    replyAccount,
    setupFound,
    stubStream,
    withReplyAccounts,
    type StubDesktop,
} from '../test/desktop';
import { FakeApi, watch } from '../test/fake-api';
import * as consoleCampaigns from './campaigns';
import { Console } from './console';
import { attention } from './needs';
import { chats, here, lines, setup, setupError } from './state';

// In the demo the page's acts that connect or change a real account are off and say why, once per card; in Live they
// are on. Reads stay: the accounts shown are whatever the installation holds. Connecting an AI is not one of them.

const sentence = 'Not in the demo: accounts are connected in your own installation.';

const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();

async function renderAt(
    kept: 'live' | 'demo',
    panel: 'Connect' | 'Accounts',
    reply: Partial<DesktopSetup['reply']> = {},
    status: DesktopSetup = setupFound,
): Promise<StubDesktop> {
    const desktop = chatDesktop({
        ...status,
        reply: { ...status.reply, ...reply },
        plugins: status.plugins.map((each) => (each.id === 'ntfy' ? { ...each, binding: true } : each)),
    });
    desktop.modeKept = kept;
    await loadMode(desktop);
    const fake = new FakeApi()
        .answer('approval.list', 'approval.list/pending')
        .answer('decision.list', 'decision.list/pending')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
        .answer('plugin.list', 'plugin.list/none')
        .answer('route.list', 'route.list/empty')
        .answer('ui.tokens', 'ui.tokens/two')
        .answer('system.info', 'system.info/with-ui');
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
    render(<Console api={fake} desktop={desktop} stream={stubStream().stream} />);
    // Live's sidebar draws neither row, so each is brought forward as a link does it.
    await waitFor(() => screen.getByRole('button', { name: /^Needs you/ }));
    if (panel === 'Connect') flush(() => here().dock.show('connect'));
    else {
        const address = registry
            .list('screen')
            .find((each) => each.id === 'accounts')!
            .href();
        flush(() => here().dock.page(parseRoute(address)));
    }
    await waitFor(() => {
        if (panel === 'Connect') expect(document.querySelector('.plugin')).not.toBeNull();
        else expect(document.querySelector('.acct')).not.toBeNull();
    });
    return desktop;
}

const replyCard = () => within(document.body).getByText('Reply', { selector: 'b' }).closest<HTMLElement>('.card')!;
/** The Accounts page's card of the account, under its Reply section. */
const accountCard = () => document.querySelector<HTMLElement>('.reply-account')!;
const button = (inside: HTMLElement, name: string) => within(inside).getByRole('button', { name }) as HTMLButtonElement;
const notes = () => screen.queryAllByRole('note').filter((each) => words(each) === sentence);
const rowOf = (card: HTMLElement) =>
    within(card).getByText('Sales inbox', { selector: 'strong' }).closest<HTMLElement>('.acct')!;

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
});

afterEach(() => {
    cleanup();
    mode.value = 'live';
    modeRefusal.value = null;
    modeUnopened.value = null;
});

describe('The Connect panel in the demo', () => {
    it('keeps the bar on it, and says once on each of the Reply and Plugins cards that accounts are not connected here', async () => {
        await renderAt('demo', 'Connect');
        expect(screen.getAllByRole('region', { name: 'Mode bar' })).toHaveLength(1);
        expect(notes()).toHaveLength(2);
        expect(within(replyCard()).getAllByRole('note').map(words)).toContain(sentence);
    });

    it('turns off Sign in with Reply, the API key, Connect a mailbox or LinkedIn and every act on a mailbox’s or a LinkedIn account’s row, and still lists them', async () => {
        const desktop = await renderAt('demo', 'Connect');
        const card = replyCard();
        expect(words(card)).toContain('Sales inbox');
        expect(button(card, 'Connect a mailbox or LinkedIn').disabled).toBe(true);
        const acts = within(rowOf(card)).getAllByRole('button') as HTMLButtonElement[];
        expect(acts.map(words)).toEqual(['Limits', 'Unblock', 'Delete']);
        for (const each of acts) expect(each.disabled).toBe(true);
        for (const each of [...acts, button(card, 'Connect a mailbox or LinkedIn')]) fireEvent.click(each);
        expect(card.querySelector('.connect-sender')).toBeNull();
        cleanup();
        // A card not signed in offers the sign-in, turned off the same way.
        const signedOut = await renderAt('demo', 'Connect', { signedIn: false, user: null, accounts: [] });
        const out = replyCard();
        for (const name of ['Sign in with Reply', 'Use key']) expect(button(out, name).disabled).toBe(true);
        fireEvent.click(button(out, 'Sign in with Reply'));
        expect(
            [...desktop.calls, ...signedOut.calls].filter(
                (each) => each.name.startsWith('setup.reply') || each.name === 'setup.connectReply',
            ),
        ).toEqual([]);
    });

    it('turns off Add Reply account, Sign out and Remove on the Accounts page, and none of them runs', async () => {
        const mailbox = {
            id: 'm_1',
            channel: 'email',
            name: 'Sales inbox',
            address: 'sales@example.test',
            status: 'connected',
        };
        const accounts = withReplyAccounts(setupFound, [
            replyAccount('default', { default: true, signedIn: true, user: 'ada@example.test', senders: [mailbox] }),
            replyAccount('spare'),
        ]);
        const desktop = await renderAt('demo', 'Accounts', {}, accounts);
        const page = document.querySelector<HTMLElement>('.reply-accounts')!;
        const card = (name: string) => within(page).getByRole('region', { name: `Reply account ${name}` });
        fireEvent.input(within(page).getByRole('textbox', { name: 'Name for a new Reply account' }), {
            target: { value: 'Made-up Ops' },
        });
        const controls = [
            button(page, 'Add Reply account'),
            button(card('default'), 'Sign out'),
            button(card('spare'), 'Remove'),
        ];
        for (const each of controls) {
            expect(each.disabled).toBe(true);
            each.disabled = false;
            fireEvent.click(each);
        }
        expect(
            desktop.calls.filter((each) =>
                ['setup.addAccount', 'setup.signOut', 'setup.removeAccount'].includes(each.name),
            ),
        ).toEqual([]);
    });

    it('does not run a stale control either: the act itself refuses in the demo', async () => {
        const desktop = await renderAt('demo', 'Connect');
        const card = replyCard();
        const add = button(card, 'Connect a mailbox or LinkedIn');
        add.disabled = false;
        fireEvent.click(add);
        const del = button(rowOf(card), 'Delete');
        del.disabled = false;
        fireEvent.click(del);
        expect(card.querySelector('.connect-sender')).toBeNull();
        expect(desktop.calls.some((each) => each.name === 'setup.replyDelete')).toBe(false);
    });

    it('turns off configuring and disconnecting a notification plugin', async () => {
        const desktop = await renderAt('demo', 'Connect');
        const plugin = document.querySelector<HTMLElement>('.plugin[data-id="ntfy"]')!;
        for (const name of ['Configure', 'Disconnect', 'Use the public server']) {
            const each = button(plugin, name);
            expect(each.disabled).toBe(true);
            fireEvent.click(each);
        }
        expect(desktop.calls.some((each) => each.name === 'setup.configurePlugin')).toBe(false);
    });

    it('leaves connecting an AI alone: a program Install and a model key Save key stay on', async () => {
        await renderAt('demo', 'Connect');
        const ai = within(document.body).getByText('AI', { selector: 'b' }).closest<HTMLElement>('.card')!;
        expect(button(ai, 'Install').disabled).toBe(false);
        const keys = within(document.body).getByText('Model keys', { selector: 'b' }).closest<HTMLElement>('.card')!;
        expect(button(keys, 'Save key').disabled).toBe(false);
        expect(words(ai)).not.toContain(sentence);
        expect(words(keys)).not.toContain(sentence);
    });
});

describe('The Reply CLI in the demo', () => {
    const missing = { cli: { found: false, version: null, install: 'reply-cli' } };
    const old = {
        cli: { found: true, version: '0.1.0', install: 'reply-cli' },
        belowMinimum: 'This Reply CLI is older than the one Jason needs.',
    };
    const installs = (desktop: StubDesktop) => desktop.calls.filter((each) => each.name === 'setup.installProgram');

    it('turns off Install when the CLI is missing, with the sentence, and runs nothing', async () => {
        const desktop = await renderAt('demo', 'Connect', missing);
        const install = button(replyCard(), 'Install');
        expect(install.disabled).toBe(true);
        expect(within(replyCard()).getAllByRole('note').map(words)).toContain(sentence);
        install.disabled = false;
        fireEvent.click(install);
        expect(installs(desktop)).toEqual([]);
    });

    it('turns off Update when the CLI is below the minimum, and runs nothing', async () => {
        const desktop = await renderAt('demo', 'Connect', old);
        const update = button(replyCard(), 'Update');
        expect(update.disabled).toBe(true);
        update.disabled = false;
        fireEvent.click(update);
        expect(installs(desktop)).toEqual([]);
    });

    it('keeps both on in Live', async () => {
        await renderAt('live', 'Connect', missing);
        expect(button(replyCard(), 'Install').disabled).toBe(false);
        cleanup();
        await renderAt('live', 'Connect', old);
        expect(button(replyCard(), 'Update').disabled).toBe(false);
    });
});

describe('The Accounts page in the demo', () => {
    it('keeps the bar, lists the accounts, and says once, in the Reply section, that the Reply cards’ acts are off', async () => {
        await renderAt('demo', 'Accounts');
        expect(screen.getAllByRole('region', { name: 'Mode bar' })).toHaveLength(1);
        const card = accountCard();
        expect(words(card)).toContain('Sales inbox');
        expect(within(replyCard()).getAllByRole('note').map(words)).toEqual([sentence]);
        expect(notes()).toHaveLength(1);
        expect(button(card, 'Connect a mailbox or LinkedIn').disabled).toBe(true);
    });
});

describe('The same screens in Live', () => {
    it('say nothing of the demo and keep every act on the Connect panel', async () => {
        await renderAt('live', 'Connect');
        expect(screen.queryByText(/nothing is sent/)).toBeNull();
        expect(notes()).toHaveLength(0);
        const card = replyCard();
        expect(button(card, 'Connect a mailbox or LinkedIn').disabled).toBe(false);
        const plugin = document.querySelector<HTMLElement>('.plugin[data-id="ntfy"]')!;
        for (const name of ['Configure', 'Disconnect']) expect(button(plugin, name).disabled).toBe(false);
        fireEvent.click(button(card, 'Connect a mailbox or LinkedIn'));
        await waitFor(() => expect(replyCard().querySelector('.connect-sender')).not.toBeNull());
    });

    it('keep the Accounts page Reply card on, with no sentence', async () => {
        await renderAt('live', 'Accounts');
        expect(screen.queryByText(/nothing is sent/)).toBeNull();
        expect(notes()).toHaveLength(0);
        expect(button(accountCard(), 'Connect a mailbox or LinkedIn').disabled).toBe(false);
    });
});
