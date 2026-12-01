import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../api/session';
import type {
    DesktopReplySender,
    DesktopReplyChannel,
    DesktopReplyDone,
    DesktopReplyRefusal,
    DesktopSetup,
} from '../platform/desktop';
import { activatePlugins } from '../platform/plugin';
import { browserPlugins } from '../plugins';
import { route } from '../router';
import * as classicCampaigns from '../screens/campaigns/store';
import {
    replyAccount,
    setupFound,
    chatDesktop,
    stubDesktop,
    stubStream,
    withReplyAccounts,
    type StubDesktop,
} from '../test/desktop';
import { FakeApi, watch } from '../test/fake-api';
import * as consoleCampaigns from './campaigns';
import { listen } from './actions';
import { chatPlace, dropDialogs, heldDialog, replyAccountsAddress, replyCardFor, resetDialogs } from './connect';
import { Painted } from './painted';
import { Console } from './console';
import { attention } from './needs';
import { bind, chats, lines, setup, setupError } from './state';
import { bringForward } from '../test/area';

// The Connect panel's Reply card, its accounts grouped by channel with the state Reply reports, and Disconnect on the
// cards of the notification plugins.

const hostile = '<img src=x onerror="window.hit=1">';

function renderConnect(status: DesktopSetup, firstReadMs = 0): StubDesktop {
    const fake = new FakeApi()
        .answer('approval.list', 'approval.list/pending')
        .answer('decision.list', 'decision.list/pending')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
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
    const desktop = chatDesktop(status);
    if (firstReadMs > 0) {
        // A first read of the setup that answers late, as one does on a slow or busy machine.
        const read = desktop.setup.status;
        desktop.setup.status = async () => {
            await new Promise((resolve) => setTimeout(resolve, firstReadMs));
            return read();
        };
    }
    render(<Console api={fake} desktop={desktop} stream={stubStream().stream} />);
    return desktop;
}

async function openConnect(): Promise<HTMLElement> {
    await waitFor(() => screen.getByRole('textbox', { name: 'Your message' }));
    bringForward('Connect');
    return waitFor(() => {
        const panel = screen.getByRole('heading', { name: 'Connect', level: 1 }).closest<HTMLElement>('.painted')!;
        expect(panel.querySelector('.plugin')).not.toBeNull();
        return panel;
    });
}

const replyCard = (connect: HTMLElement) =>
    within(connect).getByText('Reply', { selector: 'b' }).closest<HTMLElement>('.card')!;

const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();
/** Words as drawn: the hint of a Reply account’s mark shows only under the pointer or the keyboard’s focus. */
const drawnWords = (element: Element) => {
    const drawn = element.cloneNode(true) as Element;
    drawn.querySelectorAll('.acct-elsewhere-hint, .acct-mark-hint').forEach((hint) => hint.remove());
    return words(drawn);
};

const sender = (id: string, channel: string, status: string, name = `Account ${id}`): DesktopReplySender => ({
    id,
    channel,
    name,
    address: `${id}@example.test`,
    status,
});

const withSenders = (senders: DesktopReplySender[]): DesktopSetup => ({
    ...setupFound,
    reply: { ...setupFound.reply, accounts: senders },
});

const statusReads = (desktop: StubDesktop) => desktop.calls.filter((call) => call.name === 'setup.status').length;

const focusBack = () => fireEvent.focus(window);

/** The card's one status, as the right end of its account's head says it. */
const statusOf = (card: HTMLElement) => words(card.querySelector('.acct-head > .acct-status:last-child')!);

/** The card's sign-in as its labelled rows say it, each a label and what it names. */
const signInRows = (card: HTMLElement) =>
    Array.from(card.querySelectorAll('.reply-state .acct-field'), (row) => [
        words(row.querySelector('.acct-label')!),
        words(row.querySelector('.grow')!),
    ]);

/** Each sender's row as a person reads it: the heading over it, its name and its state. */
function rows(card: HTMLElement): [string, string, string][] {
    return Array.from(card.querySelectorAll<HTMLElement>('.acct')).map((row) => [
        words(row.closest('.acct-group')!.querySelector('.acct-hd')!),
        words(row.querySelector('strong')!),
        words(row.querySelector('.pillc')!),
    ]);
}

beforeEach(() => {
    // The setup is module state: one test's reading must not stand in for the next test's before its own arrives.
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
    delete (window as { hit?: number }).hit;
});

describe('the Reply card', () => {
    it('groups the accounts by channel: email, then LinkedIn, then a channel it does not know, by its own name', async () => {
        renderConnect(
            withSenders([
                sender('li1', 'linkedin', 'enabled'),
                sender('x1', 'whatsapp', 'connected'),
                sender('em1', 'email', 'connected'),
                sender('li2', 'linkedin', 'disabled'),
                sender('em2', 'email', 'disconnected'),
            ]),
        );
        const card = replyCard(await openConnect());
        expect(Array.from(card.querySelectorAll('.acct-hd'), words)).toEqual(['Email', 'LinkedIn', 'whatsapp']);
        expect(rows(card).map(([heading, name]) => [heading, name])).toEqual([
            ['Email', 'Account em1'],
            ['Email', 'Account em2'],
            ['LinkedIn', 'Account li1'],
            ['LinkedIn', 'Account li2'],
            ['whatsapp', 'Account x1'],
        ]);
    });

    it('shows the accounts however late the first read of the setup answers', async () => {
        renderConnect(withSenders([sender('em1', 'email', 'connected'), sender('li1', 'linkedin', 'enabled')]), 1500);
        const card = replyCard(await openConnect());
        expect(Array.from(card.querySelectorAll('.acct-hd'), words)).toEqual(['Email', 'LinkedIn']);
    });

    it('draws no heading for a channel with no account', async () => {
        renderConnect(withSenders([sender('li1', 'linkedin', 'enabled')]));
        const card = replyCard(await openConnect());
        expect(Array.from(card.querySelectorAll('.acct-hd'), words)).toEqual(['LinkedIn']);
    });

    it('draws nothing of the accounts for an empty list', async () => {
        renderConnect(withSenders([]));
        const card = replyCard(await openConnect());
        expect(card.querySelector('.acct-group')).toBeNull();
        expect(card.querySelector('.acct')).toBeNull();
    });

    it('says each state Reply reports in plain words, an unknown one as its own text, and an absent one as unknown', async () => {
        const long = `pausedForReview${'x'.repeat(45)}`;
        renderConnect(
            withSenders([
                sender('e1', 'email', 'connected'),
                sender('e2', 'email', 'disconnected'),
                sender('e3', 'email', 'unknown'),
                sender('l1', 'linkedin', 'enabled'),
                sender('l2', 'linkedin', 'disabled'),
                sender('l3', 'linkedin', 'cookieInvalid'),
                sender('l4', 'linkedin', 'dailyLimitReached'),
                sender('e4', 'email', hostile),
                sender('e5', 'email', long),
                sender('e6', 'email', ''),
                sender('l5', 'linkedin', 'connected'),
            ]),
        );
        const card = replyCard(await openConnect());
        const states = new Map(rows(card).map(([, name, state]) => [name, state]));
        expect(Object.fromEntries(states)).toEqual({
            'Account e1': 'Connected',
            'Account e2': 'Disconnected',
            'Account e3': 'Unknown',
            'Account l1': 'Enabled',
            'Account l2': 'Disabled',
            'Account l3': 'Signed out',
            'Account l4': 'Daily limit reached',
            'Account e4': hostile,
            'Account e5': `${long.slice(0, 40)}…`,
            'Account e6': 'State unknown',
            // A word of the other channel's is not this channel's state: drawn as Reply wrote it.
            'Account l5': 'connected',
        });
        const pill = (name: string) =>
            Array.from(card.querySelectorAll<HTMLElement>('.acct'))
                .find((row) => words(row.querySelector('strong')!) === name)!
                .querySelector('.pillc')!.className;
        expect(pill('Account e1')).toBe('pillc green');
        expect(pill('Account e2')).toBe('pillc red');
        expect(pill('Account e3')).toBe('pillc gray');
        expect(pill('Account l1')).toBe('pillc green');
        expect(pill('Account l2')).toBe('pillc gray');
        expect(pill('Account l3')).toBe('pillc red');
        expect(pill('Account l4')).toBe('pillc amber');
        expect(pill('Account e4')).toBe('pillc gray');
        expect(pill('Account e6')).toBe('pillc gray');
        expect(card.querySelector('img')).toBeNull();
        expect((window as { hit?: number }).hit).toBeUndefined();
    });

    it('cuts by characters, never inside one, and leaves forty characters whole', async () => {
        const forty = `${'x'.repeat(39)}😀`;
        renderConnect(withSenders([sender('e1', 'email', `${forty}yy`), sender('e2', 'email', forty)]));
        const states = new Map(rows(replyCard(await openConnect())).map(([, name, state]) => [name, state]));
        expect(states.get('Account e1')).toBe(`${forty}…`);
        expect(states.get('Account e2')).toBe(forty);
    });

    it('draws a channel it does not know as inert text, cut to forty characters', async () => {
        const channel = `${hostile}${'y'.repeat(30)}`;
        renderConnect(withSenders([sender('z1', channel, 'connected')]));
        const card = replyCard(await openConnect());
        expect(Array.from(card.querySelectorAll('.acct-hd'), (each) => each.textContent!.trim())).toEqual([
            `${channel.slice(0, 40)}…`,
        ]);
        expect(card.querySelector('img')).toBeNull();
    });

    it('opens Reply for what the card does not do with one plain https link', async () => {
        renderConnect(withSenders([sender('em1', 'email', 'connected'), sender('li1', 'linkedin', 'enabled')]));
        const card = replyCard(await openConnect());
        const links = within(card).getAllByRole('link');
        expect(links).toHaveLength(1);
        const link = links[0]! as HTMLAnchorElement;
        expect(words(link)).toBe('Manage mailboxes and LinkedIn accounts in Reply');
        expect(link.getAttribute('href')).toBe(replyAccountsAddress);
        expect(new URL(link.href).protocol).toBe('https:');
        expect(link.tagName).toBe('A');
        expect(link.getAttribute('target')).toBe('_blank');
        expect(link.getAttribute('rel')).toBe('noreferrer');
        expect(link.getAttribute('data-act')).toBeNull();
        expect(words(link.parentElement!)).toContain(
            'Other mailboxes (SMTP/IMAP), signatures and a LinkedIn account’s limits are set in Reply.',
        );
        for (const row of card.querySelectorAll('.acct')) expect(row.querySelector('a')).toBeNull();
    });
});

