import { effect, signal } from '@preact/signals-react';
import type {
    DesktopAccountChange,
    DesktopAccountRef,
    DesktopBoundTeam,
    DesktopDefaultFor,
    DesktopHost,
    DesktopLoginTeam,
    DesktopLoginTeams,
    DesktopPlugin,
    DesktopReplySender,
    DesktopReplyChannel,
    DesktopReplyCopied,
    DesktopReplyDone,
    DesktopReplyOpened,
    DesktopReplyPending,
    DesktopReplyRefusal,
    DesktopReplySignIn,
    DesktopReplyTeam,
    DesktopSetup,
} from '../platform/desktop';
import { t } from '../platform/i18n';
import { mode } from '../platform/mode';
import { act, argsOf, define, type Action } from './actions';
import { withModels } from './chat-model';
import { html, type Html } from './html';
import { svg } from './icons';
import { signInSentence } from './live';
import { earlier } from '../platform/window-desktop';
import { here, messageOf, mounted, setup, setupBusy, setupError, setupReadFailed } from './state';

// Connect: what the desktop found and set up, and the acts that set the rest up. The desktop does each act; the card
// says where things stand afterwards, from what `setup.status()` answers.

/** Keys and tokens being typed, held only until they are handed to the desktop. */
const typed = new Map<string, string>();

// In the demo the acts that connect or change a real account are off: the accounts there are the demo provider's, and a
// real one is connected in the person's own installation. A control drawn for such an act is disabled and the card says
// why in one sentence; the act itself also refuses to run, so a stale control cannot reach a real account.

/** Whether this window is the demo. */
const inDemo = (): boolean => mode.value === 'demo';

/** Defines an act that connects or changes a real account: in the demo it does nothing. */
function defineReal(name: string, action: Action): void {
    define(name, (args, element, event) => {
        if (!inDemo()) action(args, element, event);
    });
}

/** The one sentence a card says in the demo about its acts being off. */
const notInDemo = (): Html | null =>
    inDemo() ? html`<div class="setrow meta demo-off" role="note">${t('mode.notDemo')}</div>` : null;

/** `busy`, or disabled in the demo, for a control that connects or changes a real account. */
const realBusy = (busy: Html | null): Html | null => (inDemo() ? html`disabled` : busy);

/**
 * `realBusy`, and disabled too until the desktop has answered every act on a Reply account asked of it, whether or not
 * its dialog is still open: one act at a time, as the desktop holds it.
 */
const asking = (busy: Html | null): Html | null =>
    realBusy(busy ?? (waitingAsks.value.size > 0 ? html`disabled` : null));

/** The plugin whose Disconnect waits on the person's confirmation; null when none does. */
const confirming = signal<string | null>(null);

// A confirmation is forgotten once the plugin it names is no longer configured, so configuring it again asks afresh.
effect(() => {
    const id = confirming.value;
    if (id !== null && !setup.value?.plugins.some((each) => each.id === id && each.configured)) confirming.value = null;
});

/**
 * Reply's web app, where what the card does not do is managed: a mailbox other than Gmail or Outlook (SMTP/IMAP),
 * signatures, and a LinkedIn account's limits. The card links there for those.
 */
export const replyAccountsAddress = 'https://run.reply.io/';

/** The channels the Reply CLI lists senders for, in the order the card shows them, with their headings. */
const channels: readonly (readonly [string, string])[] = [
    ['email', 'Email'],
    ['linkedin', 'LinkedIn'],
];

type Tone = 'green' | 'amber' | 'red' | 'gray' | 'blue';

/**
 * The state Reply reports for a sender (`reply_status` in `reply account list --json`, see the Reply CLI's
 * `src/operations/accounts.ts`), in words, by channel. A word not here is shown as Reply wrote it, in a neutral pill.
 */
const states: Record<string, Record<string, readonly [string, Tone]>> = {
    email: {
        connected: ['Connected', 'green'],
        disconnected: ['Disconnected', 'red'],
        unknown: ['Unknown', 'gray'],
    },
    linkedin: {
        enabled: ['Enabled', 'green'],
        disabled: ['Disabled', 'gray'],
        cookieInvalid: ['Signed out', 'red'],
        dailyLimitReached: ['Daily limit reached', 'amber'],
    },
};

/** Text the card did not write, cut to forty characters so a long one cannot crowd the row; never inside one. */
const cap = (text: string): string => {
    const characters = [...text];
    return characters.length > 40 ? `${characters.slice(0, 40).join('')}…` : text;
};

// ---- The Reply accounts: one card per profile of the Reply CLI ------------------------------------------------------
//
// The desktop reads the accounts at each status and keeps none: every profile the Reply CLI holds and every profile a
// route to Jason's Reply plugin names, the default first. A desktop of an earlier version sends none, and its one Reply
// state is drawn as one account whose name it cannot give, with the acts of its version, which name no account.

/** One Reply account as the page draws it, from either desktop; the chat's accounts card draws it in the same words. */
export interface AccountView {
    /** How the page names it to the desktop; null for an earlier desktop's one account, whose name it cannot give. */
    ref: DesktopAccountRef | null;
    isDefault: boolean;
    /** Every other global route to Reply that names it, each a mark of its card. */
    defaultFor: readonly DesktopDefaultFor[];
    /** Whether the Reply CLI holds its profile; false for one only a route names. */
    held: boolean;
    /** Whether a route that names no profile follows it as the Reply CLI's current profile, so it is not removed. */
    followed: boolean;
    signedIn: boolean;
    user: string | null;
    /** The team its sign-in is bound to; null where it is bound to none, or the desktop does not say. */
    team: DesktopBoundTeam | null;
    /** Its sign-in could not be read: said as that, and no sign-in. */
    authUnread: boolean;
    /** The teams of its sign-in could not be read: said as that, its other reads standing. */
    teamsUnread: boolean;
    /** Who its sign-in is could not be read, once it was bound: said as that, `user` being null. */
    loginUnread: boolean;
    senders: readonly DesktopReplySender[];
    absent: readonly DesktopReplyChannel[];
    unread: readonly DesktopReplyChannel[];
    pending: readonly DesktopReplyPending[];
    pendingUnread: readonly DesktopReplyChannel[];
    /** The teams its sign-in can act in, where Reply would not list it for want of one; null where there is no choice. */
    teams: readonly DesktopReplyTeam[] | null;
    /** Among `teams`, the one its profile still pins after Keep it, which its sends go to until one is chosen; or null. */
    pinned: DesktopReplyTeam | null;
    /** Who it was last seen signed in as, as the desktop's note keeps it; null where nothing is noted. */
    lastSignIn: DesktopReplySignIn | null;
    /** How the last read found its sign-in changed from what the note says; null where it did not. */
    change: DesktopAccountChange | null;
    /** The API address its profile points at where that is not Reply's production; null on production or unsaid. */
    nonProductionApi: string | null;
    /** Whether the desktop offers Change team on it: its login is in more than one team. */
    changesTeam: boolean;
}

const listOf = <T>(value: readonly T[] | undefined): readonly T[] => (Array.isArray(value) ? value : []);

/** Whether the desktop sent the accounts at all, which a desktop of an earlier version does not. */
export const accountsSent = (state: DesktopSetup): boolean => Array.isArray(state.accounts?.accounts);

/**
 * The accounts the page draws: the desktop's, in its order; or, from a desktop of an earlier version, its one Reply state
 * as one account, where its Reply CLI was found.
 */
export function accountViews(state: DesktopSetup): AccountView[] {
    if (accountsSent(state))
        return state.accounts!.accounts.map((each) => ({
            ref: { type: each.type, name: each.name },
            isDefault: each.default,
            defaultFor: each.defaultFor,
            held: each.held,
            followed: each.followed,
            signedIn: each.signedIn,
            user: each.user,
            team: each.team,
            authUnread: each.notRead.includes('auth'),
            teamsUnread: each.notRead.includes('teams'),
            loginUnread: each.notRead.includes('login'),
            senders: each.senders,
            absent: each.absent,
            unread: each.unread,
            pending: each.pending,
            pendingUnread: each.pendingUnread,
            teams: each.teams !== undefined && each.teams.length > 0 ? each.teams : null,
            pinned: each.pinned ?? null,
            lastSignIn: each.lastSignIn,
            change: each.change,
            nonProductionApi: each.nonProductionApi ?? null,
            changesTeam: each.changesTeam === true,
        }));
    const reply = state.reply;
    if (!reply.cli.found) return [];
    return [
        {
            ref: null,
            isDefault: false,
            defaultFor: [],
            held: true,
            followed: false,
            signedIn: reply.signedIn,
            user: reply.user,
            team: null,
            authUnread: listOf(reply.notRead).includes('auth'),
            teamsUnread: false,
            loginUnread: false,
            senders: listOf(reply.accounts),
            absent: listOf(reply.absent),
            unread: listOf(reply.unread),
            pending: listOf(reply.pending),
            pendingUnread: listOf(reply.pendingUnread),
            teams: null,
            pinned: null,
            lastSignIn: null,
            change: null,
            nonProductionApi: null,
            changesTeam: false,
        },
    ];
}

/**
 * The account drawn wherever the page offers Reply outside the Accounts page: the default, else the profile `default`;
 * from a desktop of an earlier version, its one. Null where there is none to draw, and where Jason's routes could not be
 * read: which account is the default is not known then, and an act on `default` in its place could reach an account no
 * route uses.
 */
function defaultAccount(state: DesktopSetup): AccountView | null {
    if (accountsSent(state) && listOf(state.accounts!.notRead).includes('routes')) return null;
    const views = accountViews(state);
    return (
        views.find((each) => each.isDefault) ??
        views.find((each) => each.ref === null || each.ref.name === 'default') ??
        null
    );
}

/** The Accounts page's place of an account's card: its own, so a dialog asked on one card never shows on another. */
const accountPlace = (view: AccountView): Place =>
    view.ref === null ? accountsPlace : `${accountsPlace}:${JSON.stringify(view.ref.name)}`;

/** The account a card at `place` is: on the Accounts page, the one its place names; anywhere else, the default. */
function accountAt(place: Place, state: DesktopSetup | null = setup.value): AccountView | null {
    if (state === null) return null;
    if (place === accountsPlace || place.startsWith(`${accountsPlace}:`))
        return accountViews(state).find((each) => accountPlace(each) === place) ?? null;
    return defaultAccount(state);
}

/** How an account is told from the others, an earlier desktop's one account included. */
const accountKey = (view: AccountView): string =>
    view.ref === null ? '' : JSON.stringify([view.ref.type, view.ref.name]);

/** An account's sign-in as a read shows it: signed out, or signed in and as whom; null where it could not be read. */
const signInOf = (view: AccountView): string | null =>
    view.authUnread ? null : view.signedIn ? `in ${view.user ?? ''}` : 'out';

/** Whether the desktop has Make default, which one of an earlier version does not: asked before it is offered. */
const makesDefault = (): boolean => mounted() && typeof earlier(here().desktop).setup?.makeDefault === 'function';

/** Whether the desktop can pin a team on a profile, which one of an earlier version cannot: asked before a choice is offered. */
const choosesTeam = (): boolean => mounted() && typeof earlier(here().desktop).setup?.chooseTeam === 'function';

/** Whether the desktop has Add Reply account, Sign out and Remove, which one of an earlier version does not. */
const addsAccount = (): boolean => mounted() && typeof earlier(here().desktop).setup?.addAccount === 'function';
const signsOut = (): boolean => mounted() && typeof earlier(here().desktop).setup?.signOut === 'function';
const removesAccount = (): boolean => mounted() && typeof earlier(here().desktop).setup?.removeAccount === 'function';
const keepsChange = (): boolean => mounted() && typeof earlier(here().desktop).setup?.keepChange === 'function';
const changesTeam = (): boolean => mounted() && typeof earlier(here().desktop).setup?.changeTeam === 'function';
const cancelsSignIn = (): boolean => mounted() && typeof earlier(here().desktop).setup?.cancelSignIn === 'function';

/** Whether the Reply CLI is found, at the version the acts need and of a version that was read. */
const usableCli = (reply: DesktopSetup['reply']): boolean =>
    reply.cli.found && typeof reply.belowMinimum !== 'string' && !listOf(reply.notRead).includes('version');

/** The account a card's act names, after the act's own arguments; none for an earlier desktop's one account. */
const named = (view: AccountView): [] | [DesktopAccountRef] => (view.ref === null ? [] : [view.ref]);

/** A team's organization by its name, where Reply named one; null for none, one Reply gives no name, or not said. */
const orgName = (team: DesktopBoundTeam): string | null =>
    team.org === undefined || team.org === null || team.org.name === '' ? null : team.org.name;

/**
 * A team as a sentence of the card names it: by the name Reply gives it, set as a name is, then the organization it
 * belongs to in brackets, by its name, where Reply named one; never by an id. Null where Reply gives the team no name, or its
 * name was not read: no team is named then, nor its organization.
 */
function teamWords(team: DesktopBoundTeam): Html | null {
    if (team.name === null || team.name === '') return null;
    const org = orgName(team);
    return html`<strong>${team.name}</strong>${org === null ? null : html` (<strong>${org}</strong>)`}`;
}

