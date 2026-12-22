import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { readdirSync, readFileSync } from 'node:fs';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { session } from '../../api/session';
import { Console } from '../../console/console';
import { resetDialogs } from '../../console/connect';
import { attention } from '../../console/needs';
import * as consoleCampaigns from '../../console/campaigns';
import { chats, lines, setup, setupError } from '../../console/state';
import { activatePlugins } from '../../platform/plugin';
import { browserPlugins } from '../../plugins';
import { route } from '../../router';
import type { DesktopAccount, DesktopReplyDone, DesktopSetup } from '../../platform/desktop';
import {
    chatDesktop,
    replyAccount,
    setupFound,
    stubStream,
    withReplyAccounts,
    type StubDesktop,
} from '../../test/desktop';
import { FakeApi, watch } from '../../test/fake-api';
import { agentHeads } from '../../test/agent-head';
import { renderApp } from '../../test/render-app';
import * as classicCampaigns from '../campaigns/store';
import { bringForward } from '../../test/area';

// The Accounts page: the provider's accounts by the Reply card's own code inside the desktop, nothing of them in a
// browser. The notification channels are Settings', not this page's.

const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();
/** Words as drawn: the hint of a Reply account’s mark shows only under the pointer or the keyboard’s focus. */
const drawnWords = (element: Element) => {
    const drawn = element.cloneNode(true) as Element;
    drawn.querySelectorAll('.acct-elsewhere-hint, .acct-mark-hint').forEach((hint) => hint.remove());
    return words(drawn);
};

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
    resetDialogs();
});

afterEach(() => cleanup());

function inBrowser(): FakeApi {
    const fake = new FakeApi()
        .answer('approval.list', 'approval.list/empty')
        .answer('decision.list', 'decision.list/empty');
    renderApp(fake);
    route.value = { screen: 'accounts' };
    return fake;
}

describe('Accounts in a browser', () => {
    it('is in the sidebar, and says in one sentence that the provider acts are the desktops, with none offered', async () => {
        inBrowser();
        await waitFor(() => screen.getByRole('heading', { name: 'Accounts', level: 1 }));
        expect(
            within(screen.getByRole('navigation', { name: 'Screens' })).getByRole('link', { name: 'Accounts' }),
        ).toBeTruthy();
        const provider = screen.getByRole('heading', { name: 'Provider' }).closest<HTMLElement>('section')!;
        expect(words(provider)).toContain(
            'Connecting, reconnecting, pausing and removing a provider’s accounts are done in Jason Desktop; a browser cannot do them.',
        );
        expect(within(provider).queryAllByRole('button')).toEqual([]);
    });

    it('draws nothing of the notification channels: they are Settings’', async () => {
        inBrowser();
        await waitFor(() => screen.getByRole('heading', { name: 'Provider' }));
        expect(screen.queryByRole('heading', { name: /^Notifications/ })).toBeNull();
        expect(screen.queryByText(/notification/i)).toBeNull();
    });
});

function inDesktop(status: DesktopSetup = setupFound, given?: StubDesktop): StubDesktop {
    const fake = new FakeApi()
        .answer('system.info', 'system.info/with-ui')
        .answer('approval.list', 'approval.list/pending')
        .answer('decision.list', 'decision.list/pending')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
        .answer('plugin.list', 'plugin.list/none')
        .answer('route.list', 'route.list/empty')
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
    const desktop = given ?? chatDesktop(status);
    render(<Console api={fake} desktop={desktop} stream={stubStream().stream} />);
    return desktop;
}

const side = () => within(document.querySelector<HTMLElement>('.side')!);

async function openAccounts(drawn = '.card .acct'): Promise<HTMLElement> {
    await waitFor(() => side().getByRole('button', { name: /^Needs you/ }));
    bringForward('Accounts');
    return waitFor(() => {
        const page = screen.getByRole('heading', { name: 'Accounts', level: 1 }).closest<HTMLElement>('.main')!;
        expect(page.querySelector(drawn)).not.toBeNull();
        return page;
    });
}

/** The card of the one account a desktop of an earlier version draws, whose name it cannot give. */
const earlierCard = (where: HTMLElement) => within(where).getByRole('region', { name: 'Reply account' });

describe('Accounts inside a desktop of an earlier version, which sends one Reply state and no accounts', () => {
    it('draws that state as one account’s card with its senders, and not the browser’s sentence', async () => {
        inDesktop();
        const page = await openAccounts();
        const card = earlierCard(page);
        expect(words(card.querySelector('.acct')!)).toContain('Sales inbox');
        expect(words(page)).not.toContain('a browser cannot do them');
        expect(screen.queryByRole('heading', { name: /^Notifications/ })).toBeNull();
    });

    it('asks the desktop for a Pause by the sender’s id, naming no account, and the desktop answers it', async () => {
        const desktop = inDesktop({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                accounts: [
                    {
                        id: 'li_1',
                        channel: 'linkedin',
                        name: 'Outreach profile',
                        address: 'p@example.test',
                        status: 'enabled',
                    },
                ],
            },
        });
        const page = await openAccounts();
        const card = () => earlierCard(page);
        const row = Array.from(card().querySelectorAll<HTMLElement>('.acct')).find((each) =>
            words(each).includes('Outreach profile'),
        )!;
        fireEvent.click(within(row).getByRole('button', { name: 'Pause' }));
        await waitFor(() => expect(words(within(card()).getByRole('dialog'))).toMatch(/Done\./));
        expect(
            desktop.calls
                .filter((call) => call.name.startsWith('setup.reply'))
                .map((call) => [call.name, ...call.args]),
        ).toEqual([['setup.replyPause', 'li_1']]);
    });

    it('keeps an act asked on Accounts off the Connect panel, and one asked there off Accounts', async () => {
        const desktop = inDesktop({
            ...setupFound,
            reply: {
                ...setupFound.reply,
                accounts: [
                    {
                        id: 'li_1',
                        channel: 'linkedin',
                        name: 'Outreach profile',
                        address: 'p@example.test',
                        status: 'enabled',
                    },
                ],
            },
        });
        const page = await openAccounts();
        const cardIn = (where: HTMLElement) =>
            where.querySelector<HTMLElement>('.reply-account') ??
            within(where).getByText('Reply', { selector: 'b' }).closest<HTMLElement>('.card')!;
        const row = (where: HTMLElement) =>
            Array.from(cardIn(where).querySelectorAll<HTMLElement>('.acct')).find((each) =>
                words(each).includes('Outreach profile'),
            )!;
        fireEvent.click(within(row(page)).getByRole('button', { name: 'Pause' }));
        await waitFor(() => expect(words(within(cardIn(page)).getByRole('dialog'))).toMatch(/Done\./));
        // Connect is under More.
        bringForward('Connect');
        const connect = await waitFor(() => {
            const panel = screen.getByRole('heading', { name: 'Connect', level: 1 }).closest<HTMLElement>('.painted')!;
            expect(panel.querySelector('.acct')).not.toBeNull();
            return panel;
        });
        expect(within(cardIn(connect)).queryByRole('dialog')).toBeNull();
        // The other way round: an act asked on Connect shows its dialog there and not on Accounts.
        fireEvent.click(within(row(connect)).getByRole('button', { name: 'Delete' }));
        await waitFor(() => expect(within(cardIn(connect)).queryByRole('dialog')).not.toBeNull());
        // Leaving Accounts for the panel put the chat's address after Accounts' own; Back draws Accounts again, without it.
        history.back();
        const again = await waitFor(() => {
            const shown = screen.getByRole('heading', { name: 'Accounts', level: 1 }).closest<HTMLElement>('.main')!;
            expect(shown.querySelector('.card .acct')).not.toBeNull();
            return shown;
        });
        expect(within(cardIn(again)).queryByRole('dialog')).toBeNull();
        expect(desktop.calls.filter((call) => call.name.startsWith('setup.reply')).length).toBeGreaterThan(0);
    });

    it('drops a choice the card held open when the page stops drawing it', async () => {
        inDesktop();
        const page = await openAccounts();
        const card = () => earlierCard(page);
        fireEvent.click(within(card()).getByRole('button', { name: 'Connect a mailbox or LinkedIn' }));
        await waitFor(() => within(card()).getByRole('button', { name: 'Gmail' }));
        bringForward('System');
        await waitFor(() => expect(screen.queryByRole('heading', { name: 'Accounts', level: 1 })).toBeNull());
        bringForward('Accounts');
        const again = await openAccounts();
        expect(within(again).queryByRole('button', { name: 'Gmail' })).toBeNull();
    });
});