describe('the Reply card, a channel it did not list', () => {
    const with_ = (
        absent: DesktopReplyChannel[],
        unread: DesktopReplyChannel[],
        pendingUnread: DesktopReplyChannel[] = [],
    ): DesktopSetup => ({
        ...setupFound,
        reply: { ...setupFound.reply, accounts: [sender('em1', 'email', 'connected')], absent, unread, pendingUnread },
    });
    const noted = (card: HTMLElement) => Array.from(card.querySelectorAll('.acct-none'), words);

    it('says a channel the CLI named as not in the plan or role in one fixed line, beside the other rows, as no error', async () => {
        const card = replyCard((renderConnect(with_(['linkedin'], [])), await openConnect()));
        expect(rows(card)).toEqual([['Email', 'Account em1', 'Connected']]);
        expect(noted(card)).toEqual(['This Reply account has no LinkedIn.']);
        expect(within(card).queryByRole('alert')).toBeNull();
    });

    it('says the same of email', async () => {
        const card = replyCard((renderConnect(with_(['email'], [])), await openConnect()));
        expect(noted(card)).toEqual(['This Reply account has no email.']);
    });

    it('says a channel that could not be read in its own fixed sentence, never as an absent one', async () => {
        const card = replyCard((renderConnect(with_([], ['linkedin'])), await openConnect()));
        expect(rows(card)).toEqual([['Email', 'Account em1', 'Connected']]);
        expect(noted(card)).toEqual(['LinkedIn accounts could not be read.']);
        expect(card.textContent).not.toContain('has no LinkedIn');
    });

    it('says the unread sentence for email too, and one line for each channel when both ended so', async () => {
        const card = replyCard((renderConnect(with_(['linkedin'], ['email'])), await openConnect()));
        expect(noted(card)).toEqual(['This Reply account has no LinkedIn.', 'Mailboxes could not be read.']);
    });

    it('says a listed channel whose links still waiting could not be read in its own line, its mailboxes or LinkedIn accounts staying', async () => {
        const card = replyCard((renderConnect(with_([], ['linkedin'], ['email'])), await openConnect()));
        expect(rows(card)).toEqual([['Email', 'Account em1', 'Connected']]);
        expect(noted(card)).toEqual([
            'LinkedIn accounts could not be read.',
            'Email links still waiting could not be read.',
        ]);
        cleanup();
        const linkedin = replyCard((renderConnect(with_([], [], ['linkedin'])), await openConnect()));
        expect(noted(linkedin)).toEqual(['LinkedIn links still waiting could not be read.']);
        expect(within(linkedin).getByRole('button', { name: 'Check again' })).toBeTruthy();
    });

    it('says nothing when both channels were listed, an empty one included, nor from a desktop that sends no word of the links still waiting', async () => {
        renderConnect(withSenders([sender('em1', 'email', 'connected')]));
        expect((await openConnect()).querySelector('.acct-none')).toBeNull();
        cleanup();
        // As seen on a live account: both channels read, both empty, no link waiting. An empty state is not drawn.
        renderConnect({ ...setupFound, reply: { ...setupFound.reply, accounts: [], pending: [] } });
        const empty = replyCard(await openConnect());
        expect(empty.querySelector('.acct-group')).toBeNull();
        expect(empty.querySelector('.acct-none')).toBeNull();
        expect(words(empty)).not.toContain('has no');
        expect(words(empty)).not.toContain('could not be read');
        cleanup();
        const older: Partial<DesktopSetup['reply']> = { ...setupFound.reply };
        delete older.pendingUnread;
        renderConnect({ ...setupFound, reply: older as DesktopSetup['reply'] });
        const card = replyCard(await openConnect());
        expect(rows(card)).toEqual([['Email', 'Sales inbox', 'Connected']]);
        expect(card.querySelector('.acct-none')).toBeNull();
    });
});

describe('the Reply card, reading again', () => {
    afterEach(() => vi.useRealTimers());

    it('has one Check again, an icon at the top of the card, that reads the list again', async () => {
        const desktop = renderConnect(withSenders([sender('em1', 'email', 'connected')]));
        const card = replyCard(await openConnect());
        // Named Check again, its hint saying what it reads; none among the card's acts or its rows. Breaks if the card draws
        // a Check again button of its own again.
        const again = within(card).getAllByRole('button', { name: 'Check again' });
        expect(
            again.map((button) => [
                button.closest('.reply-top') !== null,
                button.classList.contains('check-again'),
                button.querySelector('svg') !== null,
                words(button.querySelector('.check-again-hint')!),
            ]),
        ).toEqual([[true, true, true, 'Reads the Reply accounts again.']]);
        expect(words(card)).not.toContain('Check again');
        const before = statusReads(desktop);
        fireEvent.click(within(card).getByRole('button', { name: 'Check again' }));
        await waitFor(() => expect(statusReads(desktop)).toBe(before + 1));
    });

    it('reads again when the window takes the focus back, not more often than once in thirty seconds', async () => {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2026-11-12T10:00:00Z'));
        const desktop = renderConnect(withSenders([sender('em1', 'email', 'connected')]));
        await openConnect();
        await waitFor(() => expect(statusReads(desktop)).toBeGreaterThan(0));
        const first = statusReads(desktop);
        vi.setSystemTime(new Date('2026-11-12T10:00:29Z'));
        focusBack();
        await Promise.resolve();
        expect(statusReads(desktop)).toBe(first);
        vi.setSystemTime(new Date('2026-11-12T10:00:31Z'));
        focusBack();
        await waitFor(() => expect(statusReads(desktop)).toBe(first + 1));
        vi.setSystemTime(new Date('2026-11-12T10:00:50Z'));
        focusBack();
        await Promise.resolve();
        expect(statusReads(desktop)).toBe(first + 1);
    });

    it('does not start a read on the focus while one is going', async () => {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2026-11-12T10:00:00Z'));
        const desktop = renderConnect(withSenders([sender('em1', 'email', 'connected')]));
        await openConnect();
        const first = statusReads(desktop);
        let release: () => void = () => undefined;
        const slow = new Promise<DesktopSetup>((resolve) => (release = () => resolve(desktop.status)));
        desktop.setup.status = () => {
            desktop.calls.push({ name: 'setup.status', args: [] });
            return slow;
        };
        vi.setSystemTime(new Date('2026-11-12T10:01:00Z'));
        focusBack();
        vi.setSystemTime(new Date('2026-11-12T10:02:00Z'));
        focusBack();
        expect(statusReads(desktop)).toBe(first + 1);
        release();
    });
});