/** A sign-in as a sentence of the card says it: the login, and the team it is bound to where the card can name it. */
export function signInWords(signIn: DesktopReplySignIn): Html {
    const team = teamWords(signIn.team);
    return html`<strong>${signIn.user}</strong>${team === null ? null : html` in ${team}`}`;
}

/**
 * The team a profile still pins, as a sentence of the card names it: by the name Reply gives it, then that it is the one
 * it was pinned to; where Reply gives it none, as that alone.
 */
export const pinnedWords = (team: DesktopReplyTeam): Html =>
    team.name === '' ? html`the team it was pinned to` : html`<strong>${team.name}</strong>, the team it was pinned to`;

/** One labelled row of a signed-in card: Login or Team, and what it names, in the page's own font. */
const signInRow = (label: string, value: string): Html =>
    html`<div class="setrow acct-field">
        <span class="meta acct-label">${label}</span>
        <span class="grow">${value}</span>
    </div>`;

/**
 * A signed-in card's sign-in as rows: its login, and the team it is bound to with its organization in brackets, each where
 * the card can name it; a team whose name was not read says that, one Reply gives no name is not named. Where the sign-in
 * could not be read, that sentence instead. None for a card not signed in, which its status says.
 */
export function signInView(view: AccountView): Html | null {
    if (view.authUnread)
        return html`<div class="setrow reply-state">
            <div class="grow">The Reply sign-in could not be read.</div>
        </div>`;
    if (!view.signedIn) return null;
    const team = view.team;
    const org = team === null ? null : orgName(team);
    const rows = [
        view.user === null ? null : signInRow('Login', view.user),
        team === null || team.name === ''
            ? null
            : signInRow(
                  'Team',
                  team.name === null ? 'Its name could not be read' : `${team.name}${org === null ? '' : ` (${org})`}`,
              ),
    ].filter((row) => row !== null);
    return rows.length === 0 ? null : html`<div class="reply-state">${rows}</div>`;
}

/** What a notice says of a change, by the kind the desktop gave it, each a sentence of the account as it was and as it is. */
function changeWords(view: AccountView, last: DesktopReplySignIn): Html {
    const was = teamWords(last.team);
    switch (view.change) {
        case 'login':
            return html`This Reply account was ${signInWords(last)}, and is now <strong>${view.user ?? ''}</strong>:
                campaigns sending through it now send as the new one.`;
        case 'left':
            return was === null
                ? html`This Reply account’s sign-in can no longer work in the team it was in.`
                : html`This Reply account was in ${was}, and this sign-in can no longer work in it.`;
        case 'team': {
            const now = view.team === null ? null : teamWords(view.team);
            const inNow = now === null ? html`in another team` : html`in ${now}`;
            return html`This Reply account ${was === null ? null : html`was in ${was}, and `}is now ${inNow}: campaigns
            sending through it now send in the new team, except those whose route names a team of its own, which keep
            sending in that team.`;
        }
        default:
            return html`This Reply account was ${signInWords(last)}, and who is signed in now could not be read.`;
    }
}

/**
 * What the desktop's note of an account says: on a card not signed in, who it was last signed in as; on one whose sign-in
 * the last read found changed, the change as the desktop decided it (`changeWords`), with Keep it and Sign out, but Keep it
 * only where who signed in was read: nothing is bound to a login nobody named.
 */
function noteView(view: AccountView, place: Place, real: Html | null): Html | null {
    const last = view.lastSignIn;
    if (last === null || view.authUnread) return null;
    if (!view.signedIn)
        return html`<div class="setrow meta acct-last">
            <div class="grow">Last signed in as ${signInWords(last)}.</div>
        </div>`;
    if (view.change === null || !keepsChange()) return null;
    return html`<div class="note am acct-changed" role="note">
        <div>${changeWords(view, last)}</div>
        <div class="setrow">
            ${view.change === 'unknown' ? null : html`<button class="btn p sm" type="button" ${real} ${act('connect.keepChange', place)}>Keep it</button>`}
            ${signsOut() ? html`<button class="btn sm" type="button" ${real} ${act('connect.signOut', place)}>Sign out</button>` : null}
        </div>
    </div>`;
}

/**
 * The one line for each read the desktop did not wholly make, from its lists of closed words: the teams of the sign-in
 * that could not be read, the channels the CLI says are not in the plan or role, the channels that could not be read,
 * then the listed channels whose links still waiting could not be read. A channel read and empty has none: an error is
 * said, an empty state is not. Only the card's own sentences, never the CLI's; Check again is the card's or the section's.
 */
const unlisted = (view: AccountView): string[] => [
    ...(view.signedIn && view.teamsUnread ? ['The teams of this sign-in could not be read.'] : []),
    ...(view.signedIn && view.loginUnread ? ['The login of this sign-in could not be read.'] : []),
    ...view.absent.map((channel) => `This Reply account has no ${channel === 'linkedin' ? 'LinkedIn' : 'email'}.`),
    ...view.unread.map((channel) => `${channel === 'linkedin' ? 'LinkedIn accounts' : 'Mailboxes'} could not be read.`),
    ...view.pendingUnread.map(
        (channel) => `${channel === 'linkedin' ? 'LinkedIn' : 'Email'} links still waiting could not be read.`,
    ),
];

function stateOf(sender: DesktopReplySender): readonly [string, Tone] {
    if (!sender.status) return ['State unknown', 'gray'];
    const known = Object.hasOwn(states, sender.channel) ? states[sender.channel]! : {};
    return Object.hasOwn(known, sender.status) ? known[sender.status]! : [cap(sender.status), 'gray'];
}

/**
 * The senders by channel: the known channels in their order, then any other under its own name, as it first comes;
 * each with the links made for it and not used yet, which make its heading even with no sender.
 */
function grouped(
    senders: readonly DesktopReplySender[],
    pending: readonly DesktopReplyPending[],
): [string, string, DesktopReplySender[], readonly DesktopReplyPending[]][] {
    const others = [...new Set(senders.map((each) => each.channel))].filter(
        (channel) => !channels.some(([known]) => known === channel),
    );
    return [...channels, ...others.map((channel) => [channel, cap(channel)] as const)]
        .map(([channel, heading]): [string, string, DesktopReplySender[], readonly DesktopReplyPending[]] => [
            channel,
            heading,
            senders.filter((each) => each.channel === channel),
            pending.filter((row) => row.channel === channel),
        ])
        .filter(([, , members, waiting]) => members.length > 0 || waiting.length > 0);
}

/**
 * The states a reconnect does not change, by channel: a mailbox connected, a LinkedIn account enabled, disabled by its
 * owner or at its daily limit. Every other state of these two channels, an unknown one included, offers Reconnect.
 */
const good: Record<string, readonly string[]> = {
    email: ['connected'],
    linkedin: ['enabled', 'disabled', 'dailyLimitReached'],
};

const needsReconnect = (sender: DesktopReplySender): boolean =>
    Object.hasOwn(good, sender.channel) && !good[sender.channel]!.includes(sender.status);

// ---- The acts: a Reply CLI verb each, which the desktop runs; Make default asks Jason's runtime, Keep it its note ---
//
// A link the Reply CLI makes for connecting or reconnecting a sender goes from the desktop straight to the person's
// browser: the card learns only that it was opened, when it stops working and its pending entry. A limit's change, a
// pause, a resume, an unblock and a delete ask the person first in a box of the desktop's own, as do a forced delete, a
// sign-out and a removal; the card can only ask for the act.

/**
 * Which of the cards a dialog or a choice belongs to: the Connect panel's, a chat's, or an account's on the Accounts page.
 */
type Place = string;

type Channel = DesktopReplyChannel;

/** What the card may do next after a refusal offered it: the same ask again, forced. */
type Again = () => Promise<DesktopReplyOpened | DesktopReplyCopied | DesktopReplyDone | DesktopReplyRefusal>;

/** A link act's answer: opened in the browser, copied for the person to hand on, or refused. */
type LinkAnswer = DesktopReplyOpened | DesktopReplyCopied | DesktopReplyRefusal;

interface ActDialog {
    place: Place;
    title: string;
    asking: boolean;
    /** What the card says while the desktop has not answered. */
    waiting: string;
    opened: DesktopReplyOpened | null;
    /** A link the desktop put on the clipboard for the person to hand on; the card never holds the link itself. */
    copied: DesktopReplyCopied | null;
    done: boolean;
    /** The desktop's sentence where a done needs a warning, said under it: a Sign out that Reply did not confirm. */
    warning: string | null;
    refused: DesktopReplyRefusal | null;
    /** The sender the act was on, for a Reconnect a signed-out refusal offers; null for a new one. */
    sender: { channel: Channel; id: string } | null;
    /** The ask the refusal's offer makes: the forced delete; null for none. */
    again: Again | null;
    /** Whether it goes with the sign-in it was asked under, as an act on the account's rows does; Make default's does not. */
    signedIn: boolean;
    /**
     * The account it finished on (`standingOf`): once a read shows another, the panel closes, so nothing it says or offers
     * stands under a change it was not said of. Null while it is asked, until the read its answer asked for is shown, and
     * for a done's warning, which keeps its own rule.
     */
    standing: string | null;
    /** Change team's choice: the login's teams the desktop read, each but the current one a pick; null for none. */
    teams: readonly DesktopLoginTeam[] | null;
}

const actDialog = signal<ActDialog | null>(null);
/** The place whose choices of Connect a mailbox or LinkedIn are open; null when none is. */
const connecting = signal<Place | null>(null);
/** The place whose LinkedIn name field is open; null when none is. */
const naming = signal<Place | null>(null);
/** The mailbox whose daily limit is shown for a change, at its place; null when none is. */
const limiting = signal<{ place: Place; id: string; daily: number | null } | null>(null);
/** Whether a new link is copied to hand on instead of opened here. */
const copying = signal(false);
/** The LinkedIn accounts the CLI said are signed out, by id: Pause and Resume are not offered while that stands. */
const signedOut = signal<readonly string[]>([]);
/**
 * A sign-in's or a key's refusal, said on the card it was asked on while that card draws the account it was said of,
 * until the next act, or a read that shows that account's sign-in changed; null when none is. `read` is the number of
 * reads begun when it was said, and `signIn` the account's sign-in as the first read begun after it showed it, since the
 * act may have signed it in before it was refused.
 */
const cardRefused = signal<{ place: Place; account: string; said: string; read: number; signIn?: string } | null>(null);
/**
 * The card a sign-in or a key runs on, until the read after it is shown, and whether it is a browser's, which waits on the
 * browser and may be cancelled; null when none runs.
 */
const signingIn = signal<{ place: Place; browser: boolean } | null>(null);
/** The card whose sign-in Cancel was asked for, until that sign-in ends; null when none. */
const cancelAsked = signal<Place | null>(null);
/** Moves on at each ask and each close, so an answer that comes after its dialog was closed or replaced is dropped. */
let asked = 0;
/** Where an ask was made: the card and the account it drew then; null once that card went. */
type AskedAt = { place: Place; account: string } | null;
/**
 * The asks the desktop has not answered yet, by their number, each until the page has done what it does with the answer.
 * While one is here every card's acts are off, its dialog closed or not. A card that goes leaves its asks here with no
 * place, so a done's warning whose dialog was closed first opens only on a card still drawn (`ask`).
 */
const waitingAsks = signal<ReadonlyMap<number, AskedAt>>(new Map());

/**
 * What a finished act's panel stands on: the account the card at `place` draws, its sign-in, its login, its team and the
 * change the desktop found of it; null where there is none, or its sign-in could not be read, which shows no change.
 */
function standingOf(place: Place, state: DesktopSetup | null): string | null {
    const view = accountAt(place, state);
    if (view === null || view.authUnread) return null;
    return JSON.stringify([accountKey(view), view.signedIn, view.user, view.team?.id ?? null, view.change]);
}

/** The panel of the ask numbered `mine`, where it is still the one shown, takes the account as it now stands. */
function standAt(mine: number, place: Place): void {
    const shown = actDialog.peek();
    if (mine === asked && shown !== null && !shown.asking && shown.warning === null)
        actDialog.value = { ...shown, standing: standingOf(place, setup.peek()) };
}

/** Puts the ask numbered `each` in `waitingAsks` as asked at `at`, or takes it out where `at` is undefined. */
function waitOn(each: number, at: AskedAt | undefined): void {
    const next = new Map(waitingAsks.peek());
    if (at === undefined) next.delete(each);
    else next.set(each, at);
    waitingAsks.value = next;
}

/** Forgets where the asks of the cards `gone` names were made: they went before the desktop answered. */
function forgetAsks(gone: (place: Place) => boolean): void {
    for (const [each, at] of waitingAsks.peek()) if (at !== null && gone(at.place)) waitOn(each, null);
}

const mailboxProviders: readonly (readonly ['gmail' | 'office365', string])[] = [
    ['gmail', 'Gmail'],
    ['office365', 'Outlook'],
];

const isProvider = (value: unknown): value is 'gmail' | 'office365' =>
    mailboxProviders.some(([each]) => each === value);
const isChannel = (value: unknown): value is Channel => value === 'email' || value === 'linkedin';

function closeDialog(): void {
    asked += 1;
    actDialog.value = null;
}