describe('Reply accounts, one card per profile', () => {
    const mailbox = {
        id: 'm_1',
        channel: 'email',
        name: 'Sales inbox',
        address: 'sales@example.test',
        status: 'connected',
    };
    const linkedIn = { id: 'l_1', channel: 'linkedin', name: 'Made-up Bea', address: '', status: 'enabled' };
    const three = withReplyAccounts(setupFound, [
        replyAccount('default', {
            default: true,
            signedIn: true,
            user: 'ada@example.test',
            team: { id: '3', name: 'Made-up Three', org: { id: '4242', name: 'Made-up Org' } },
            senders: [mailbox],
        }),
        replyAccount('outbound', {
            signedIn: true,
            user: 'bea@example.test',
            team: { id: '9', name: null },
            notRead: ['teams'],
            senders: [linkedIn],
            nonProductionApi: 'https://api.example.test',
        }),
        replyAccount('routed-only', { held: false }),
    ]);
    const cardOf = (page: HTMLElement, label: string) => within(page).getByRole('region', { name: label });
    const cards = (page: HTMLElement) =>
        Array.from(page.querySelectorAll<HTMLElement>('.reply-account')).map((card) =>
            drawnWords(card.querySelector('.acct-head')!),
        );
    /** A card's one status, as the right end of its head says it: the same place on every card. */
    const statusOf = (card: HTMLElement) => {
        const said = card.querySelectorAll('.acct-status');
        expect(said).toHaveLength(1);
        expect(card.querySelector('.acct-head > .acct-status:last-child')).toBe(said[0]);
        return words(said[0]!);
    };
    /** A card's sign-in as its labelled rows say it, each a label and what it names. */
    const signInRows = (card: HTMLElement) =>
        Array.from(card.querySelectorAll('.reply-state .acct-field'), (row) => [
            words(row.querySelector('.acct-label')!),
            words(row.querySelector('.grow')!),
        ]);
    /** The acts on a card's account as a whole, in their own row. */
    const cardActs = (card: HTMLElement) => Array.from(card.querySelectorAll('.acct-acts button'), words);
    /** The console's rules, each its selectors and its body, read from the file: the test run hands a stylesheet import back empty. The run starts in ui/. */
    const sheetRules = () =>
        readFileSync('src/console/console.css', 'utf8')
            .replace(/[/][*][^]*?[*][/]/g, '')
            .matchAll(/([^{}@]+)[{]([^{}]*)[}]/g);
    /** The selectors of the console's rules that set the code font. */
    const codeFont = Array.from(sheetRules())
        .filter((rule) => /font-family:\s*var\(--m\)/.test(rule[2]!))
        .flatMap((rule) => rule[1]!.split(',').map((each) => each.trim()));
    /**
     * The code-font selectors something on the card matches: none, so no name on it is set as code. Each element is
     * matched whole, its ancestors outside the card included, which a query scoped to the card does not do here.
     */
    const inCodeFont = (card: HTMLElement) =>
        codeFont.filter((selector) =>
            [card, ...Array.from(card.querySelectorAll('*'))].some((each) => each.matches(selector)),
        );
    const section = (page: HTMLElement) => within(page).getByRole('region', { name: 'Reply' });
    /** Signed in and bound to a team: what a ready card needs. */
    const adaIn3 = { signedIn: true, user: 'ada@example.test', team: { id: '3', name: 'Made-up Three' } };
    const refusal = (refused: string) => ({ refused, code: null, offer: null, reread: false });

    it('draws one Reply section, then one card per account in the desktop’s order, each headed as the Reply account the Reply CLI names its profile, with its status at the head’s right, the default marked as used for campaigns, one whose profile is not on Reply’s production marked with its address in the mark’s hint, its sign-in as a Login row and a Team row with that team’s organization, no name in a code font, and no Make default once a default is set', async () => {
        inDesktop(three);
        const page = await openAccounts('.reply-account');
        expect(words(section(page).querySelector('.reply-name')!)).toBe('Reply Recommended');
        expect(cards(page)).toEqual([
            'Reply account “default” Used for campaigns Ready',
            'Reply account “outbound” Ready',
            'Reply account “routed-only” Not signed in',
        ]);
        // The sign-in as two labelled rows: the login, and the team, then in brackets the organization it belongs to, each by
        // its name and never by an id. Breaks if the sign-in is one sentence again, or a team is numbered.
        const ada = cardOf(page, 'Reply account default');
        expect(signInRows(ada)).toEqual([
            ['Login', 'ada@example.test'],
            ['Team', 'Made-up Three (Made-up Org)'],
        ]);
        expect(words(page)).not.toContain('4242');
        expect(words(ada.querySelector('.acct')!)).toContain('Sales inbox');
        expect(within(ada).queryByRole('button', { name: 'Make default' })).toBeNull();
        expect(words(ada)).not.toContain('could not be read');
        // A team whose name could not be read, while its teams could not be read, said as that, never by its id; teams that
        // could not be read said as that, the account's mailboxes and LinkedIn accounts standing, the card ready.
        const bea = cardOf(page, 'Reply account outbound');
        expect(signInRows(bea)).toEqual([
            ['Login', 'bea@example.test'],
            ['Team', 'Its name could not be read'],
        ]);
        expect(words(bea.querySelector('.acct')!)).toContain('Made-up Bea');
        expect(Array.from(bea.querySelectorAll('.acct-none')).map((line) => words(line))).toEqual([
            'The teams of this sign-in could not be read.',
        ]);
        // One Check again for the Reply accounts: an icon at the top of the Reply section, named Check again, its hint
        // saying it reads them again; no card has one of its own. Breaks if a Check again comes back among a card's acts,
        // or a sentence still ends asking for it.
        const againAt = (where: HTMLElement) =>
            within(where)
                .queryAllByRole('button', { name: 'Check again' })
                .map((button) => [
                    button.closest('.reply-top') !== null,
                    button.classList.contains('check-again'),
                    button.querySelector('svg') !== null,
                    words(button.querySelector('.check-again-hint')!),
                ]);
        expect(againAt(section(page))).toEqual([[true, true, true, 'Reads the Reply accounts again.']]);
        expect([ada, bea, cardOf(page, 'Reply account routed-only')].flatMap(againAt)).toEqual([]);
        expect(words(page)).not.toContain('Check again');
        // A profile pointed at another Reply than production: a mark beside its name, which says so and gives the address,
        // as its hint and to a screen reader, and which the keyboard reaches. Its hint is words of the page, shown while the
        // pointer is over the mark and while the keyboard's focus is on it, never a browser's title, which shows only under
        // the pointer. A profile on production shows none.
        const elsewhere = within(bea.querySelector<HTMLElement>('.acct-head')!).getByRole('img', {
            name: 'Not Reply’s production: https://api.example.test',
        });
        expect([
            elsewhere.hasAttribute('title'),
            words(elsewhere.querySelector('.acct-elsewhere-hint')!),
            elsewhere.tabIndex,
        ]).toEqual([false, 'Not Reply’s production: https://api.example.test', 0]);
        const shownBy = Array.from(sheetRules())
            .filter((rule) => /display: block;/.test(rule[2]!))
            .flatMap((rule) => rule[1]!.split(',').map((each) => each.trim()));
        expect(shownBy).toEqual(
            expect.arrayContaining([
                '.jc-console .reply-card .acct-head .acct-elsewhere:hover .acct-elsewhere-hint',
                '.jc-console .reply-card .acct-head .acct-elsewhere:focus-visible .acct-elsewhere-hint',
            ]),
        );
        expect(
            [ada, cardOf(page, 'Reply account routed-only')].map((card) => card.querySelector('.acct-elsewhere')),
        ).toEqual([null, null]);
        expect(drawnWords(page)).not.toContain('production');
        // A profile only a route names, which the Reply CLI does not hold: not signed in, said once, by its status, with the
        // sign-in that makes it as its main act.
        const routed = cardOf(page, 'Reply account routed-only');
        expect([statusOf(ada), statusOf(bea), statusOf(routed)]).toEqual(['Ready', 'Ready', 'Not signed in']);
        expect(routed.querySelector('.reply-state')).toBeNull();
        expect(words(routed).split('Not signed in')).toHaveLength(2);
        expect(within(routed).getByRole('button', { name: 'Sign in with Reply' }).classList.contains('p')).toBe(true);
        expect(within(routed).getByRole('button', { name: 'Use key' })).toBeTruthy();
        expect(within(routed).queryByRole('button', { name: 'Connect a mailbox or LinkedIn' })).toBeNull();
        // No name on a card is set in a code font: its profile's, its login, its team, its organization, its mailboxes'.
        // Breaks if any element of a card matches a rule of the console that sets one.
        expect(codeFont.length).toBeGreaterThan(0);
        expect([ada, bea, routed].map(inCodeFont)).toEqual([[], [], []]);
        // No card says who uses it.
        expect(words(page)).not.toMatch(/uses this sign-in|does not use it yet|whether jason uses/i);
        cleanup();
        // Every other global route to Reply marks the card of the account it names, at most once a channel, in plain
        // words: every route of one channel's work, by its channel or, as LinkedIn invitations, by its nature, as one mark
        // of that channel; every route of work with no channel as one mark of other work, but on the default's card,
        // which is used for all of it already. The routes are as the desktop sends them: invitations take no channel, so
        // their route is an operation's. A route of messages, replies or the list of mailboxes and LinkedIn accounts that
        // names no channel is the work of each channel it serves: every channel no route of that operation's own channel
        // takes. Breaks if a card marks an operation by its name, marks one channel twice, says LinkedIn invitations or a
        // channel's messages as other work, or claims a channel another Reply account's route of that work takes.
        const marked = withReplyAccounts(setupFound, [
            {
                ...three.accounts!.accounts[0]!,
                defaultFor: [
                    { kind: 'channel', operation: 'conversation.reply', channel: 'linkedin' },
                    { kind: 'operation', operation: 'engagement.summarize' },
                ],
            },
            {
                ...three.accounts!.accounts[1]!,
                defaultFor: [
                    { kind: 'operation', operation: 'audience.search' },
                    { kind: 'operation', operation: 'conversation.list' },
                    // Messages on every channel but LinkedIn, whose own route names routed-only.
                    { kind: 'operation', operation: 'message.send' },
                    { kind: 'operation', operation: 'audience.preview' },
                    { kind: 'operation', operation: 'contact.find' },
                ],
            },
            {
                // LinkedIn messages and LinkedIn invitations, both set to one Reply account.
                ...three.accounts!.accounts[2]!,
                defaultFor: [
                    { kind: 'channel', operation: 'message.send', channel: 'linkedin' },
                    { kind: 'operation', operation: 'social_invitation.send' },
                ],
            },
        ]);
        inDesktop(marked);
        const markedPage = await openAccounts('.reply-account');
        expect(cards(markedPage)).toEqual([
            'Reply account “default” Used for campaigns Used for LinkedIn Ready',
            'Reply account “outbound” Used for email Used for other work Ready',
            'Reply account “routed-only” Used for LinkedIn Not signed in',
        ]);
        // Each mark says itself in a sentence: as its hint, shown under the pointer and under the keyboard's focus, and to a
        // screen reader as the mark's name; other work named in words, never by an operation's name.
        const agents = 'Agents with no route of their own';
        const hints = (name: string) =>
            Array.from(
                cardOf(markedPage, `Reply account ${name}`).querySelectorAll<HTMLElement>('.acct-mark'),
                (mark) => [
                    mark.getAttribute('role'),
                    mark.getAttribute('aria-label'),
                    words(mark.querySelector('.acct-mark-hint')!),
                    mark.tabIndex,
                    mark.hasAttribute('title'),
                ],
            );
        expect([hints('default'), hints('outbound'), hints('routed-only')]).toEqual([
            [
                [
                    'img',
                    `Used for campaigns: ${agents} send through this Reply account.`,
                    `${agents} send through this Reply account.`,
                    0,
                    false,
                ],
                [
                    'img',
                    `Used for LinkedIn: ${agents} use this Reply account for LinkedIn.`,
                    `${agents} use this Reply account for LinkedIn.`,
                    0,
                    false,
                ],
            ],
            [
                [
                    'img',
                    `Used for email: ${agents} use this Reply account for email.`,
                    `${agents} use this Reply account for email.`,
                    0,
                    false,
                ],
                [
                    'img',
                    `Used for other work: ${agents} use this Reply account for finding people, reading replies and other work.`,
                    `${agents} use this Reply account for finding people, reading replies and other work.`,
                    0,
                    false,
                ],
            ],
            [
                [
                    'img',
                    `Used for LinkedIn: ${agents} use this Reply account for LinkedIn.`,
                    `${agents} use this Reply account for LinkedIn.`,
                    0,
                    false,
                ],
            ],
        ]);
        for (const operation of ['audience', 'social_invitation', 'conversation', 'contact.find', 'message.send'])
            expect(words(markedPage), operation).not.toContain(operation);
        const shown = Array.from(sheetRules())
            .filter((rule) => /display: block;/.test(rule[2]!))
            .flatMap((rule) => rule[1]!.split(',').map((each) => each.trim()));
        expect(shown).toEqual(
            expect.arrayContaining([
                '.jc-console .reply-card .acct-head .acct-mark:hover .acct-mark-hint',
                '.jc-console .reply-card .acct-head .acct-mark:focus-visible .acct-mark-hint',
            ]),
        );
        // A hint longer than its box wraps inside it, the box growing in height: the mark is a pill, whose words never
        // wrap, so the hint says so itself. Breaks if a long hint runs on in one line past its box, cut off at its edge.
        const wrapped = Array.from(sheetRules())
            .filter((rule) => /white-space: normal;/.test(rule[2]!) && /max-width: \d+px;/.test(rule[2]!))
            .flatMap((rule) => rule[1]!.split(',').map((each) => each.trim()));
        expect(wrapped).toEqual(
            expect.arrayContaining([
                '.jc-console .reply-card .acct-head .acct-mark-hint',
                '.jc-console .reply-card .acct-head .acct-elsewhere-hint',
            ]),
        );
        cleanup();
        // Every operation of Jason's catalog routed to one account by itself, as `route set --global --operation` makes
        // each: where no route of its own channel takes any, a route of a channel's work naming no channel marks the account
        // for every channel, and the hint of other work names each other kind of work in the page's own words, campaigns
        // and not sequences. Breaks if such a route is other work or marks one channel alone, or if an operation of the
        // catalog has no words of its own and is said as "other work".
        const catalog = readdirSync('../docs/contracts/operations')
            .filter((file) => file.endsWith('.json'))
            .map((file) => file.slice(0, -'.json'.length))
            .sort();
        expect(catalog).toHaveLength(30);
        inDesktop(
            withReplyAccounts(setupFound, [
                three.accounts!.accounts[0]!,
                {
                    ...three.accounts!.accounts[1]!,
                    defaultFor: catalog.map((operation) => ({ kind: 'operation' as const, operation })),
                },
            ]),
        );
        const everything = await openAccounts('.reply-account');
        expect(cards(everything)).toEqual([
            'Reply account “default” Used for campaigns Ready',
            'Reply account “outbound” Used for email Used for LinkedIn Used for other work Ready',
        ]);
        expect(
            Array.from(cardOf(everything, 'Reply account outbound').querySelectorAll('.acct-mark-hint'), words),
        ).toEqual([
            `${agents} use this Reply account for email.`,
            `${agents} use this Reply account for LinkedIn.`,
            `${agents} use this Reply account for finding people, running campaigns, adding people to campaigns, updating and deleting contacts, reading replies, reading campaign statistics, checking and cancelling sent messages, recording opt-outs and reading sending schedules.`,
        ]);
    });

    it('says one status per card at the right of its head, one for each state the page knows, and draws the act it waits for as the card’s main act', async () => {
        const teams = [
            { id: '5', name: 'Made-up Five' },
            { id: '9', name: 'Made-up Nine' },
        ];
        const ada3 = { user: 'ada@example.test', team: { id: '3', name: 'Made-up Three' } };
        // Each state the page knows: the status it gives, and the main buttons the card offers. Breaks if a state gives
        // another status or none, or the act it waits for is not the card's main button.
        const rows: [DesktopAccount, string, string[]][] = [
            [replyAccount('ready', { ...adaIn3, senders: [mailbox] }), 'Ready', []],
            // Lists, links still waiting and the login that could not be read are sentences of a card that works.
            [
                replyAccount('ready-unread', {
                    ...adaIn3,
                    user: null,
                    unread: ['linkedin'],
                    pendingUnread: ['email'],
                    notRead: ['login'],
                }),
                'Ready',
                [],
            ],
            [
                replyAccount('choosing', {
                    signedIn: true,
                    user: 'bea@example.test',
                    teams,
                    unread: ['email', 'linkedin'],
                }),
                'Choose a team',
                ['Choose', 'Choose'],
            ],
            [
                replyAccount('held', { signedIn: true, user: 'dee@example.test', lastSignIn: ada3, change: 'login' }),
                'Your answer needed',
                ['Keep it'],
            ],
            [replyAccount('out', { lastSignIn: ada3 }), 'Not signed in', ['Sign in with Reply']],
            [replyAccount('routed', { held: false }), 'Not signed in', ['Sign in with Reply']],
            [replyAccount('auth-unread', { notRead: ['auth'] }), 'Could not be read', []],
            // Signed in and bound to no team, its teams not read: it cannot work yet, and no read says who or where.
            [
                replyAccount('unbound', { signedIn: true, user: 'bea@example.test', notRead: ['teams'] }),
                'Could not be read',
                [],
            ],
        ];
        const accounts = rows.map(([account]) => account);
        const desktop = inDesktop(withReplyAccounts(setupFound, accounts));
        const page = await openAccounts('.reply-account');
        const card = (name: string) => cardOf(page, `Reply account ${name}`);
        const mainActs = (name: string) => Array.from(card(name).querySelectorAll('button.p'), words);
        for (const [account, status, main] of rows)
            expect([statusOf(card(account.name)), mainActs(account.name)], account.name).toEqual([status, main]);
        // "Signed in" alone is never a card's status, nor said beside one.
        expect(words(page)).not.toMatch(/Signed in(?! as)/);
        // While a browser's sign-in on a card runs, that card alone says so, and offers Cancel, the one act on any card;
        // Cancel asks the desktop to stop it, and the card is as it was, every act on again. Breaks if a sign-in whose page
        // never loads holds every card with no way out.
        let finish: () => void = () => undefined;
        desktop.setup.connectReply = () => new Promise<void>((resolve) => (finish = resolve));
        // The desktop refuses the first cancel, as it does one that comes after the sign-in's wait ended: Cancel is offered
        // again. Breaks if a refused cancel leaves Cancel off while the card still signs in.
        const cancelled: unknown[] = [];
        desktop.setup.cancelSignIn = (account) => {
            cancelled.push(account);
            if (cancelled.length === 1)
                return Promise.resolve({
                    refused: 'No sign-in is running on this Reply account.',
                    code: null,
                    offer: null,
                    reread: false,
                });
            finish();
            return Promise.resolve({ done: true });
        };
        const on = () =>
            Array.from(page.querySelectorAll<HTMLButtonElement>('.reply-account button'))
                .filter((button) => !button.disabled)
                .map(words);
        const before = on();
        fireEvent.click(within(card('out')).getByRole('button', { name: 'Sign in with Reply' }));
        await waitFor(() => expect(statusOf(card('out'))).toBe('Signing in…'));
        expect(statusOf(card('routed'))).toBe('Not signed in');
        expect(on()).toEqual(['Cancel']);
        fireEvent.click(within(card('out')).getByRole('button', { name: 'Cancel' }));
        await waitFor(() => expect(cancelled).toHaveLength(1));
        await waitFor(() => expect(on()).toEqual(['Cancel']));
        fireEvent.click(within(card('out')).getByRole('button', { name: 'Cancel' }));
        await waitFor(() => expect(statusOf(card('out'))).toBe('Not signed in'));
        expect(cancelled).toEqual([
            { type: 'reply', name: 'out' },
            { type: 'reply', name: 'out' },
        ]);
        await waitFor(() => expect(on()).toEqual(before));
        // A key's sign-in offers no Cancel: it waits on no browser.
        desktop.setup.connectReplyWithKey = () => new Promise<void>((resolve) => (finish = resolve));
        fireEvent.input(within(card('out')).getByPlaceholderText('Or paste a Reply API key'), {
            target: { value: 'made-up-key' },
        });
        fireEvent.click(within(card('out')).getByRole('button', { name: 'Use key' }));
        await waitFor(() => expect(statusOf(card('out'))).toBe('Signing in…'));
        expect(on()).toEqual([]);
        finish();
        await waitFor(() => expect(statusOf(card('out'))).toBe('Not signed in'));
        // The read after a sign-in says what it made.
        desktop.setup.connectReply = () => new Promise<void>((resolve) => (finish = resolve));
        fireEvent.click(within(card('out')).getByRole('button', { name: 'Sign in with Reply' }));
        await waitFor(() => expect(statusOf(card('out'))).toBe('Signing in…'));
        desktop.status = withReplyAccounts(
            setupFound,
            accounts.map((each) => (each.name === 'out' ? { ...each, ...adaIn3 } : each)),
        );
        finish();
        await waitFor(() => expect(statusOf(card('out'))).toBe('Ready'));
        cleanup();
        // A desktop of an earlier version binds no team: its one account is ready once signed in.
        inDesktop();
        expect(statusOf(earlierCard(await openAccounts()))).toBe('Ready');
    });

    it('asks every act on a card as that card’s account, and a sign-in or a key for that account alone', async () => {
        const disconnected = {
            id: 'm_2',
            channel: 'email',
            name: 'Made-up Ops',
            address: 'ops@example.test',
            status: 'disconnected',
        };
        const disabled = { id: 'l_2', channel: 'linkedin', name: 'Made-up Cy', address: '', status: 'disabled' };
        const desktop = inDesktop(
            withReplyAccounts(setupFound, [
                replyAccount('default', {
                    default: true,
                    signedIn: true,
                    user: 'ada@example.test',
                    senders: [mailbox],
                }),
                replyAccount('outbound', {
                    signedIn: true,
                    user: 'bea@example.test',
                    senders: [disconnected, linkedIn, disabled],
                }),
                replyAccount('routed-only', { held: false }),
            ]),
        );
        const page = await openAccounts('.reply-account');
        const bea = () => cardOf(page, 'Reply account outbound');
        const outbound = { type: 'reply', name: 'outbound' };
        const rowOf = (name: string) =>
            Array.from(bea().querySelectorAll<HTMLElement>('.acct')).find(
                (each) => words(each.querySelector('strong')!) === name,
            )!;
        const answered = async (text: RegExp) =>
            waitFor(() => expect(words(within(bea()).getByRole('dialog'))).toMatch(text));
        fireEvent.click(within(rowOf('Made-up Bea')).getByRole('button', { name: 'Pause' }));
        await answered(/Done\./);
        expect(within(cardOf(page, 'Reply account default')).queryByRole('dialog')).toBeNull();
        fireEvent.click(within(rowOf('Made-up Cy')).getByRole('button', { name: 'Resume' }));
        await answered(/Done\./);
        fireEvent.click(within(rowOf('Made-up Ops')).getByRole('button', { name: 'Reconnect' }));
        await answered(/The link opened in your browser\./);
        fireEvent.click(within(rowOf('Made-up Ops')).getByRole('button', { name: 'Limits' }));
        const field = await waitFor(() => within(bea()).getByRole('textbox', { name: 'Daily limit' }));
        fireEvent.input(field, { target: { value: '40' } });
        fireEvent.click(within(bea()).getByRole('button', { name: 'Set' }));
        await answered(/Done\./);
        fireEvent.click(within(rowOf('Made-up Ops')).getByRole('button', { name: 'Delete' }));
        await answered(/Done\./);
        fireEvent.click(within(bea()).getByRole('button', { name: 'Connect a mailbox or LinkedIn' }));
        fireEvent.click(await waitFor(() => within(bea()).getByRole('button', { name: 'Gmail' })));
        await answered(/The link opened in your browser\./);
        fireEvent.click(within(bea()).getByRole('button', { name: 'Connect a mailbox or LinkedIn' }));
        fireEvent.click(await waitFor(() => within(bea()).getByRole('button', { name: 'LinkedIn' })));
        fireEvent.input(
            await waitFor(() => within(bea()).getByRole('textbox', { name: 'Name for the LinkedIn account' })),
            {
                target: { value: 'Made-up Dee' },
            },
        );
        fireEvent.click(within(bea()).getByRole('button', { name: 'Make the link' }));
        await answered(/The link opened in your browser\./);
        // A signed-in card offers no sign-in, by the browser or by a key: another login is another Reply account.
        expect(within(bea()).queryByRole('button', { name: 'Sign in with Reply' })).toBeNull();
        expect(within(bea()).queryByPlaceholderText('Or paste a Reply API key')).toBeNull();
        expect(within(bea()).queryByRole('button', { name: 'Use key' })).toBeNull();
        fireEvent.click(
            within(cardOf(page, 'Reply account routed-only')).getByRole('button', { name: 'Sign in with Reply' }),
        );
        await waitFor(() => expect(desktop.calls.some((call) => call.name === 'setup.connectReply')).toBe(true));
        fireEvent.input(
            within(cardOf(page, 'Reply account routed-only')).getByPlaceholderText('Or paste a Reply API key'),
            {
                target: { value: 'made-up-key' },
            },
        );
        fireEvent.click(within(cardOf(page, 'Reply account routed-only')).getByRole('button', { name: 'Use key' }));
        await waitFor(() => expect(desktop.calls.some((call) => call.name === 'setup.connectReplyWithKey')).toBe(true));
        expect(
            desktop.calls
                .filter((call) => /^setup\.(reply|connectReply)/.test(call.name))
                .map((call) => [call.name, ...call.args]),
        ).toEqual([
            ['setup.replyPause', 'l_1', outbound],
            ['setup.replyResume', 'l_2', outbound],
            ['setup.replyReconnect', 'email', 'm_2', undefined, outbound],
            ['setup.replyLimits', 'm_2', undefined, outbound],
            ['setup.replyLimits', 'm_2', 40, outbound],
            ['setup.replyDelete', 'email', 'm_2', undefined, outbound],
            ['setup.replyConnect', 'email', { provider: 'gmail' }, outbound],
            ['setup.replyConnect', 'linkedin', { name: 'Made-up Dee' }, outbound],
            ['setup.connectReply', { type: 'reply', name: 'routed-only' }],
            ['setup.connectReplyWithKey', 'made-up-key', { type: 'reply', name: 'routed-only' }],
        ]);
    });

    it('offers Make default in the acts of a ready card alone while no account is the default, asks the desktop by that account, says on its card what the desktop answered, and waits on the default being made', async () => {
        const none = withReplyAccounts(
            setupFound,
            three.accounts!.accounts.map((each) => ({ ...each, default: false })),
            { noDefault: true },
        );
        const desktop = inDesktop(none);
        desktop.actAnswers.set('setup.makeDefault', [
            refusal(
                'Jason is not running, so nothing was changed. Start it with jason runtime start in a terminal, then try again.',
            ),
            { done: true },
        ]);
        const page = await openAccounts('.reply-account');
        // Among the acts on the account, never in the head beside its name, where it read as a mark.
        expect(cards(page)).toEqual([
            'Reply account “default” Ready',
            'Reply account “outbound” Ready',
            'Reply account “routed-only” Not signed in',
        ]);
        const named = (name: string) => cardOf(page, `Reply account ${name}`);
        // Not on a card that is not signed in: its first sign-in makes it the default by itself. Breaks if Make default is
        // drawn on a card that cannot send yet.
        expect(['default', 'outbound', 'routed-only'].map((name) => cardActs(named(name)))).toEqual([
            ['Sign out', 'Make default'],
            ['Sign out', 'Remove', 'Make default'],
            ['Sign in with Reply'],
        ]);
        const bea = () => named('outbound');
        fireEvent.click(within(bea()).getByRole('button', { name: 'Make default' }));
        await waitFor(() => expect(words(within(bea()).getByRole('alert'))).toMatch(/^Jason is not running/));
        expect(within(named('default')).queryByRole('dialog')).toBeNull();
        const reads = desktop.calls.filter((call) => call.name === 'setup.status').length;
        fireEvent.click(within(bea()).getByRole('button', { name: 'Make default' }));
        await waitFor(() => expect(words(within(bea()).getByRole('dialog'))).toMatch(/Done\./));
        await waitFor(() =>
            expect(desktop.calls.filter((call) => call.name === 'setup.status').length).toBeGreaterThan(reads),
        );
        expect(desktop.calls.filter((call) => call.name === 'setup.makeDefault').map((call) => call.args)).toEqual([
            [{ type: 'reply', name: 'outbound' }],
            [{ type: 'reply', name: 'outbound' }],
        ]);
        // While the desktop has not answered, the card says the default is being made, never that Reply is asked, which
        // Make default never asks.
        let held: (answer: DesktopReplyDone) => void = () => undefined;
        desktop.setup.makeDefault = () => new Promise((resolve) => (held = resolve));
        fireEvent.click(within(bea()).getByRole('button', { name: 'Make default' }));
        await waitFor(() => expect(words(within(bea()).getByRole('dialog'))).toContain('Making it the default…'));
        expect(words(bea())).not.toContain('Asking Reply');
        // Meanwhile Make default is off, on that card and on the others, as every act is while one is asked.
        for (const name of ['outbound', 'default'])
            expect(
                (within(named(name)).getByRole('button', { name: 'Make default' }) as HTMLButtonElement).disabled,
                name,
            ).toBe(true);
        // Done is said once the accounts are read again: until then the act is still asked and Make default stays off, so
        // no card offers it under Done.
        let reading: (state: DesktopSetup) => void = () => undefined;
        desktop.setup.status = () => new Promise((resolve) => (reading = resolve));
        held({ done: true });
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect(words(within(bea()).getByRole('dialog'))).not.toMatch(/Done\./);
        expect((within(bea()).getByRole('button', { name: 'Make default' }) as HTMLButtonElement).disabled).toBe(true);
        reading(
            withReplyAccounts(
                setupFound,
                three.accounts!.accounts.map((each) => ({ ...each, default: each.name === 'outbound' })),
            ),
        );
        await waitFor(() => expect(words(within(bea()).getByRole('dialog'))).toMatch(/Done\./));
        expect(within(page).queryByRole('button', { name: 'Make default' })).toBeNull();
        cleanup();
        // A card that waits for a team, for an answer, or whose sign-in or team could not be read offers it neither: only a
        // ready card can be made the default. Breaks if Make default is offered on any card but a ready one.
        const ada3 = { user: 'ada@example.test', team: { id: '3', name: 'Made-up Three' } };
        inDesktop(
            withReplyAccounts(
                setupFound,
                [
                    replyAccount('ready', { ...adaIn3 }),
                    replyAccount('choosing', {
                        signedIn: true,
                        user: 'bea@example.test',
                        teams: [
                            { id: '5', name: 'Made-up Five' },
                            { id: '9', name: 'Made-up Nine' },
                        ],
                    }),
                    replyAccount('held', {
                        signedIn: true,
                        user: 'dee@example.test',
                        lastSignIn: ada3,
                        change: 'login',
                    }),
                    replyAccount('unbound', { signedIn: true, user: 'bea@example.test', notRead: ['teams'] }),
                    replyAccount('auth-unread', { notRead: ['auth'] }),
                    replyAccount('out'),
                ],
                { noDefault: true },
            ),
        );
        const waiting = await openAccounts('.reply-account');
        expect(
            Array.from(waiting.querySelectorAll<HTMLElement>('.reply-account'))
                .filter((card) => within(card).queryByRole('button', { name: 'Make default' }) !== null)
                .map(statusOf),
        ).toEqual(['Ready']);
    });

    it('says what of the accounts could not be read in the section, never as a state: no account where the profiles were not, no mark and no Make default where the routes were not; and while no account is the default, to make one signed in the default, or, with none signed in, on the first card alone that its first sign-in makes it the one', async () => {
        inDesktop(withReplyAccounts(setupFound, [], { notRead: ['profiles'] }));
        let page = await openAccounts('.reply-section');
        expect(words(section(page))).toContain('The Reply accounts could not be read.');
        // Said beside the section's own Check again, which reads them again: the sentence offers none of its own.
        expect(within(section(page)).getAllByRole('button', { name: 'Check again' })).toHaveLength(1);
        expect(section(page).querySelector('.accounts-unread button')).toBeNull();
        expect(page.querySelector('.reply-account')).toBeNull();
        cleanup();

        inDesktop(
            withReplyAccounts(setupFound, [replyAccount('default', { ...adaIn3 }), replyAccount('outbound')], {
                notRead: ['routes'],
            }),
        );
        page = await openAccounts('.reply-account');
        expect(words(section(page))).toContain('Which Reply account is the default could not be read.');
        expect(section(page).querySelector('.no-default')).toBeNull();
        expect(cards(page)).toEqual(['Reply account “default” Ready', 'Reply account “outbound” Not signed in']);
        expect(within(page).queryByRole('button', { name: 'Make default' })).toBeNull();
        cleanup();

        inDesktop(
            withReplyAccounts(setupFound, [replyAccount('default', { ...adaIn3 }), replyAccount('outbound')], {
                noDefault: true,
            }),
        );
        page = await openAccounts('.reply-account');
        // Accounts signed in and none the default: the section asks for one of them to be made it. Breaks if the line
        // says nothing to do, or is drawn while nothing is signed in.
        const noneYet = 'Campaigns have no Reply account to send through yet. Make one of these the default.';
        const firstHint = 'The first Reply account you sign in is the one campaigns send through.';
        expect(Array.from(section(page).querySelectorAll('.no-default'), words)).toEqual([noneYet]);
        expect(words(page)).not.toContain('No Reply account is the default yet');
        expect(words(page)).not.toContain(firstHint);
        expect(cards(page)).toEqual(['Reply account “default” Ready', 'Reply account “outbound” Not signed in']);
        expect(cardActs(cardOf(page, 'Reply account default'))).toEqual(['Sign out', 'Make default']);
        cleanup();

        // No account signed in and none the default: no line in the section; the first card says that its first sign-in
        // makes it the one campaigns send through, the others nothing. Breaks if the section still says it, or every card
        // repeats it.
        const notYet = withReplyAccounts(setupFound, [replyAccount('default'), replyAccount('outbound')], {
            noDefault: true,
        });
        const first = inDesktop(notYet);
        page = await openAccounts('.reply-account');
        expect(section(page).querySelector('.no-default')).toBeNull();
        expect(words(page)).not.toContain(noneYet);
        const hints = () =>
            ['default', 'outbound'].map((name) =>
                Array.from(cardOf(page, `Reply account ${name}`).querySelectorAll('.acct-first'), words),
            );
        expect(hints()).toEqual([[firstHint], []]);
        // Gone once an account is signed in, whichever.
        first.status = withReplyAccounts(
            setupFound,
            [replyAccount('default'), replyAccount('outbound', { ...adaIn3, user: 'bea@example.test' })],
            { noDefault: true },
        );
        first.changed();
        await waitFor(() => expect(hints()).toEqual([[], []]));
        cleanup();

        // A default of another plugin: no Reply account is marked, none offers Make default, and nothing is missing.
        inDesktop(withReplyAccounts(setupFound, [replyAccount('default', { ...adaIn3 })]));
        page = await openAccounts('.reply-account');
        expect(words(section(page))).not.toMatch(/could not be read/i);
        expect(page.querySelector('.no-default, .acct-first')).toBeNull();
        expect(cards(page)).toEqual(['Reply account “default” Ready']);
    });

    it('with no usable Reply CLI draws the section alone, saying what it says of the CLI', async () => {
        const missing = withReplyAccounts(
            { ...setupFound, reply: { ...setupFound.reply, cli: { found: false, version: null, install: 'reply' } } },
            [],
        );
        inDesktop(missing);
        const page = await openAccounts('.reply-section');
        expect(words(section(page))).toContain('The Reply CLI was not found.');
        expect(within(section(page)).getByRole('button', { name: 'Install' })).toBeTruthy();
        expect(page.querySelector('.reply-account')).toBeNull();
    });

    it('says a sign-in’s or a key’s refusal on the card of the account it was asked for, in the desktop’s words without the window’s wrapper, and keeps it until a read shows that account’s sign-in changed, or the next act', async () => {
        // `outbound` not signed in, so its card offers the key.
        const [ada, signedIn, routedOnly] = three.accounts!.accounts as [
            DesktopAccount,
            DesktopAccount,
            DesktopAccount,
        ];
        const bea: DesktopAccount = { ...signedIn, signedIn: false, user: null, team: null, notRead: [], senders: [] };
        const start = withReplyAccounts(setupFound, [ada, bea, routedOnly]);
        const desktop = inDesktop(start);
        const wrapped = (member: string, words: string) =>
            `Error invoking remote method 'jason:setup.${member}': Error: ${words}`;
        const keyRefused = 'Reply did not accept that key. Authentication credentials are missing or invalid.';
        const notPlaced =
            'Signed in, but Jason’s Reply plugin could not be placed or loaded. The update feed at http://127.0.0.1:9/manifest.json could not be reached.';
        desktop.refuse.set('setup.connectReplyWithKey', wrapped('connectReplyWithKey', keyRefused));
        desktop.refuse.set('setup.connectReply', wrapped('connectReply', notPlaced));
        const page = await openAccounts('.reply-account');
        const card = (name: string) => cardOf(page, `Reply account ${name}`);
        const useKey = (name: string) => {
            fireEvent.input(within(card(name)).getByPlaceholderText('Or paste a Reply API key'), {
                target: { value: 'made-up-key' },
            });
            fireEvent.click(within(card(name)).getByRole('button', { name: 'Use key' }));
        };
        const checkAgain = () => fireEvent.click(within(section(page)).getByRole('button', { name: 'Check again' }));
        const refused = (name: string) => {
            const line = within(card(name)).queryByRole('alert');
            return line === null ? null : words(line);
        };
        let landEarlier: (state: DesktopSetup) => void = () => undefined;
        let earlierState = start;
        // Each step, then the refusal each card says; the section says none.
        const steps: [string, () => Promise<void>, Record<'default' | 'outbound' | 'routed-only', string | null>][] = [
            [
                'a key refused on one card',
                async () => useKey('outbound'),
                { default: null, outbound: keyRefused, 'routed-only': null },
            ],
            [
                'a read that shows another account’s sign-in changed',
                async () => {
                    desktop.status = withReplyAccounts(setupFound, [
                        { ...ada, user: 'cy@example.test' },
                        bea,
                        routedOnly,
                    ]);
                    checkAgain();
                    await waitFor(() => expect(words(card('default'))).toContain('cy@example.test'));
                },
                { default: null, outbound: keyRefused, 'routed-only': null },
            ],
            [
                'a sign-in on another card, which signs it in, then cannot place the plugin',
                async () => {
                    const status = desktop.setup.status;
                    desktop.setup.status = () => new Promise((resolve) => (landEarlier = resolve));
                    checkAgain();
                    desktop.setup.status = status;
                    earlierState = desktop.status;
                    desktop.status = withReplyAccounts(setupFound, [
                        ada,
                        bea,
                        { ...routedOnly, signedIn: true, user: 'bea@example.test' },
                    ]);
                    fireEvent.click(within(card('routed-only')).getByRole('button', { name: 'Sign in with Reply' }));
                },
                { default: null, outbound: null, 'routed-only': notPlaced },
            ],
            [
                'the read after it, which shows that account signed in: the sign-in’s own change',
                async () => {
                    await waitFor(() => expect(words(card('routed-only'))).toContain('Login bea@example.test'));
                },
                { default: null, outbound: null, 'routed-only': notPlaced },
            ],
            [
                'a read begun before the sign-in that lands after it, which the page drops: the card stays as the later read drew it',
                async () => {
                    const reads = desktop.calls.filter((call) => call.name === 'setup.status').length;
                    landEarlier(earlierState);
                    await new Promise((resolve) => setTimeout(resolve, 50));
                    expect(desktop.calls.filter((call) => call.name === 'setup.status').length).toBe(reads);
                    expect(words(card('routed-only'))).toContain('Login bea@example.test');
                },
                { default: null, outbound: null, 'routed-only': notPlaced },
            ],
            [
                'a read that shows that account’s sign-in changed: signed out in a terminal',
                async () => {
                    desktop.status = start;
                    checkAgain();
                },
                { default: null, outbound: null, 'routed-only': null },
            ],
            [
                'a key refused again, then the next act of any kind: an Unblock on another card',
                async () => {
                    useKey('outbound');
                    await waitFor(() => expect(refused('outbound')).toBe(keyRefused));
                    fireEvent.click(within(card('default')).getByRole('button', { name: 'Unblock' }));
                    await waitFor(() =>
                        expect(desktop.calls.some((call) => call.name === 'setup.replyUnblock')).toBe(true),
                    );
                },
                { default: null, outbound: null, 'routed-only': null },
            ],
        ];
        for (const [step, act, expected] of steps) {
            await act();
            await waitFor(() =>
                expect(
                    {
                        default: refused('default'),
                        outbound: refused('outbound'),
                        'routed-only': refused('routed-only'),
                    },
                    step,
                ).toEqual(expected),
            );
            expect(within(section(page)).queryByRole('alert'), step).toBeNull();
        }
        expect(words(document.body)).not.toContain('Error invoking remote method');
    });

    it('says an act with no card of its own, and a read that failed, in the section without the window’s wrapper; a good read takes the read’s line away', async () => {
        const missing = withReplyAccounts(
            { ...setupFound, reply: { ...setupFound.reply, cli: { found: false, version: null, install: 'reply' } } },
            [],
        );
        const desktop = inDesktop(missing);
        desktop.refuse.set(
            'setup.installProgram',
            "Error invoking remote method 'jason:setup.installProgram': Error: npm ended with code 1.",
        );
        let page = await openAccounts('.reply-section');
        fireEvent.click(within(section(page)).getByRole('button', { name: 'Install' }));
        await waitFor(() => expect(words(within(section(page)).getByRole('alert'))).toBe('npm ended with code 1.'));
        cleanup();

        const reading = inDesktop(three);
        page = await openAccounts('.reply-account');
        reading.refuse.set(
            'setup.status',
            "Error invoking remote method 'jason:setup.status': Error: This window may not ask that.",
        );
        fireEvent.click(within(section(page)).getByRole('button', { name: 'Check again' }));
        await waitFor(() =>
            expect(words(within(section(page)).getByRole('alert'))).toBe('This window may not ask that.'),
        );
        reading.refuse.delete('setup.status');
        fireEvent.click(within(section(page)).getByRole('button', { name: 'Check again' }));
        await waitFor(() => expect(within(section(page)).queryByRole('alert')).toBeNull());
        expect(words(page)).not.toContain('Error invoking remote method');
    });

    it('offers Add Reply account in the Reply section wherever the accounts were read, asks the desktop under the name typed, an empty one too, and says its refusal under the field', async () => {
        const desktop = inDesktop(three);
        const taken = 'The Reply CLI holds a Reply account of that name already; choose another name.';
        const badName = 'Name the Reply account in one line of up to 64 characters that does not begin with a hyphen.';
        desktop.actAnswers.set('setup.addAccount', [
            refusal(badName),
            { ...refusal(taken), reread: true },
            { done: true },
        ]);
        const page = await openAccounts('.reply-account');
        const adding = () => section(page).querySelector<HTMLElement>('.reply-add')!;
        const field = () => within(adding()).getByRole('textbox', { name: 'Name for a new Reply account' });
        const reads = () => desktop.calls.filter((call) => call.name === 'setup.status').length;
        // An empty field is asked too, and refused as every name the desktop refuses is, under the field.
        fireEvent.click(within(adding()).getByRole('button', { name: 'Add Reply account' }));
        await waitFor(() => expect(words(within(adding()).getByRole('alert'))).toBe(badName));
        fireEvent.input(field(), { target: { value: '  outbound ' } });
        fireEvent.click(within(adding()).getByRole('button', { name: 'Add Reply account' }));
        await waitFor(() => expect(words(within(adding()).getByRole('alert'))).toBe(taken));
        expect(within(page).getAllByRole('alert')).toHaveLength(1);
        const before = reads();
        fireEvent.input(field(), { target: { value: 'Made-up Ops' } });
        fireEvent.click(within(adding()).getByRole('button', { name: 'Add Reply account' }));
        await waitFor(() => expect(within(adding()).queryByRole('alert')).toBeNull());
        await waitFor(() => expect(reads()).toBeGreaterThan(before));
        expect((field() as HTMLInputElement).value).toBe('');
        // The name typed is asked for trimmed.
        expect(desktop.calls.filter((call) => call.name === 'setup.addAccount').map((call) => call.args)).toEqual([
            [''],
            ['outbound'],
            ['Made-up Ops'],
        ]);
        cleanup();
        // Not where the accounts were not read, nor below the Reply CLI the acts need, nor from a desktop without it.
        inDesktop(withReplyAccounts(setupFound, [], { notRead: ['profiles'] }));
        expect((await openAccounts('.reply-section')).querySelector('.reply-add')).toBeNull();
        cleanup();
        const older = chatDesktop(three);
        delete (older.setup as Partial<typeof older.setup>).addAccount;
        inDesktop(three, older);
        expect((await openAccounts('.reply-account')).querySelector('.reply-add')).toBeNull();
    });

    it('offers Sign out on a signed-in card and Remove on a card whose profile the Reply CLI holds, never default’s, asks the desktop as that card’s account, and says on its card how it ended', async () => {
        const four = withReplyAccounts(setupFound, [
            ...three.accounts!.accounts,
            replyAccount('spare'),
            // The Reply CLI's current profile, which a route naming no profile follows: Remove would move that route.
            replyAccount('quiet', { signedIn: true, user: 'cy@example.test', followed: true }),
        ]);
        const desktop = inDesktop(four);
        const notRemoved = 'The Reply CLI did not remove the profile. Could not write the configuration.';
        desktop.actAnswers.set('setup.removeAccount', [{ ...refusal(notRemoved), reread: true }, { done: true }]);
        const notConfirmed =
            'Signed out on this computer, but Reply did not confirm that the sign-in ended, so it may still be valid there.';
        desktop.actAnswers.set('setup.signOut', { done: true, warning: notConfirmed });
        const page = await openAccounts('.reply-account');
        const card = (name: string) => cardOf(page, `Reply account ${name}`);
        expect(['default', 'outbound', 'routed-only', 'spare', 'quiet'].map((name) => cardActs(card(name)))).toEqual([
            ['Sign out'],
            ['Sign out', 'Remove'],
            ['Sign in with Reply'],
            ['Sign in with Reply', 'Remove'],
            ['Sign out'],
        ]);
        const outbound = { type: 'reply', name: 'outbound' };
        fireEvent.click(within(card('outbound')).getByRole('button', { name: 'Sign out' }));
        await waitFor(() => expect(words(within(card('outbound')).getByRole('dialog'))).toMatch(/Done\./));
        // A done the desktop says more of, a Sign out Reply did not confirm, is said under its Done on that card alone, until
        // the next act. Breaks if the sentence is dropped, drawn on another card, or outlives the act it was said of.
        expect(words(within(card('outbound')).getByRole('dialog'))).toBe(`Sign out Done. ${notConfirmed} Close`);
        expect(words(page).split(notConfirmed)).toHaveLength(2);
        fireEvent.click(within(card('outbound')).getByRole('button', { name: 'Remove' }));
        await waitFor(() => expect(words(within(card('outbound')).getByRole('alert'))).toBe(notRemoved));
        expect(words(page)).not.toContain(notConfirmed);
        fireEvent.click(within(card('outbound')).getByRole('button', { name: 'Remove' }));
        await waitFor(() => expect(words(within(card('outbound')).getByRole('dialog'))).toMatch(/Done\./));
        expect(within(card('default')).queryByRole('dialog')).toBeNull();
        // While the card's act is asked, its Sign out and Remove are off, as its other acts are.
        let held: (answer: DesktopReplyDone) => void = () => undefined;
        desktop.setup.signOut = () => new Promise((resolve) => (held = resolve));
        fireEvent.click(within(card('outbound')).getByRole('button', { name: 'Sign out' }));
        await waitFor(() => expect(words(within(card('outbound')).getByRole('dialog'))).toContain('Signing it out…'));
        const off = (name: string) =>
            (within(card('outbound')).getByRole('button', { name }) as HTMLButtonElement).disabled;
        expect([off('Sign out'), off('Remove')]).toEqual([true, true]);
        held({ done: true });
        await waitFor(() => expect([off('Sign out'), off('Remove')]).toEqual([false, false]));
        expect(
            desktop.calls
                .filter((call) => call.name === 'setup.signOut' || call.name === 'setup.removeAccount')
                .map((call) => [call.name, ...call.args]),
        ).toEqual([
            ['setup.signOut', outbound],
            ['setup.removeAccount', outbound],
            ['setup.removeAccount', outbound],
        ]);
        // A Close while Sign out is asked: a plain done stays closed, as every act's does, but a done with a warning opens
        // on the card it was asked on once it answers. Breaks if a Close before the answer leaves a sign-out Reply did not
        // confirm unsaid, or if the warning opens on another card, or a plain done opens at all.
        // While it is asked every card's acts are off, the sign-ins among them; Check again, which only reads, is the
        // section's and stays on. The
        // desktop still runs the act after the Close: they stay off as while it was asked, and are on again once it
        // answered. Breaks if an act is offered while asked, if the Close turns them on before the answer, or they stay
        // off after it.
        const reads = () => desktop.calls.filter((call) => call.name === 'setup.status').length;
        const acts = () =>
            Array.from(page.querySelectorAll<HTMLButtonElement>('.reply-account button'))
                .filter((button) => button.closest('[role="dialog"]') === null)
                .map((button) => `${words(button)}${button.disabled ? ' (off)' : ''}`);
        for (const late of [{ done: true } as const, { done: true, warning: notConfirmed } as const]) {
            const actsBefore = acts();
            fireEvent.click(within(card('outbound')).getByRole('button', { name: 'Sign out' }));
            const asking = await waitFor(() => within(card('outbound')).getByRole('dialog'));
            expect(words(asking)).toContain('Signing it out…');
            const actsAsked = acts();
            expect(actsAsked).not.toEqual(actsBefore);
            expect(actsAsked.filter((each) => !each.endsWith(' (off)'))).toEqual([]);
            expect(
                (within(section(page)).getByRole('button', { name: 'Check again' }) as HTMLButtonElement).disabled,
            ).toBe(false);
            fireEvent.click(within(asking).getByRole('button', { name: 'Close' }));
            expect(within(card('outbound')).queryByRole('dialog')).toBeNull();
            expect(acts()).toEqual(actsAsked);
            const before = reads();
            held(late);
            await waitFor(() => expect(reads()).toBeGreaterThan(before));
            await waitFor(() => expect(acts()).toEqual(actsBefore));
            if ('warning' in late)
                await waitFor(() =>
                    expect(words(within(card('outbound')).getByRole('dialog'))).toBe(
                        `Sign out Done. ${notConfirmed} Close`,
                    ),
                );
            else {
                await new Promise((resolve) => setTimeout(resolve, 0));
                expect(within(card('outbound')).queryByRole('dialog')).toBeNull();
            }
            expect(within(card('default')).queryByRole('dialog')).toBeNull();
        }
        // The sentence stays through a read and a sign-in on another card, and goes with a sign-in on its own card, under
        // which it would read as said of the new sign-in. Breaks if a sign-in elsewhere drops it, or one on its card
        // keeps it.
        desktop.status = withReplyAccounts(
            setupFound,
            four.accounts!.accounts.map((each) =>
                each.name === 'outbound' ? { ...each, signedIn: false, user: null } : each,
            ),
        );
        fireEvent.click(within(section(page)).getByRole('button', { name: 'Check again' }));
        await waitFor(() => within(card('outbound')).getByRole('button', { name: 'Use key' }));
        const readsBefore = reads();
        fireEvent.click(within(card('spare')).getByRole('button', { name: 'Sign in with Reply' }));
        await waitFor(() => expect(reads()).toBeGreaterThan(readsBefore));
        expect(words(within(card('outbound')).getByRole('dialog'))).toBe(`Sign out Done. ${notConfirmed} Close`);
        fireEvent.input(within(card('outbound')).getByPlaceholderText('Or paste a Reply API key'), {
            target: { value: 'made-up-key' },
        });
        fireEvent.click(within(card('outbound')).getByRole('button', { name: 'Use key' }));
        await waitFor(() => expect(within(card('outbound')).queryByRole('dialog')).toBeNull());
        expect(words(page)).not.toContain(notConfirmed);
        cleanup();
        // Where the routes could not be read, the desktop takes the Reply CLI's current profile as followed: its card
        // offers no Remove, and every other card whose profile the Reply CLI holds still does.
        inDesktop(
            withReplyAccounts(
                setupFound,
                [
                    replyAccount('default', { signedIn: true, user: 'ada@example.test' }),
                    replyAccount('outbound', { signedIn: true, user: 'bea@example.test', followed: true }),
                    replyAccount('spare'),
                ],
                { notRead: ['routes'] },
            ),
        );
        const unread = await openAccounts('.reply-account');
        expect(
            ['default', 'outbound', 'spare'].map((name) => cardActs(cardOf(unread, `Reply account ${name}`))),
        ).toEqual([['Sign out'], ['Sign out'], ['Sign in with Reply', 'Remove']]);
        cleanup();
        // A desktop of an earlier version, without them, is asked for neither.
        const older = chatDesktop(four);
        delete (older.setup as Partial<typeof older.setup>).signOut;
        delete (older.setup as Partial<typeof older.setup>).removeAccount;
        inDesktop(four, older);
        const drawn = await openAccounts('.reply-account');
        expect(Array.from(drawn.querySelectorAll('.acct-acts button'), words)).toEqual([
            'Sign in with Reply',
            'Sign in with Reply',
        ]);
    });

    it('says who a card not signed in was last signed in as, and where the last read found its sign-in changed, the change the desktop found (another login, a team the same login is no longer in, another of its teams, or a login that could not be read), with Keep it and Sign out, Keep it only where who signed in was read, and nothing to do in the account meanwhile; a team only by its name, then its organization’s in brackets where Reply named one, and none where Reply gives it none', async () => {
        const org = { id: '4242', name: 'Made-up Org' };
        const ada3 = { user: 'ada@example.test', team: { id: '3', name: 'Made-up Three', org } };
        const bea9 = { user: 'bea@example.test', team: { id: '9', name: '' } };
        const desktop = inDesktop(
            withReplyAccounts(setupFound, [
                // The same login, pinned to another of its teams: listed as it now is.
                replyAccount('default', {
                    default: true,
                    signedIn: true,
                    user: 'ada@example.test',
                    team: { id: '6', name: 'Made-up Six', org },
                    lastSignIn: ada3,
                    change: 'team',
                    senders: [mailbox],
                }),
                replyAccount('outbound', { lastSignIn: ada3 }),
                // Signed in as the note says, in a team Reply gives no name: no team named, no change to say.
                replyAccount('quiet', { signedIn: true, user: 'bea@example.test', team: bea9.team, lastSignIn: bea9 }),
                replyAccount('personal', { lastSignIn: bea9 }),
                replyAccount('spare'),
                // Another login: no team and nothing listed until Keep it.
                replyAccount('moved', { signedIn: true, user: 'dee@example.test', lastSignIn: ada3, change: 'login' }),
                // The same login, which can no longer work in the noted team.
                replyAccount('left', { signedIn: true, user: 'ada@example.test', lastSignIn: ada3, change: 'left' }),
                // A login Reply does not name before it has a team.
                replyAccount('unknown', { signedIn: true, lastSignIn: ada3, change: 'unknown' }),
                // Each change, where the team was one Reply gives no name.
                replyAccount('moved-nameless', {
                    signedIn: true,
                    user: 'dee@example.test',
                    lastSignIn: bea9,
                    change: 'login',
                }),
                replyAccount('left-nameless', {
                    signedIn: true,
                    user: 'bea@example.test',
                    lastSignIn: bea9,
                    change: 'left',
                }),
                // A team outside an organization: its name alone.
                replyAccount('team-nameless', {
                    signedIn: true,
                    user: 'bea@example.test',
                    team: { id: '6', name: 'Made-up Six', org: null },
                    lastSignIn: bea9,
                    change: 'team',
                }),
                // Bound, and its login could not be read; its organization one Reply gives no name: no brackets.
                replyAccount('unnamed', {
                    signedIn: true,
                    team: { id: '6', name: 'Made-up Six', org: { id: '7', name: '' } },
                    notRead: ['login'],
                }),
            ]),
        );
        const page = await openAccounts('.reply-account');
        const card = (name: string) => cardOf(page, `Reply account ${name}`);
        // The login and the team the card can name as rows, none where it names nothing: never "Signed in" alone. A team Reply
        // gives no name, or an organization it gives none, is not named; one whose login could not be read shows its team.
        expect(['moved', 'left', 'unknown', 'quiet', 'unnamed'].map((name) => signInRows(card(name)))).toEqual([
            [['Login', 'dee@example.test']],
            [['Login', 'ada@example.test']],
            [],
            [['Login', 'bea@example.test']],
            [['Team', 'Made-up Six']],
        ]);
        expect(words(page)).not.toMatch(/Signed in(?! as)/);
        // A change waits on an answer, said as the status; a sign-in whose login could not be read at all is a failure, said
        // as that; a card bound as noted, or whose login alone could not be read, is ready; one not signed in says that alone,
        // and who it was last.
        expect(
            Object.fromEntries(
                ['default', 'moved', 'left', 'unknown', 'team-nameless', 'quiet', 'unnamed', 'outbound'].map((name) => [
                    name,
                    statusOf(card(name)),
                ]),
            ),
        ).toEqual({
            default: 'Your answer needed',
            moved: 'Your answer needed',
            left: 'Your answer needed',
            unknown: 'Could not be read',
            'team-nameless': 'Your answer needed',
            quiet: 'Ready',
            unnamed: 'Ready',
            outbound: 'Not signed in',
        });
        expect(words(card('unnamed'))).toContain('The login of this sign-in could not be read.');
        // A change of team moves every campaign sending through the account but one whose route names a team of its own: the
        // notice says both. Breaks if it says every campaign now sends in the new team.
        const changed: [string, string][] = [
            [
                'default',
                'This Reply account was in Made-up Three (Made-up Org), and is now in Made-up Six (Made-up Org): campaigns sending through it now send in the new team, except those whose route names a team of its own, which keep sending in that team. Keep it Sign out',
            ],
            [
                'moved',
                'This Reply account was ada@example.test in Made-up Three (Made-up Org), and is now dee@example.test: campaigns sending through it now send as the new one. Keep it Sign out',
            ],
            [
                'left',
                'This Reply account was in Made-up Three (Made-up Org), and this sign-in can no longer work in it. Keep it Sign out',
            ],
            // Who signed in could not be read: said as a failure, and nothing offered to keep, since nothing is bound to a
            // login nobody named. Breaks if the card offers Keep it there, or says it as a state.
            [
                'unknown',
                'This Reply account was ada@example.test in Made-up Three (Made-up Org), and who is signed in now could not be read. Sign out',
            ],
            [
                'moved-nameless',
                'This Reply account was bea@example.test, and is now dee@example.test: campaigns sending through it now send as the new one. Keep it Sign out',
            ],
            [
                'left-nameless',
                'This Reply account’s sign-in can no longer work in the team it was in. Keep it Sign out',
            ],
            [
                'team-nameless',
                'This Reply account is now in Made-up Six: campaigns sending through it now send in the new team, except those whose route names a team of its own, which keep sending in that team. Keep it Sign out',
            ],
        ];
        for (const [name, said] of changed) {
            expect(words(card(name).querySelector('.acct-changed')!), name).toBe(said);
            // The answer it waits for is the card's main act, not small print.
            if (name !== 'unknown')
                expect(
                    within(card(name).querySelector<HTMLElement>('.acct-changed')!)
                        .getByRole('button', { name: 'Keep it' })
                        .classList.contains('p'),
                    name,
                ).toBe(true);
            // Sign out is the notice's, once: the card's head offers none beside it.
            expect(within(card(name)).getAllByRole('button', { name: 'Sign out' }), name).toHaveLength(1);
            // Until it is answered, nothing is offered to do in the account: no connect, no line about reading it again,
            // and no act on a sender it lists.
            expect(
                within(card(name)).queryByRole('button', { name: 'Connect a mailbox or LinkedIn' }),
                name,
            ).toBeNull();
            expect(words(card(name)), name).not.toContain('read again');
            for (const row of Array.from(card(name).querySelectorAll('.acct')))
                expect(within(row as HTMLElement).queryAllByRole('button'), name).toEqual([]);
        }
        for (const name of ['moved', 'left', 'unknown']) expect(card(name).querySelector('.acct'), name).toBeNull();
        expect(card('outbound').querySelector('.reply-state')).toBeNull();
        expect(words(card('outbound').querySelector('.acct-head + .acct-last')!)).toBe(
            'Last signed in as ada@example.test in Made-up Three (Made-up Org).',
        );
        expect(words(card('personal').querySelector('.acct-head + .acct-last')!)).toBe(
            'Last signed in as bea@example.test.',
        );
        // Who it was last, and the notice's login and team, are words of a sentence in the page's own font, never code.
        // Breaks if a name in those sentences is set in a code font again.
        expect(['outbound', 'personal', 'moved', 'unknown'].map((name) => inCodeFont(card(name)))).toEqual([
            [],
            [],
            [],
            [],
        ]);
        // A team Reply gives no name is an empty state, not a failure: nothing says it could not be read.
        for (const name of ['quiet', 'personal', 'moved-nameless', 'left-nameless', 'team-nameless'])
            expect(words(card(name)), name).not.toContain('could not be read');
        // Nothing noted, or signed in as noted: no line and no notice.
        for (const name of ['spare', 'quiet'])
            expect([card(name).querySelector('.acct-last'), card(name).querySelector('.acct-changed')]).toEqual([
                null,
                null,
            ]);
        // The notice stands while the desktop says the change, and the lists are the account's as it now is.
        const notice = () => card('default').querySelector<HTMLElement>('.acct-changed')!;
        // A team is named, never numbered.
        expect(words(page)).not.toMatch(/team \d/);
        expect(words(card('default').querySelector('.acct')!)).toContain('Sales inbox');
        fireEvent.click(within(notice()).getByRole('button', { name: 'Keep it' }));
        await waitFor(() => expect(desktop.calls.some((call) => call.name === 'setup.keepChange')).toBe(true));
        // The notice's Sign out says a sign-out Reply did not confirm as the card's own does, under its Done.
        const notConfirmed =
            'Signed out on this computer, but Reply did not confirm that the sign-in ended, so it may still be valid there.';
        desktop.actAnswers.set('setup.signOut', { done: true, warning: notConfirmed });
        fireEvent.click(within(notice()).getByRole('button', { name: 'Sign out' }));
        await waitFor(() => expect(desktop.calls.some((call) => call.name === 'setup.signOut')).toBe(true));
        await waitFor(() =>
            expect(words(within(card('default')).getByRole('dialog'))).toBe(`Sign out Done. ${notConfirmed} Close`),
        );
        expect(
            desktop.calls
                .filter((call) => call.name === 'setup.keepChange' || call.name === 'setup.signOut')
                .map((call) => [call.name, ...call.args]),
        ).toEqual([
            ['setup.keepChange', { type: 'reply', name: 'default' }],
            ['setup.signOut', { type: 'reply', name: 'default' }],
        ]);
    });

    it('asks a desktop that lacks Make default for none: no card offers it, even with no default set', async () => {
        const none = withReplyAccounts(
            setupFound,
            three.accounts!.accounts.map((each) => ({ ...each, default: false })),
            { noDefault: true },
        );
        const desktop = chatDesktop(none);
        delete (desktop.setup as Partial<typeof desktop.setup>).makeDefault;
        inDesktop(none, desktop);
        const page = await openAccounts('.reply-account');
        expect(cards(page)).toEqual([
            'Reply account “default” Ready',
            'Reply account “outbound” Ready',
            'Reply account “routed-only” Not signed in',
        ]);
        expect(within(page).queryByRole('button', { name: 'Make default' })).toBeNull();
    });

    it('offers the teams of a sign-in in more than one in place of its mailboxes and LinkedIn accounts, from the read right after a sign-in on the card, each by its name or as one with none, and pins the one picked', async () => {
        const teams = [
            { id: '5', name: 'Made-up Five' },
            { id: '9', name: 'Made-up Nine' },
            { id: '7', name: '' },
        ];
        const ada = replyAccount('default', {
            default: true,
            signedIn: true,
            user: 'ada@example.test',
            senders: [mailbox],
        });
        const signedIn = { signedIn: true, user: 'bea@example.test' };
        const teamless = withReplyAccounts(setupFound, [
            ada,
            replyAccount('outbound', { ...signedIn, unread: ['email', 'linkedin'], teams }),
        ]);
        const desktop = inDesktop(withReplyAccounts(setupFound, [ada, replyAccount('outbound')]));
        const page = await openAccounts('.reply-account');
        const bea = () => cardOf(page, 'Reply account outbound');
        const why = 'This sign-in belongs to more than one Reply team. Choose the one this Reply account works in.';
        const teamRows = () => Array.from(bea().querySelectorAll<HTMLElement>('.acct-team')).map(words);
        // A browser's sign-in of a login in several teams: the read that follows the sign-in offers them at once, one Reply
        // gives no name as that, and no line says that something could not be read.
        desktop.status = teamless;
        fireEvent.click(within(bea()).getByRole('button', { name: 'Sign in with Reply' }));
        await waitFor(() => expect(words(bea())).toContain(why));
        expect(words(bea())).not.toMatch(/could not be read/);
        expect(teamRows()).toEqual(['Made-up Five Choose', 'Made-up Nine Choose', 'A team with no name Choose']);
        expect(Array.from(bea().querySelectorAll('.acct-team strong'), words)).toEqual([
            'Made-up Five',
            'Made-up Nine',
        ]);
        // It waits for a team, said as its status, and the pick is the card's main act: its sentence is not small print, and
        // each Choose is a main button. Breaks if the choice is grey print again beside a card that reads as signed in.
        expect(statusOf(bea())).toBe('Choose a team');
        expect(bea().querySelector('.acct-teams-why')!.classList.contains('meta')).toBe(false);
        expect(
            Array.from(bea().querySelectorAll('.acct-team button'), (button) => button.classList.contains('p')),
        ).toEqual([true, true, true]);
        expect(within(bea()).queryByRole('button', { name: 'Connect a mailbox or LinkedIn' })).toBeNull();
        // Right after a sign-in nothing is pinned, and nothing is said of a pin. After Keep it on another login its team is
        // picked afresh while its profile still pins one of its teams, which campaigns sending through it send in until one
        // is chosen: said by that team's name, or as the team it was pinned to where Reply gives it none, Choose a team still
        // the act; a campaign whose route names a team of its own sends in that team. Breaks if the card reads as in no
        // team while the pin sends, or as sending every campaign in the pin.
        expect(bea().querySelector('.acct-teams-pinned')).toBeNull();
        for (const [pinned, said] of [
            [
                teams[0]!,
                'Until you choose one, campaigns sending through this Reply account still send in Made-up Five, the team it was pinned to, except those whose route names a team of its own.',
            ],
            [
                teams[2]!,
                'Until you choose one, campaigns sending through this Reply account still send in the team it was pinned to, except those whose route names a team of its own.',
            ],
        ] as const) {
            desktop.status = withReplyAccounts(setupFound, [
                ada,
                replyAccount('outbound', { ...signedIn, unread: ['email', 'linkedin'], teams, pinned }),
            ]);
            desktop.changed();
            await waitFor(() => expect(words(bea().querySelector('.acct-teams-pinned') ?? bea())).toBe(said));
            expect(statusOf(bea())).toBe('Choose a team');
            expect(teamRows()).toEqual(['Made-up Five Choose', 'Made-up Nine Choose', 'A team with no name Choose']);
        }
        desktop.status = teamless;
        desktop.changed();
        await waitFor(() => expect(bea().querySelector('.acct-teams-pinned')).toBeNull());
        // A pick asks the desktop by the account and the team's id, with no question, and the card reads as that team.
        const nine = { id: '9', name: 'Made-up Nine' };
        const chosen = replyAccount('outbound', { ...signedIn, team: nine, senders: [linkedIn] });
        desktop.status = withReplyAccounts(setupFound, [ada, chosen]);
        const row = (name: string) =>
            bea().querySelectorAll<HTMLElement>('.acct-team')[teams.findIndex((each) => each.name === name)]!;
        fireEvent.click(within(row('Made-up Nine')).getByRole('button', { name: 'Choose' }));
        await waitFor(() => expect(words(bea())).toContain('Made-up Bea'));
        expect(words(bea())).not.toContain(why);
        expect(desktop.calls.filter((call) => call.name === 'setup.chooseTeam').map((call) => call.args)).toEqual([
            [{ type: 'reply', name: 'outbound' }, '9'],
        ]);
        // Its Done stays through a read that changes nothing of the account, and one that changes another card; it closes
        // once the account changes under it, here its team changed in a terminal, so it never reads as said of the notice
        // that comes. Breaks if a finished act's panel outlives the change under it.
        const done = () => within(bea()).queryByRole('dialog');
        expect(words(done()!)).toBe('Choose a team Done. Close');
        desktop.status = withReplyAccounts(setupFound, [{ ...ada, user: 'cy@example.test' }, chosen]);
        desktop.changed();
        await waitFor(() => expect(words(cardOf(page, 'Reply account default'))).toContain('cy@example.test'));
        expect(done()).not.toBeNull();
        desktop.status = withReplyAccounts(setupFound, [
            ada,
            {
                ...chosen,
                team: { id: '5', name: 'Made-up Five' },
                lastSignIn: { user: 'bea@example.test', team: nine },
                change: 'team',
            },
        ]);
        desktop.changed();
        await waitFor(() => expect(statusOf(bea())).toBe('Your answer needed'));
        expect(done()).toBeNull();
        // Its refusal, the desktop's own sentence, is said on the card.
        desktop.status = teamless;
        desktop.changed();
        await waitFor(() => expect(teamRows()).toHaveLength(3));
        desktop.actAnswers.set(
            'setup.chooseTeam',
            refusal('The team was not chosen: this sign-in can no longer work in it.'),
        );
        fireEvent.click(within(row('Made-up Five')).getByRole('button', { name: 'Choose' }));
        await waitFor(() =>
            expect(words(within(bea()).getByRole('alert'))).toBe(
                'The team was not chosen: this sign-in can no longer work in it.',
            ),
        );
    });
    it('offers Change team among the acts of a ready card whose login is in more than one team, opens the card’s dialog with the login’s teams by name and organization, the current one marked, asks the desktop by the team picked, and the card names the new team', async () => {
        const org = { id: '4242', name: 'Made-up Org' };
        const five = { id: '5', name: 'Made-up Five', org };
        const nine = { id: '9', name: 'Made-up Nine', org: null };
        const bea = (team: typeof five | typeof nine) =>
            replyAccount('outbound', { signedIn: true, user: 'bea@example.test', team, changesTeam: true });
        const solo = replyAccount('solo', { ...adaIn3 });
        const desktop = inDesktop(withReplyAccounts(setupFound, [bea(five), solo]));
        desktop.actAnswers.set('setup.changeTeam', [
            {
                teams: [
                    { id: '5', name: 'Made-up Five', org, current: true },
                    { id: '9', name: 'Made-up Nine', org: null, current: false },
                    { id: '7', name: '', current: false },
                ],
            },
            { done: true },
        ]);
        const page = await openAccounts('.reply-account');
        const card = () => cardOf(page, 'Reply account outbound');
        // Offered where the desktop says the login is in more than one team, among the acts on the account; never on a
        // card whose login is in one. Breaks if Change team is offered on every card, or nowhere.
        expect([cardActs(card()), cardActs(cardOf(page, 'Reply account solo'))]).toEqual([
            ['Sign out', 'Remove', 'Change team'],
            ['Sign out', 'Remove'],
        ]);
        fireEvent.click(within(card()).getByRole('button', { name: 'Change team' }));
        const dialog = await waitFor(() => {
            const shown = within(card()).getByRole('dialog', { name: 'Change team' });
            expect(shown.querySelector('.change-team')).not.toBeNull();
            return shown;
        });
        // The teams by name, then the organization in brackets where Reply named one, or that it could not be read where
        // Reply's answer in that team could not be, the current one marked and offered nothing, each other one a pick; and
        // what the pick does, in a sentence, which a route that names a team of its own escapes. Breaks if an organization that
        // could not be read is drawn as none, or if the sentence says every campaign moves to the team picked.
        expect(words(dialog.querySelector('.change-team-why')!)).toBe(
            'Campaigns sending through this Reply account will send in the team you pick from now on, except those whose route names a team of its own, which keep sending in that team.',
        );
        const rows = () => Array.from(dialog.querySelectorAll<HTMLElement>('.change-team-row'));
        expect(rows().map(words)).toEqual([
            'Made-up Five (Made-up Org) Current',
            'Made-up Nine Choose',
            'A team with no name (its organization could not be read) Choose',
        ]);
        expect(inCodeFont(card())).toEqual([]);
        desktop.status = withReplyAccounts(setupFound, [bea(nine), solo]);
        fireEvent.click(within(rows()[1]!).getByRole('button', { name: 'Choose' }));
        await waitFor(() => expect(words(within(card()).getByRole('dialog'))).toMatch(/Done\./));
        expect(signInRows(card())).toEqual([
            ['Login', 'bea@example.test'],
            ['Team', 'Made-up Nine'],
        ]);
        expect(desktop.calls.filter((call) => call.name === 'setup.changeTeam').map((call) => call.args)).toEqual([
            [{ type: 'reply', name: 'outbound' }],
            [{ type: 'reply', name: 'outbound' }, '9'],
        ]);
        cleanup();
        // A desktop of an earlier version, without it, is asked for none.
        const older = chatDesktop(withReplyAccounts(setupFound, [bea(five)]));
        delete (older.setup as Partial<typeof older.setup>).changeTeam;
        inDesktop(withReplyAccounts(setupFound, [bea(five)]), older);
        expect(cardActs(cardOf(await openAccounts('.reply-account'), 'Reply account outbound'))).toEqual([
            'Sign out',
            'Remove',
        ]);
    });
});
