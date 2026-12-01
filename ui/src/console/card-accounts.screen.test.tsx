import { readFileSync } from 'node:fs';
import { act as flush, fireEvent, render, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../api/session';
import type { DesktopAccount, DesktopConversationRecord, DesktopKeptEntry, DesktopSetup } from '../platform/desktop';
import { mode } from '../platform/mode';
import { activatePlugins } from '../platform/plugin';
import { browserPlugins } from '../plugins';
import { route } from '../router';
import * as classicCampaigns from '../screens/campaigns/store';
import {
    journalLine,
    replyAccount,
    setupFound,
    stubDesktop,
    stubStream,
    withReplyAccounts,
    type StubDesktop,
    type StubStream,
} from '../test/desktop';
import { callsBeyondStart, FakeApi, watch } from '../test/fake-api';
import { agentHeads } from '../test/agent-head';
import { nothingWaitsInChats } from '../test/waiting';
import { clock } from '../time/format';
import { acts } from './card-acts';
import { cardReads } from './card-frame';
import * as consoleCampaigns from './campaigns';
import { resetDialogs } from './connect';
import { Console } from './console';
import { attention } from './needs';
import { chats, conversations, feedId, feedUnseen, setupBusy } from './state';
import { forgetWaiting } from './waiting';

// The accounts card the chat's AI asks for, as a person meets it: under its header, when it was read and a Refresh, the
// provider's part as the desktop reads Reply now, one block for each Reply account it shows (the accounts the AI named,
// or the conversation's own: the ones its agent's sends go through, or the default), each headed and signed in as the
// Accounts page says it, with its mailboxes and LinkedIn accounts in Reply's own words for their state, and the channels
// Reply did not list and why; and under them, only where it says something wrong, the plugin the runtime routes the
// conversation's sends to and its state as the runtime answers it. Neither part has a caption. It reads once when drawn
// and again only on its Refresh, never on a journal line or a change the desktop reports; it acts on nothing.

const setupChat = 'conv_01JDACCOUNTS00000000000000S';
const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
const fenced = (value: unknown) => `\`\`\`card\n${JSON.stringify(value)}\n\`\`\``;
const asking = (text = `Here is where your accounts stand.\n\n${fenced({ kind: 'accounts' })}`): DesktopKeptEntry => ({
    kind: 'text',
    text,
});
const setUp = (entries: DesktopKeptEntry[]) => ({ id: setupChat, campaignId: null, title: 'Sending', entries });
const turn = (): DesktopKeptEntry[] => [{ kind: 'user', text: 'Which accounts can send?' }, asking()];
/** A turn that ends in the card naming these Reply accounts, in this order. */
const naming = (...names: string[]): DesktopKeptEntry[] => [
    { kind: 'user', text: 'Show me these.' },
    asking(
        `Here they are.\n\n${fenced({ kind: 'accounts', accounts: names.map((name) => ({ type: 'reply', name })) })}`,
    ),
];
/**
 * An agent's chat, by the campaign the fixtures of the accounts-by-route story number, under the name the console's own
 * list of agents gives it.
 */
const agentChat = (campaignId: string, title: string, entries: DesktopKeptEntry[] = turn()) => ({
    id: `conv_01JDACCOUNTS00000000000000${campaignId.slice(-1)}`,
    campaignId,
    title,
    entries,
});

/** Reply as the desktop reads it: signed in and used by Jason, with an account in each of Reply's words for a state. */
const everyState: DesktopSetup = {
    ...setupFound,
    reply: {
        ...setupFound.reply,
        user: 'owner@example.test',
        accounts: [
            { id: 'a1', channel: 'email', name: 'Sales inbox', address: 'sales@example.test', status: 'connected' },
            { id: 'a2', channel: 'email', name: 'Old inbox', address: 'old@example.test', status: 'disconnected' },
            { id: 'a3', channel: 'email', name: 'Shared inbox', address: 'team@example.test', status: 'unknown' },
            { id: 'a4', channel: 'linkedin', name: 'Owner Example', address: 'owner-li', status: 'enabled' },
            { id: 'a5', channel: 'linkedin', name: 'Second Seat', address: 'second-li', status: 'disabled' },
            { id: 'a6', channel: 'linkedin', name: 'Third Seat', address: 'third-li', status: 'cookieInvalid' },
            { id: 'a7', channel: 'linkedin', name: 'Fourth Seat', address: 'fourth-li', status: 'dailyLimitReached' },
            { id: 'a8', channel: 'email', name: 'New inbox', address: 'new@example.test', status: 'warmingUp' },
            { id: 'a9', channel: 'email', name: 'Quiet inbox', address: 'quiet@example.test', status: '' },
        ],
    },
};

/** The team the default Reply account is bound to, and the organization it belongs to, as Reply named them. */
const ownTeam = { id: '2001', name: 'Default Team', org: { id: '7', name: 'Example Org' } };

/**
 * A desktop of this version with four Reply accounts: `outbound`, the default, signed in and bound to its team, with an
 * account in each of Reply's words for a state; `social`, which global routes name for both LinkedIn messages and LinkedIn
 * invitations, in a team outside any organization; `default`, signed out, last signed in elsewhere; `staging`, on another
 * Reply than production, in a team with no name. `social` is noted as last signed in too, which its card says nothing of
 * while it is signed in.
 */
const accountsState: DesktopSetup = withReplyAccounts(setupFound, [
    replyAccount('outbound', {
        default: true,
        signedIn: true,
        user: 'owner@example.test',
        team: ownTeam,
        senders: everyState.reply.accounts,
    }),
    replyAccount('social', {
        defaultFor: [
            { kind: 'channel', operation: 'message.send', channel: 'linkedin' },
            { kind: 'operation', operation: 'social_invitation.send' },
        ],
        signedIn: true,
        user: 'social@example.test',
        team: { id: '2003', name: 'Social Team', org: null },
        senders: [{ id: 'b1', channel: 'linkedin', name: 'Social Seat', address: 'social-li', status: 'enabled' }],
        lastSignIn: { user: 'social@example.test', team: { id: '2003', name: 'Social Team', org: null } },
    }),
    replyAccount('default', { lastSignIn: { user: 'old@example.test', team: { id: '2009', name: 'Old Team' } } }),
    replyAccount('staging', {
        signedIn: true,
        user: 'dev@example.test',
        team: { id: '9', name: '' },
        nonProductionApi: 'https://api.staging.example.test',
    }),
]);
/** The same desktop with one account changed. */
const changed = (name: string, over: Partial<DesktopAccount>, state: DesktopSetup = accountsState): DesktopSetup =>
    withReplyAccounts(
        setupFound,
        state.accounts!.accounts.map((each) => (each.name === name ? { ...each, ...over } : each)),
        { notRead: state.accounts!.notRead, noDefault: state.accounts!.noDefault },
    );

function renderConsole(
    records: (Partial<DesktopConversationRecord> & { id: string })[],
    desktop: StubDesktop = stubDesktop(everyState),
    fake: FakeApi = new FakeApi(),
    journal: StubStream = stubStream(),
): { fake: FakeApi; desktop: StubDesktop; journal: StubStream } {
    if (!fake.offers('plugin.list')) fake.answer('plugin.list', 'plugin.list/card-accounts-reply');
    if (!fake.offers('route.list')) fake.answer('route.list', 'route.list/card-accounts-reply');
    nothingWaitsInChats(fake)
        .answer('approval.list', 'approval.list/pending')
        .answer('decision.list', 'decision.list/pending')
        .answer('preference.list', 'preference.list/set')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
        .answer('system.info', 'system.info/with-ui');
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
    for (const record of records) desktop.keep(record);
    render(<Console api={fake} desktop={desktop} stream={journal.stream} />);
    return { fake, desktop, journal };
}

async function openChat(title: string): Promise<HTMLElement> {
    await waitFor(() => {
        const list = within(document.querySelector<HTMLElement>('.side')!).getByRole('navigation', {
            name: 'Conversations',
        });
        fireEvent.click(within(list).getByRole('button', { name: title }));
        expect(document.querySelector('.area > .pane:not([hidden]) .chat-panel')).not.toBeNull();
    });
    return document.querySelector<HTMLElement>('.area > .pane:not([hidden])')!;
}

const card = (pane: HTMLElement) => within(pane).getByRole('group', { name: 'Accounts' });
/** The card once it has read: its "As of" is there and nothing is being read. */
const read = (pane: HTMLElement) =>
    waitFor(() => {
        const shown = card(pane);
        expect(within(shown).getByText(/^As of /)).toBeTruthy();
        expect(within(shown).queryByText('Reading...')).toBeNull();
        return shown;
    });
const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();
/** Reply's part of a card: the facts read from Reply now. */
const fromReply = (shown: HTMLElement): HTMLElement => {
    const part = shown.querySelector<HTMLElement>('.card-facts.card-provider');
    expect(part).not.toBeNull();
    return part!;
};
/** The runtime's part of a card: what is wrong with where its sends go, and the way to the Accounts page. */
const onRecord = (shown: HTMLElement): HTMLElement => {
    const part = shown.querySelector<HTMLElement>('.card-facts:not(.card-provider)');
    expect(part).not.toBeNull();
    return part!;
};
const count = (desktop: StubDesktop, name: string) => desktop.calls.filter((each) => each.name === name).length;
// The console's own read at its start, for the mode strip, is not the card's.
const asked = (fake: FakeApi, operation: string) => callsBeyondStart(fake, operation).length;
const rows = (shown: HTMLElement) =>
    [...shown.querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('td')].map((cell) => words(cell)));