/**
 * Drops the dialog, the choices, the limit field and the name field a card at `place` has open: called when that card is
 * removed; a tab that is only hidden keeps its open dialog.
 */
export function dropDialogs(place: Place): void {
    if (actDialog.peek()?.place === place) closeDialog();
    if (connecting.peek() === place) connecting.value = null;
    if (naming.peek() === place) naming.value = null;
    if (limiting.peek()?.place === place) limiting.value = null;
    if (cardRefused.peek()?.place === place) cardRefused.value = null;
    forgetAsks((each) => each === place);
}

/** The place whose dialog the card holds open; null when none is. */
export const heldDialog = (): Place | null => actDialog.peek()?.place ?? null;

/** Drops every dialog, choice and field the card has open: what a console that goes away leaves behind. */
export function resetDialogs(): void {
    closeDialog();
    connecting.value = null;
    naming.value = null;
    limiting.value = null;
    signedOut.value = [];
    copying.value = false;
    cardRefused.value = null;
    signingIn.value = null;
    cancelAsked.value = null;
    addingAccount.value = { asking: false, refused: null };
    waitingAsks.value = new Map();
}

/** The card's account, and the sender of it a control names by channel and id, as the last read listed them. */
function listedSender(
    place: unknown,
    channel: unknown,
    id: unknown,
): { view: AccountView; sender: DesktopReplySender } | null {
    const view = typeof place === 'string' ? accountAt(place) : null;
    const sender = view?.senders.find((each) => each.channel === channel && each.id === id);
    return view && sender ? { view, sender } : null;
}

const senderTitle = (sender: DesktopReplySender): string =>
    cap(sender.name || sender.address || (sender.channel === 'linkedin' ? 'the LinkedIn account' : 'the mailbox'));

/** What a link connects, by its channel: a mailbox or a LinkedIn account. */
const linkedSender = (channel: DesktopReplyChannel): string =>
    channel === 'linkedin' ? 'LinkedIn account' : 'mailbox';

/**
 * What an ask holds besides its act: what a refusal may offer next, whether the act goes with the sign-in it was asked
 * under (`ActDialog.signedIn`), and what the card says while the desktop has not answered.
 */
interface AskOptions {
    again?: (refusal: DesktopReplyRefusal) => Again | null;
    signedIn?: boolean;
    waiting?: string;
}

/**
 * Opens a dialog that asks the desktop for one act and says how it ended. A refusal that says the list may have changed
 * reads it again, as does an act done; nothing is ever repeated without the person's click. An answer whose dialog was
 * closed or replaced meanwhile is dropped, but for a done's warning (a Sign out Reply did not confirm), which opens a
 * dialog of its own once the list is read again: on the card it was asked on, where that card is still drawn, draws the
 * account it was asked as and holds no other act still asked.
 */
async function ask(
    place: Place,
    title: string,
    sender: ActDialog['sender'],
    run: () => Promise<
        | DesktopReplyOpened
        | DesktopReplyCopied
        | DesktopReplyDone
        | DesktopReplyRefusal
        | { daily: number | null }
        | DesktopLoginTeams
    >,
    { again = () => null, signedIn = true, waiting = 'Asking Reply…' }: AskOptions = {},
): Promise<void> {
    asked += 1;
    const mine = asked;
    connecting.value = null;
    naming.value = null;
    limiting.value = null;
    cardRefused.value = null;
    actDialog.value = {
        place,
        title,
        asking: true,
        waiting,
        opened: null,
        copied: null,
        done: false,
        warning: null,
        refused: null,
        sender,
        again: null,
        signedIn,
        standing: null,
        teams: null,
    };
    const drawn = accountAt(place);
    waitOn(mine, { place, account: drawn === null ? '' : accountKey(drawn) });
    try {
        let answer:
            | DesktopReplyOpened
            | DesktopReplyCopied
            | DesktopReplyDone
            | DesktopReplyRefusal
            | { daily: number | null }
            | DesktopLoginTeams;
        try {
            answer = await run();
        } catch (error) {
            answer = { refused: messageOf(error), code: null, offer: null, reread: false };
        }
        const warning =
            'done' in answer && typeof answer.warning === 'string' && answer.warning !== '' ? answer.warning : null;
        // A warning outlives a dialog closed before it was said, once the list is read again, where its card is still
        // drawn as the account it was asked as and asks nothing else; a plain Done does not.
        const sayLate = (): void => {
            const owed = waitingAsks.peek().get(mine);
            const view = accountAt(place);
            if (warning === null || !owed || view === null || accountKey(view) !== owed.account) return;
            if (actDialog.value?.asking === true) return;
            asked += 1;
            actDialog.value = {
                place,
                title,
                asking: false,
                waiting,
                opened: null,
                copied: null,
                done: true,
                warning,
                refused: null,
                sender,
                again: null,
                signedIn,
                standing: null,
                teams: null,
            };
        };
        if (mine !== asked || actDialog.value === null) {
            // The dialog went while the act was asked; the list is still read again where the act was done or said to.
            if (warning !== null) {
                await reload();
                sayLate();
            } else if (!('refused' in answer) || answer.reread) void reload();
            return;
        }
        if ('refused' in answer) {
            if (answer.offer === 'reconnect' && sender !== null && !signedOut.value.includes(sender.id))
                signedOut.value = [...signedOut.value, sender.id];
            actDialog.value = {
                ...actDialog.value,
                asking: false,
                refused: answer,
                again: again(answer),
                standing: answer.reread ? null : standingOf(place, setup.peek()),
            };
            if (answer.reread) void reload().then(() => standAt(mine, place));
            return;
        }
        if ('teams' in answer) {
            // Change team's read: its choice shown in the dialog, which goes as a finished panel does if the account
            // changes under it.
            actDialog.value = {
                ...actDialog.value,
                asking: false,
                teams: answer.teams,
                standing: standingOf(place, setup.peek()),
            };
            return;
        }
        if ('daily' in answer) {
            // A limit read: shown in its field for a change, and the dialog that read it closed.
            actDialog.value = null;
            if (sender !== null) {
                typed.set(`limit:${sender.id}`, answer.daily === null ? '' : String(answer.daily));
                limiting.value = { place, id: sender.id, daily: answer.daily };
            }
            return;
        }
        if ('done' in answer) {
            // Said once the accounts are read again, so no card still offers what the act changed under its Done.
            await reload();
            if (mine !== asked || actDialog.value === null) {
                sayLate();
                return;
            }
        } else void reload().then(() => standAt(mine, place));
        actDialog.value = {
            ...actDialog.value,
            asking: false,
            opened: 'opened' in answer ? answer : null,
            copied: 'copied' in answer ? answer : null,
            done: 'done' in answer,
            warning,
            standing: 'done' in answer && warning === null ? standingOf(place, setup.peek()) : null,
        };
    } finally {
        waitOn(mine, undefined);
    }
}

/** A link act: connect or reconnect, copied instead of opened where the person asked so. */
function askLink(
    place: Place,
    title: string,
    sender: ActDialog['sender'],
    run: (how: { copy?: true }) => Promise<LinkAnswer>,
): Promise<void> {
    const copy = copying.value;
    return ask(place, title, sender, () => run(copy ? { copy } : {}));
}

define('connect.copyLinks', (_args, element) => {
    if (element instanceof HTMLInputElement) copying.value = element.checked;
});

defineReal('connect.connectSender', ([place]) => {
    if (typeof place !== 'string') return;
    connecting.value = connecting.value === place ? null : place;
    naming.value = null;
});

define('connect.connectCancel', () => {
    connecting.value = null;
    naming.value = null;
});

defineReal('connect.connectMailbox', ([place, provider]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || !view || !isProvider(provider)) return;
    const name = mailboxProviders.find(([each]) => each === provider)![1];
    void askLink(place, `Connect a ${name} mailbox`, null, (how) =>
        here().desktop.setup.replyConnect('email', { provider, ...how }, ...named(view)),
    );
});

defineReal('connect.nameLinkedIn', ([place]) => {
    if (typeof place === 'string') naming.value = place;
});

defineReal('connect.makeLinkedIn', ([place]) => {
    const name = typedOf('linkedin-name');
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || !view || !name) return;
    const copy = copying.value;
    void ask(place, 'Connect a LinkedIn account', null, async () => {
        const answer = await here().desktop.setup.replyConnect(
            'linkedin',
            { name, ...(copy ? { copy } : {}) },
            ...named(view),
        );
        if (!('refused' in answer)) forget('linkedin-name');
        return answer;
    });
});

defineReal('connect.reconnect', ([place, channel, id]) => {
    const on = listedSender(place, channel, id);
    if (typeof place !== 'string' || !isChannel(channel) || !on) return;
    const { view, sender } = on;
    signedOut.value = signedOut.value.filter((each) => each !== sender.id);
    void askLink(place, `Reconnect ${senderTitle(sender)}`, { channel, id: sender.id }, (how) =>
        here().desktop.setup.replyReconnect(channel, sender.id, how.copy ? how : undefined, ...named(view)),
    );
});

defineReal('connect.pause', ([place, id]) => {
    const on = listedSender(place, 'linkedin', id);
    if (typeof place === 'string' && on)
        void ask(place, `Pause ${senderTitle(on.sender)}`, { channel: 'linkedin', id: on.sender.id }, () =>
            here().desktop.setup.replyPause(on.sender.id, ...named(on.view)),
        );
});

defineReal('connect.resume', ([place, id]) => {
    const on = listedSender(place, 'linkedin', id);
    if (typeof place === 'string' && on)
        void ask(place, `Resume ${senderTitle(on.sender)}`, { channel: 'linkedin', id: on.sender.id }, () =>
            here().desktop.setup.replyResume(on.sender.id, ...named(on.view)),
        );
});

defineReal('connect.unblock', ([place, id]) => {
    const on = listedSender(place, 'email', id);
    if (typeof place === 'string' && on)
        void ask(place, `Unblock ${senderTitle(on.sender)}`, { channel: 'email', id: on.sender.id }, () =>
            here().desktop.setup.replyUnblock(on.sender.id, ...named(on.view)),
        );
});

defineReal('connect.delete', ([place, channel, id]) => {
    const on = listedSender(place, channel, id);
    if (typeof place !== 'string' || !isChannel(channel) || !on) return;
    const { view, sender } = on;
    void ask(
        place,
        `Delete ${senderTitle(sender)}`,
        { channel, id: sender.id },
        () => here().desktop.setup.replyDelete(channel, sender.id, undefined, ...named(view)),
        {
            again: (refusal) =>
                refusal.offer === 'force'
                    ? () => here().desktop.setup.replyDelete(channel, sender.id, { force: true }, ...named(view))
                    : null,
        },
    );
});

defineReal('connect.limits', ([place, id]) => {
    const on = listedSender(place, 'email', id);
    if (typeof place !== 'string' || !on) return;
    if (limiting.value?.place === place && limiting.value.id === on.sender.id) {
        limiting.value = null;
        return;
    }
    void ask(place, `Daily limit of ${senderTitle(on.sender)}`, { channel: 'email', id: on.sender.id }, () =>
        here().desktop.setup.replyLimits(on.sender.id, undefined, ...named(on.view)),
    );
});

defineReal('connect.setLimit', ([place, id]) => {
    const on = listedSender(place, 'email', id);
    const text = typedOf(`limit:${typeof id === 'string' ? id : ''}`);
    if (typeof place !== 'string' || !on || !/^\d{1,10}$/.test(text)) return;
    void ask(place, `Daily limit of ${senderTitle(on.sender)}`, { channel: 'email', id: on.sender.id }, () =>
        here()
            .desktop.setup.replyLimits(on.sender.id, Number(text), ...named(on.view))
            .then((answer) => ('refused' in answer ? answer : { done: true as const })),
    );
});

defineReal('connect.again', () => {
    const shown = actDialog.value;
    if (shown?.again != null) void ask(shown.place, shown.title, shown.sender, shown.again);
});

// A team for an account whose sign-in belongs to several and whose profile pins none: one the desktop offered, pinned on
// the profile in the Reply CLI with no question, since nothing is lost by it; the card reads as that team after.
defineReal('connect.chooseTeam', ([place, teamId]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || view?.ref == null || !choosesTeam()) return;
    if (typeof teamId !== 'string' || !(view.teams ?? []).some((team) => team.id === teamId)) return;
    const ref = view.ref;
    void ask(place, 'Choose a team', null, () => here().desktop.setup.chooseTeam(ref, teamId));
});

// Make default, offered only while Jason has no default, and said on the card as it ended. It asks Jason's runtime, never
// Reply, so meanwhile the card says the default is being made.
defineReal('connect.makeDefault', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || view?.ref == null || !makesDefault()) return;
    const ref = view.ref;
    void ask(place, 'Make default', null, () => here().desktop.setup.makeDefault(ref), {
        signedIn: false,
        waiting: 'Making it the default…',
    });
});

// Sign out and Remove, said on the card as they ended. Each asks the person in the desktop's own box first, so meanwhile the
// card says what it waits on.
defineReal('connect.signOut', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || view?.ref == null || !signsOut()) return;
    const ref = view.ref;
    void ask(place, 'Sign out', null, () => here().desktop.setup.signOut(ref), {
        signedIn: false,
        waiting: 'Signing it out…',
    });
});