describe('the Reply card, its acts', () => {
    beforeEach(() => resetDialogs());
    afterEach(() => vi.restoreAllMocks());

    const actCalls = (desktop: StubDesktop) =>
        desktop.calls.filter((call) => call.name.startsWith('setup.reply')).map((call) => [call.name, ...call.args]);
    const dialogOf = (card: () => HTMLElement) => within(card()).getByRole('dialog');
    const addAccount = async (card: () => HTMLElement, choice: string) => {
        fireEvent.click(within(card()).getByRole('button', { name: 'Connect a mailbox or LinkedIn' }));
        fireEvent.click(await waitFor(() => within(card()).getByRole('button', { name: choice })));
    };
    const rowOf = (card: () => HTMLElement, name: string) =>
        Array.from(card().querySelectorAll<HTMLElement>('.acct')).find(
            (each) => words(each.querySelector('strong')!) === name,
        )!;
    const buttonsOf = (row: HTMLElement) => within(row).queryAllByRole('button').map(words);
    const opened = 'The link opened in your browser.';
    const refusal = (
        refused: string,
        code: string | null,
        offer: DesktopReplyRefusal['offer'] = null,
        reread = false,
    ) => ({ refused, code, offer, reread }) satisfies DesktopReplyRefusal;

    it('offers Gmail, Outlook and LinkedIn, and no form that takes a password', async () => {
        renderConnect(withSenders([]));
        const connect = await openConnect();
        const card = () => replyCard(connect);
        fireEvent.click(within(card()).getByRole('button', { name: 'Connect a mailbox or LinkedIn' }));
        const offered = await waitFor(() => card().querySelector<HTMLElement>('.connect-sender')!);
        expect(within(offered).getAllByRole('button').map(words)).toEqual(['Gmail', 'Outlook', 'LinkedIn', 'Cancel']);
        expect(card().querySelector('input[type="password"]:not([aria-label="Or paste a Reply API key"])')).toBeNull();
    });

    it('draws the card as a recommended service, one sentence, the sign-in or that it could not be read, and a key field with its button', async () => {
        renderConnect({ ...setupFound, reply: { ...setupFound.reply, signedIn: false, user: null, accounts: [] } });
        const connect = await openConnect();
        // The panel's own line names no bare "accounts".
        expect(words(connect.querySelector('.ph p')!)).toBe(
            'The AI that does the work, and the services it works through.',
        );
        const card = replyCard(connect);
        expect(words(card.querySelector('.reply-name')!)).toBe('Reply Recommended');
        expect(words(card.querySelector('.reply-why')!)).toBe(
            'Reply.io is the service Jason sends through. You connect your Gmail, Outlook or other mailbox and your LinkedIn account to it, and Jason sends from them once you approve.',
        );
        expect(statusOf(card)).toBe('Not signed in');
        expect(words(card)).not.toContain('Jason uses this sign-in');
        expect(words(card)).not.toContain('Jason does not use it yet');
        expect(within(card).getByRole('button', { name: 'Sign in with Reply' }).classList.contains('p')).toBe(true);
        expect(within(card).getByRole('button', { name: 'Sign in with Reply' })).toBeTruthy();
        const key = within(card).getByPlaceholderText('Or paste a Reply API key');
        expect(key.getAttribute('type')).toBe('password');
        expect(within(card).getByRole('button', { name: 'Use key' })).toBeTruthy();
        expect(within(card).queryByRole('button', { name: 'Connect' })).toBeNull();
        expect(
            within(card).getByRole('link', { name: 'Manage mailboxes and LinkedIn accounts in Reply' }),
        ).toBeTruthy();
        cleanup();

        // A sign-in the desktop could not read is said as that, in the sign-in's place, beside the card's Check again:
        // neither "Not signed in" nor "Signed in as". No sign-in and no key field are offered, since either could replace
        // a sign-in the card cannot see; nor any act on an account.
        const signedOut = { ...setupFound.reply, signedIn: false, user: null, accounts: [] };
        const desktop = renderConnect({ ...setupFound, reply: { ...signedOut, notRead: ['auth'] } });
        const unread = replyCard(await openConnect());
        const row = unread.querySelector<HTMLElement>('.reply-state')!;
        expect(words(row.querySelector('.grow')!)).toBe('The Reply sign-in could not be read.');
        expect(statusOf(unread)).toBe('Could not be read');
        expect(within(row).queryAllByRole('button')).toEqual([]);
        expect(words(unread)).not.toMatch(/not signed in|signed in as|uses this sign-in|does not use it yet/i);
        expect(within(unread).queryByRole('button', { name: 'Sign in with Reply' })).toBeNull();
        expect(within(unread).queryByPlaceholderText('Or paste a Reply API key')).toBeNull();
        expect(within(unread).queryByRole('button', { name: 'Connect a mailbox or LinkedIn' })).toBeNull();
        const reads = statusReads(desktop);
        fireEvent.click(within(unread).getByRole('button', { name: 'Check again' }));
        await waitFor(() => expect(statusReads(desktop)).toBe(reads + 1));
        cleanup();

        // A desktop of an earlier version sends no such word: its card says "Not signed in", as it did.
        const older: Partial<DesktopSetup['reply']> = { ...signedOut };
        delete older.notRead;
        renderConnect({ ...setupFound, reply: older as DesktopSetup['reply'] });
        const earlier = replyCard(await openConnect());
        expect([statusOf(earlier), earlier.querySelector('.reply-state')]).toEqual(['Not signed in', null]);
    });

    it('keeps who is signed in beside the same card, and says nothing of who uses it, read or not', async () => {
        renderConnect({ ...setupFound, reply: { ...setupFound.reply, signedIn: true, user: 'ann@example.test' } });
        const card = replyCard(await openConnect());
        expect([statusOf(card), signInRows(card)]).toEqual(['Ready', [['Login', 'ann@example.test']]]);
        // Another login is another Reply account: a signed-in card offers no sign-in, by the browser or by a key.
        expect(within(card).queryByRole('button', { name: 'Sign in with Reply' })).toBeNull();
        expect(within(card).queryByPlaceholderText('Or paste a Reply API key')).toBeNull();
        expect(words(card.querySelector('.reply-name')!)).toBe('Reply Recommended');
        cleanup();

        // Not wired, or whether it is not read: an account says neither; the default is the Accounts page's mark alone.
        for (const reply of [{ wired: false }, { wired: false, notRead: ['route' as const] }]) {
            renderConnect({
                ...setupFound,
                reply: { ...setupFound.reply, signedIn: true, user: 'ann@example.test', ...reply },
            });
            const shown = replyCard(await openConnect());
            expect(signInRows(shown)).toEqual([['Login', 'ann@example.test']]);
            expect(words(shown)).not.toMatch(/uses this sign-in|does not use it yet|whether jason uses/i);
            cleanup();
        }
    });

    it('draws the default account’s card, or the profile default’s where no Reply account is the default, marked where its profile is not on Reply’s production, and asks its acts as that account', async () => {
        const mailbox = sender('m_1', 'email', 'connected', 'Made-up Sales');
        const twoAccounts = (defaulted: string | null) =>
            withReplyAccounts(
                setupFound,
                [
                    replyAccount('default', {
                        default: defaulted === 'default',
                        signedIn: true,
                        user: 'ada@example.test',
                        team: { id: '3', name: 'Made-up Three' },
                        senders: [mailbox],
                    }),
                    replyAccount('outbound', {
                        default: defaulted === 'outbound',
                        signedIn: false,
                        nonProductionApi: 'https://api.example.test',
                    }),
                ],
                { noDefault: defaulted === null },
            );
        const desktop = renderConnect(twoAccounts('outbound'));
        let card = replyCard(await openConnect());
        expect(drawnWords(card.querySelector('.acct-head')!)).toBe(
            'Reply account “outbound” Used for campaigns Not signed in',
        );
        // Its profile is not on Reply's production: the card's mark says so, here as on the Accounts page.
        expect(
            within(card.querySelector<HTMLElement>('.acct-head')!)
                .getByRole('img', { name: 'Not Reply’s production: https://api.example.test' })
                .querySelector('.acct-elsewhere-hint')?.textContent,
        ).toBe('Not Reply’s production: https://api.example.test');
        expect(card.querySelector('.reply-state')).toBeNull();
        expect(card.querySelector('.acct')).toBeNull();
        fireEvent.click(within(card).getByRole('button', { name: 'Sign in with Reply' }));
        await waitFor(() => expect(desktop.calls.some((call) => call.name === 'setup.connectReply')).toBe(true));
        expect(desktop.calls.find((call) => call.name === 'setup.connectReply')?.args).toEqual([
            { type: 'reply', name: 'outbound' },
        ]);
        cleanup();

        const none = renderConnect(twoAccounts(null));
        card = replyCard(await openConnect());
        expect(words(card.querySelector('.acct-head')!)).toBe('Reply account “default” Ready');
        expect(Array.from(card.querySelectorAll('.acct-acts button'), words)).toEqual(['Sign out', 'Make default']);
        // The one card here asks for its own account to be made the default. Breaks if it points at "these" cards, as the
        // Accounts page's section does, where there is one.
        expect(Array.from(card.querySelectorAll('.no-default'), words)).toEqual([
            'Campaigns have no Reply account to send through yet. Make it the default.',
        ]);
        expect(signInRows(card)).toEqual([
            ['Login', 'ada@example.test'],
            ['Team', 'Made-up Three'],
        ]);
        expect(card.querySelector('.acct-head .acct-elsewhere')).toBeNull();
        expect(words(card.querySelector('.acct')!)).toContain('Made-up Sales');
        fireEvent.click(within(card.querySelector<HTMLElement>('.acct')!).getByRole('button', { name: 'Unblock' }));
        await waitFor(() => expect(none.calls.some((call) => call.name === 'setup.replyUnblock')).toBe(true));
        expect(none.calls.find((call) => call.name === 'setup.replyUnblock')?.args).toEqual([
            'm_1',
            { type: 'reply', name: 'default' },
        ]);
        cleanup();

        // Where the account signed in is not the one the card draws, or the card draws none, the line sends the person to
        // Accounts. Breaks if it asks for "it" to be made the default where the card offers no Make default.
        const elsewhere = 'Campaigns have no Reply account to send through yet: make one the default on Accounts.';
        const outbound = replyAccount('outbound', {
            signedIn: true,
            user: 'ada@example.test',
            team: { id: '3', name: 'Made-up Three' },
        });
        renderConnect(withReplyAccounts(setupFound, [replyAccount('default'), outbound], { noDefault: true }));
        card = replyCard(await openConnect());
        expect(words(card.querySelector('.acct-head')!)).toBe('Reply account “default” Not signed in');
        expect(Array.from(card.querySelectorAll('.acct-acts button'), words)).toEqual(['Sign in with Reply']);
        expect(Array.from(card.querySelectorAll('.no-default'), words)).toEqual([elsewhere]);
        cleanup();

        renderConnect(withReplyAccounts(setupFound, [replyAccount('sales'), outbound], { noDefault: true }));
        card = replyCard(await openConnect());
        expect(card.querySelector('.acct-head')).toBeNull();
        expect(Array.from(card.querySelectorAll('.no-default'), words)).toEqual([elsewhere]);
        cleanup();

        // Jason's routes not read (the runtime starting or stopped, `route list` failing): which account Jason's work uses
        // is not known, so the card draws none and says so, with Check again alone, as the connect strip does then. Breaks
        // if it draws the profile `default` in its place, whose acts would reach an account no route may use.
        renderConnect(
            withReplyAccounts(
                setupFound,
                [
                    replyAccount('default', {
                        signedIn: true,
                        user: 'ada@example.test',
                        team: { id: '3', name: 'Made-up Three' },
                        senders: [mailbox],
                    }),
                    replyAccount('outbound', { signedIn: true, user: 'bea@example.test' }),
                ],
                { notRead: ['routes'] },
            ),
        );
        card = replyCard(await openConnect());
        expect(card.querySelector('.acct-head')).toBeNull();
        expect(card.querySelector('.acct')).toBeNull();
        expect(Array.from(card.querySelectorAll('.default-unread'), words)).toEqual([
            'Which Reply account is the default could not be read.',
        ]);
        expect(
            within(card)
                .getAllByRole('button')
                .map((button) => button.getAttribute('aria-label')),
        ).toEqual(['Check again']);
    });

    it('says a key’s refusal for the account it was asked for: not once the card shows another account, nor when it shows that one again, nor where the default moved while the key was asked', async () => {
        const wrapped = (member: string, said: string) =>
            `Error invoking remote method 'jason:setup.${member}': Error: ${said}`;
        const keyRefused = 'Reply did not accept that key. Authentication credentials are missing or invalid.';
        // Two accounts not signed in, each of which offers the key.
        const ada = replyAccount('default', { default: true });
        const bea = replyAccount('outbound');
        const first = withReplyAccounts(setupFound, [ada, bea]);
        // The default moved to the other account, which is not signed in either.
        const moved = withReplyAccounts(setupFound, [
            { ...bea, default: true },
            { ...ada, default: false },
        ]);
        const desktop = renderConnect(first);
        desktop.refuse.set('setup.connectReplyWithKey', wrapped('connectReplyWithKey', keyRefused));
        await openConnect();
        const panel = () =>
            screen.getByRole('heading', { name: 'Connect', level: 1 }).closest<HTMLElement>('.painted')!;
        const card = () => replyCard(panel());
        const drawn = () => card().querySelector('.acct-name')?.textContent;
        const useKey = () => {
            fireEvent.input(within(card()).getByPlaceholderText('Or paste a Reply API key'), {
                target: { value: 'made-up-key' },
            });
            fireEvent.click(within(card()).getByRole('button', { name: 'Use key' }));
        };
        await waitFor(() => expect(drawn()).toBe('default'));
        useKey();
        await waitFor(() => expect(words(within(card()).getByRole('alert'))).toBe(keyRefused));
        desktop.status = moved;
        desktop.changed();
        await waitFor(() => expect(drawn()).toBe('outbound'));
        expect(within(card()).queryByRole('alert')).toBeNull();
        desktop.status = first;
        desktop.changed();
        await waitFor(() => expect(drawn()).toBe('default'));
        expect(within(card()).queryByRole('alert')).toBeNull();
        // The default moves while the key is asked, and no read comes after it: no card says the refusal.
        let refuseKey: (error: Error) => void = () => undefined;
        desktop.setup.connectReplyWithKey = () => new Promise((_, reject) => (refuseKey = reject));
        useKey();
        desktop.status = moved;
        desktop.changed();
        await waitFor(() => expect(drawn()).toBe('outbound'));
        desktop.refuse.set('setup.status', wrapped('status', 'This window may not ask that.'));
        refuseKey(new Error(wrapped('connectReplyWithKey', keyRefused)));
        await waitFor(() => expect(words(panel())).toContain('This window may not ask that.'));
        expect(words(card())).not.toContain(keyRefused);
        expect(words(document.body)).not.toContain('Error invoking remote method');
    });

    it('offers no channel the CLI says is not in the plan or role, and nothing before a sign-in', async () => {
        renderConnect({ ...setupFound, reply: { ...setupFound.reply, accounts: [], absent: ['email'] } });
        const connect = await openConnect();
        const card = () => replyCard(connect);
        fireEvent.click(within(card()).getByRole('button', { name: 'Connect a mailbox or LinkedIn' }));
        const offered = await waitFor(() => card().querySelector<HTMLElement>('.connect-sender')!);
        expect(within(offered).getAllByRole('button').map(words)).toEqual(['LinkedIn', 'Cancel']);
    });

    it('has no Connect a mailbox or LinkedIn and no act on a row before the Reply account is signed in', async () => {
        renderConnect({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                signedIn: false,
                user: null,
                accounts: [sender('2', 'email', 'disconnected')],
            },
        });
        const connect = await openConnect();
        const card = () => replyCard(connect);
        expect(within(card()).queryByRole('button', { name: 'Connect a mailbox or LinkedIn' })).toBeNull();
        expect(buttonsOf(rowOf(card, 'Account 2'))).toEqual([]);
    });

    it('connects a mailbox for its provider: the desktop opens the link, and the card says so and never holds it', async () => {
        const desktop = renderConnect(withSenders([]));
        const connect = await openConnect();
        const card = () => replyCard(connect);
        expect(actCalls(desktop)).toEqual([]);
        await addAccount(card, 'Gmail');
        await waitFor(() => expect(words(dialogOf(card))).toContain(opened));
        expect(actCalls(desktop)).toEqual([['setup.replyConnect', 'email', { provider: 'gmail' }]]);
        const dialog = dialogOf(card);
        expect(words(dialog)).toContain('It connects one mailbox until it expires.');
        expect(within(dialog).queryByRole('textbox')).toBeNull();
        expect(within(dialog).queryByRole('link')).toBeNull();
        expect(within(dialog).queryByRole('button', { name: 'Copy link' })).toBeNull();
        const before = statusReads(desktop);
        fireEvent.click(within(dialog).getByRole('button', { name: 'Check now' }));
        await waitFor(() => expect(statusReads(desktop)).toBe(before + 1));
        // The opened link's panel stays through a read that changes nothing of the sign-in, and goes once the sign-in is
        // another login: the link was made for the account as it was. Breaks if a link's panel outlives a change of its
        // account, or goes on a read that changed nothing.
        await new Promise((resolve) => setTimeout(resolve, 0));
        expect(words(dialogOf(card))).toContain(opened);
        desktop.status = { ...desktop.status, reply: { ...desktop.status.reply, user: 'cy@example.test' } };
        fireEvent.click(within(dialogOf(card)).getByRole('button', { name: 'Check now' }));
        await waitFor(() => expect(within(card()).queryByRole('dialog')).toBeNull());
        await addAccount(card, 'Outlook');
        await waitFor(() => expect(words(dialogOf(card))).toContain(opened));
        expect(actCalls(desktop)[1]).toEqual(['setup.replyConnect', 'email', { provider: 'office365' }]);
    });

    it('asks a LinkedIn account’s name, then its link, says until when it works, and reads the list again', async () => {
        const desktop = renderConnect(withSenders([]));
        desktop.actAnswers.set('setup.replyConnect', {
            opened: true,
            channel: 'linkedin',
            kind: 'connect',
            linkKind: 'connection_link',
            expiresAt: '2026-11-19T04:59:00Z',
            pendingId: 51,
        });
        const connect = await openConnect();
        const card = () => replyCard(connect);
        await addAccount(card, 'LinkedIn');
        const name = await waitFor(() =>
            within(card()).getByRole('textbox', { name: 'Name for the LinkedIn account' }),
        );
        fireEvent.click(within(card()).getByRole('button', { name: 'Make the link' }));
        expect(actCalls(desktop)).toEqual([]);
        fireEvent.input(name, { target: { value: '  Made-up Sales  ' } });
        const before = statusReads(desktop);
        fireEvent.click(within(card()).getByRole('button', { name: 'Make the link' }));
        await waitFor(() => expect(words(dialogOf(card))).toContain(opened));
        expect(actCalls(desktop)).toEqual([['setup.replyConnect', 'linkedin', { name: 'Made-up Sales' }]]);
        expect(words(dialogOf(card))).toContain('It connects one LinkedIn account until 2026-11-19 04:59 UTC.');
        await waitFor(() => expect(statusReads(desktop)).toBe(before + 1));
    });

    it('says the plain refusal where this Reply makes no one-mailbox link, and offers nothing after it', async () => {
        const desktop = renderConnect(withSenders([]));
        const sentence = 'Reply did not do it: the Reply CLI answered email_link.not_available.';
        desktop.actAnswers.set('setup.replyConnect', refusal(sentence, 'email_link.not_available'));
        const connect = await openConnect();
        const card = () => replyCard(connect);
        await addAccount(card, 'Gmail');
        const alert = await waitFor(() => within(dialogOf(card)).getByRole('alert'));
        expect(words(alert)).toBe(sentence);
        expect(actCalls(desktop)).toEqual([['setup.replyConnect', 'email', { provider: 'gmail' }]]);
        expect(
            within(dialogOf(card))
                .getAllByRole('button')
                .map((button) => button.textContent?.trim()),
        ).toEqual(['Close']);
        expect(words(dialogOf(card))).not.toContain('shared mailbox page');
    });

    it('copies a new link instead of opening it where the person ticks so, and says until when it works', async () => {
        const desktop = renderConnect(withSenders([sender('14', 'linkedin', 'cookieInvalid')]));
        const connect = await openConnect();
        const card = () => replyCard(connect);
        const box = within(card()).getByRole('checkbox', {
            name: 'Copy a new link to hand on to whoever owns the mailbox or LinkedIn account, instead of opening it here',
        }) as HTMLInputElement;
        expect(box.checked).toBe(false);
        fireEvent.click(box);
        desktop.actAnswers.set('setup.replyConnect', {
            copied: true,
            channel: 'email',
            kind: 'connect',
            linkKind: 'connection_link',
            expiresAt: '2026-11-18T12:00:00Z',
            pendingId: 50,
        });
        await addAccount(card, 'Gmail');
        await waitFor(() => expect(words(dialogOf(card))).toContain('The link was copied.'));
        expect(words(dialogOf(card))).toContain(
            'Hand it to whoever owns the mailbox: it connects one mailbox to this Reply account until 2026-11-18 12:00 UTC, so send it to no one else.',
        );
        expect(words(dialogOf(card))).not.toContain('works once');
        expect(words(dialogOf(card))).not.toContain(opened);
        fireEvent.click(within(dialogOf(card)).getByRole('button', { name: 'Close' }));
        fireEvent.click(within(rowOf(card, 'Account 14')).getByRole('button', { name: 'Reconnect' }));
        await waitFor(() => expect(words(dialogOf(card))).toContain('The link was copied.'));
        expect(actCalls(desktop)).toEqual([
            ['setup.replyConnect', 'email', { provider: 'gmail', copy: true }],
            ['setup.replyReconnect', 'linkedin', '14', { copy: true }],
        ]);
    });

    it('offers each row the acts its channel and state take, and Reconnect only where the state is not good', async () => {
        renderConnect(
            withSenders([
                sender('1', 'email', 'connected'),
                sender('2', 'email', 'disconnected'),
                sender('11', 'linkedin', 'enabled'),
                sender('12', 'linkedin', 'disabled'),
                sender('13', 'linkedin', 'dailyLimitReached'),
                sender('14', 'linkedin', 'cookieInvalid'),
                sender('15', 'linkedin', ''),
                sender('21', 'whatsapp', 'broken'),
            ]),
        );
        const connect = await openConnect();
        const card = () => replyCard(connect);
        expect(
            ['1', '2', '11', '12', '13', '14', '15', '21'].map((id) => [id, buttonsOf(rowOf(card, `Account ${id}`))]),
        ).toEqual([
            ['1', ['Limits', 'Unblock', 'Delete']],
            ['2', ['Reconnect', 'Limits', 'Unblock', 'Delete']],
            ['11', ['Pause', 'Delete']],
            ['12', ['Resume', 'Delete']],
            ['13', ['Delete']],
            ['14', ['Reconnect', 'Delete']],
            ['15', ['Reconnect', 'Delete']],
            ['21', []],
        ]);
    });

    it('asks the desktop for each act by the account’s channel and id, and reads the list again once it is done', async () => {
        const desktop = renderConnect(
            withSenders([
                sender('2', 'email', 'disconnected'),
                sender('11', 'linkedin', 'enabled'),
                sender('12', 'linkedin', 'disabled'),
            ]),
        );
        const connect = await openConnect();
        const card = () => replyCard(connect);
        for (const [name, label] of [
            ['Account 2', 'Reconnect'],
            ['Account 2', 'Unblock'],
            ['Account 11', 'Pause'],
            ['Account 12', 'Resume'],
            ['Account 11', 'Delete'],
        ] as const) {
            const before = statusReads(desktop);
            fireEvent.click(within(rowOf(card, name)).getByRole('button', { name: label }));
            await waitFor(() => expect(words(dialogOf(card))).toMatch(/Done\.|opened in your browser/));
            await waitFor(() => expect(statusReads(desktop)).toBe(before + 1));
            fireEvent.click(within(dialogOf(card)).getByRole('button', { name: 'Close' }));
        }
        expect(actCalls(desktop)).toEqual([
            ['setup.replyReconnect', 'email', '2', undefined],
            ['setup.replyUnblock', '2'],
            ['setup.replyPause', '11'],
            ['setup.replyResume', '12'],
            ['setup.replyDelete', 'linkedin', '11', undefined],
        ]);
    });

    it('offers the forced delete only after the desktop said sequences use the account, and never forces first', async () => {
        const desktop = renderConnect(withSenders([sender('11', 'linkedin', 'enabled')]));
        desktop.actAnswers.set('setup.replyDelete', [
            refusal('Sequences use this LinkedIn account, so it was not deleted.', 'linkedin.account_in_use', 'force'),
            { done: true },
        ]);
        const connect = await openConnect();
        const card = () => replyCard(connect);
        fireEvent.click(within(rowOf(card, 'Account 11')).getByRole('button', { name: 'Delete' }));
        await waitFor(() => within(dialogOf(card)).getByRole('alert'));
        expect(actCalls(desktop)).toEqual([['setup.replyDelete', 'linkedin', '11', undefined]]);
        fireEvent.click(within(dialogOf(card)).getByRole('button', { name: 'Delete anyway…' }));
        await waitFor(() => expect(words(dialogOf(card))).toContain('Done.'));
        expect(actCalls(desktop)[1]).toEqual(['setup.replyDelete', 'linkedin', '11', { force: true }]);
        // A refusal's offer goes once the account is signed in as another login under it: Delete anyway would act on
        // that one. A read that changes nothing of the sign-in keeps it. Breaks if a finished act's panel outlives the
        // change of its account.
        desktop.actAnswers.set(
            'setup.replyDelete',
            refusal('Sequences use this LinkedIn account, so it was not deleted.', 'linkedin.account_in_use', 'force'),
        );
        fireEvent.click(within(rowOf(card, 'Account 11')).getByRole('button', { name: 'Delete' }));
        await waitFor(() => within(dialogOf(card)).getByRole('button', { name: 'Delete anyway…' }));
        const reads = statusReads(desktop);
        fireEvent.click(within(card()).getByRole('button', { name: 'Check again' }));
        await waitFor(() => expect(statusReads(desktop)).toBe(reads + 1));
        await new Promise((resolve) => setTimeout(resolve, 0));
        expect(within(dialogOf(card)).getByRole('button', { name: 'Delete anyway…' })).toBeTruthy();
        desktop.status = { ...desktop.status, reply: { ...desktop.status.reply, user: 'cy@example.test' } };
        fireEvent.click(within(card()).getByRole('button', { name: 'Check again' }));
        await waitFor(() => expect(within(card()).queryByRole('dialog')).toBeNull());
        expect(actCalls(desktop)).toHaveLength(3);
    });

    it('offers Reconnect on a signed-out answer, and no Pause or Resume for that account while it stands', async () => {
        const desktop = renderConnect(withSenders([sender('11', 'linkedin', 'enabled')]));
        desktop.actAnswers.set(
            'setup.replyPause',
            refusal('The LinkedIn account is signed out of LinkedIn.', 'linkedin.invalid_cookie', 'reconnect'),
        );
        const connect = await openConnect();
        const card = () => replyCard(connect);
        fireEvent.click(within(rowOf(card, 'Account 11')).getByRole('button', { name: 'Pause' }));
        await waitFor(() => within(dialogOf(card)).getByRole('alert'));
        expect(buttonsOf(rowOf(card, 'Account 11'))).toEqual(['Delete']);
        fireEvent.click(within(dialogOf(card)).getByRole('button', { name: 'Reconnect' }));
        await waitFor(() => expect(words(dialogOf(card))).toContain(opened));
        expect(actCalls(desktop)[1]).toEqual(['setup.replyReconnect', 'linkedin', '11', undefined]);
    });

    it('reads the list again where the answer says so, offers nothing for a plan’s limit, and says any code inert', async () => {
        const desktop = renderConnect(withSenders([sender('11', 'linkedin', 'enabled')]));
        const connect = await openConnect();
        const card = () => replyCard(connect);
        const ask = async (answer: DesktopReplyRefusal) => {
            desktop.actAnswers.set('setup.replyPause', answer);
            const before = statusReads(desktop);
            fireEvent.click(within(rowOf(card, 'Account 11')).getByRole('button', { name: 'Pause' }));
            const alert = await waitFor(() => within(dialogOf(card)).getByRole('alert'));
            await new Promise((resolve) => setTimeout(resolve, 0));
            const shown = {
                words: words(alert),
                buttons: buttonsOf(dialogOf(card)),
                reads: statusReads(desktop) - before,
            };
            fireEvent.click(within(dialogOf(card)).getByRole('button', { name: 'Close' }));
            return shown;
        };
        expect(await ask(refusal('Its state changed meanwhile.', 'account.status_changed', null, true))).toEqual({
            words: 'Its state changed meanwhile.',
            buttons: ['Close'],
            reads: 1,
        });
        expect(
            await ask(
                refusal('This Reply account’s plan or role does not include that.', 'access.feature_unavailable'),
            ),
        ).toEqual({
            words: 'This Reply account’s plan or role does not include that.',
            buttons: ['Close'],
            reads: 0,
        });
        const odd = `Reply did not do it: the Reply CLI answered linkedin.new_code ${hostile}.`;
        expect((await ask(refusal(odd, 'linkedin.new_code'))).words).toBe(odd);
        expect(card().querySelector('img')).toBeNull();
        // One ask per click: a reread is a read of the list, never the act again.
        expect(desktop.calls.filter((call) => call.name === 'setup.replyPause')).toHaveLength(3);
        // A refusal that asked for a read again stays through a later read that changes nothing of the sign-in, and goes
        // once the sign-in is another login. Breaks if such a refusal outlives a change of its account.
        desktop.actAnswers.set(
            'setup.replyPause',
            refusal('Its state changed meanwhile.', 'account.status_changed', null, true),
        );
        const reads = statusReads(desktop);
        fireEvent.click(within(rowOf(card, 'Account 11')).getByRole('button', { name: 'Pause' }));
        await waitFor(() => within(dialogOf(card)).getByRole('alert'));
        await waitFor(() => expect(statusReads(desktop)).toBe(reads + 1));
        await new Promise((resolve) => setTimeout(resolve, 0));
        fireEvent.click(within(card()).getByRole('button', { name: 'Check again' }));
        await waitFor(() => expect(statusReads(desktop)).toBe(reads + 2));
        await new Promise((resolve) => setTimeout(resolve, 0));
        expect(words(within(dialogOf(card)).getByRole('alert'))).toBe('Its state changed meanwhile.');
        desktop.status = { ...desktop.status, reply: { ...desktop.status.reply, user: 'cy@example.test' } };
        fireEvent.click(within(card()).getByRole('button', { name: 'Check again' }));
        await waitFor(() => expect(within(card()).queryByRole('dialog')).toBeNull());
    });

    it('reads a mailbox’s daily limit into a field, and sets it to what is typed on Set', async () => {
        const desktop = renderConnect(withSenders([sender('2', 'email', 'connected')]));
        desktop.actAnswers.set('setup.replyLimits', [{ daily: 500 }, { daily: 200 }]);
        const connect = await openConnect();
        const card = () => replyCard(connect);
        fireEvent.click(within(rowOf(card, 'Account 2')).getByRole('button', { name: 'Limits' }));
        const field = await waitFor(
            () => within(card()).getByRole('textbox', { name: 'Daily limit' }) as HTMLInputElement,
        );
        expect(field.value).toBe('500');
        expect(words(card().querySelector('.acct-limit')!)).toContain('now 500');
        expect(within(card()).queryByRole('dialog')).toBeNull();
        fireEvent.input(field, { target: { value: '200' } });
        fireEvent.click(within(card()).getByRole('button', { name: 'Set' }));
        await waitFor(() => expect(words(dialogOf(card))).toContain('Done.'));
        expect(actCalls(desktop)).toEqual([
            ['setup.replyLimits', '2', undefined],
            ['setup.replyLimits', '2', 200],
        ]);
    });

    it('below the Reply CLI the acts need, says so once, offers the desktop’s update and no act; with its version not read, says that and offers Check again alone', async () => {
        const below = 'Managing Reply accounts here needs the Reply CLI 0.22.0 or later: update the Reply CLI.';
        const desktop = renderConnect({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                cli: { found: true, version: '0.21.0', install: 'reply' },
                accounts: [sender('2', 'email', 'disconnected')],
                belowMinimum: below,
            },
        });
        const connect = await openConnect();
        const card = () => replyCard(connect);
        expect(Array.from(card().querySelectorAll('.below-minimum'), words)).toEqual([`${below} Update`]);
        expect(card().querySelector('.version-unread')).toBeNull();
        // A version of a CLI that is found is not drawn; only the sentence a person acts on is.
        expect(words(card())).not.toContain('Reply CLI 0.21.0');
        expect(within(card()).queryByRole('button', { name: 'Connect a mailbox or LinkedIn' })).toBeNull();
        expect(buttonsOf(rowOf(card, 'Account 2'))).toEqual([]);
        fireEvent.click(within(card()).getByRole('button', { name: 'Update' }));
        await waitFor(() =>
            expect(desktop.calls.filter((call) => call.name === 'setup.installProgram')).toEqual([
                { name: 'setup.installProgram', args: ['reply'] },
            ]),
        );
        cleanup();

        // A version the desktop could not read: said as that with the Check again icon in its row, its hint saying it
        // reads the version again, in place of the sentence below the
        // minimum and its Update, which it still sends for a page of an earlier version; no act is offered.
        const unreadVersion = {
            ...setupFound.reply,
            cli: { found: true, version: null, install: 'reply' },
            accounts: [sender('2', 'email', 'disconnected')],
            belowMinimum: below,
        };
        const asked = renderConnect({ ...setupFound, reply: { ...unreadVersion, notRead: ['version'] } });
        const again = await openConnect();
        const unread = () => replyCard(again);
        const row = unread().querySelector<HTMLElement>('.version-unread')!;
        expect(words(row.querySelector('.grow')!)).toBe('The Reply CLI’s version could not be read.');
        expect(
            within(row)
                .getAllByRole('button')
                .map((button) => [
                    button.getAttribute('aria-label'),
                    button.classList.contains('check-again'),
                    words(button.querySelector('.check-again-hint')!),
                ]),
        ).toEqual([['Check the Reply CLI’s version again', true, 'Reads the Reply CLI’s version again.']]);
        // Its name is its own: a screen reader, which the hint is hidden from, never hears two buttons of one name. Breaks
        // if the version's icon is named Check again beside the accounts' one.
        expect(within(unread()).getAllByRole('button', { name: 'Check again' })).toHaveLength(1);
        expect(unread().querySelector('.below-minimum')).toBeNull();
        expect(words(unread())).not.toContain('or later');
        expect(within(unread()).queryByRole('button', { name: 'Update' })).toBeNull();
        expect(within(unread()).queryByRole('button', { name: 'Connect a mailbox or LinkedIn' })).toBeNull();
        expect(buttonsOf(rowOf(unread, 'Account 2'))).toEqual([]);
        const reads = statusReads(asked);
        fireEvent.click(within(row).getByRole('button', { name: 'Check the Reply CLI’s version again' }));
        await waitFor(() => expect(statusReads(asked)).toBe(reads + 1));
        expect(asked.calls.filter((call) => call.name === 'setup.installProgram')).toEqual([]);
        cleanup();

        // A desktop of an earlier version sends no such word: its card says the sentence below the minimum, as it did.
        const older: Partial<DesktopSetup['reply']> = { ...unreadVersion };
        delete older.notRead;
        renderConnect({ ...setupFound, reply: older as DesktopSetup['reply'] });
        expect(Array.from(replyCard(await openConnect()).querySelectorAll('.below-minimum'), words)).toEqual([
            `${below} Update`,
        ]);
    });

    it('below the minimum with no npm to update with, says so and offers no button', async () => {
        renderConnect({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                cli: { found: true, version: '0.21.0', install: null },
                accounts: [],
                belowMinimum: 'Managing Reply accounts here needs the Reply CLI 0.22.0 or later: update the Reply CLI.',
            },
        });
        const card = replyCard(await openConnect());
        expect(within(card.querySelector<HTMLElement>('.below-minimum')!).queryAllByRole('button')).toEqual([]);
    });

    it('with neither the Reply CLI nor npm, says what to install, where, and what to do after, as text alone', async () => {
        renderConnect({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                cli: { found: false, version: null, install: null },
                signedIn: false,
                user: null,
                accounts: [],
            },
        });
        const card = replyCard(await openConnect());
        const row = within(card)
            .getByText(/The Reply CLI was not found[.]/)
            .closest<HTMLElement>('.setrow')!;
        expect(words(row)).toBe(
            'The Reply CLI was not found. It is a Node.js program installed with npm, and npm was not found on this ' +
                'computer. Install Node.js from nodejs.org, which brings npm, then quit Jason and open it again: this ' +
                'card will offer to install the Reply CLI.',
        );
        expect(row.querySelectorAll('a, button')).toHaveLength(0);
        // Nothing was asked of the sign-in, so nothing is said of it.
        expect(card.querySelector('.reply-state')).toBeNull();
        expect(words(card)).not.toMatch(/signed in/i);
    });

    it('with npm there and no Reply CLI, says it was not found and offers Install', async () => {
        renderConnect({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                cli: { found: false, version: null, install: 'reply' },
                signedIn: false,
                user: null,
                accounts: [],
            },
        });
        const card = replyCard(await openConnect());
        const row = within(card)
            .getByText(/The Reply CLI was not found[.]/)
            .closest<HTMLElement>('.setrow')!;
        expect(words(row)).toBe('The Reply CLI was not found. Install');
        expect(card.querySelector('.reply-state')).toBeNull();
        expect(words(card)).not.toMatch(/signed in/i);
    });

    it('says what came of the update at the start in one line, as text, and nothing where the desktop says nothing', async () => {
        const updated = 'Jason updated the Reply CLI to 0.25.0 when it started.';
        renderConnect({ ...setupFound, reply: { ...setupFound.reply, startUpdate: updated } });
        const outcomes = (card: HTMLElement) => Array.from(card.querySelectorAll('.start-update'), words);
        expect(outcomes(replyCard(await openConnect()))).toEqual([updated]);
        cleanup();
        const failed = `Jason tried to update the Reply CLI when it started and could not: ${hostile}.`;
        const desktop = renderConnect({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                cli: { found: true, version: '0.21.0', install: 'reply' },
                accounts: [],
                belowMinimum: 'Managing Reply accounts here needs the Reply CLI 0.22.0 or later: update the Reply CLI.',
                startUpdate: failed,
            },
        });
        const card = replyCard(await openConnect());
        expect(outcomes(card)).toEqual([failed]);
        expect(card.querySelector('img')).toBeNull();
        // The update stays the person's to press, under the line.
        const below = card.querySelector<HTMLElement>('.below-minimum')!;
        expect(
            card.querySelector('.start-update')!.compareDocumentPosition(below) & Node.DOCUMENT_POSITION_FOLLOWING,
        ).toBeTruthy();
        fireEvent.click(within(below).getByRole('button', { name: 'Update' }));
        await waitFor(() =>
            expect(desktop.calls.filter((call) => call.name === 'setup.installProgram')).toEqual([
                { name: 'setup.installProgram', args: ['reply'] },
            ]),
        );
        cleanup();
        // A desktop with nothing to say, and one of an earlier version, which has no such field.
        for (const reply of [{ ...setupFound.reply, startUpdate: null }, setupFound.reply]) {
            renderConnect({ ...setupFound, reply });
            expect(outcomes(replyCard(await openConnect()))).toEqual([]);
            cleanup();
        }
    });

    it('turns every act off while one is being asked for, and on again once it answers', async () => {
        const desktop = renderConnect(
            withSenders([sender('14', 'linkedin', 'cookieInvalid'), sender('2', 'email', 'disconnected')]),
        );
        let release: () => void = () => undefined;
        desktop.setup.replyReconnect = () =>
            new Promise((resolve) => {
                release = () =>
                    resolve({
                        opened: true,
                        channel: 'linkedin',
                        kind: 'reconnect',
                        linkKind: 'connection_link',
                        expiresAt: null,
                        pendingId: null,
                    });
            });
        const connect = await openConnect();
        const card = () => replyCard(connect);
        const acts = () =>
            Array.from(card().querySelectorAll<HTMLButtonElement>('button')).filter(
                (each) =>
                    ['Reconnect', 'Limits', 'Unblock', 'Delete', 'Connect a mailbox or LinkedIn'].includes(
                        words(each),
                    ) && !each.closest('[role="dialog"]'),
            );
        fireEvent.click(within(rowOf(card, 'Account 14')).getByRole('button', { name: 'Reconnect' }));
        await waitFor(() => expect(words(dialogOf(card))).toContain('Asking Reply'));
        expect(acts().length).toBe(7);
        expect(acts().every((each) => each.disabled)).toBe(true);
        release();
        await waitFor(() => expect(words(dialogOf(card))).toContain(opened));
        expect(acts().every((each) => !each.disabled)).toBe(true);
    });

    it('takes its dialog with it when the console goes away', async () => {
        renderConnect(withSenders([]));
        const connect = await openConnect();
        await addAccount(() => replyCard(connect), 'Gmail');
        await waitFor(() => expect(heldDialog()).toBe('connect'));
        cleanup();
        expect(heldDialog()).toBeNull();
    });

    it('drops an answer that comes after its dialog was closed', async () => {
        const desktop = renderConnect(withSenders([]));
        let release: () => void = () => undefined;
        desktop.setup.replyConnect = () =>
            new Promise((resolve) => {
                release = () => resolve(refusal(`Late. ${hostile}`, null));
            });
        const connect = await openConnect();
        const card = () => replyCard(connect);
        await addAccount(card, 'Gmail');
        const dialog = await waitFor(() => dialogOf(card));
        expect(words(dialog)).toContain('Asking Reply');
        fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }));
        release();
        await new Promise((resolve) => setTimeout(resolve, 0));
        expect(within(card()).queryByRole('dialog')).toBeNull();
        expect(card().textContent).not.toContain('Late.');
    });

    it('reads the list again when an act answers done or asks for a read after its dialog was closed', async () => {
        const desktop = renderConnect(withSenders([sender('11', 'linkedin', 'enabled')]));
        const connect = await openConnect();
        const card = () => replyCard(connect);
        for (const late of [
            { done: true } as const,
            refusal('Changed meanwhile.', 'account.status_changed', null, true),
        ]) {
            let release: () => void = () => undefined;
            desktop.setup.replyPause = () => new Promise((resolve) => (release = () => resolve(late)));
            fireEvent.click(within(rowOf(card, 'Account 11')).getByRole('button', { name: 'Pause' }));
            fireEvent.click(within(await waitFor(() => dialogOf(card))).getByRole('button', { name: 'Close' }));
            const before = statusReads(desktop);
            release();
            await waitFor(() => expect(statusReads(desktop)).toBe(before + 1));
            expect(within(card()).queryByRole('dialog')).toBeNull();
        }
    });

    it('keeps a dialog, and a key’s refusal, to the card they were asked on: another chat’s card never shows them, and a card that goes drops them', async () => {
        const desktop = stubDesktop({ ...setupFound, reply: { ...setupFound.reply, accounts: [] } });
        setup.value = desktop.status;
        const unbind = bind({ api: new FakeApi(), desktop, dock: {} as never });
        const one = replyCardFor('chat_one');
        const two = replyCardFor('chat_two');
        expect(replyCardFor('chat_one')).toBe(one);
        const { container, rerender } = render(
            <>
                <div className="one">
                    <Painted view={one} onGone={() => dropDialogs(chatPlace('chat_one'))} />
                </div>
                <div className="two">
                    <Painted view={two} onGone={() => dropDialogs(chatPlace('chat_two'))} />
                </div>
            </>,
        );
        const stop = listen(container);
        const cardIn = (which: string) => () => container.querySelector<HTMLElement>(`.${which} .card`)!;
        await addAccount(cardIn('one'), 'Gmail');
        await waitFor(() => expect(heldDialog()).toBe(chatPlace('chat_one')));
        expect(within(cardIn('one')()).queryByRole('dialog')).not.toBeNull();
        expect(within(cardIn('two')()).queryByRole('dialog')).toBeNull();
        rerender(
            <>
                <div className="one" />
                <div className="two">
                    <Painted view={two} onGone={() => dropDialogs(chatPlace('chat_two'))} />
                </div>
            </>,
        );
        expect(heldDialog()).toBeNull();
        // So does a key's refusal said on it, on a card not signed in, which is the one that offers the key: drawn again,
        // the card says nothing of it.
        desktop.status = { ...setupFound, reply: { ...setupFound.reply, signedIn: false, user: null, accounts: [] } };
        setup.value = desktop.status;
        const both = (
            <>
                <div className="one">
                    <Painted view={one} onGone={() => dropDialogs(chatPlace('chat_one'))} />
                </div>
                <div className="two">
                    <Painted view={two} onGone={() => dropDialogs(chatPlace('chat_two'))} />
                </div>
            </>
        );
        rerender(both);
        desktop.refuse.set('setup.connectReplyWithKey', 'Reply did not accept that key.');
        fireEvent.input(within(cardIn('one')()).getByPlaceholderText('Or paste a Reply API key'), {
            target: { value: 'made-up-key' },
        });
        fireEvent.click(within(cardIn('one')()).getByRole('button', { name: 'Use key' }));
        await waitFor(() =>
            expect(within(cardIn('one')()).getByRole('alert').textContent).toBe('Reply did not accept that key.'),
        );
        expect(within(cardIn('two')()).queryByRole('alert')).toBeNull();
        rerender(
            <>
                <div className="one" />
                <div className="two">
                    <Painted view={two} onGone={() => dropDialogs(chatPlace('chat_two'))} />
                </div>
            </>,
        );
        rerender(both);
        expect(within(cardIn('one')()).queryByRole('alert')).toBeNull();
        // A chat's card offers Sign out on its signed-in account, and says a sign-out Reply did not confirm under its Done,
        // on that chat's card alone. Breaks if the chat's card drops the desktop's sentence or another chat's shows it.
        const notConfirmed =
            'Signed out on this computer, but Reply did not confirm that the sign-in ended, so it may still be valid there.';
        desktop.status = withReplyAccounts(setupFound, [
            replyAccount('default', { default: true, signedIn: true, user: 'ada@example.test' }),
        ]);
        setup.value = desktop.status;
        desktop.actAnswers.set('setup.signOut', { done: true, warning: notConfirmed });
        rerender(both);
        fireEvent.click(within(cardIn('one')()).getByRole('button', { name: 'Sign out' }));
        await waitFor(() =>
            expect(words(within(cardIn('one')()).getByRole('dialog'))).toBe(`Sign out Done. ${notConfirmed} Close`),
        );
        expect(within(cardIn('two')()).queryByRole('dialog')).toBeNull();
        // A card that goes while its act is asked takes its dialog with it, but the desktop still runs the act: the other
        // card's acts stay off as while it was asked until it answers, and its warning opens nowhere. Breaks if the card's
        // going turns them on before the answer, they stay off after it, or the warning opens on the other card.
        let held: (answer: DesktopReplyDone) => void = () => undefined;
        desktop.setup.signOut = () => new Promise((resolve) => (held = resolve));
        const actsOfTwo = () =>
            Array.from(cardIn('two')().querySelectorAll<HTMLButtonElement>('button'))
                .filter((button) => button.closest('[role="dialog"]') === null)
                .map((button) => `${words(button)}${button.disabled ? ' (off)' : ''}`);
        const twoBefore = actsOfTwo();
        fireEvent.click(within(cardIn('one')()).getByRole('button', { name: 'Sign out' }));
        await waitFor(() => expect(words(within(cardIn('one')()).getByRole('dialog'))).toContain('Signing it out…'));
        const twoAsked = actsOfTwo();
        expect(twoAsked).not.toEqual(twoBefore);
        rerender(
            <>
                <div className="one" />
                <div className="two">
                    <Painted view={two} onGone={() => dropDialogs(chatPlace('chat_two'))} />
                </div>
            </>,
        );
        expect(heldDialog()).toBeNull();
        expect(actsOfTwo()).toEqual(twoAsked);
        const before = statusReads(desktop);
        held({ done: true, warning: notConfirmed });
        await waitFor(() => expect(statusReads(desktop)).toBeGreaterThan(before));
        await waitFor(() => expect(actsOfTwo()).toEqual(twoBefore));
        expect(within(cardIn('two')()).queryByRole('dialog')).toBeNull();
        stop();
        unbind();
    });

    it('lists the links made and not used yet under their channel, by name, state and expiry, with no act', async () => {
        renderConnect({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                accounts: [],
                pending: [
                    {
                        channel: 'linkedin',
                        id: '41',
                        name: 'Made-up one',
                        kind: 'connect',
                        expiresAt: '2026-11-19T04:59:00Z',
                        expired: false,
                    },
                    { channel: 'linkedin', id: '42', name: hostile, kind: 'connect', expiresAt: null, expired: true },
                    { channel: 'email', id: '50', name: '', kind: 'reconnect', expiresAt: null, expired: false },
                ],
            },
        });
        const connect = await openConnect();
        const card = () => replyCard(connect);
        const pending = Array.from(card().querySelectorAll<HTMLElement>('.acct-pending'));
        expect(pending.map((row) => words(row.closest('.acct-group')!.querySelector('.acct-hd')!))).toEqual([
            'Email',
            'LinkedIn',
            'LinkedIn',
        ]);
        expect(words(pending[0]!)).toContain('A reconnect');
        expect(words(pending[1]!)).toContain('Made-up one');
        expect(words(pending[1]!)).toContain('Waiting');
        expect(words(pending[1]!)).toContain('2026-11-19 04:59 UTC');
        expect(words(pending[2]!)).toContain('Expired');
        expect(card().querySelector('img')).toBeNull();
        for (const row of pending) expect(within(row).queryAllByRole('button')).toEqual([]);
        // Each group with a waiting link says how to make a new one, once.
        expect(Array.from(card().querySelectorAll('.acct-pending-hint'), words)).toEqual([
            'A link here is not shown again: connect the mailbox or LinkedIn account again to make a new link.',
            'A link here is not shown again: connect the mailbox or LinkedIn account again to make a new link.',
        ]);
    });
});