/** The blocks of Reply's part, one per Reply account shown. */
const sections = (part: HTMLElement) => [...part.querySelectorAll<HTMLElement>('.card-acct')];
/** What a person sees of an element: its words, but the hints the page shows only under the pointer or the focus. */
const drawnWords = (element: Element) => {
    const drawn = element.cloneNode(true) as Element;
    drawn.querySelectorAll('.acct-elsewhere-hint, .acct-mark-hint').forEach((hint) => hint.remove());
    return words(drawn);
};
/** Each section's head as the Accounts page heads its card: "Reply account", its name, its marks and its one status. */
const heads = (part: HTMLElement) => sections(part).map((each) => drawnWords(each.querySelector('.acct-head')!));
/** The sign-ins of a part as the Accounts page draws them: each Login and Team row, or that the sign-in could not be read. */
const signIns = (part: HTMLElement) =>
    [...part.querySelectorAll('.reply-state.setrow, .reply-state > .setrow')].map(words);
/** The plain lines a part says, and its warnings: what could not be read, or waits on Accounts. */
const notes = (part: HTMLElement) => [...part.querySelectorAll('.card-note')].map(words);
const warned = (part: HTMLElement) => [...part.querySelectorAll('.ask-w')].map(words);
/** What Reply's part says first where the desktop's look could not read Jason's routes. */
const routesUnread =
    'Jason’s routes could not be read: which Reply account is the default is not known, and a Reply account only a route names is not shown.';
/** A bare "account" in what a person reads: only a Reply account and a LinkedIn account are said. */
const bareAccount = /(?<!(Reply|LinkedIn) )\baccounts?\b/;

beforeEach(() => {
    chats.value = {};
    conversations.value = [];
    acts.value = {};
    cardReads.value = {};
    consoleCampaigns.campaigns.value = [];
    consoleCampaigns.read.value = false;
    classicCampaigns.shown.value = null;
    attention.loaded.value = false;
    attention.detail.value = null;
    forgetWaiting();
    feedId.value = null;
    feedUnseen.value = false;
    // A sign-in a row starts on the Accounts page is the page's state, which outlives the row.
    resetDialogs();
    setupBusy.value = null;
});

afterEach(() => {
    vi.restoreAllMocks();
    mode.value = 'live';
});

/** Opens the Feed from the sidebar's menu and returns its pane. */
async function openFeed(): Promise<HTMLElement> {
    await waitFor(() => {
        const menu = within(document.querySelector<HTMLElement>('.side')!).getByRole('navigation', { name: 'Menu' });
        fireEvent.click(within(menu).getByRole('button', { name: /^Feed/ }));
        expect(document.querySelector('.area > .pane:not([hidden]) .chat-panel')).not.toBeNull();
    });
    return document.querySelector<HTMLElement>('.area > .pane:not([hidden])')!;
}