defineReal('connect.removeAccount', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || view?.ref == null || !removesAccount()) return;
    const ref = view.ref;
    void ask(place, 'Remove', null, () => here().desktop.setup.removeAccount(ref), {
        signedIn: false,
        waiting: 'Removing it…',
    });
});

// Change team: the login's teams read into the card's dialog, then the one picked pinned and noted as the account's, so no
// change is said; the card's Team row names it once the accounts are read again.
defineReal('connect.changeTeam', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || view?.ref == null || !changesTeam()) return;
    const ref = view.ref;
    void ask(place, 'Change team', null, () => here().desktop.setup.changeTeam(ref), { waiting: 'Reading its teams…' });
});

defineReal('connect.pickTeam', ([place, teamId]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    const offered = actDialog.peek()?.teams ?? [];
    if (typeof place !== 'string' || view?.ref == null || !changesTeam()) return;
    if (typeof teamId !== 'string' || !offered.some((team) => team.id === teamId && !team.current)) return;
    const ref = view.ref;
    void ask(place, 'Change team', null, () => here().desktop.setup.changeTeam(ref, teamId), {
        waiting: 'Changing its team…',
    });
});

// Keep it: the account as it now is becomes the one the desktop's note keeps, and the card no longer says the change.
defineReal('connect.keepChange', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (typeof place !== 'string' || view?.ref == null || !keepsChange()) return;
    const ref = view.ref;
    void ask(place, 'Keep it', null, () => here().desktop.setup.keepChange(ref), { waiting: 'Keeping it…' });
});

/** Where the name of a new Reply account is kept until the desktop takes it. */
const accountNameField = 'reply-account-name';

/** Add Reply account's ask: whether one is going, and what the desktop refused the last one with, said under its field. */
const addingAccount = signal<{ asking: boolean; refused: string | null }>({ asking: false, refused: null });

// Add Reply account: the name typed, trimmed, asked of the desktop, an empty one too, which it refuses as it refuses every
// name it does not take; its card is the next read's, and a refusal is said under the field, which keeps the name.
defineReal('connect.addReplyAccount', () => {
    const name = typedOf(accountNameField);
    if (!addsAccount() || addingAccount.value.asking) return;
    addingAccount.value = { asking: true, refused: null };
    void here()
        .desktop.setup.addAccount(name)
        .catch((error: unknown): DesktopReplyRefusal => ({
            refused: messageOf(error),
            code: null,
            offer: null,
            reread: false,
        }))
        .then((answer) => {
            if ('refused' in answer) {
                addingAccount.value = { asking: false, refused: answer.refused };
                if (answer.reread) void reload();
                return;
            }
            forget(accountNameField);
            addingAccount.value = { asking: false, refused: null };
            void reload();
        });
});

define('connect.closeLink', () => closeDialog());
define('connect.checkNow', () => void reload());

// What a card holds open goes with the sign-in it was asked under, and with the card: Make default's dialog stays while
// the account is drawn, signed in or not. A finished act's panel goes once the account changes under it: its sign-in, its
// login, its team or a change the desktop found; a done's warning keeps its own rule.
effect(() => {
    const state = setup.value;
    if (state === null) return;
    const gone = (place: Place) => accountAt(place, state) === null;
    const signedOutAt = (place: Place) => !(accountAt(place, state)?.signedIn ?? false);
    const shown = actDialog.peek();
    const movedUnder = (open: ActDialog): boolean => {
        const now = open.standing === null ? null : standingOf(open.place, state);
        return now !== null && now !== open.standing;
    };
    if (shown !== null && (gone(shown.place) || (shown.signedIn && signedOutAt(shown.place)) || movedUnder(shown)))
        closeDialog();
    if (connecting.peek() !== null && signedOutAt(connecting.peek()!)) connecting.value = null;
    if (naming.peek() !== null && signedOutAt(naming.peek()!)) naming.value = null;
    if (limiting.peek() !== null && signedOutAt(limiting.peek()!.place)) limiting.value = null;
    const refused = cardRefused.peek();
    if (refused === null) return;
    const view = accountAt(refused.place, state);
    if (view === null || accountKey(view) !== refused.account) cardRefused.value = null;
    else if (shownRead > refused.read) {
        const signIn = signInOf(view);
        if (signIn === null) return;
        if (refused.signIn === undefined) cardRefused.value = { ...refused, signIn };
        else if (refused.signIn !== signIn) cardRefused.value = null;
    }
});

/** A moment Reply wrote, as a person reads it: `2026-11-19 04:59 UTC`; null for one that is not a moment. */
function momentOf(text: string | null): string | null {
    if (text === null) return null;
    const at = new Date(/(?:Z|[+-]\d{2}:\d{2})$/.test(text) ? text : `${text}Z`);
    return Number.isNaN(at.getTime()) ? null : `${at.toISOString().slice(0, 16).replace('T', ' ')} UTC`;
}

const offers: Record<NonNullable<DesktopReplyRefusal['offer']>, string> = {
    force: 'Delete anyway…',
    reconnect: 'Reconnect',
};

/**
 * Change team's choice: what a pick does, then the login's teams, each by its name and the organization it belongs to in
 * brackets where Reply named one, the current one marked and the others offered.
 */
function changeTeamView(teams: readonly DesktopLoginTeam[], place: Place, busy: Html | null): Html {
    return html`<div class="change-team">
        <div class="setrow change-team-why">
            Campaigns sending through this Reply account will send in the team you pick from now on, except those whose
            route names a team of its own, which keep sending in that team.
        </div>
        ${teams.map((team) => {
            // An organization not read is said as that, never as none.
            const org =
                team.org === undefined ? undefined : team.org === null || team.org.name === '' ? null : team.org.name;
            return html`<div class="setrow change-team-row">
                <div class="grow">
                    ${team.name === '' ? 'A team with no name' : html`<strong>${team.name}</strong>`}${
                        org === undefined
                            ? html` <span class="meta">(its organization could not be read)</span>`
                            : org === null
                              ? null
                              : html` (<strong>${org}</strong>)`
                    }
                </div>
                ${
                    team.current
                        ? html`<span class="pillc green">Current</span>`
                        : html`<button class="btn sm" type="button" ${busy} ${act('connect.pickTeam', place, team.id)}>
                              Choose
                          </button>`
                }
            </div>`;
        })}
    </div>`;
}

function dialogView(shown: ActDialog, busy: Html | null): Html {
    const opened = shown.opened;
    const until = momentOf(opened?.expiresAt ?? null);
    const offer = shown.refused?.offer ?? null;
    return html`<div class="note act-dialog" role="dialog" aria-label="${shown.title}">
        <b>${shown.title}</b>
        ${shown.asking ? html`<div class="meta" role="status"><span class="spin"></span>${shown.waiting}</div>` : null}
        ${shown.refused !== null ? html`<div class="note am" role="alert">${shown.refused.refused}</div>` : null}
        ${
            offer === 'reconnect' && shown.sender !== null
                ? html`<div class="setrow">
                      <button
                          class="btn sm"
                          type="button"
                          ${busy}
                          ${act('connect.reconnect', shown.place, shown.sender.channel, shown.sender.id)}
                      >
                          ${offers.reconnect}
                      </button>
                  </div>`
                : offer !== null && shown.again !== null
                  ? html`<div class="setrow">
                        <button class="btn sm" type="button" ${busy} ${act('connect.again')}>${offers[offer]}</button>
                    </div>`
                  : null
        }
        ${
            opened !== null
                ? html`<div class="meta" role="status">The link opened in your browser.</div>
                      <p class="meta link-note">
                          It connects one ${linkedSender(opened.channel)} until ${until ?? 'it expires'}.
                      </p>
                      <div class="setrow">
                          <div class="grow meta">
                              The ${linkedSender(opened.channel)} appears in the list when the sign-in there is
                              finished.
                          </div>
                          <button class="btn sm" type="button" ${act('connect.checkNow')}>Check now</button>
                      </div>`
                : null
        }
        ${
            shown.copied !== null
                ? html`<div class="meta" role="status">The link was copied.</div>
                      <p class="meta link-note">
                          Hand it to whoever owns the ${linkedSender(shown.copied.channel)}: it connects one
                          ${linkedSender(shown.copied.channel)} to this Reply account until
                          ${momentOf(shown.copied.expiresAt) ?? 'it expires'}, so send it to no one else.
                      </p>
                      <div class="setrow">
                          <div class="grow meta">
                              The ${linkedSender(shown.copied.channel)} appears in the list when they finish.
                          </div>
                          <button class="btn sm" type="button" ${act('connect.checkNow')}>Check now</button>
                      </div>`
                : null
        }
        ${shown.teams === null ? null : changeTeamView(shown.teams, shown.place, busy)}
        ${shown.done ? html`<div class="meta" role="status">Done.</div>` : null}
        ${shown.warning !== null ? html`<div class="note am" role="note">${shown.warning}</div>` : null}
        <div class="setrow"><button class="btn sm" type="button" ${act('connect.closeLink')}>Close</button></div>
    </div>`;
}

/** Connect a mailbox or LinkedIn's choices: Gmail and Outlook where email is not absent, LinkedIn where it is not, and Cancel. */
function senderChoices(view: AccountView, place: Place, busy: Html | null): Html {
    const absent = view.absent;
    return html`<div class="setrow connect-sender">
            ${
                absent.includes('email')
                    ? null
                    : mailboxProviders.map(
                          ([provider, name]) =>
                              html`<button
                                  class="btn sm"
                                  type="button"
                                  ${busy}
                                  ${act('connect.connectMailbox', place, provider)}
                              >
                                  ${name}
                              </button>`,
                      )
            }
            ${
                absent.includes('linkedin')
                    ? null
                    : html`<button class="btn sm" type="button" ${busy} ${act('connect.nameLinkedIn', place)}>
                          LinkedIn
                      </button>`
            }
            <button class="btn sm" type="button" ${act('connect.connectCancel')}>Cancel</button>
        </div>
        ${
            naming.value === place
                ? html`<div class="setrow">
                      ${field('linkedin-name', 'Name for the LinkedIn account', 'text')}
                      <button class="btn sm" type="button" ${busy} ${act('connect.makeLinkedIn', place)}>
                          Make the link
                      </button>
                  </div>`
                : null
        }`;
}

/** The acts a sender's row offers, by its channel and state; Pause and Resume not while it is signed out. */
function rowActs(sender: DesktopReplySender, place: Place, busy: Html | null): Html[] {
    const button = (label: string, name: string, ...args: string[]) =>
        html`<button class="btn sm" type="button" ${busy} ${act(name, place, ...args)}>${label}</button>`;
    const acts: Html[] = [];
    if (needsReconnect(sender)) acts.push(button('Reconnect', 'connect.reconnect', sender.channel, sender.id));
    if (sender.channel === 'email') {
        acts.push(button('Limits', 'connect.limits', sender.id), button('Unblock', 'connect.unblock', sender.id));
    } else if (
        sender.channel === 'linkedin' &&
        sender.status !== 'cookieInvalid' &&
        !signedOut.value.includes(sender.id)
    ) {
        // Reply's one call flips the state, so Pause is offered only from enabled and Resume only from disabled; a
        // LinkedIn account at its daily limit is on and offers neither.
        if (sender.status === 'disabled') acts.push(button('Resume', 'connect.resume', sender.id));
        else if (sender.status === 'enabled') acts.push(button('Pause', 'connect.pause', sender.id));
    }
    if (sender.channel === 'email' || sender.channel === 'linkedin')
        acts.push(button('Delete', 'connect.delete', sender.channel, sender.id));
    return acts;
}

/** A mailbox's daily limit, open for a change: the field, and Set, which the desktop asks the person about first. */
function limitView(sender: DesktopReplySender, place: Place, busy: Html | null): Html | null {
    const open = limiting.value;
    if (open === null || open.place !== place || open.id !== sender.id) return null;
    return html`<div class="setrow acct-limit">
        <div class="grow meta">Emails a day${open.daily === null ? '' : `, now ${open.daily}`}:</div>
        ${field(`limit:${sender.id}`, 'Daily limit', 'text')}
        <button class="btn sm" type="button" ${busy} ${act('connect.setLimit', place, sender.id)}>Set</button>
    </div>`;
}

function pendingView(row: DesktopReplyPending): Html {
    const until = momentOf(row.expiresAt);
    return html`<div class="setrow acct-pending">
        <div class="grow">
            <strong
                >${cap(row.name || (row.kind === 'reconnect' ? 'A reconnect' : `A new ${linkedSender(row.channel)}`))}</strong
            >
            <span class="meta"
                >${row.expired ? 'Its link expired' : until ? `Link valid until ${until}` : 'Waiting to be finished'}</span
            >
        </div>
        <span class="pillc ${row.expired ? 'gray' : 'amber'}">${row.expired ? 'Expired' : 'Waiting'}</span>
    </div>`;
}

/** How many reads of the setup are going, and when the last one began. */
let reading = 0;
let lastRead = Number.NEGATIVE_INFINITY;
/** How many reads have begun, and which of them gave the state the page shows. */
let begun = 0;
let shownRead = 0;
/** Whether the error the page says is a read's that failed, which the next read that succeeds takes away; an act's stays. */
let readSaid = false;