describe('Disconnect', () => {
    const allConfigured: DesktopSetup = {
        ...setupFound,
        plugins: [
            { ...setupFound.plugins[0]!, id: 'slack', label: 'Slack', configured: true, binding: true },
            { ...setupFound.plugins[0]!, configured: true, binding: true },
            ...setupFound.plugins.slice(1),
        ],
    };
    const card = (connect: HTMLElement, id: string) => connect.querySelector<HTMLElement>(`.plugin[data-id="${id}"]`)!;

    it('is offered on a configured slack, telegram and ntfy, and never on the journal forwarder', async () => {
        renderConnect(allConfigured);
        const connect = await openConnect();
        for (const id of ['slack', 'telegram', 'ntfy'])
            expect(within(card(connect, id)).getAllByRole('button', { name: 'Disconnect' })).toHaveLength(1);
        expect(allConfigured.plugins.find((each) => each.id === 'journal-forwarder')!.configured).toBe(true);
        expect(within(card(connect, 'journal-forwarder')).queryByRole('button', { name: 'Disconnect' })).toBeNull();
    });

    it('is not offered on a plugin that is not configured', async () => {
        renderConnect(setupFound);
        const connect = await openConnect();
        expect(within(card(connect, 'telegram')).queryByRole('button', { name: 'Disconnect' })).toBeNull();
    });

    it('asks once, saying what goes and what stays, and a cancel changes nothing', async () => {
        const desktop = renderConnect(allConfigured);
        const connect = await openConnect();
        fireEvent.click(within(card(connect, 'ntfy')).getByRole('button', { name: 'Disconnect' }));
        const asking = await waitFor(() => within(card(connect, 'ntfy')).getByRole('alertdialog'));
        expect(words(asking)).toContain(
            'Every value under its configuration in the settings file and its notification target are removed. Jason stops sending notifications there. The plugin stays installed.',
        );
        expect(words(asking)).not.toContain('granted');
        expect(desktop.calls.some((each) => each.name === 'setup.disconnectPlugin')).toBe(false);
        fireEvent.click(within(asking).getByRole('button', { name: 'Cancel' }));
        await waitFor(() => expect(within(card(connect, 'ntfy')).queryByRole('alertdialog')).toBeNull());
        expect(desktop.calls.some((each) => each.name === 'setup.disconnectPlugin')).toBe(false);
    });

    it('disconnects through the desktop on the confirmation, then reads the cards again', async () => {
        const desktop = renderConnect(allConfigured);
        const connect = await openConnect();
        const read = desktop.calls.filter((each) => each.name === 'setup.status').length;
        fireEvent.click(within(card(connect, 'slack')).getByRole('button', { name: 'Disconnect' }));
        const asking = await waitFor(() => within(card(connect, 'slack')).getByRole('alertdialog'));
        fireEvent.click(within(asking).getByRole('button', { name: 'Disconnect Slack' }));
        await waitFor(() => expect(desktop.calls.some((each) => each.name === 'setup.disconnectPlugin')).toBe(true));
        expect(desktop.calls.filter((each) => each.name === 'setup.disconnectPlugin').map((each) => each.args)).toEqual(
            [['slack']],
        );
        await waitFor(() => expect(desktop.calls.filter((each) => each.name === 'setup.status').length).toBe(read + 1));
        expect(within(card(connect, 'slack')).queryByRole('alertdialog')).toBeNull();
    });

    it('forgets a confirmation left open once its plugin is no longer configured, so configuring it again asks afresh', async () => {
        const desktop = renderConnect(allConfigured);
        const connect = await openConnect();
        fireEvent.click(within(card(connect, 'telegram')).getByRole('button', { name: 'Disconnect' }));
        await waitFor(() => within(card(connect, 'telegram')).getByRole('alertdialog'));
        const unconfigured = (configured: boolean): DesktopSetup => ({
            ...allConfigured,
            plugins: allConfigured.plugins.map((each) => (each.id === 'telegram' ? { ...each, configured } : each)),
        });
        desktop.status = unconfigured(false);
        desktop.changed();
        await waitFor(() => expect(within(card(connect, 'telegram')).getByText('Not configured')).toBeTruthy());
        desktop.status = unconfigured(true);
        desktop.changed();
        await waitFor(() => expect(within(card(connect, 'telegram')).getByText('Configured')).toBeTruthy());
        expect(within(card(connect, 'telegram')).queryByRole('alertdialog')).toBeNull();
        expect(within(card(connect, 'telegram')).getAllByRole('button', { name: 'Disconnect' })).toHaveLength(1);
    });

    it('says a Disconnect the desktop refuses as its words, inert, and leaves the card as it stood', async () => {
        const desktop = renderConnect(allConfigured);
        const reason = `The settings file has Notifications:Plugins:slack as something other than an object, so it was left as it is. Edit it by hand, then press Reload. ${hostile}`;
        desktop.refuse.set('setup.disconnectPlugin', reason);
        const connect = await openConnect();
        const read = desktop.calls.filter((each) => each.name === 'setup.status').length;
        fireEvent.click(within(card(connect, 'slack')).getByRole('button', { name: 'Disconnect' }));
        const asking = await waitFor(() => within(card(connect, 'slack')).getByRole('alertdialog'));
        fireEvent.click(within(asking).getByRole('button', { name: 'Disconnect Slack' }));
        const alert = await waitFor(() => within(connect).getByRole('alert'));
        expect(words(alert)).toBe(reason);
        expect(connect.querySelector('img')).toBeNull();
        expect((window as { hit?: number }).hit).toBeUndefined();
        await waitFor(() => expect(desktop.calls.filter((each) => each.name === 'setup.status').length).toBe(read + 1));
        const slack = card(connect, 'slack');
        expect(within(slack).getByText('Configured')).toBeTruthy();
        expect(within(slack).queryByRole('alertdialog')).toBeNull();
        expect(within(slack).getAllByRole('button', { name: 'Disconnect' })).toHaveLength(1);
    });

    it('is not offered while the settings file cannot be kept, as Configure is not', async () => {
        renderConnect({ ...allConfigured, settingsRefused: 'The settings file is not plain JSON.' });
        const connect = await openConnect();
        expect(within(connect).queryByRole('button', { name: 'Disconnect' })).toBeNull();
        expect(within(connect).queryByRole('button', { name: 'Configure' })).toBeNull();
    });
});