describe('the accounts card', () => {
    it('in a chat about no campaign shows the default Reply account headed, marked and given its status as the Accounts page heads its card, its sign-in as Login and Team rows, its mailboxes and LinkedIn accounts each in Reply’s own word with no header row, and nothing of the route the runtime holds while it is well', async () => {
        renderConsole([setUp(turn())], stubDesktop(accountsState));
        const pane = await openChat('Sending');
        const shown = await read(pane);
        expect(words(shown).startsWith('Accounts')).toBe(true);
        // The block itself never reaches the page; the words before it keep the speaker's name, the card has none.
        expect(pane.textContent).not.toContain('"kind"');
        expect(within(pane).getByText('Here is where your accounts stand.')).toBeTruthy();
        expect(shown.querySelector('.who')).toBeNull();
        const provider = fromReply(shown);
        // The default alone, never the other accounts; its team named with its organization, never by a number.
        // Headed as the Accounts page heads its card: "Reply account", its name, its mark as the default, and at the head's
        // right its one status. Breaks if the card names or marks an account in other words than the Accounts page.
        expect(heads(provider)).toEqual(['Reply account “outbound” Used for campaigns Ready']);
        expect(words(provider.querySelector('.acct-head > .acct-status:last-child')!)).toBe('Ready');
        // Its sign-in as the page's two labelled rows, Login and Team, the organization in brackets.
        expect(
            [...provider.querySelectorAll('.acct-field')].map((row) => [
                words(row.querySelector('.acct-label')!),
                words(row.querySelector('.grow')!),
            ]),
        ).toEqual([
            ['Login', 'owner@example.test'],
            ['Team', 'Default Team (Example Org)'],
        ]);
        expect(words(provider)).not.toContain('2001');
        // Whether the runtime's plugin uses the sign-in is not the card's to say: the account is there as the default.
        expect(words(provider)).not.toMatch(/uses this sign-in|does not use/);
        expect(words(provider)).not.toMatch(bareAccount);
        // The rows read without a header row: a name over its address, a channel by its glyph and word, a state as a chip.
        expect(provider.querySelectorAll('thead, th')).toHaveLength(0);
        expect(rows(provider)).toEqual([
            ['Sales inbox sales@example.test', 'Email', 'connected'],
            ['Old inbox old@example.test', 'Email', 'disconnected'],
            ['Shared inbox team@example.test', 'Email', 'unknown'],
            ['Owner Example owner-li', 'LinkedIn', 'enabled'],
            ['Second Seat second-li', 'LinkedIn', 'disabled'],
            ['Third Seat third-li', 'LinkedIn', 'cookieInvalid'],
            ['Fourth Seat fourth-li', 'LinkedIn', 'dailyLimitReached'],
            ['New inbox new@example.test', 'Email', 'warmingUp'],
            ['Quiet inbox quiet@example.test', 'Email', 'none given'],
        ]);
        // The account is its name over its address, the channel has a glyph, the status is a chip in Reply's own word, and
        // only the two words Reply uses for a usable account are green.
        const chips = [...provider.querySelectorAll('.acct-chip')];
        expect(chips.map((each) => [each.textContent, each.classList.contains('ready')])).toEqual([
            ['connected', true],
            ['disconnected', false],
            ['unknown', false],
            ['enabled', true],
            ['disabled', false],
            ['cookieInvalid', false],
            ['dailyLimitReached', false],
            ['warmingUp', false],
            ['none given', false],
        ]);
        expect(provider.querySelectorAll('tbody .acct-chan svg')).toHaveLength(9);
        expect(provider.querySelector('tbody tr .acct-name')?.textContent).toBe('Sales inbox');
        expect(provider.querySelector('tbody tr .acct-sub')?.textContent).toBe('sales@example.test');
        // The default route sends through Reply's plugin, listed and valid: nothing is wrong, so the runtime's part has no
        // line of its own, only the way to the Accounts page; and nothing of the runtime's stands among Reply's facts.
        expect(words(onRecord(shown))).toBe('Open Accounts');
        expect(words(provider)).not.toContain('Its state');
    });

    it('draws its header at plain weight and no caption over its parts: Reply’s accounts come first, with nothing over them, and the runtime’s part after them has none either', async () => {
        renderConsole([setUp(turn())]);
        const pane = await openChat('Sending');
        const shown = await read(pane);
        // Breaks if "Read from Reply now" or "On record now" comes back over this card's parts: they meant nothing to a
        // person reading it. The other data cards keep "On record now".
        const captions = [...shown.querySelectorAll('.card-head, .card-rec, .card-lab')];
        expect(captions.map((each) => words(each))).toEqual(['Accounts']);
        expect(words(shown)).not.toMatch(/Read from Reply now|On record now/i);
        expect(fromReply(shown).firstElementChild?.classList.contains('card-acct')).toBe(true);
        for (const caption of captions) {
            expect(caption.closest('b, strong')).toBeNull();
            expect(caption.querySelector('b, strong')).toBeNull();
            expect(caption.classList.contains('card-who')).toBe(false);
        }
    });

    it('from a desktop of an earlier version, which sends no Reply accounts, shows its one Reply state as one section with no name: signed out, or its sign-in not read, and nothing of it without the Reply CLI; never whether the runtime’s plugin uses the sign-in', async () => {
        const out: DesktopSetup = {
            ...setupFound,
            reply: { ...setupFound.reply, signedIn: false, user: null, wired: false, accounts: [] },
        };
        const desktop = stubDesktop(out);
        renderConsole([setUp(turn())], desktop);
        const pane = await openChat('Sending');
        const provider = fromReply(await read(pane));
        // One section, headed "Reply account" alone with its status: this desktop cannot name its account.
        expect(heads(provider)).toEqual(['Reply account Not signed in']);
        expect(signIns(provider)).toEqual([]);
        expect(provider.querySelector('table')).toBeNull();
        expect(words(provider)).not.toMatch(/plugin/);

        // Each answer below is read on Refresh, as the card reads again, until it says what that answer alone says.
        const again = async (reply: DesktopSetup['reply'], says: string) => {
            desktop.setup.status = () => Promise.resolve({ ...setupFound, reply });
            fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
            return waitFor(() => {
                const part = fromReply(card(pane));
                expect(words(part)).toContain(says);
                return part;
            });
        };
        // A sign-in that could not be read: said in the card's voice, never as not signed in.
        const authUnread = await again({ ...out.reply, notRead: ['auth'] }, 'The Reply sign-in could not be read.');
        expect(heads(authUnread)).toEqual(['Reply account Could not be read']);
        expect(signIns(authUnread)).toEqual(['The Reply sign-in could not be read.']);
        // Whether the runtime's plugin uses the sign-in, read or not, is said nowhere: signed in, and the lists empty.
        const routeUnread = await again(
            { ...setupFound.reply, user: 'owner@example.test', wired: false, accounts: [], notRead: ['route'] },
            'Login owner@example.test',
        );
        expect(heads(routeUnread)).toEqual(['Reply account Ready']);
        expect(signIns(routeUnread)).toEqual(['Login owner@example.test']);
        expect([...warned(routeUnread), ...notes(routeUnread)]).toEqual([]);
        // Without the Reply CLI nothing was asked: it says only that.
        const missing = await again(
            { ...out.reply, cli: { found: false, version: null, install: 'reply' } },
            'not found',
        );
        expect(notes(missing)).toEqual(['The Reply CLI was not found.']);
        expect([...sections(missing), ...warned(missing)]).toEqual([]);
        // A desktop older still sends no such word: signed out is said as it was.
        const older: Partial<DesktopSetup['reply']> = { ...out.reply };
        delete older.notRead;
        const said = await again(older as DesktopSetup['reply'], 'Not signed in');
        expect([heads(said), signIns(said)]).toEqual([['Reply account Not signed in'], []]);
    });

    it('says which channels Reply did not list, and why; and why it asked for no list: a Reply CLI below the minimum in the desktop’s own sentence, one whose version could not be read in its own', async () => {
        const partly: DesktopSetup = {
            ...setupFound,
            reply: {
                ...setupFound.reply,
                absent: ['linkedin'],
                unread: ['email'],
                accounts: [
                    { id: 'a4', channel: 'linkedin', name: 'Owner Example', address: 'owner-li', status: 'enabled' },
                ],
            },
        };
        const desktop = stubDesktop(partly);
        renderConsole([setUp(turn())], desktop);
        const pane = await openChat('Sending');
        const provider = fromReply(await read(pane));
        expect(notes(provider)).toEqual(['LinkedIn is not in this Reply account’s plan or role, so Reply lists none.']);
        expect(warned(provider)).toEqual(['Mailboxes could not be read from Reply.']);
        expect(rows(provider)).toEqual([['Owner Example owner-li', 'LinkedIn', 'enabled']]);

        const below = 'Managing Reply accounts here needs the Reply CLI 0.23.2 or later: update the Reply CLI.';
        const belowState: DesktopSetup = {
            ...setupFound,
            reply: {
                ...setupFound.reply,
                cli: { found: true, version: '0.22.0', install: 'reply' },
                accounts: [],
                belowMinimum: below,
            },
        };
        // Below the minimum, the lists were not asked: the desktop's sentence, as text, before the sign-in it read.
        desktop.setup.status = () => Promise.resolve(belowState);
        fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
        const asked = await waitFor(() => {
            const part = fromReply(card(pane));
            expect(words(part)).toContain(below);
            return part;
        });
        expect(notes(asked)).toEqual([below]);
        expect(signIns(asked)).toEqual(['Login person@example.test']);
        expect(warned(asked)).toEqual([]);
        expect(asked.querySelectorAll('button')).toHaveLength(0);

        // A version that could not be read: said in the card's voice, never as below the minimum.
        desktop.setup.status = () =>
            Promise.resolve({
                ...belowState,
                reply: {
                    ...belowState.reply,
                    cli: { found: true, version: null, install: 'reply' },
                    notRead: ['version'],
                },
            });
        fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
        const unread = await waitFor(() => {
            const part = fromReply(card(pane));
            expect(warned(part)).toEqual(['The Reply CLI’s version could not be read.']);
            return part;
        });
        expect(signIns(unread)).toEqual(['Login person@example.test']);
        expect(words(unread)).not.toContain('or later');
    });

    it('is drawn in the Feed and reads once there, showing the default Reply account as a chat about no campaign does', async () => {
        // The Feed's row is in the demo's sidebar.
        mode.value = 'demo';
        const { fake } = renderConsole(
            [{ id: 'conv_01JDACCOUNTS00000000000000F', campaignId: null, title: 'Feed', main: true, entries: turn() }],
            stubDesktop(accountsState),
        );
        const feed = await openFeed();
        const shown = await read(feed);
        expect(heads(fromReply(shown))).toEqual(['Reply account “outbound” Used for campaigns Ready']);
        expect(within(shown).getByText('sales@example.test')).toBeTruthy();
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([1, 1]);
    });

    it('reads again on Refresh in one chat and leaves another chat’s card as it was read', async () => {
        const at = new Date('2026-10-16T09:05:00.000Z').getTime();
        const now = vi.spyOn(Date, 'now').mockReturnValue(at);
        const { fake } = renderConsole([
            setUp(turn()),
            { id: 'conv_01JDACCOUNTS00000000000000B', campaignId: null, title: 'Second', entries: turn() },
        ]);
        await read(await openChat('Sending'));
        now.mockReturnValue(at + 60_000);
        const second = await openChat('Second');
        expect(within(await read(second)).getByText(`As of ${clock(new Date(at + 60_000), zone)}`)).toBeTruthy();
        expect(asked(fake, 'route.list')).toBe(2);
        now.mockReturnValue(at + 5 * 60_000);
        const again = await openChat('Sending');
        fireEvent.click(within(card(again)).getByRole('button', { name: 'Refresh' }));
        await waitFor(() => within(card(again)).getByText(`As of ${clock(new Date(at + 5 * 60_000), zone)}`));
        expect(asked(fake, 'route.list')).toBe(3);
        const back = await openChat('Second');
        expect(within(await read(back)).getByText(`As of ${clock(new Date(at + 60_000), zone)}`)).toBeTruthy();
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([3, 3]);
    });

    it('says which channels no route sends, and never that no route sends messages where a channel’s route does', async () => {
        const fake = new FakeApi().answer('route.list', 'route.list/empty');
        const desktop = stubDesktop(everyState);
        renderConsole([setUp(turn())], desktop, fake);
        const pane = await openChat('Sending');
        expect(words(onRecord(await read(pane)))).toBe(
            'No route sends email or LinkedIn messages: the runtime routes no plugin to send them. Open Accounts',
        );
        // No default and no route of message.send's own, but a route for LinkedIn messages to Reply's plugin, listed and
        // valid: email alone goes nowhere. Breaks if the card says no route sends messages while LinkedIn messages have one.
        desktop.setup.status = () =>
            Promise.resolve(
                withReplyAccounts(
                    setupFound,
                    [
                        replyAccount('social', {
                            defaultFor: [{ kind: 'channel', operation: 'message.send', channel: 'linkedin' }],
                            signedIn: true,
                            user: 'social@example.test',
                            team: { id: '2003', name: 'Social Team', org: null },
                        }),
                    ],
                    { noDefault: true },
                ),
            );
        fake.answer('route.list', 'route.list/card-accounts-linkedin-route').answer(
            'plugin.list',
            'plugin.list/card-accounts-routes',
        );
        fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
        await waitFor(() =>
            expect(words(onRecord(card(pane)))).toBe(
                'No route sends email: the runtime routes no plugin to send it. Open Accounts',
            ),
        );
        expect(notes(fromReply(card(pane)))).toEqual(['No Reply account is the default yet.']);
    });

    it('says the plugin a route names only where it is wrong: one the runtime does not list, not said to send, or one whose state is not valid; and nothing of it once it is well', async () => {
        const fake = new FakeApi().answer('plugin.list', 'plugin.list/none');
        renderConsole([setUp(turn())], stubDesktop(everyState), fake);
        const pane = await openChat('Sending');
        const record = words(onRecord(await read(pane)));
        expect(record).toContain('reply');
        expect(record).toContain('The runtime does not list this plugin.');
        expect(record).not.toContain('sends messages');
        // Each pair of answers below, recorded together, is read on Refresh. Breaks if a plugin that cannot send is not said,
        // or if a usable one is.
        const again = (
            [routes, plugins]:
                | ['route.list/reply-unavailable', 'plugin.list/reply-unavailable']
                | ['route.list/card-accounts-reply', 'plugin.list/card-accounts-reply'],
            says: string,
        ) => {
            fake.answer('route.list', routes).answer('plugin.list', plugins);
            fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
            return waitFor(() => expect(words(onRecord(card(pane)))).toBe(says));
        };
        // Held back by an old Reply CLI, the plugin the default and the route for LinkedIn messages both name, each said.
        // Breaks if a channel's route is not read, or its plugin not said where it cannot send.
        await again(
            ['route.list/reply-unavailable', 'plugin.list/reply-unavailable'],
            'Plugin that sends messages by default Reply (reply) Its state: unavailable Plugin that sends messages on LinkedIn Reply (reply) Its state: unavailable Open Accounts',
        );
        await again(['route.list/card-accounts-reply', 'plugin.list/card-accounts-reply'], 'Open Accounts');
    });

    it('does not read again when Plan only marks its words as the plan, or takes the mark off', async () => {
        const desktop = stubDesktop(everyState);
        const { fake } = renderConsole([{ ...setUp(turn()), mode: 'plan_only' }], desktop);
        const pane = await openChat('Sending');
        await read(pane);
        flush(() => desktop.emit(setupChat, { kind: 'done', error: null, plan: true }));
        flush(() => desktop.emit(setupChat, { kind: 'done', error: null }));
        await read(pane);
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([1, 1]);
    });

    it('names no speaker among its facts: the word Jason is nowhere on it', async () => {
        renderConsole([setUp(turn())]);
        const pane = await openChat('Sending');
        expect(card(pane).textContent).not.toMatch(/Jason/);
        expect((await read(pane)).textContent).not.toMatch(/Jason/);
    });

    it('takes a desktop read that throws as a read that failed, and reads again on Refresh', async () => {
        const desktop = stubDesktop(everyState);
        const { fake } = renderConsole([setUp(turn())], desktop);
        await waitFor(() => expect(desktop.calls.some((each) => each.name === 'setup.status')).toBe(true));
        const status = desktop.setup.status;
        desktop.setup.status = () => {
            throw new Error('The desktop could not answer.');
        };
        const pane = await openChat('Sending');
        const shown = await read(pane);
        expect(words(fromReply(shown))).toContain('Reply could not be read: The desktop could not answer.');
        desktop.setup.status = status;
        fireEvent.click(within(shown).getByRole('button', { name: 'Refresh' }));
        await waitFor(() => within(card(pane)).getByText('sales@example.test'));
        expect(asked(fake, 'route.list')).toBe(2);
    });

    it('says each runtime read that failed, not the first alone', async () => {
        const fake = new FakeApi();
        fake.unreachable('route.list');
        fake.unreachable('plugin.list');
        renderConsole([setUp(turn())], stubDesktop(everyState), fake);
        const pane = await openChat('Sending');
        const record = words(onRecord(await read(pane)));
        expect(record).toContain('The runtime’s routes could not be read: Failed to fetch');
        expect(record).toContain('The runtime’s plugins could not be read: Failed to fetch');
    });

    it('opened afresh, reads only its last card that reads; an earlier one stands as a stub until Show now', async () => {
        const { fake } = renderConsole([
            setUp([...turn(), { kind: 'user', text: 'And now?' }, asking(`Again.\n\n${fenced({ kind: 'accounts' })}`)]),
        ]);
        const pane = await openChat('Sending');
        await waitFor(() => expect(within(pane).getAllByRole('group', { name: 'Accounts' })).toHaveLength(2));
        await waitFor(() => {
            const [earlier, later] = within(pane).getAllByRole('group', { name: 'Accounts' });
            expect(within(later!).getByText(/^As of /)).toBeTruthy();
            expect(within(earlier!).getByRole('button', { name: 'Show now' })).toBeTruthy();
        });
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([1, 1]);
        const [earlier] = within(pane).getAllByRole('group', { name: 'Accounts' });
        fireEvent.click(within(earlier!).getByRole('button', { name: 'Show now' }));
        await waitFor(() =>
            expect(
                within(within(pane).getAllByRole('group', { name: 'Accounts' })[0]!).getByText(/^As of /),
            ).toBeTruthy(),
        );
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([2, 2]);
    });

    it('is drawn in an agent’s chat as in a set-up chat, its turn’s words after it named as the speaker’s', async () => {
        const after = `${fenced({ kind: 'accounts' })}\n\nThe first one sends.`;
        const fake = new FakeApi()
            .answer(
                'route.resolve',
                'route.resolve/card-accounts-spring-email',
                'route.resolve/card-accounts-spring-linkedin',
            )
            .answer('plugin.list', 'plugin.list/card-accounts-routes');
        renderConsole(
            [
                {
                    id: 'conv_01JDACCOUNTS00000000000000A',
                    campaignId: 'cmp_1',
                    title: 'Spring',
                    entries: [{ kind: 'user', text: 'Which accounts can send?' }, asking(after)],
                },
            ],
            stubDesktop(everyState),
            fake,
        );
        const pane = await openChat('Spring');
        const shown = await read(pane);
        expect(within(shown).getByText('sales@example.test')).toBeTruthy();
        expect(shown.querySelector('.who')).toBeNull();
        expect(words(pane.querySelector('.m.ai')!)).toBe('Jason The first one sends.');
    });

    it('reads once when drawn and again only on its Refresh: never on a journal line or a change the desktop reports', async () => {
        const at = new Date('2026-10-16T09:05:00.000Z').getTime();
        const now = vi.spyOn(Date, 'now').mockReturnValue(at);
        const { desktop, fake, journal } = renderConsole([setUp(turn())]);
        // What the console itself reads of the desktop as it starts is counted before the card is drawn.
        await waitFor(() => expect(count(desktop, 'setup.status')).toBeGreaterThan(0));
        await new Promise((resolve) => setTimeout(resolve, 50));
        const before = count(desktop, 'setup.status');
        const pane = await openChat('Sending');
        let shown = await read(pane);
        expect(count(desktop, 'setup.status')).toBe(before + 1);
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([1, 1]);
        expect(within(shown).getByText(`As of ${clock(new Date(at), zone)}`)).toBeTruthy();

        // A journal line and a change the desktop reports leave the card as it was read.
        desktop.status = {
            ...everyState,
            reply: {
                ...everyState.reply,
                accounts: [
                    {
                        id: 'b1',
                        channel: 'email',
                        name: 'Later inbox',
                        address: 'later@example.test',
                        status: 'connected',
                    },
                ],
            },
        };
        flush(() => {
            journal.open();
            journal.send(
                journalLine({
                    id: 'jrn_31',
                    kind: 'campaign_paused',
                    campaign_id: 'cmp_1',
                    ts: '2026-10-16T09:06:00.000Z',
                    actor: { type: 'human', id: 'ada' },
                }),
            );
        });
        const console = count(desktop, 'setup.status');
        flush(() => desktop.changed());
        await new Promise((resolve) => setTimeout(resolve, 50));
        shown = card(pane);
        expect(within(shown).queryByText('later@example.test')).toBeNull();
        expect(within(shown).getByText('sales@example.test')).toBeTruthy();
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([1, 1]);
        // The console reads the desktop again on its change; the card adds no read of its own.
        const afterChange = count(desktop, 'setup.status');
        expect(afterChange - console).toBeLessThanOrEqual(1);

        // Refresh reads all three again, once, and draws the new answer at the new moment.
        now.mockReturnValue(at + 3 * 60_000);
        fireEvent.click(within(shown).getByRole('button', { name: 'Refresh' }));
        await waitFor(() => within(card(pane)).getByText('later@example.test'));
        expect(count(desktop, 'setup.status')).toBe(afterChange + 1);
        expect([asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([2, 2]);
        expect(within(card(pane)).getByText(`As of ${clock(new Date(at + 3 * 60_000), zone)}`)).toBeTruthy();
    });

    it('says it is reading while a read is under way, and when it read once it has', async () => {
        const fake = new FakeApi();
        const release = fake.hold('route.list');
        renderConsole([setUp(turn())], stubDesktop(everyState), fake);
        const pane = await openChat('Sending');
        const shown = await waitFor(() => {
            const each = card(pane);
            expect(within(each).getByText('Reading...')).toBeTruthy();
            return each;
        });
        expect(within(shown).queryByText(/^As of /)).toBeNull();
        flush(() => release());
        expect(within(await read(pane)).getByText('sales@example.test')).toBeTruthy();
    });

    it('acts on nothing: its only buttons are Refresh and Open Accounts, which opens the Accounts page; a sign-in that runs there is never said on it', async () => {
        const { desktop } = renderConsole([setUp(naming('default'))], stubDesktop(accountsState));
        const pane = await openChat('Sending');
        const shown = await read(pane);
        expect(
            within(shown)
                .getAllByRole('button')
                .map((each) => words(each)),
        ).toEqual(['Refresh', 'Open Accounts']);
        expect(shown.querySelector('a, input, select, textarea, form')).toBeNull();
        const acted = desktop.calls.filter((each) => /^setup\.(reply|connect|configure|disconnect)/.test(each.name));
        fireEvent.click(within(shown).getByRole('button', { name: 'Open Accounts' }));
        await waitFor(() => expect(route.value).toEqual({ screen: 'accounts' }));
        expect(desktop.calls.filter((each) => /^setup\.(reply|connect|configure|disconnect)/.test(each.name))).toEqual(
            acted,
        );
        // A sign-in started on the Accounts page's card of the same Reply account, and still running. Breaks if the chat's
        // card is drawn at that card's place: it would say "Signing in…" and offer the page's Cancel.
        let finish: () => void = () => undefined;
        desktop.setup.connectReply = () => new Promise<void>((resolve) => (finish = resolve));
        const onPage = () => within(document.body).getByRole('region', { name: 'Reply account default' });
        await waitFor(() => fireEvent.click(within(onPage()).getByRole('button', { name: 'Sign in with Reply' })));
        await waitFor(() => expect(words(onPage().querySelector('.acct-status')!)).toBe('Signing in…'));
        const again = await openChat('Sending');
        fireEvent.click(within(card(again)).getByRole('button', { name: 'Refresh' }));
        const after = await read(again);
        expect(heads(fromReply(after))).toEqual(['Reply account “default” Not signed in']);
        expect(
            within(after)
                .getAllByRole('button')
                .map((each) => words(each)),
        ).toEqual(['Refresh', 'Open Accounts']);
        finish();
        await waitFor(() => expect(setupBusy.value).toBeNull());
    });

    it('draws each part it could read when the other’s read failed, with the reason in the reader’s own words', async () => {
        const fake = new FakeApi();
        const back = fake.unreachable('route.list');
        const { desktop } = renderConsole([setUp(turn())], stubDesktop(everyState), fake);
        const pane = await openChat('Sending');
        const shown = await read(pane);
        expect(words(onRecord(shown))).toContain('The runtime’s routes could not be read: Failed to fetch');
        expect(within(shown).getByText('sales@example.test')).toBeTruthy();
        // The desktop's read refused: the runtime's part stands, Reply's says it could not be read.
        back();
        desktop.refuse.set('setup.status', 'The Reply CLI did not answer.');
        fireEvent.click(within(shown).getByRole('button', { name: 'Refresh' }));
        await waitFor(() => within(card(pane)).getByText(/^Reply could not be read/));
        const again = await read(pane);
        expect(words(fromReply(again))).toContain('Reply could not be read: The Reply CLI did not answer.');
        expect(within(again).queryByText('sales@example.test')).toBeNull();
        // The runtime's routes, read again, are well: its part says nothing wrong, and the reading is over.
        expect(words(onRecord(again))).toBe('Open Accounts');
    });
});

describe('which Reply accounts the card shows', () => {
    it('in a chat about no campaign with no default shows none, and says that no Reply account is the default yet, that which one is could not be read, or that the accounts could not be read', async () => {
        const none = withReplyAccounts(setupFound, [replyAccount('default'), replyAccount('outbound')], {
            noDefault: true,
        });
        const desktop = stubDesktop(none);
        renderConsole([setUp(turn())], desktop);
        const pane = await openChat('Sending');
        const provider = fromReply(await read(pane));
        expect(sections(provider)).toEqual([]);
        expect(notes(provider)).toEqual(['No Reply account is the default yet.']);
        const again = async (state: DesktopSetup, says: string) => {
            desktop.setup.status = () => Promise.resolve(state);
            fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
            return waitFor(() => {
                const part = fromReply(card(pane));
                expect(words(part)).toContain(says);
                return part;
            });
        };
        // The routes not read: which is the default is not known, and is said as that, never as none.
        const routes = await again(
            withReplyAccounts(setupFound, none.accounts!.accounts, { notRead: ['routes'] }),
            'could not be read',
        );
        expect(warned(routes)).toEqual([routesUnread]);
        expect(notes(routes)).toEqual([]);
        // A Reply CLI below the minimum, or of a version not read: no account at all, and so no word of a default.
        const below = 'Managing Reply accounts here needs the Reply CLI 0.23.2 or later: update the Reply CLI.';
        const old: DesktopSetup = {
            ...setupFound,
            reply: {
                ...setupFound.reply,
                cli: { found: true, version: '0.22.0', install: 'reply' },
                belowMinimum: below,
            },
        };
        const belowMinimum = await again(withReplyAccounts(old, []), below);
        expect([...notes(belowMinimum), ...warned(belowMinimum)]).toEqual([below]);
        const none2 = withReplyAccounts(old, []);
        const unreadVersion = await again(
            {
                ...none2,
                reply: {
                    ...none2.reply,
                    cli: { found: true, version: null, install: 'reply' },
                    notRead: ['version', 'auth'],
                },
            },
            'version',
        );
        expect([...notes(unreadVersion), ...warned(unreadVersion)]).toEqual([
            'The Reply CLI’s version could not be read.',
        ]);
        // A default route to another plugin: no Reply account is the default, and nothing is unread.
        const elsewhere = await again(withReplyAccounts(setupFound, none.accounts!.accounts), 'another plugin');
        expect(notes(elsewhere)).toEqual([
            'No Reply account is the default: the default route sends through another plugin.',
        ]);
        // The profiles not read: no account at all, said as that.
        const profiles = await again(withReplyAccounts(setupFound, [], { notRead: ['profiles'] }), 'could not be read');
        expect(warned(profiles)).toEqual(['The Reply accounts could not be read.']);
        expect(sections(profiles)).toEqual([]);
    });

    it('with a list shows exactly the Reply accounts named, in the list’s order, each a block of its own headed and signed in as the Accounts page heads and signs in its card, and says a name that is no account in its place', async () => {
        // One more account, whose team's name, teams and login could not be read: each said as that.
        const unread = replyAccount('unread', {
            signedIn: true,
            team: { id: '5', name: null },
            notRead: ['teams', 'login'],
        });
        const state = withReplyAccounts(setupFound, [...accountsState.accounts!.accounts, unread]);
        renderConsole(
            [setUp(naming('social', 'nobody', 'Social', 'default', 'staging', 'unread'))],
            stubDesktop(state),
        );
        const pane = await openChat('Sending');
        const provider = fromReply(await read(pane));
        // In the list's order, the names that are no account among them, one that differs from an account's only in letter
        // case too, since the card shows exactly the account named; the default, not named, is not shown.
        const shown = [...provider.querySelectorAll('.card-acct, .card-unknown')].map((each) =>
            each.classList.contains('card-acct') ? drawnWords(each.querySelector('.acct-head')!) : words(each),
        );
        // Each headed as the Accounts page heads its card, with its one status. social's LinkedIn messages and LinkedIn
        // invitations are one mark, as on the Accounts page: never an operation's name. Breaks if the card marks a channel's
        // work twice, or names an operation.
        expect(shown).toEqual([
            'Reply account “social” Used for LinkedIn Ready',
            'No Reply account named “nobody”.',
            'No Reply account named “Social”.',
            'Reply account “default” Not signed in',
            'Reply account “staging” Ready',
            'Reply account “unread” Ready',
        ]);
        expect(
            [...sections(provider)[0]!.querySelectorAll('.acct-mark')].map((mark) => mark.getAttribute('aria-label')),
        ).toEqual(['Used for LinkedIn: Agents with no route of their own use this Reply account for LinkedIn.']);
        for (const operation of ['social_invitation', 'message.send', 'invitation.send'])
            expect(words(card(pane)), operation).not.toContain(operation);
        // staging's profile is not on Reply's production: the page's mark says so, its hint giving the address.
        expect(
            within(sections(provider)[2]!.querySelector<HTMLElement>('.acct-head')!).getByRole('img', {
                name: 'Not Reply’s production: https://api.staging.example.test',
            }),
        ).toBeTruthy();
        // The sign-ins as Login and Team rows: a team outside an organization is named alone; a team Reply gives no name
        // has no Team row, nor its number; one whose name could not be read says so, and no login read, no Login row.
        expect(signIns(provider)).toEqual([
            'Login social@example.test',
            'Team Social Team',
            'Login dev@example.test',
            'Team Its name could not be read',
        ]);
        expect(warned(sections(provider)[3]!)).toEqual([
            'The teams of this sign-in could not be read.',
            'The login of this sign-in could not be read.',
        ]);
        expect(words(provider)).not.toMatch(/\b9\b/);
        // A Reply account signed out says who it was last signed in as, as its card on the Accounts page does.
        // Who it was last signed in as is said only while it is not signed in: social, signed in, says none.
        expect(notes(provider)).toEqual(['Last signed in as old@example.test in Old Team.']);
        expect(rows(provider)).toEqual([['Social Seat social-li', 'LinkedIn', 'enabled']]);
        expect(words(provider)).not.toMatch(bareAccount);
        // Each Reply account is a block of its own, its head first, side by side in Reply's part and never one inside
        // another; a name that is no account is a line between them, not a block. Breaks if accounts run on in one column.
        const blocks = sections(provider);
        expect(blocks.map((each) => each.parentElement)).toEqual(blocks.map(() => provider));
        expect(blocks.map((each) => each.firstElementChild?.classList.contains('acct-head'))).toEqual([
            true,
            true,
            true,
            true,
        ]);
        expect(blocks.map((each) => each.querySelector('.card-acct'))).toEqual([null, null, null, null]);
        // The block's own edge and a gap divide two accounts, and only a lighter line divides the rows inside one. Breaks if
        // the line between two accounts is drawn as the lines inside one. Read from the file: the test run hands a
        // stylesheet import back empty; the run starts in ui/.
        const sheet = readFileSync('src/console/chat-cards.css', 'utf8').replace(/[/][*][^]*?[*][/]/g, '');
        const ruled = (selector: string) =>
            Array.from(sheet.matchAll(/([^{}@]+)[{]([^{}]*)[}]/g))
                .filter((rule) => rule[1]!.split(',').some((each) => each.trim() === selector))
                .map((rule) => rule[2]!.replace(/\s+/g, ' ').trim())
                .join(' ');
        expect(ruled('.jc-console .chat-accounts .card-acct')).toMatch(
            /margin-top: \d+px;.*border: 1px solid var\(--line\);.*border-radius: \d+px;/,
        );
        expect(ruled('.jc-console .chat-accounts .card-acct .card-tbl td')).toBe('border-bottom-color: var(--line2);');
        // The Login and Team rows bring no line of the Accounts page's rows into the block. Breaks if they do.
        expect(ruled('.jc-console .chat-accounts .card-acct .setrow')).toMatch(/border-bottom: 0;/);
        // A long name, login or address breaks anywhere rather than widen the card, and a mark's hint opens under the head,
        // never wider than its block. Breaks if either can scroll a narrow chat sideways.
        expect(ruled('.jc-console .chat-accounts .card-provider')).toMatch(/overflow-wrap: anywhere;/);
        expect(ruled('.jc-console .chat-accounts .card-acct .acct-head')).toMatch(/position: relative;/);
        expect(ruled('.jc-console .chat-accounts .card-acct .acct-head .acct-mark')).toMatch(/position: static;/);
        expect(ruled('.jc-console .chat-accounts .card-acct .acct-head .acct-elsewhere')).toMatch(/position: static;/);
        expect(ruled('.jc-console .chat-accounts .card-acct .acct-head .acct-mark-hint')).toMatch(/max-width: 100%;/);
        expect(ruled('.jc-console .chat-accounts .card-acct .acct-head .acct-elsewhere-hint')).toMatch(
            /max-width: 100%;/,
        );
        // A mark's hint is shown only under the pointer and under the keyboard's focus, here as on the Accounts page. Breaks
        // if the card draws every hint as text beside its mark.
        const pageSheet = readFileSync('src/console/console.css', 'utf8').replace(/[/][*][^]*?[*][/]/g, '');
        const showing = (declaration: RegExp) =>
            Array.from(pageSheet.matchAll(/([^{}@]+)[{]([^{}]*)[}]/g))
                .filter((rule) => declaration.test(rule[2]!))
                .flatMap((rule) => rule[1]!.split(',').map((each) => each.trim()));
        expect(showing(/display: none;/)).toEqual(
            expect.arrayContaining(['.jc-console .chat-accounts .acct-head .acct-mark-hint']),
        );
        expect(showing(/display: block;/)).toEqual(
            expect.arrayContaining([
                '.jc-console .chat-accounts .acct-head .acct-mark:hover .acct-mark-hint',
                '.jc-console .chat-accounts .acct-head .acct-mark:focus-visible .acct-mark-hint',
            ]),
        );
    });

    it('in an agent’s chat with no list shows the Reply accounts its sends go through, one block each, saying which channel it sends, each list of mailboxes and LinkedIn accounts with no header row; and nothing of the plugin those sends go to while it is well', async () => {
        const fake = new FakeApi()
            .answer(
                'route.resolve',
                'route.resolve/card-accounts-spring-email',
                'route.resolve/card-accounts-spring-linkedin',
            )
            .answer('plugin.list', 'plugin.list/card-accounts-routes');
        renderConsole([agentChat('cmp_1', 'Spring')], stubDesktop(accountsState), fake);
        const pane = await openChat('Spring');
        const shown = await read(pane);
        const provider = fromReply(shown);
        // Email by the campaign's own default route, LinkedIn by its channel's route: two accounts, the routes' order.
        expect(heads(provider)).toEqual([
            'Reply account “outbound” Used for campaigns Ready',
            'Reply account “social” Used for LinkedIn Ready',
        ]);
        expect(sections(provider).map(notes)).toEqual([
            ['This agent sends email through this Reply account.'],
            ['This agent sends LinkedIn messages through this Reply account.'],
        ]);
        expect(signIns(provider)).toEqual([
            'Login owner@example.test',
            'Team Default Team (Example Org)',
            'Login social@example.test',
            'Team Social Team',
        ]);
        // Each account lists its own, and no list repeats a header row. Breaks if a header row is drawn for each account.
        expect(
            sections(provider).map((each) => [
                each.querySelectorAll('tbody tr').length > 0,
                each.querySelectorAll('thead tr').length,
            ]),
        ).toEqual([
            [true, 0],
            [true, 0],
        ]);
        // The runtime's part follows the same conversation: the plugin this agent's sends go to, not the global routes,
        // which is listed and valid, so it says nothing of it.
        expect(words(onRecord(shown))).toBe('Open Accounts');
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect([asked(fake, 'route.resolve'), asked(fake, 'route.list'), asked(fake, 'plugin.list')]).toEqual([
            2, 0, 1,
        ]);
        expect(
            callsBeyondStart(fake, 'route.resolve').map((call) => (call.body as { channel?: string }).channel),
        ).toEqual(['email', 'linkedin']);
    });

    it('says an agent’s own route where it is unusual: one that names no profile follows the Reply CLI’s current profile, named; one that names a team sends in it', async () => {
        const fake = new FakeApi()
            .answer(
                'route.resolve',
                'route.resolve/card-accounts-autumn-email',
                'route.resolve/card-accounts-autumn-linkedin',
            )
            .answer('plugin.list', 'plugin.list/card-accounts-routes');
        // The Reply CLI is set to outbound: the account a route that names no profile follows.
        const desktop = stubDesktop(changed('outbound', { followed: true }));
        renderConsole([agentChat('cmp_2', 'Autumn')], desktop, fake);
        const pane = await openChat('Autumn');
        const provider = fromReply(await read(pane));
        // Both channels go through one account: one section, each unusual route one plain line, no error and no act.
        expect(heads(provider)).toEqual(['Reply account “outbound” Used for campaigns Ready']);
        expect(notes(provider)).toEqual([
            'This agent sends email and LinkedIn messages through this Reply account.',
            'This agent’s route for email names no Reply account, so it follows the Reply CLI’s current profile, “outbound”.',
            'This agent’s route for LinkedIn messages names a Reply team of its own: it sends in that team, not in the one this Reply account is bound to.',
        ]);
        expect(warned(provider)).toEqual([]);
        expect(provider.querySelectorAll('button')).toHaveLength(0);
        // Bound to the very team the route names, the line says so.
        desktop.setup.status = () =>
            Promise.resolve(changed('outbound', { followed: true, team: { id: '2002', name: 'Second Team' } }));
        fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
        await waitFor(() =>
            expect(notes(fromReply(card(pane)))).toContain(
                'This agent’s route for LinkedIn messages names a Reply team, the one this Reply account is bound to.',
            ),
        );
        // No account marked as the Reply CLI's current one: the route that names none is said without a name.
        desktop.setup.status = () => Promise.resolve(accountsState);
        fireEvent.click(within(card(pane)).getByRole('button', { name: 'Refresh' }));
        await waitFor(() =>
            expect(notes(fromReply(card(pane)))).toContain(
                'This agent’s route for email names no Reply account, so it follows the Reply CLI’s current profile.',
            ),
        );
    });

    it('says nothing unusual of a global route an agent falls back to, whatever it names: only the agent’s own routes are its side', async () => {
        // The draft agent of the plan's story has no route of its own: both channels go by the global default, which
        // names no profile, so they follow the Reply CLI's current profile, outbound here.
        const fake = new FakeApi()
            .answer('route.resolve', 'route.resolve/card-plan-email', 'route.resolve/card-plan-linkedin')
            .answer('plugin.list', 'plugin.list/card-accounts');
        renderConsole([agentChat('cmp_5', 'Winter plan')], stubDesktop(changed('outbound', { followed: true })), fake);
        const pane = await openChat('Winter plan');
        const provider = fromReply(await read(pane));
        expect(heads(provider)).toEqual(['Reply account “outbound” Used for campaigns Ready']);
        expect(notes(provider)).toEqual(['This agent sends email and LinkedIn messages through this Reply account.']);
    });

    it('says a channel an agent sends through another plugin in Reply’s part, and in the runtime’s part only where that plugin cannot send it, and a channel no route sends in the runtime’s part alone', async () => {
        const fake = new FakeApi()
            .answer(
                'route.resolve',
                'route.resolve/card-accounts-winter-email',
                'route.resolve/card-accounts-winter-linkedin',
                'route.resolve/card-accounts-winter-later-email',
                'route.resolve/card-accounts-winter-later-linkedin',
            )
            .answer('plugin.list', 'plugin.list/card-accounts-routes');
        renderConsole([agentChat('cmp_3', 'Summer referrals')], stubDesktop(accountsState), fake);
        const pane = await openChat('Summer referrals');
        const shown = await read(pane);
        const provider = fromReply(shown);
        expect(sections(provider)).toEqual([]);
        // An agent that sends no LinkedIn messages is at no fault for having no route for them: Reply's part says nothing.
        expect(notes(provider)).toEqual(['This agent sends email through another plugin, other-tool.']);
        expect(warned(provider)).toEqual([]);
        expect(words(onRecord(shown))).toBe(
            'No route sends this agent’s LinkedIn messages: the runtime routes no plugin to send them. Open Accounts',
        );

        // Read again on Refresh once its email route is gone: email by the global default to a plugin listed and valid that
        // performs no message.send, LinkedIn messages by the global route to the Reply account social. Breaks if a plugin
        // that cannot send this agent's messages is not said, whether because it does not send or because an agent's
        // plugins go unsaid, or if Reply's part says the agent sends email through a plugin that cannot send it.
        fireEvent.click(within(shown).getByRole('button', { name: 'Refresh' }));
        const later = await waitFor(() => {
            const each = card(pane);
            expect(heads(fromReply(each))).toEqual(['Reply account “social” Used for LinkedIn Ready']);
            return each;
        });
        expect(notes(fromReply(later))).toEqual([
            'This agent sends LinkedIn messages through this Reply account.',
            'This agent’s route for email names another plugin, records-tool.',
        ]);
        expect(words(onRecord(later))).toBe(
            'Plugin the route for messages names for this agent on Email records-tool Its state: valid. Its operations do not include message.send. Open Accounts',
        );
    });

    it('where the desktop could not read Jason’s routes, says so, and says a name it did not list as not known, never as no Reply account; in an agent’s chat, still what the agent sends through it', async () => {
        const unreadRoutes = withReplyAccounts(setupFound, [replyAccount('default')], { notRead: ['routes'] });
        renderConsole([setUp(naming('outbound', 'default'))], stubDesktop(unreadRoutes));
        const pane = await openChat('Sending');
        const provider = fromReply(await read(pane));
        expect(warned(provider)).toEqual([routesUnread, 'Whether “outbound” is a Reply account is not known.']);
        expect(heads(provider)).toEqual(['Reply account “default” Not signed in']);
        expect(words(provider)).not.toContain('No Reply account named');
    });

    it('in an agent’s chat whose routes the desktop could not read, says what the agent sends through each Reply account it did not list', async () => {
        const fake = new FakeApi()
            .answer(
                'route.resolve',
                'route.resolve/card-accounts-spring-email',
                'route.resolve/card-accounts-spring-linkedin',
            )
            .answer('plugin.list', 'plugin.list/card-accounts-routes');
        const unreadRoutes = withReplyAccounts(setupFound, [replyAccount('default')], { notRead: ['routes'] });
        renderConsole([agentChat('cmp_1', 'Spring')], stubDesktop(unreadRoutes), fake);
        const pane = await openChat('Spring');
        const provider = fromReply(await read(pane));
        expect(warned(provider)).toEqual([
            routesUnread,
            'This agent sends email through the Reply account “outbound”, which was not read.',
            'This agent sends LinkedIn messages through the Reply account “social”, which was not read.',
        ]);
        expect(words(provider)).not.toContain('No Reply account named');
    });

    it('says in Reply’s part a channel whose route could not be read, and in the runtime’s part what the runtime said', async () => {
        const fake = new FakeApi()
            .answer(
                'route.resolve',
                'route.resolve/card-accounts-spring-email',
                'route.resolve/card-accounts-spring-linkedin',
            )
            .answer('plugin.list', 'plugin.list/card-accounts-routes');
        fake.unreachable('route.resolve', (body) => (body as { channel?: string }).channel === 'linkedin');
        renderConsole([agentChat('cmp_1', 'Spring')], stubDesktop(accountsState), fake);
        const pane = await openChat('Spring');
        const shown = await read(pane);
        const provider = fromReply(shown);
        expect(heads(provider)).toEqual(['Reply account “outbound” Used for campaigns Ready']);
        expect(warned(provider)).toEqual(['Where this agent sends LinkedIn messages could not be read.']);
        expect(words(onRecord(shown))).toContain(
            'Where this agent’s messages on LinkedIn go could not be read: Failed to fetch',
        );
    });

    it('says a Reply account whose sign-in changed, or that waits for a team, in one line that points to Accounts, and lists what the page lists for it then', async () => {
        const state = withReplyAccounts(setupFound, [
            replyAccount('outbound', {
                default: true,
                signedIn: true,
                user: 'new@example.test',
                change: 'login',
                lastSignIn: { user: 'owner@example.test', team: ownTeam },
            }),
            replyAccount('social', {
                signedIn: true,
                user: 'social@example.test',
                team: { id: '2004', name: 'Other Team' },
                change: 'team',
                lastSignIn: { user: 'social@example.test', team: { id: '2003', name: 'Social Team' } },
                senders: [
                    { id: 'b1', channel: 'linkedin', name: 'Social Seat', address: 'social-li', status: 'enabled' },
                ],
            }),
            replyAccount('picker', {
                signedIn: true,
                user: 'pick@example.test',
                teams: [
                    { id: '31', name: 'North' },
                    { id: '32', name: 'South' },
                ],
                unread: ['email', 'linkedin'],
            }),
            // After Keep it its team is picked afresh while its profile still pins one of its teams.
            replyAccount('kept', {
                signedIn: true,
                user: 'keep@example.test',
                teams: [
                    { id: '31', name: 'North' },
                    { id: '32', name: 'South' },
                ],
                pinned: { id: '32', name: 'South' },
                unread: ['email', 'linkedin'],
            }),
        ]);
        renderConsole([setUp(naming('outbound', 'social', 'picker', 'kept'))], stubDesktop(state));
        const pane = await openChat('Sending');
        const shown = await read(pane);
        const provider = fromReply(shown);
        // Each head says what it waits for, as the Accounts page's does; the act it waits for is that page's. Breaks if a
        // held or a two-team account is said Ready, or offered an act here.
        expect(heads(provider)).toEqual([
            'Reply account “outbound” Used for campaigns Your answer needed',
            'Reply account “social” Your answer needed',
            'Reply account “picker” Choose a team',
            'Reply account “kept” Choose a team',
        ]);
        expect(sections(provider).map(warned)).toEqual([
            [
                'This Reply account’s sign-in has changed since it was noted: the Accounts page says how, and asks whether to keep it.',
            ],
            [
                'This Reply account’s sign-in has changed since it was noted: the Accounts page says how, and asks whether to keep it.',
            ],
            [
                'This sign-in belongs to more than one Reply team, and none is chosen yet: the Accounts page asks which one this Reply account works in.',
            ],
            // The team its pin still sends in is said, never as none, and not for a route that names a team of its own.
            // Breaks if it reads as in no team while the pin sends, or as sending every campaign in the pin.
            [
                'This sign-in belongs to more than one Reply team, and none is chosen yet: until one is, campaigns sending through this Reply account still send in South, the team it was pinned to, except those whose route names a team of its own. The Accounts page asks which one it works in.',
            ],
        ]);
        // Another login lists nothing until it is answered; another team lists its own; a choice to make lists nothing.
        expect(sections(provider).map((each) => each.querySelector('table') !== null)).toEqual([
            false,
            true,
            false,
            false,
        ]);
        expect(rows(provider)).toEqual([['Social Seat social-li', 'LinkedIn', 'enabled']]);
        // The card acts on none of it: Keep it, Sign out and Choose are the Accounts page's.
        expect(
            within(shown)
                .getAllByRole('button')
                .map((each) => words(each)),
        ).toEqual(['Refresh', 'Open Accounts']);
    });

    it('from a desktop of an earlier version says of a list that this version cannot tell the Reply accounts apart, and shows its one Reply state', async () => {
        renderConsole([setUp(naming('outbound', 'social'))]);
        const pane = await openChat('Sending');
        const provider = fromReply(await read(pane));
        expect(warned(provider)).toEqual([
            'This version of Jason Desktop cannot tell the Reply accounts apart: this is the one Reply sign-in it reads.',
        ]);
        expect(heads(provider)).toEqual(['Reply account Ready']);
        expect(signIns(provider)).toEqual(['Login owner@example.test']);
        expect(words(provider)).not.toContain('No Reply account named');
    });
});