/** The window taking the focus back reads again no more often than this. */
const focusReadSpacingMs = 30_000;

export async function reload(): Promise<void> {
    reading += 1;
    lastRead = Date.now();
    begun += 1;
    const read = begun;
    try {
        const status = await here().desktop.setup.status();
        // A read that began before the one shown answers last: what it read is older, and is dropped.
        if (read < shownRead) return;
        shownRead = read;
        setup.value = { ...status, hosts: withModels(status.hosts) };
        setupReadFailed.value = false;
        if (readSaid) setupError.value = null;
        readSaid = false;
    } catch (error) {
        if (read < shownRead) return;
        setupError.value = messageOf(error);
        setupReadFailed.value = true;
        readSaid = true;
    } finally {
        reading -= 1;
    }
}

/** The window took the focus back: read again, unless a read is going or the last began under thirty seconds ago. */
export function reloadOnFocus(): void {
    if (reading > 0 || Date.now() - lastRead < focusReadSpacingMs) return;
    void reload();
}

define('connect.check', () => void reload());

/**
 * Runs an act, with its busy line. Its refusal is said on the card at `place` of the account it was asked as where it has
 * one (a sign-in, a key), else in the error line of the section or panel the act is on. Such an act drops the dialog that
 * card holds, so what it says of an earlier act never stands under a new sign-in.
 */
async function doing(
    what: string,
    run: () => Promise<void>,
    card: { place: Place; view: AccountView; browser?: boolean } | null = null,
): Promise<void> {
    if (setupBusy.value !== null) return;
    setupBusy.value = what;
    setupError.value = null;
    readSaid = false;
    cardRefused.value = null;
    if (card !== null) {
        signingIn.value = { place: card.place, browser: card.browser === true };
        if (actDialog.peek()?.place === card.place) closeDialog();
    }
    try {
        try {
            await run();
        } catch (error) {
            if (card === null) setupError.value = messageOf(error);
            else
                cardRefused.value = {
                    place: card.place,
                    account: accountKey(card.view),
                    said: messageOf(error),
                    read: begun,
                };
        } finally {
            setupBusy.value = null;
        }
        await reload();
    } finally {
        if (card !== null && signingIn.peek()?.place === card.place) {
            signingIn.value = null;
            cancelAsked.value = null;
        }
    }
}

/** What is typed under `key`, trimmed. It stays typed until the desktop accepts the act, so a refusal is corrected. */
const typedOf = (key: string): string => (typed.get(key) ?? '').trim();

/** Forgets what was typed under `keys`, once the desktop has accepted what it was typed for. */
function forget(...keys: string[]): void {
    for (const key of keys) typed.delete(key);
}

define('connect.type', (args, element) => {
    if (typeof args[0] === 'string' && element instanceof HTMLInputElement) typed.set(args[0], element.value);
});

define('connect.install', ([program]) => {
    // The Reply CLI is the Reply account's program: placing or updating it is off in the demo, an AI's program is not.
    if (inDemo() && program === setup.value?.reply.cli.install) return;
    if (typeof program === 'string')
        void doing(`Installing ${program}…`, () => here().desktop.setup.installProgram(program));
});

// A sign-in is the card's account's: the desktop makes its profile in the Reply CLI where only a route names it, and makes
// it the default where none is set.
defineReal('connect.reply', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    if (view)
        void doing('Signing in to Reply…', () => here().desktop.setup.connectReply(...named(view)), {
            place: place as Place,
            view,
            browser: true,
        });
});

// Cancel: the browser's sign-in running on the card stopped by the desktop; the sign-in then ends as it says, and the card
// is read again.
defineReal('connect.cancelSignIn', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    const running = signingIn.peek();
    if (typeof place !== 'string' || view?.ref == null || running?.place !== place || !running.browser) return;
    if (!cancelsSignIn() || cancelAsked.peek() === place) return;
    cancelAsked.value = place;
    // A cancel the desktop refused, the sign-in past its wait by then, offers Cancel again while the card still signs in.
    const offerAgain = () => {
        if (cancelAsked.peek() === place) cancelAsked.value = null;
    };
    void here()
        .desktop.setup.cancelSignIn(view.ref)
        .then((answer) => ('refused' in answer ? offerAgain() : undefined), offerAgain);
});

/** Where a card's typed key is kept until the desktop takes it: one per card. */
const keyField = (place: Place): string => `reply:${place}`;

defineReal('connect.replyKey', ([place]) => {
    const view = typeof place === 'string' ? accountAt(place) : null;
    const key = typeof place === 'string' ? typedOf(keyField(place)) : '';
    if (view && key)
        void doing(
            'Connecting Reply with the key…',
            async () => {
                await here().desktop.setup.connectReplyWithKey(key, ...named(view));
                forget(keyField(place as string));
            },
            { place: place as Place, view },
        );
});

define('connect.providerKey', ([provider, remove]) => {
    if (typeof provider !== 'string') return;
    const key = remove === true ? '' : typedOf(`provider:${provider}`);
    if (key || remove === true)
        void doing(remove === true ? 'Removing the key…' : 'Saving the key…', async () => {
            await here().desktop.setup.setProviderKey(provider, key);
            forget(`provider:${provider}`);
        });
});

defineReal('connect.plugin', ([id]) => {
    const plugin = setup.value?.plugins.find((each) => each.id === id);
    if (!plugin) return;
    const keys = ['token', 'target', 'server'].map((name) => `plugin:${plugin.id}:${name}`);
    const [token, target, typedServer] = keys.map(typedOf);
    const server = plugin.serverLabel ? typedServer : '';
    // A blank field is left out, which keeps what the file holds; removing a server is a button of its own.
    const values = { ...(token ? { token } : {}), ...(target ? { target } : {}), ...(server ? { server } : {}) };
    if (Object.keys(values).length === 0) return;
    void doing(`Configuring ${plugin.label}…`, async () => {
        await here().desktop.setup.configurePlugin(plugin.id, values);
        forget(...keys);
    });
});

defineReal('connect.pluginServerClear', ([id]) => {
    const plugin = setup.value?.plugins.find((each) => each.id === id);
    if (plugin?.serverLabel)
        void doing(`Configuring ${plugin.label}…`, () =>
            here().desktop.setup.configurePlugin(plugin.id, { server: '' }),
        );
});

define('connect.disconnect', ([id]) => {
    if (typeof id === 'string') confirming.value = id;
});

define('connect.disconnectCancel', () => {
    confirming.value = null;
});

defineReal('connect.disconnectConfirm', ([id]) => {
    const plugin = setup.value?.plugins.find((each) => each.id === id);
    confirming.value = null;
    if (plugin) void doing(`Disconnecting ${plugin.label}…`, () => here().desktop.setup.disconnectPlugin(plugin.id));
});

// Reload is the configure call with no values: it writes nothing, has the runtime read its plugins again, and reads
// them back. The reload is the installation's, so any of the plugins names it.
define('connect.reload', () => {
    const first = setup.value?.plugins[0];
    if (first) void doing('Reading the settings again…', () => here().desktop.setup.configurePlugin(first.id, {}));
});

const field = (key: string, label: string, kind: 'text' | 'password'): Html =>
    html`<input
        class="inp"
        type="${kind}"
        autocomplete="off"
        aria-label="${label}"
        placeholder="${label}"
        value="${typed.get(key) ?? ''}"
        data-input="connect.type"
        ${argsOf(key)}
    />`;

const secret = (key: string, label: string): Html => field(key, label, 'password');

/** A desktop sentence with each command it names, between backticks, drawn as code. */
const withCode = (sentence: string): Html[] =>
    sentence.split('`').map((part, at) => (at % 2 ? html`<code>${part}</code>` : html`${part}`));

/** How many of a host's own MCP servers its line names before it counts the rest. */
const ownServersShown = 5;

/**
 * The one line under Claude Code or Codex naming the person's own MCP servers, as the desktop read them from that
 * program's own settings: the first five in the file's order, then how many more, and where they work: in the chat in
 * Full access, the one mode whose turns load the person's own configuration on either program, and when Jason is opened
 * in that program from Open in. Nothing for a host with none, a host not found, or a file the desktop could not read.
 * The names are the person's own text, drawn as text and nothing else.
 */
export function ownServersLine(host: DesktopHost): string | null {
    const names = Array.isArray(host.ownServers) ? host.ownServers : [];
    if (host.kind !== 'program' || !host.found || names.length === 0) return null;
    const first = names.slice(0, ownServersShown).join(', ');
    const more = names.length - ownServersShown;
    return t('connect.ownServers', {
        names: more > 0 ? t('connect.ownServers.more', { names: first, count: String(more) }) : first,
        host: host.label,
    });
}

/**
 * The one line under the program the agents' roles run on by default, where the chat can use it — it drives the chat, is
 * found here and is at its version floor: the host and the profile's name, as the desktop read them from the
 * installation's settings and the runtime. Nothing for any other host.
 */
export function runsRolesLine(host: DesktopHost): string | null {
    if (
        host.kind !== 'program' ||
        !host.found ||
        !host.drivesChat ||
        host.belowFloor !== null ||
        typeof host.runsRoles !== 'string'
    )
        return null;
    return t('connect.runsRoles', { host: host.label, profile: host.runsRoles });
}

/**
 * Whether a host is drawn as a card of its own: found here, or carrying a sentence about its version. Every other host is
 * named on the one line of the hosts not found.
 */
export const hostRow = (host: DesktopHost): boolean => host.found || host.belowFloor !== null;

/**
 * Whether a program is the one in use: the one the agents' roles run on by default, the fact its runs-roles line says.
 * At most one program answers it, since the default profile is on one program.
 */
export const inUse = (host: DesktopHost): boolean => runsRolesLine(host) !== null;

/**
 * Whether a program's card offers Use: a program found here that could carry "In use" — it drives the chat and is at its
 * version floor, as the runs-roles line needs — and does not carry it now. Never a key provider, which runs no role.
 */
export const usable = (host: DesktopHost): boolean =>
    host.kind === 'program' && host.found && host.drivesChat && host.belowFloor === null && !inUse(host);

/** The program a person last put the agents' roles on with Use, while the page is open; null before any. */
const used = signal<string | null>(null);

/**
 * The line a program's card says after a person's Use, while the card reads that program in use again: what the act did
 * not change. What it changed, that the roles run on this program, is the runs-roles line the card already draws, since
 * In use and that line are one fact, so it is never said twice.
 */
export function usedLine(host: DesktopHost): string | null {
    return used.value === host.id && inUse(host) ? t('connect.used') : null;
}

define('connect.use', ([id]) => {
    if (typeof id !== 'string') return;
    const host = setup.value?.hosts.find((each) => each.id === id);
    if (host === undefined || !usable(host)) return;
    used.value = null;
    void doing(t('connect.using', { host: host.label }), async () => {
        await here().desktop.setup.useProgram(id);
        used.value = id;
    });
});

/** A program found here: a card, its name, its version as its state and "In use" on one line, its notes under it. */
function program(host: DesktopHost, busy: Html | null): Html {
    const sentence = signInSentence(host);
    const own = ownServersLine(host);
    const roles = runsRolesLine(host);
    const after = usedLine(host);
    const state = host.found ? (host.version ?? 'Found') : 'Not found';
    const tone = host.belowFloor !== null ? 'amber' : host.found ? 'green' : 'gray';
    const how = host.belowFloor !== null || sentence !== null || own !== null || roles !== null || after !== null;
    return html`<div class="setrow host-row host-card">
        <div class="grow">
            <div class="row-hd">
                <b>${host.label}</b> <span class="pillc ${tone} host-state">${state}</span>
                ${inUse(host) ? html`<span class="pillc green in-use">In use</span>` : null}
                ${
                    usable(host)
                        ? html`<button class="btn sm use-program" type="button" ${busy} ${act('connect.use', host.id)}>
                              Use
                          </button>`
                        : null
                }
                ${
                    !host.found && host.install
                        ? html`<button class="btn sm" type="button" ${busy} ${act('connect.install', host.install)}>
                              Install
                          </button>`
                        : null
                }
            </div>
            ${
                host.found
                    ? html`<div class="host-does">
                          ${host.drivesChat ? 'Drives the chat' : 'Runs campaign work, not the chat yet'}
                      </div>`
                    : null
            }
            ${
                how
                    ? html`<div class="host-how">
                          ${host.belowFloor !== null ? html`<div class="meta">${withCode(host.belowFloor)}</div>` : null}
                          ${sentence ? html`<div class="meta sign-in">${withCode(sentence)}</div>` : null}
                          ${own !== null ? html`<div class="meta own-servers">${own}</div>` : null}
                          ${roles !== null ? html`<div class="meta runs-roles">${roles}</div>` : null}
                          ${after !== null ? html`<div class="meta used-program" role="status">${after}</div>` : null}
                      </div>`
                    : null
            }
        </div>
    </div>`;
}

/**
 * The hosts not found, on one quiet line that names them: those that can be installed first, each followed by its own
 * Install button, then the others.
 */
function notFound(hosts: readonly DesktopHost[], busy: Html | null): Html | null {
    if (hosts.length === 0) return null;
    const ordered = [...hosts.filter((each) => each.install), ...hosts.filter((each) => !each.install)];
    return html`<div class="meta hosts-absent">
        <span>Not found</span>:
        ${ordered.map(
            (host, at) =>
                html`${at > 0 ? html`<span class="sep">·</span>` : null}<span class="absent-host"
                        >${host.label}${
                            host.install
                                ? html` <button
                                      class="btn sm"
                                      type="button"
                                      ${busy}
                                      ${act('connect.install', host.install)}
                                  >
                                      Install
                                  </button>`
                                : null
                        }</span
                    >`,
        )}
    </div>`;
}

/** The key provider the person picked in the panel; null until they pick one. */
const chosenProvider = signal<string | null>(null);

define('connect.provider', (_args, element) => {
    if (!(element instanceof HTMLSelectElement)) return;
    // A key typed and not saved is not kept behind the person's back under the provider they leave.
    for (const key of [...typed.keys()]) if (key.startsWith('provider:')) typed.delete(key);
    chosenProvider.value = element.value;
});

/** The provider the panel shows: the one picked, else the first with no key, else the first. */
export function shownProvider(providers: readonly DesktopHost[], picked: string | null): DesktopHost | undefined {
    return providers.find((each) => each.id === picked) ?? providers.find((each) => !each.found) ?? providers[0];
}

/**
 * The key providers whose key is set, as one row of what is on this computer: "Model keys" and each such provider as a
 * pill; nothing when none is.
 */
function keysSet(providers: readonly DesktopHost[]): Html | null {
    const set = providers.filter((each) => each.found);
    if (set.length === 0) return null;
    return html`<div class="setrow host-card keys-set">
        <div class="row-hd">
            <b>Model keys</b>
            ${set.map((each) => html`<span class="pillc green key-held">${each.label}</span>`)}
        </div>
    </div>`;
}

/**
 * The model keys as one panel: a Provider select over the key providers, each with a key saying so; under it, for the
 * provider shown, the API key field and Save key when it has no key, or Key set and Remove the key when it has one.
 */
function keyPanel(providers: readonly DesktopHost[], busy: Html | null): Html | null {
    const shown = shownProvider(providers, chosenProvider.value);
    if (!shown) return null;
    const key = `provider:${shown.id}`;
    return html`<div class="key-panel">
        <div class="key-hd">
            <b>Model keys</b>
            <span class="meta">Run through Claude Code; kept in the system keychain.</span>
        </div>
        <label class="key-fld">
            <span>Provider</span>
            <select class="inp" aria-label="Provider" data-change="connect.provider">
                ${providers.map(
                    (each) =>
                        html`<option value="${each.id}" ${each.id === shown.id ? html`selected` : null}>
                            ${each.label}${each.found ? ' · key set' : ''}
                        </option>`,
                )}
            </select>
        </label>
        ${
            shown.found
                ? html`<div class="key-act" data-id="${shown.id}">
                      <span class="pillc green key-state">Key set</span>
                      <button class="btn sm" type="button" ${busy} ${act('connect.providerKey', shown.id, true)}>
                          Remove the key
                      </button>
                  </div>`
                : html`<label class="key-fld">
                          <span>API key</span>
                          <input
                              class="inp"
                              type="password"
                              autocomplete="off"
                              aria-label="API key"
                              placeholder="Enter your API key"
                              value="${typed.get(key) ?? ''}"
                              data-input="connect.type"
                              ${argsOf(key)}
                          />
                      </label>
                      <div class="key-act" data-id="${shown.id}">
                          <button class="btn p sm" type="button" ${busy} ${act('connect.providerKey', shown.id)}>
                              Save key
                          </button>
                      </div>`
        }
    </div>`;
}

/**
 * Check again, as an icon: named Check again, or by what it reads where another icon beside it reads something else, with
 * a hint saying what it reads, shown while the pointer is over it or the keyboard's focus is on it. It only reads, so no
 * act being asked turns it off.
 */
const checkAgain = (hint: string, name = 'Check again'): Html =>
    html`<button class="btn sm check-again" type="button" aria-label="${name}" ${act('connect.check')}>
        ${svg('refresh', 14)}<span class="check-again-hint" aria-hidden="true">${hint}</span>
    </button>`;

/** The Reply accounts' one Check again, at the top of the Reply section and of the one card outside the Accounts page. */
const checkAccounts = (): Html => checkAgain('Reads the Reply accounts again.');

/** What Reply is, as the head of the Reply section and of the one card drawn outside the Accounts page. */
const replyHead = (): Html =>
    html`<div class="reply-name"><b>Reply</b> <span class="pillc green">Recommended</span></div>
        <p class="meta reply-why">
            Reply.io is the service Jason sends through. You connect your Gmail, Outlook or other mailbox and your
            LinkedIn account to it, and Jason sends from them once you approve.
        </p>`;

/**
 * The Reply CLI's state, only where there is something to say: not found and Install, or what to install where npm is
 * missing too; what came of the update at the start; a version not read, with its own Check again; below the minimum and
 * Update.
 */
function cliLines(reply: DesktopSetup['reply'], real: Html | null): Html {
    const below = typeof reply.belowMinimum === 'string' ? reply.belowMinimum : null;
    const notRead = listOf(reply.notRead);
    const missing = reply.cli.found
        ? null
        : reply.cli.install
          ? html`<span class="meta">The Reply CLI was not found.</span>
                <button class="btn sm" type="button" ${real} ${act('connect.install', reply.cli.install)}>
                    Install
                </button>`
          : // Nothing installs it from here where npm is missing too: what to install, and from where, is said instead.
            html`<div class="meta">
                The Reply CLI was not found. It is a Node.js program installed with npm, and npm was not found on this
                computer. Install Node.js from nodejs.org, which brings npm, then quit Jason and open it again: this
                card will offer to install the Reply CLI.
            </div>`;
    // What came of the update the desktop made at its start: its own sentence, and npm's words in it, as text.
    const startUpdate = typeof reply.startUpdate === 'string' ? reply.startUpdate : null;
    return html`${missing === null ? null : html`<div class="setrow"><div class="grow">${missing}</div></div>`}
    ${startUpdate === null ? null : html`<div class="setrow start-update" role="note"><div class="grow meta">${startUpdate}</div></div>`}
    ${
        reply.cli.found && notRead.includes('version')
            ? html`<div class="setrow version-unread">
                  <div class="grow meta">The Reply CLI’s version could not be read.</div>
                  ${checkAgain('Reads the Reply CLI’s version again.', 'Check the Reply CLI’s version again')}
              </div>`
            : reply.cli.found && below !== null
              ? html`<div class="setrow below-minimum">
                    <div class="grow meta">${below}</div>
                    ${
                        reply.cli.install
                            ? html`<button
                                  class="btn sm"
                                  type="button"
                                  ${real}
                                  ${act('connect.install', reply.cli.install)}
                              >
                                  Update
                              </button>`
                            : null
                    }
                </div>`
              : null
    }`;
}

/** Whether any Reply account is signed in, as the last read found them. */
const anySignedIn = (state: DesktopSetup): boolean =>
    accountsSent(state) && state.accounts!.accounts.some((each) => each.signedIn);

/**
 * Whether the first card says that its first sign-in makes it the account campaigns send through: while no account is the
 * default and none is signed in, as a first sign-in on a card makes that account the default by itself.
 */
const firstSignInHint = (state: DesktopSetup): boolean =>
    accountsSent(state) && state.accounts!.noDefault && !anySignedIn(state);

/**
 * What of the accounts as a whole the desktop could not read, said as that and never as a state; and, where the routes
 * were read and name no default while accounts are signed in, that one of them is to be made the default: on the one
 * card outside Accounts, its own account where it `offers` Make default, else one on Accounts (with none signed in, the
 * first card says what its first sign-in does instead): from a desktop of this version alone.
 */
function accountsLines(state: DesktopSetup, one: boolean, offers = false): Html | null {
    if (!accountsSent(state)) return null;
    const notRead = listOf(state.accounts!.notRead);
    return html`${
        notRead.includes('profiles')
            ? html`<div class="setrow accounts-unread">
                  <div class="grow">The Reply accounts could not be read.</div>
              </div>`
            : null
    }
    ${notRead.includes('routes') ? html`<div class="setrow meta default-unread">Which Reply account is the default could not be read.</div>` : null}
    ${
        state.accounts!.noDefault && anySignedIn(state)
            ? html`<div class="setrow meta no-default" role="note">
                  ${
                      !one
                          ? 'Campaigns have no Reply account to send through yet. Make one of these the default.'
                          : offers
                            ? 'Campaigns have no Reply account to send through yet. Make it the default.'
                            : 'Campaigns have no Reply account to send through yet: make one the default on Accounts.'
                  }
              </div>`
            : null
    }`;
}

/** Where what the card does not do is managed. */
const manageInReply = (): Html =>
    html`<div class="setrow">
        <div class="grow meta">
            Other mailboxes (SMTP/IMAP), signatures and a LinkedIn account’s limits are set in Reply.
            <a href="${replyAccountsAddress}" target="_blank" rel="noreferrer"
                >Manage mailboxes and LinkedIn accounts in Reply</a
            >
        </div>
    </div>`;

/** A channel as a mark names it. */
const channelWords = (channel: string): string => (channel === 'linkedin' ? 'LinkedIn' : cap(channel));

/**
 * The work of Jason's operations as the hint of Used for other work names it; an operation not here is "other work". A
 * channel's work (`servedBy`) is its channel's mark instead, so it has no words here.
 */
const workWords: Readonly<Record<string, string>> = {
    'campaign.get': 'running campaigns',
    'campaign.create': 'running campaigns',
    'campaign.pause': 'running campaigns',
    'campaign.activate': 'running campaigns',
    'list_membership.add': 'adding people to campaigns',
    'campaign.enroll': 'adding people to campaigns',
    'enrollment.list': 'adding people to campaigns',
    'enrollment.stop': 'adding people to campaigns',
    'engagement.summarize': 'reading campaign statistics',
    'conversation.list': 'reading replies',
    'conversation.get': 'reading replies',
    'conversation.classify': 'reading replies',
    'conversation.close': 'reading replies',
    'conversation.reopen': 'reading replies',
    'optout.record': 'recording opt-outs',
    'contact.update': 'updating and deleting contacts',
    'contact.delete': 'updating and deleting contacts',
    'schedule.list': 'reading sending schedules',
    'message.status': 'checking and cancelling sent messages',
    'message.cancel': 'checking and cancelling sent messages',
    'audience.preview': 'finding people',
    'audience.search': 'finding people',
    'audience.search_status': 'finding people',
    'audience.search_cancel': 'finding people',
    'audience.filter_values': 'finding people',
    'audience.availability': 'finding people',
};

/**
 * The operations whose work belongs to one channel by its nature, though their route names none: each folds into that
 * channel's mark.
 */
const channelOfWork: Readonly<Record<string, string>> = { 'social_invitation.send': 'linkedin' };

/**
 * The operations a route may name a channel of (their document's `route_channel_argument`): a route of theirs that names
 * none is the work of each channel no route of that operation's own channel takes.
 */
const channelRouted: ReadonlySet<string> = new Set(['message.send', 'conversation.reply', 'sender.list']);

/** Every global route to Reply of one operation's own channel, as `<operation> <channel>`, whichever account it names. */
const channelRoutes = (state: DesktopSetup): ReadonlySet<string> =>
    new Set(
        accountsSent(state)
            ? state.accounts!.accounts.flatMap((account) =>
                  account.defaultFor.flatMap((mark) =>
                      mark.kind === 'channel' ? [`${mark.operation} ${mark.channel}`] : [],
                  ),
              )
            : [],
    );

/**
 * The channels a route that names the account serves: its own channel; the channel its work belongs to by its nature;
 * for a route of a channel's work that names none, each channel no route of that operation's own channel takes. Null
 * for a route of other work.
 */
function servedBy(mark: DesktopDefaultFor, taken: ReadonlySet<string>): string[] | null {
    if (mark.kind === 'channel') return [mark.channel];
    if (Object.hasOwn(channelOfWork, mark.operation)) return [channelOfWork[mark.operation]!];
    if (channelRouted.has(mark.operation))
        return channels.map(([channel]) => channel).filter((channel) => !taken.has(`${mark.operation} ${channel}`));
    return null;
}

/** Words in one sentence: "a", "a and b", "a, b and c". */
const listed = (each: readonly string[]): string =>
    each.length < 2 ? (each[0] ?? '') : `${each.slice(0, -1).join(', ')} and ${each.at(-1)!}`;

/** A mark of a card, and the sentence that says it. */
interface Mark {
    words: string;
    hint: string;
}

/**
 * The marks of the global routes that name the account, at most one a channel, in plain words: the default route as
 * "Used for campaigns"; every route of one channel's work, by the channels it serves (`servedBy`), whatever its
 * operations, as one "Used for email" or "Used for LinkedIn", email first; every route of other work as one "Used for
 * other work", whose hint names that work in words, but on the default's card, which carries that work already. `taken`
 * holds every route of an operation's own channel (`channelRoutes`). No operation's name is shown.
 */
function marksOf(view: AccountView, taken: ReadonlySet<string>): Mark[] {
    const agents = 'Agents with no route of their own';
    const marks: Mark[] = view.isDefault
        ? [{ words: 'Used for campaigns', hint: `${agents} send through this Reply account.` }]
        : [];
    const routed = view.defaultFor.flatMap((mark) => servedBy(mark, taken) ?? []);
    const ordered = [...new Set([...channels.map(([channel]) => channel), ...routed])].filter((channel) =>
        routed.includes(channel),
    );
    for (const channel of ordered)
        marks.push({
            words: `Used for ${channelWords(channel)}`,
            hint: `${agents} use this Reply account for ${channelWords(channel)}.`,
        });
    const work = view.isDefault
        ? []
        : view.defaultFor.flatMap((mark) =>
              servedBy(mark, taken) === null
                  ? [Object.hasOwn(workWords, mark.operation) ? workWords[mark.operation]! : 'other work']
                  : [],
          );
    if (work.length > 0) {
        const named = [...new Set(work)].sort((a, b) => Number(a === 'other work') - Number(b === 'other work'));
        marks.push({ words: 'Used for other work', hint: `${agents} use this Reply account for ${listed(named)}.` });
    }
    return marks;
}

/**
 * A mark as the card draws it: its words, and its sentence as a hint shown while the pointer is over the mark or the
 * keyboard's focus is on it, and read by a screen reader with the mark's name, never a browser's title.
 */
const markView = (mark: Mark): Html =>
    html`<span class="pillc green acct-mark" role="img" tabindex="0" aria-label="${mark.words}: ${mark.hint}"
        >${mark.words}<span class="acct-mark-hint" aria-hidden="true">${mark.hint}</span></span
    >`;

/** What a card's account is, or what it waits for: its one status, said at the right of its head. */
type AccountStatus = 'ready' | 'team' | 'answer' | 'out' | 'signing' | 'unread';

const statusWords: Record<AccountStatus, readonly [string, Tone]> = {
    ready: ['Ready', 'green'],
    team: ['Choose a team', 'amber'],
    answer: ['Your answer needed', 'amber'],
    out: ['Not signed in', 'gray'],
    signing: ['Signing in…', 'blue'],
    unread: ['Could not be read', 'red'],
};

/**
 * A card's status, from what the page knows of its account. While a sign-in runs on the card it is signing in; a sign-in
 * that could not be read cannot be said; one not signed in is that; a change of its sign-in waits for an answer, but one
 * whose new login could not be read cannot be said, and a sign-in in several teams waits for a pick; a sign-in bound to a
 * team is ready, whatever of its lists could not be read, and one bound to none with nothing to choose, its teams or its
 * login not read or its pin not written, cannot be said either. A desktop of an earlier version binds no team: its one
 * account is ready once signed in.
 */
function statusOf(view: AccountView, place: Place): AccountStatus {
    if (signingIn.value?.place === place) return 'signing';
    if (view.authUnread) return 'unread';
    if (!view.signedIn) return 'out';
    if (view.change !== null && keepsChange()) return view.change === 'unknown' ? 'unread' : 'answer';
    if (view.teams !== null && choosesTeam()) return 'team';
    return view.ref === null || view.team !== null ? 'ready' : 'unread';
}

/** Whether a card of this status offers Make default: ready, where the desktop has it and the routes name no default. */
const offersDefault = (state: DesktopSetup, status: AccountStatus): boolean =>
    status === 'ready' && state.accounts?.noDefault === true && makesDefault();

/**
 * An account's head: "Reply account" and its name exactly as the Reply CLI has it, the mark of a profile not on
 * production, the marks of the global routes that name it, then at its right its one status, in the same place on every
 * card. An earlier desktop's account has no name.
 */
export function accountHead(state: DesktopSetup, view: AccountView, place: Place): Html {
    const [words, tone] = statusWords[statusOf(view, place)];
    return html`<div class="acct-head">
        <span class="acct-title"
            >Reply account${view.ref === null ? null : html` “<span class="acct-name">${view.ref.name}</span>”`}</span
        >${elsewhereMark(view)} ${marksOf(view, channelRoutes(state)).map((mark) => html` ${markView(mark)}`)}
        <span class="pillc ${tone} acct-status">${words}</span>
    </div>`;
}

/**
 * The mark beside an account's name where its profile points at another Reply than production: the hint says so and
 * gives the API address, shown while the pointer is over the mark or the keyboard's focus is on it, and read by a screen
 * reader as the mark's name. None on production.
 */
function elsewhereMark(view: AccountView): Html | null {
    if (view.nonProductionApi === null) return null;
    const hint = `Not Reply’s production: ${view.nonProductionApi}`;
    return html`<span class="acct-elsewhere" role="img" tabindex="0" aria-label="${hint}"
        >${svg('att', 14)}<span class="acct-elsewhere-hint" aria-hidden="true">${hint}</span></span
    >`;
}

/**
 * The teams of a sign-in that belongs to more than one, in place of its account's senders, where the profile pins none
 * and Reply would not list it without one: each by its name, or as one Reply gives none, with Choose. Where the profile
 * still pins one of them after Keep it, that its campaigns still send in that one until a team is chosen.
 */
function teamChoice(
    teams: readonly DesktopReplyTeam[],
    pinned: DesktopReplyTeam | null,
    place: Place,
    asks: Html | null,
): Html {
    return html`<div class="acct-group acct-teams">
        <div class="setrow acct-teams-why">
            This sign-in belongs to more than one Reply team. Choose the one this Reply account works in.
        </div>
        ${
            pinned === null
                ? null
                : html`<div class="setrow acct-teams-pinned">
                      <div class="grow">
                          Until you choose one, campaigns sending through this Reply account still send in
                          ${pinnedWords(pinned)}, except those whose route names a team of its own.
                      </div>
                  </div>`
        }
        ${teams.map(
            (team) =>
                html`<div class="setrow acct-team">
                    <div class="grow">
                        ${team.name === '' ? 'A team with no name' : html`<strong>${team.name}</strong>`}
                    </div>
                    <button class="btn p sm" type="button" ${asks} ${act('connect.chooseTeam', place, team.id)}>
                        Choose
                    </button>
                </div>`,
        )}
    </div>`;
}

/**
 * An account's body: its sign-in as rows, or who it was last and the notice of a change; the teams to choose from; the acts
 * on the account as a whole and the key for a sign-in; its senders (its mailboxes and LinkedIn accounts) with their acts,
 * what of them could not be read, its Connect a mailbox or LinkedIn, and the dialog an act on it opened.
 */
function accountBody(state: DesktopSetup, view: AccountView, busy: Html | null, place: Place, first: boolean): Html {
    const reply = state.reply;
    const shown = actDialog.value?.place === place ? actDialog.value : null;
    // Below the Reply CLI the acts need, the card offers no act: only a desktop of an earlier version draws an account then.
    // While a change of its sign-in is not answered, nothing is done in the account: no act on a sender, no connect.
    const offering = view.signedIn && usableCli(reply) && view.change === null;
    // A sign-in in several teams, its profile pinning none: the teams to choose from, in place of its senders and acts.
    const choosing = view.signedIn && view.teams !== null && choosesTeam();
    // Every act is off while one is being asked for.
    const asks = asking(busy);
    const shownRefusal = cardRefused.value;
    const refused =
        shownRefusal?.place === place && shownRefusal.account === accountKey(view) ? shownRefusal.said : null;
    const acts = accountActs(state, view, place, asks, statusOf(view, place));
    return html`${signInView(view)} ${noteView(view, place, asks)}
    ${
        first && firstSignInHint(state)
            ? html`<div class="setrow meta acct-first" role="note">
                  The first Reply account you sign in is the one campaigns send through.
              </div>`
            : null
    }
    ${choosing ? teamChoice(view.teams!, view.pinned, place, asks) : null}
    ${acts.length > 0 ? html`<div class="setrow acct-acts">${acts}</div>` : null}
    ${
        view.signedIn || view.authUnread
            ? null
            : html`<div class="reply-key">
                      ${secret(keyField(place), 'Or paste a Reply API key')}
                      <button class="btn" type="button" ${asks} ${act('connect.replyKey', place)}>Use key</button>
                  </div>
                  <div class="meta reply-key-why">For a Reply account the browser sign-in does not reach.</div>`
    }
    ${refused === null ? null : html`<div class="note am" role="alert">${refused}</div>`}
    ${(choosing ? [] : grouped(view.senders, view.pending)).map(
        ([, heading, members, waiting]) =>
            html`<div class="acct-group">
                <div class="setrow meta acct-hd">${heading}</div>
                ${members.map((sender) => {
                    const [words, tone] = stateOf(sender);
                    return html`<div class="setrow acct">
                            <div class="grow">
                                <strong>${sender.name}</strong> <span class="meta">${sender.address}</span>
                            </div>
                            <span class="pillc ${tone}">${words}</span>
                            ${offering ? rowActs(sender, place, asks) : null}
                        </div>
                        ${offering ? limitView(sender, place, asks) : null}`;
                })}
                ${waiting.map((row) => pendingView(row))}
                ${
                    waiting.length > 0
                        ? html`<div class="setrow meta acct-pending-hint">
                              A link here is not shown again: connect the mailbox or LinkedIn account again to make a
                              new link.
                          </div>`
                        : null
                }
            </div>`,
    )}
    ${(choosing ? [] : unlisted(view)).map((line) => html`<div class="setrow meta acct-none">${line}</div>`)}
    ${
        offering && !choosing
            ? html`<div class="setrow">
                      <div class="grow meta">
                          Mailboxes and LinkedIn accounts are read again when this window takes the focus back.
                      </div>
                      <button class="btn sm" type="button" ${asks} ${act('connect.connectSender', place)}>
                          Connect a mailbox or LinkedIn
                      </button>
                  </div>
                  <label class="setrow meta link-copy">
                      <input type="checkbox" data-change="connect.copyLinks" ${copying.value ? html`checked` : null} />
                      Copy a new link to hand on to whoever owns the mailbox or LinkedIn account, instead of opening it
                      here
                  </label>
                  ${connecting.value === place ? senderChoices(view, place, asks) : null}`
            : null
    }
    ${shown !== null ? dialogView(shown, asks) : null}`;
}

/**
 * The acts on the card's account as a whole, in a row of their own under its sign-in: Sign in with Reply while it is not
 * signed in, Sign out once it is, but where the notice of a change offers it, Remove where the Reply CLI holds its profile,
 * it is not the Reply CLI's own `default` and no route that names no profile follows it, and Make default on a ready card
 * where the desktop has it and the routes were read and name no default at all, since a card's first sign-in makes it the
 * default by itself; each only where the desktop has it.
 */
function accountActs(
    state: DesktopSetup,
    view: AccountView,
    place: Place,
    real: Html | null,
    status: AccountStatus,
): Html[] {
    // While a browser's sign-in runs on the card, Cancel takes Sign in with Reply's place, the one act left on.
    const running = signingIn.value;
    const cancelling = running?.place === place && running.browser && cancelsSignIn();
    const signIn = cancelling
        ? html`<button
              class="btn p"
              type="button"
              ${cancelAsked.value === place ? html`disabled` : null}
              ${act('connect.cancelSignIn', place)}
          >
              Cancel
          </button>`
        : signInButton(view, place, real);
    const acts = signIn === null ? [] : [signIn];
    if (view.ref === null) return acts;
    if (view.signedIn && signsOut() && (view.change === null || !keepsChange()))
        acts.push(html`<button class="btn" type="button" ${real} ${act('connect.signOut', place)}>Sign out</button>`);
    if (view.held && !view.followed && view.ref.name !== 'default' && removesAccount())
        acts.push(
            html`<button class="btn" type="button" ${real} ${act('connect.removeAccount', place)}>Remove</button>`,
        );
    if (status === 'ready' && view.changesTeam && changesTeam())
        acts.push(
            html`<button class="btn" type="button" ${real} ${act('connect.changeTeam', place)}>Change team</button>`,
        );
    if (offersDefault(state, status))
        acts.push(
            html`<button class="btn" type="button" ${real} ${act('connect.makeDefault', place)}>Make default</button>`,
        );
    return acts;
}

/** Add Reply account, where the accounts were read: a name asked, and the desktop's refusal of it under the field. */
function addAccountView(state: DesktopSetup, real: Html | null): Html | null {
    if (
        !addsAccount() ||
        !accountsSent(state) ||
        listOf(state.accounts!.notRead).includes('profiles') ||
        !usableCli(state.reply)
    )
        return null;
    const { asking, refused } = addingAccount.value;
    return html`<div class="reply-add">
        <div class="setrow">
            ${field(accountNameField, 'Name for a new Reply account', 'text')}
            <button class="btn sm" type="button" ${asking ? html`disabled` : real} ${act('connect.addReplyAccount')}>
                Add Reply account
            </button>
        </div>
        ${refused === null ? null : html`<div class="note am" role="alert">${refused}</div>`}
    </div>`;
}

/**
 * "Sign in with Reply" for the card's account, its first act, only while it is not signed in, since another login is
 * another Reply account; none where its sign-in could not be read, which a sign-in would replace unseen.
 */
const signInButton = (view: AccountView, place: Place, real: Html | null): Html | null =>
    view.signedIn || view.authUnread
        ? null
        : html`<button class="btn p" type="button" ${real} ${act('connect.reply', place)}>Sign in with Reply</button>`;

/**
 * The one Reply card drawn outside the Accounts page, on the Connect panel and in a chat: what Reply is, the Reply CLI's
 * state and what of the accounts could not be read, then the default account, or the profile `default` where no Reply
 * account is the default, as its card on the Accounts page draws it; none where Jason's routes could not be read. With
 * the busy line and the error where `notes`.
 */
function replyCard(
    state: DesktopSetup,
    busy: Html | null,
    label?: string,
    place: Place = 'connect',
    notes = false,
): Html {
    const view = defaultAccount(state);
    const real = realBusy(busy);
    const failure = setupError.value;
    return html`<div class="card reply-card" ${label ? html`role="region" aria-label="${label}"` : null}>
        <div class="bd">
            <div class="reply-top">
                <div class="grow">${replyHead()}</div>
                ${checkAccounts()}
            </div>
            ${notInDemo()}
            ${notes && setupBusy.value ? html`<div class="note" role="status"><span class="spin"></span>${setupBusy.value}</div>` : null}
            ${notes && failure ? html`<div class="note am" role="alert">${failure}</div>` : null}
            ${cliLines(state.reply, real)}
            ${accountsLines(state, true, view !== null && offersDefault(state, statusOf(view, place)))}
            ${view === null ? null : html`${accountHead(state, view, place)}${accountBody(state, view, busy, place, true)}`}
            ${manageInReply()}
        </div>
    </div>`;
}

/** The Accounts page's Reply section: what Reply is, the CLI's state, what of the accounts could not be read. */
function replySection(state: DesktopSetup, busy: Html | null): Html {
    const failure = setupError.value;
    return html`<div class="card reply-card reply-section" role="region" aria-label="Reply">
        <div class="bd">
            <div class="reply-top">
                <div class="grow">${replyHead()}</div>
                ${checkAccounts()}
            </div>
            ${notInDemo()}
            ${setupBusy.value ? html`<div class="note" role="status"><span class="spin"></span>${setupBusy.value}</div>` : null}
            ${failure ? html`<div class="note am" role="alert">${failure}</div>` : null}
            ${cliLines(state.reply, realBusy(busy))} ${accountsLines(state, false)}
            ${addAccountView(state, realBusy(busy))} ${manageInReply()}
        </div>
    </div>`;
}

/** One account's card on the Accounts page, at a place of its own. */
function accountCard(state: DesktopSetup, view: AccountView, busy: Html | null, first: boolean): Html {
    const place = accountPlace(view);
    const label = view.ref === null ? 'Reply account' : `Reply account ${view.ref.name}`;
    return html`<div class="card reply-card reply-account" role="region" aria-label="${label}">
        <div class="bd">${accountHead(state, view, place)} ${accountBody(state, view, busy, place, first)}</div>
    </div>`;
}

function runtimeWords(plugin: DesktopPlugin): string {
    if (plugin.runtime === null) return 'The runtime has not read it.';
    if (!plugin.runtime.valid) return 'The runtime does not take its package or configuration as they stand.';
    const grants = plugin.runtime.grants === 1 ? '1 grant' : `${plugin.runtime.grants} grants`;
    return `The runtime reads it as valid, with ${grants}.`;
}

function plugin(each: DesktopPlugin, busyReal: Html | null, refused: boolean): Html {
    const busy = realBusy(busyReal);
    return html`<div class="setrow plugin" data-id="${each.id}">
        <div class="grow">
            <b>${each.label}</b> <span class="meta">${each.description}</span>
            <div class="meta">
                ${runtimeWords(each)}
                ${each.binding === false ? html` It has no binding yet: set its ${each.target.label.toLowerCase()}.` : null}
            </div>
            ${each.note ? html`<div class="meta">${each.note}</div>` : null}
        </div>
        ${
            each.configured
                ? html`<span class="pillc green">Configured</span>`
                : html`<span class="pillc gray">Not configured</span>`
        }
        ${
            refused
                ? null
                : html`${field(`plugin:${each.id}:target`, each.target.label, 'text')}
                      ${each.serverLabel ? field(`plugin:${each.id}:server`, each.serverLabel, 'text') : null}
                      ${each.tokenLabel ? secret(`plugin:${each.id}:token`, each.tokenLabel) : null}
                      ${
                          each.serverLabel
                              ? html`<button
                                    class="btn sm"
                                    type="button"
                                    ${busy}
                                    ${act('connect.pluginServerClear', each.id)}
                                >
                                    Use the public server
                                </button>`
                              : null
                      }
                      <button class="btn sm" type="button" ${busy} ${act('connect.plugin', each.id)}>Configure</button>
                      ${disconnect(each, busy)}`
        }
    </div>`;
}

/**
 * Disconnect, on a configured notification plugin only: the forwarder (the plugin with no binding) has none, since
 * without its receiver it would fail every journal line it is still granted. It asks once before the desktop acts.
 */
function disconnect(each: DesktopPlugin, busy: Html | null): Html | null {
    if (each.binding === null || !each.configured) return null;
    if (confirming.value !== each.id)
        return html`<button class="btn sm" type="button" ${busy} ${act('connect.disconnect', each.id)}>
            Disconnect
        </button>`;
    return html`<div class="note am" role="alertdialog" aria-label="Disconnect ${each.label}">
        Disconnect ${each.label}? Every value under its configuration in the settings file and its notification target
        are removed. Jason stops sending notifications there. The plugin stays installed.
        <button class="btn sm" type="button" ${busy} ${act('connect.disconnectConfirm', each.id)}>
            Disconnect ${each.label}
        </button>
        <button class="btn sm" type="button" ${act('connect.disconnectCancel')}>Cancel</button>
    </div>`;
}

function plugins(state: DesktopSetup, busy: Html | null): Html {
    const refused = state.settingsRefused !== null;
    return html`<div class="card">
        <div class="hd">
            <b>Plugins</b>
            <span class="meta">Where Jason tells you something waits, and where the journal goes.</span>
        </div>
        <div class="bd">
            ${notInDemo()}
            ${
                refused
                    ? html`<div class="note am" role="alert">
                          ${state.settingsRefused} Edit it by hand, then press Reload.
                          <button class="btn sm" type="button" ${busy} ${act('connect.reload')}>Reload</button>
                      </div>`
                    : null
            }
            ${state.plugins.map((each) => plugin(each, busy, refused))}
        </div>
    </div>`;
}

/** Chats whose Reply card the person dismissed, by conversation id; kept for this window only. */
export const replyDismissed = signal<readonly string[]>([]);

/** The AI card alone, for a screen that needs an AI before it goes on: the hosts, found or not, and what they ask. */
export function aiCardView(): Html {
    const state = setup.value;
    const busy = setupBusy.value;
    const failure = setupError.value;
    const disabled = busy === null ? null : html`disabled`;
    return html`<div class="card" role="region" aria-label="Connect an AI">
        <div class="hd"><b>AI</b></div>
        <div class="bd">
            ${busy ? html`<div class="note" role="status"><span class="spin"></span>${busy}</div>` : null}
            ${failure ? html`<div class="note am" role="alert">${failure}</div>` : null}
            ${
                state
                    ? state.hosts.filter((each) => each.kind === 'program').map((each) => program(each, disabled))
                    : failure
                      ? null
                      : html`<div class="empty">Reading what is set up…</div>`
            }
        </div>
    </div>`;
}

/** The place of a chat's Reply card: its own, so a link asked in one chat never shows in another. */
export const chatPlace = (chatId: string): Place => `chat:${chatId}`;

const chatCards = new Map<string, () => Html>();

/**
 * The Reply card alone, for the moment a chat's work needs a way to send: one view per chat, the same each time it is
 * asked for, so a region painting it is painted once. It draws the default account, as the Connect panel does.
 */
export function replyCardFor(chatId: string): () => Html {
    let view = chatCards.get(chatId);
    if (view === undefined) {
        view = () => {
            const state = setup.value;
            if (!state) return html``;
            return replyCard(
                state,
                setupBusy.value === null ? null : html`disabled`,
                'Connect Reply',
                chatPlace(chatId),
                true,
            );
        };
        chatCards.set(chatId, view);
    }
    return view;
}

/** The Accounts page's place, and the prefix of each of its cards' places. */
export const accountsPlace: Place = 'accounts';

/**
 * The Accounts page's Reply accounts: the Reply section, then one card per account, the default first, each at a place of
 * its own. One function, so the region painting it is painted once.
 */
export function accountsReplyView(): Html {
    const state = setup.value;
    if (!state) {
        const failure = setupError.value;
        return failure
            ? html`<div class="note am" role="alert">${failure}</div>`
            : html`<div class="empty">Reading what is set up…</div>`;
    }
    const busy = setupBusy.value === null ? null : html`disabled`;
    return html`<div class="reply-accounts" role="region" aria-label="Reply accounts">
        ${replySection(state, busy)} ${accountViews(state).map((view, at) => accountCard(state, view, busy, at === 0))}
    </div>`;
}

/** The Accounts page stopped painting its cards: a dialog or a choice one of them held open is dropped. */
export function accountsReplyGone(): void {
    const ours = (place: Place | null | undefined) =>
        place === accountsPlace || (place ?? '').startsWith(`${accountsPlace}:`);
    if (ours(actDialog.peek()?.place)) closeDialog();
    if (ours(connecting.peek())) connecting.value = null;
    if (ours(naming.peek())) naming.value = null;
    if (ours(limiting.peek()?.place)) limiting.value = null;
    if (ours(cardRefused.peek()?.place)) cardRefused.value = null;
    forgetAsks(ours);
    addingAccount.value = { ...addingAccount.peek(), refused: null };
}

/**
 * The AI card, what Connect and Settings' Models hold for the AI, in two groups. What is on this computer: each program
 * found, a card, the one in use marked, then the key providers whose key is set, in one row. Under it, in a panel of its
 * own, what can be added or changed: the programs not found, with Install where it can be done, and the model keys' panel.
 */
function aiCards(
    programs: readonly DesktopHost[],
    providers: readonly DesktopHost[],
    disabled: Html | null,
    heading = true,
): Html {
    const found = programs.filter(hostRow);
    const set = keysSet(providers);
    const absent = notFound(
        programs.filter((each) => !hostRow(each)),
        disabled,
    );
    const keys = keyPanel(providers, disabled);
    return html`<div class="card ai-card">
        ${heading ? html`<div class="hd"><b>AI</b></div>` : null}
        <div class="bd">
            ${
                found.length > 0 || set !== null
                    ? html`<div class="ai-here">
                          <div class="group-label">On this computer</div>
                          ${found.map((each) => program(each, disabled))}${set}
                      </div>`
                    : null
            }
            ${
                absent !== null || keys !== null
                    ? html`<div class="ai-add">
                          <div class="group-label">Add or change</div>
                          ${absent}${keys}
                      </div>`
                    : null
            }
        </div>
    </div>`;
}

/**
 * The AI hosts and the model keys alone, for Settings' Models section: the same cards, with the same acts, that Connect
 * draws, read from the same `setup.status()` answer, without the card's own "AI" heading: the section says "Models".
 * Connect keeps them as well, with the heading.
 */
export function modelsView(): Html {
    const state = setup.value;
    const busy = setupBusy.value;
    const failure = setupError.value;
    const disabled = busy === null ? null : html`disabled`;
    return html`${busy ? html`<div class="note" role="status"><span class="spin"></span>${busy}</div>` : null}
    ${failure ? html`<div class="note am" role="alert">${failure}</div>` : null}
    ${
        state
            ? aiCards(
                  state.hosts.filter((each) => each.kind === 'program'),
                  state.hosts.filter((each) => each.kind === 'provider'),
                  disabled,
                  false,
              )
            : failure
              ? null
              : html`<div class="empty">Reading what is set up…</div>`
    }`;
}

export function connectView(): Html {
    const state = setup.value;
    const busy = setupBusy.value;
    const failure = setupError.value;
    const disabled = busy === null ? null : html`disabled`;
    const header = html`<div class="ph">
        <div>
            <h1>Connect</h1>
            <p>The AI that does the work, and the services it works through.</p>
        </div>
    </div>`;
    if (!state)
        return html`<div class="panel-body">
            ${header}${failure ? html`<div class="note am" role="alert">${failure}</div>` : html`<div class="empty">Reading what is set up…</div>`}
        </div>`;
    const programs = state.hosts.filter((each) => each.kind === 'program');
    const providers = state.hosts.filter((each) => each.kind === 'provider');
    return html`<div class="panel-body">
        ${header} ${busy ? html`<div class="note" role="status"><span class="spin"></span>${busy}</div>` : null}
        ${failure ? html`<div class="note am" role="alert">${failure}</div>` : null}
        ${aiCards(programs, providers, disabled)} ${replyCard(state, disabled)}
        ${state.plugins.length ? plugins(state, disabled) : null}
        <div class="meta versions">
            Jason Desktop ${state.bundleVersion} · runtime ${state.runtimeVersion ?? 'not running'}
        </div>
        ${state.versionsDiffer === null ? null : html`<div class="meta versions-differ">${state.versionsDiffer}</div>`}
    </div>`;
}
