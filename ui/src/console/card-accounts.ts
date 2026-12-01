import type { Plugin, RouteResolution, Routes } from '../api/types';
import { pluginLabel } from './unavailable-model';
import type { DesktopReplySender, DesktopSetup } from '../platform/desktop';
import { channelOf, isReady, replyReadyStatus, statusWord } from './accounts-words';
import { act, define } from './actions';
import { cardAt, cardHead, drawn, frame, type Said, saidOf, saidView, startRead } from './card-frame';
import { placeOf, planChannels, type AccountsCard, type PlanChannel } from './cards';
import type { Chat } from './chat-model';
import {
    accountHead,
    accountsSent,
    accountViews,
    pinnedWords,
    signInView,
    signInWords,
    type AccountView,
} from './connect';
import { html, type Html } from './html';
import { svg } from './icons';
import { here } from './state';

// The accounts card the chat's AI asks for. Its one member is the AI's list of the Reply accounts to show, by type and
// name; everything it shows is read by the shared frame's rule (when it is the conversation's last card that reads, and
// again on its Refresh), from two readers, each in its own part, neither under a caption. Reply's part is the desktop's
// read of the accounts now (`setup.status()`, the read the Accounts page draws), one block for each account shown, headed
// and signed in by the Accounts page's own head and rows, with its marks and its status and none of its acts: the accounts
// named, in their order; with none named, the conversation's own, the accounts its
// agent's sends go through on each channel as the runtime resolves them, or the default account where it is about no
// agent. The runtime's part, under it, is the plugin those sends go to (the global routes' where there is no agent) and
// its state as `plugin.list` answers it, said only where something is wrong: a plugin not listed, not said to send or not
// valid, a route that could not be read, and each channel no route sends. The card follows neither the journal nor the
// desktop's changes, and acts on nothing: its buttons are Refresh and Open Accounts.

/** What one reader answered: its value, or what it said when it did not. */
type Part<T> = { ok: true; value: T } | { ok: false; said: Said };

/** A plugin as the card names it: its id, the name its manifest gives (null when none), and its state. */
type Listed = Plugin & { name?: string | null };

/** Where an agent's sends on one channel go: the route the runtime resolves, or null where no route sends them. */
interface Sending {
    channel: PlanChannel;
    route: Part<RouteResolution | null>;
}

/** The card's read: the desktop's, and the runtime's, of the agent's sends on each channel or of the global routes. */
interface AccountsRead {
    setup: Part<DesktopSetup>;
    /** In an agent's chat, each channel's sends; null in any other. */
    sending: Sending[] | null;
    /** In any other chat, the global routes; null in an agent's. */
    routes: Part<Routes> | null;
    plugins: Part<Listed[]>;
}

const answered = <T>(value: T): Part<T> => ({ ok: true, value });
const failed = (error: unknown): Part<never> => ({ ok: false, said: saidOf(error) });

/** `plugin.list` answers its plugins under `plugins`; only the list is read. */
function listed(answer: unknown): Listed[] {
    const list = (answer as { plugins?: unknown }).plugins;
    return Array.isArray(list) ? (list as Listed[]) : [];
}

/** Where a send on `channel` goes for the agent, as the claim reads it; a route nowhere is an answer, not a failure. */
const resolveSending = (campaignId: string, channel: PlanChannel): Promise<Sending> =>
    here()
        .api.call<RouteResolution>('route.resolve', { campaign_id: campaignId, operation: 'message.send', channel })
        .then(
            (route): Sending => ({ channel, route: answered(route) }),
            (error: unknown): Sending => {
                const said = saidOf(error);
                return { channel, route: said.code === 'no_route' ? answered(null) : { ok: false, said } };
            },
        );

/** The card's reads, together, for the agent the chat is about or none; a refusal is said in its part and nothing throws. */
async function readAccounts(campaignId: string | null): Promise<AccountsRead> {
    const { api, desktop } = here();
    // A desktop that throws rather than refuses is a read that failed, like one that refuses.
    const setup: Promise<Part<DesktopSetup>> = new Promise<DesktopSetup>((resolve) =>
        resolve(desktop.setup.status()),
    ).then(answered, failed);
    const [setupPart, sending, routes, plugins] = await Promise.all([
        setup,
        campaignId === null ? null : Promise.all(planChannels.map((channel) => resolveSending(campaignId, channel))),
        campaignId === null ? api.call<Routes>('route.list').then(answered, failed) : null,
        api.call<unknown>('plugin.list').then((answer) => answered(listed(answer)), failed),
    ]);
    return { setup: setupPart, sending, routes, plugins };
}

/** The agent a card in this chat is about: the chat's own in an agent's chat, else none. */
const agentOf = (chat: Pick<Chat, 'main' | 'campaignId'>): string | null =>
    placeOf(chat) === 'agent' ? chat.campaignId : null;

define('card.accounts', ([chatId, index]) => {
    const at = cardAt(chatId, index, 'accounts');
    if (at !== null) startRead(at.chat.id, index as number, at.now, () => readAccounts(agentOf(at.chat)));
});

define('card.accounts.open', () => {
    here().dock.page({ screen: 'accounts' });
});

/** What an agent sends on a channel, as a sentence of the card names it: its email, its LinkedIn messages. */
const sendsWords: Readonly<Record<PlanChannel, string>> = { email: 'email', linkedin: 'LinkedIn messages' };
const sendsOf = (channels: readonly PlanChannel[]): string => channels.map((each) => sendsWords[each]).join(' and ');

/** Whether the runtime lists a plugin as one that performs `message.send`. */
const sendsMessages = (plugin: Listed | undefined): boolean =>
    Array.isArray(plugin?.operations) && plugin.operations.includes('message.send');

function senderRow(sender: DesktopReplySender): Html {
    const glyph = sender.channel === 'email' ? 'mail' : sender.channel === 'linkedin' ? 'linkedin' : null;
    return html`<tr>
        <td>
            ${sender.name === '' ? null : html`<div class="acct-name">${sender.name}</div>`}
            <div class="${sender.name === '' ? 'acct-name' : 'acct-sub'}">${sender.address}</div>
        </td>
        <td>
            <span class="acct-chan">${glyph === null ? null : svg(glyph, 14)}${channelOf(sender.channel)}</span>
        </td>
        <td>
            <span class="acct-chip ${isReady(sender.status, replyReadyStatus) ? 'ready' : ''}"
                >${statusWord(sender.status)}</span
            >
        </td>
    </tr>`;
}

const note = (words: Html | string): Html => html`<div class="meta card-note">${words}</div>`;
// `card-warn` is what the chat's sheet spaces: no rule there may restyle the harness's shared `ask-w`.
const warning = (words: Html | string): Html => html`<div class="ask-w card-warn">${words}</div>`;

/** What a section of an agent's sends adds: each channel it sends, and each of the agent's own routes that is unusual. */
interface Routed {
    channels: PlanChannel[];
    /** The channels whose route is the agent's own and names no profile: it follows the Reply CLI's current profile. */
    unnamed: PlanChannel[];
    /** The channels whose route is the agent's own and names a team, by the team's id. */
    teams: { channel: PlanChannel; team: string }[];
}

/** A team the route names, said against the team the account is bound to; never by its number. */
function teamLine(view: AccountView, channels: readonly PlanChannel[], team: string): Html {
    const route = `This agent’s route for ${sendsOf(channels)}`;
    if (view.team?.id === team) return note(`${route} names a Reply team, the one this Reply account is bound to.`);
    return note(
        view.team === null
            ? `${route} names a Reply team of its own: it sends in that team.`
            : `${route} names a Reply team of its own: it sends in that team, not in the one this Reply account is bound to.`,
    );
}

/** The lines of an agent's sends through one account: the channels it sends, then each unusual route of the agent's own. */
function routedLines(view: AccountView, routed: Routed): Html[] {
    const name = view.ref === null ? null : view.ref.name;
    const teams = [...new Set(routed.teams.map((each) => each.team))].map((team) => ({
        team,
        channels: routed.teams.filter((each) => each.team === team).map((each) => each.channel),
    }));
    return [
        note(`This agent sends ${sendsOf(routed.channels)} through this Reply account.`),
        ...(routed.unnamed.length === 0
            ? []
            : [
                  note(
                      `This agent’s route for ${sendsOf(routed.unnamed)} names no Reply account, so it follows the Reply CLI’s current profile${name === null ? '.' : `, “${name}”.`}`,
                  ),
              ]),
        ...teams.map(({ team, channels }) => teamLine(view, channels, team)),
    ];
}

/**
 * The lines for what of an account the desktop did not wholly read, or what Reply does not list for it: the teams or the
 * login of its sign-in that could not be read, the channels the CLI says are not in its plan or role, the channels that
 * could not be read. A channel read and empty has none: an error is said, an empty state is not.
 */
function unlistedLines(view: AccountView): Html[] {
    return [
        ...(view.signedIn && view.teamsUnread ? [warning('The teams of this sign-in could not be read.')] : []),
        ...(view.signedIn && view.loginUnread ? [warning('The login of this sign-in could not be read.')] : []),
        ...view.absent.map((channel) =>
            note(`${channelOf(channel)} is not in this Reply account’s plan or role, so Reply lists none.`),
        ),
        ...view.unread.map((channel) =>
            warning(`${channel === 'linkedin' ? 'LinkedIn accounts' : 'Mailboxes'} could not be read from Reply.`),
        ),
    ];
}

/** Where the card draws an account: the card asks no act, so no sign-in ever runs there, nor is said to. */
const shownAt = 'accounts-card';

/**
 * One account's block: its head as the Accounts page heads its card, "Reply account", its name, its marks and its one
 * status (no name for an earlier desktop's one account); what the agent sends through it; its sign-in as that page's Login
 * and Team rows, or that it could not be read; who it was last signed in as; a change of its sign-in or a team to choose
 * said in one line that points to Accounts; its mailboxes and LinkedIn accounts as rows that read without a header, and
 * what of them could not be read.
 */
function section(state: DesktopSetup, view: AccountView, routed: Routed | null): Html {
    // A change not answered yet, or a team to choose, is the Accounts page's to answer: one line, and no act here.
    const pointer =
        view.change !== null
            ? warning(
                  'This Reply account’s sign-in has changed since it was noted: the Accounts page says how, and asks whether to keep it.',
              )
            : view.signedIn && view.teams !== null
              ? warning(
                    view.pinned === null
                        ? 'This sign-in belongs to more than one Reply team, and none is chosen yet: the Accounts page asks which one this Reply account works in.'
                        : html`This sign-in belongs to more than one Reply team, and none is chosen yet: until one is,
                          campaigns sending through this Reply account still send in ${pinnedWords(view.pinned)}, except
                          those whose route names a team of its own. The Accounts page asks which one it works in.`,
                )
              : null;
    const choosing = view.change === null && view.signedIn && view.teams !== null;
    const last = view.lastSignIn !== null && !view.signedIn && !view.authUnread ? view.lastSignIn : null;
    return html`<div class="card-acct">
        ${accountHead(state, view, shownAt)} ${routed === null ? null : routedLines(view, routed)} ${signInView(view)}
        ${last === null ? null : note(html`Last signed in as ${signInWords(last)}.`)} ${pointer}
        ${
            view.senders.length === 0 || choosing
                ? null
                : html`<table class="card-tbl">
                      <tbody>
                          ${view.senders.map(senderRow)}
                      </tbody>
                  </table>`
        }
        ${choosing ? null : unlistedLines(view)}
    </div>`;
}

/**
 * A name the AI gave that the desktop did not list: no Reply account, where the routes were read; where they were not, a
 * name not known, since a Reply account only a route names is listed from them.
 */
const unknownName = (name: string, routesRead: boolean): Html =>
    html`<div class="ask-w card-unknown">
        ${routesRead ? html`No Reply account named “${name}”.` : html`Whether “${name}” is a Reply account is not known.`}
    </div>`;

/** A Reply account an agent's route names that the desktop did not list: what the agent sends through it, and that. */
const unlistedRouted = (name: string, routed: Routed): Html =>
    html`<div class="ask-w card-unknown">
        This agent sends ${sendsOf(routed.channels)} through the Reply account “${name}”, which was not read.
    </div>`;

/** Said first where the desktop's look could not read Jason's routes, which name the default and some accounts. */
const routesUnread = (): Html =>
    warning(
        'Jason’s routes could not be read: which Reply account is the default is not known, and a Reply account only a route names is not shown.',
    );

/** The Reply account a route to Jason's Reply plugin names: its binding's profile, else the one the Reply CLI is set to. */
function routedName(route: RouteResolution, views: readonly AccountView[]): string | null {
    const profile = route.binding?.['profile'];
    if (typeof profile === 'string' && profile !== '') return profile;
    return views.find((each) => each.followed)?.ref?.name ?? null;
}

/** Whether a route is the agent's own, not a global one it falls back to. */
const ownRoute = (route: RouteResolution): boolean =>
    typeof route.scope === 'string' && route.scope.startsWith('campaign_');

/**
 * An agent's sends, by account: one block for each distinct Reply account a channel's route names, in the channels'
 * order, then a line for each channel that goes through another plugin or whose route could not be read. A channel no
 * route sends is said in the runtime's part alone: an agent that sends nothing on it is at no fault.
 */
function agentSections(
    state: DesktopSetup,
    sending: readonly Sending[],
    views: readonly AccountView[],
    plugins: Part<Listed[]>,
): Html[] {
    const byName = new Map<string, Routed>();
    const elsewhere: Html[] = [];
    for (const { channel, route } of sending) {
        if (!route.ok) {
            elsewhere.push(warning(`Where this agent sends ${sendsWords[channel]} could not be read.`));
            continue;
        }
        const resolved = route.value;
        if (resolved === null || resolved.plugin_id === null) continue;
        if (resolved.plugin_id !== 'reply') {
            const plugin = plugins.ok ? plugins.value.find((each) => each.id === resolved.plugin_id) : undefined;
            const label = pluginLabel(resolved.plugin_id, plugin?.name);
            // A plugin the runtime does not list as sending messages is only what the route names; the runtime's part
            // says why.
            elsewhere.push(
                note(
                    !plugins.ok || sendsMessages(plugin)
                        ? `This agent sends ${sendsWords[channel]} through another plugin, ${label}.`
                        : `This agent’s route for ${sendsWords[channel]} names another plugin, ${label}.`,
                ),
            );
            continue;
        }
        const name = routedName(resolved, views);
        if (name === null) {
            elsewhere.push(
                note(
                    `This agent’s route for ${sendsWords[channel]} names no Reply account, so it follows the Reply CLI’s current profile.`,
                ),
            );
            continue;
        }
        const routed = byName.get(name) ?? { channels: [], unnamed: [], teams: [] };
        routed.channels.push(channel);
        if (ownRoute(resolved)) {
            const profile = resolved.binding?.['profile'];
            const team = resolved.binding?.['team_id'];
            if (typeof profile !== 'string' || profile === '') routed.unnamed.push(channel);
            if (typeof team === 'string' && team !== '') routed.teams.push({ channel, team });
        }
        byName.set(name, routed);
    }
    return [
        ...[...byName].map(([name, routed]) => {
            const view = views.find((each) => each.ref?.name === name);
            return view === undefined ? unlistedRouted(name, routed) : section(state, view, routed);
        }),
        ...elsewhere,
    ];
}

/**
 * The default account's section; where none is, that no Reply account is the default. Where the routes were not read, which
 * is the default is not known, which the part's first line says.
 */
function defaultSection(state: DesktopSetup, views: readonly AccountView[]): Html | null {
    const shown = views.find((each) => each.isDefault);
    if (shown !== undefined) return section(state, shown, null);
    if (state.accounts!.notRead.includes('routes')) return null;
    return note(
        state.accounts!.noDefault
            ? 'No Reply account is the default yet.'
            : 'No Reply account is the default: the default route sends through another plugin.',
    );
}

/**
 * The Reply CLI's state where there is something to say: not found, a version not read, below the minimum, in the
 * desktop's own sentence. A Reply CLI that is not usable leaves no account to show.
 */
function cliLines(reply: DesktopSetup['reply']): Html[] {
    if (!reply.cli.found) return [note('The Reply CLI was not found.')];
    const notRead = Array.isArray(reply.notRead) ? reply.notRead : [];
    if (notRead.includes('version')) return [warning('The Reply CLI’s version could not be read.')];
    return typeof reply.belowMinimum === 'string' ? [note(reply.belowMinimum)] : [];
}

/** Reply's part: the accounts the card shows, as the desktop read them now, and what could not be read. */
function replyFacts(card: AccountsCard, read: AccountsRead): Html {
    if (!read.setup.ok) return warning(`Reply could not be read: ${read.setup.said.message}`);
    const state = read.setup.value;
    const lines = cliLines(state.reply);
    if (!state.reply.cli.found) return html`${lines}`;
    const views = accountViews(state);
    // A desktop of an earlier version reads one Reply state, whose account it cannot name.
    if (!accountsSent(state))
        return html`${lines}
        ${
            card.accounts === undefined
                ? null
                : warning(
                      'This version of Jason Desktop cannot tell the Reply accounts apart: this is the one Reply sign-in it reads.',
                  )
        }
        ${views.map((view) => section(state, view, null))}`;
    // A Reply CLI that is not usable has no account at all, so no name is said to be none.
    if (lines.length > 0) return html`${lines}`;
    if (state.accounts!.notRead.includes('profiles')) return warning('The Reply accounts could not be read.');
    const routesRead = !state.accounts!.notRead.includes('routes');
    const first = routesRead ? null : routesUnread();
    if (card.accounts !== undefined)
        return html`${first}
        ${card.accounts.map((named) => {
            const view = views.find((each) => each.ref?.type === named.type && each.ref.name === named.name);
            return view === undefined ? unknownName(named.name, routesRead) : section(state, view, null);
        })}`;
    if (read.sending !== null) return html`${first} ${agentSections(state, read.sending, views, read.plugins)}`;
    return html`${first} ${defaultSection(state, views)}`;
}

/** Reply's part, first, with no caption: the Reply accounts are what the card is for. */
function outside(card: AccountsCard, read: AccountsRead): Html {
    return html`<div class="card-facts card-provider">${replyFacts(card, read)}</div>`;
}

/**
 * The plugin a route for messages names, by its manifest's name and its id, and its state as the runtime lists it, where
 * something is wrong with it: the runtime does not list it, its operations do not include `message.send`, or its state is
 * not valid. A plugin that can send says nothing.
 */
function routed(where: string, pluginId: string, plugins: readonly Listed[]): Html | null {
    const plugin = plugins.find((each) => each.id === pluginId);
    const name = pluginLabel(pluginId, plugin?.name);
    const sends = sendsMessages(plugin);
    if (sends && plugin?.status === 'valid') return null;
    const label = sends ? `Plugin that sends messages ${where}` : `Plugin the route for messages names ${where}`;
    return html`<div class="card-fact">
        <span class="meta">${label}</span>
        <b>${name}</b>
        <span class="meta">
            ${
                plugin === undefined
                    ? 'The runtime does not list this plugin.'
                    : sends
                      ? `Its state: ${plugin.status}`
                      : `Its state: ${plugin.status}. Its operations do not include message.send.`
            }
        </span>
    </div>`;
}

/** The runtime's facts, for the conversation's agent or for every one, and the card's way to the Accounts page. */
function runtimeFacts(read: AccountsRead): Html {
    return html`${read.sending === null ? routeFacts(read) : agentFacts(read.sending, read.plugins)}
        <div class="ask-a">
            <button class="btn sm" type="button" ${act('card.accounts.open')}>Open Accounts</button>
        </div>`;
}

/**
 * The channels no route sends, in one line: email, LinkedIn messages or both, of this agent or of every agent with none of
 * its own. Never "messages" alone: a channel's route may send the other.
 */
function unroutedLine(channels: readonly PlanChannel[], whose: 'this agent’s ' | ''): Html | null {
    if (channels.length === 0) return null;
    const them = channels.length === 1 && channels[0] === 'email' ? 'it' : 'them';
    return html`<div class="ask-w">
        No route sends ${whose}${channels.map((each) => sendsWords[each]).join(' or ')}: the runtime routes no plugin to
        send ${them}.
    </div>`;
}

const pluginsUnread = (plugins: Part<Listed[]>): Html | null =>
    plugins.ok
        ? null
        : html`<div class="ask-w">The runtime’s plugins could not be read:</div>
              ${saidView(plugins.said)}`;

/**
 * An agent's facts, where something is wrong: the plugin each of its channels' sends go to where it cannot send, the
 * channels that share one said once; the channels no route sends, in one line; a channel whose route could not be read,
 * with what the runtime said.
 */
function agentFacts(sending: readonly Sending[], plugins: Part<Listed[]>): Html {
    if (!plugins.ok) return html`${pluginsUnread(plugins)}`;
    const byPlugin = new Map<string, PlanChannel[]>();
    const unrouted: PlanChannel[] = [];
    for (const { channel, route } of sending) {
        if (!route.ok) continue;
        if (route.value === null || route.value.plugin_id === null) unrouted.push(channel);
        else byPlugin.set(route.value.plugin_id, [...(byPlugin.get(route.value.plugin_id) ?? []), channel]);
    }
    return html`${[...byPlugin].map(([pluginId, channels]) =>
        routed(
            channels.length === sending.length
                ? 'for this agent'
                : `for this agent on ${channels.map(channelOf).join(' and ')}`,
            pluginId,
            plugins.value,
        ),
    )}
    ${unroutedLine(unrouted, 'this agent’s ')}
    ${sending.map(({ channel, route }) =>
        route.ok
            ? null
            : html`<div class="ask-w">Where this agent’s messages on ${channelOf(channel)} go could not be read:</div>
                  ${saidView(route.said)}`,
    )}`;
}

/**
 * The runtime's facts with no agent, where something is wrong: the channels no global route sends, the plugin the global
 * routes name for messages, an operation's own route over the default, and any route of a channel beside it, where it
 * cannot send; each read that failed.
 */
function routeFacts(read: AccountsRead): Html {
    const { routes, plugins } = read;
    if (routes === null) return html``;
    if (!routes.ok || !plugins.ok)
        return html`${
            routes.ok
                ? null
                : html`<div class="ask-w">The runtime’s routes could not be read:</div>
                      ${saidView(routes.said)}`
        }${pluginsUnread(plugins)}`;
    const global = routes.value.global;
    const sends = global.operations['message.send'] ?? global.default;
    const byChannel = global.channels['message.send'] ?? {};
    // A channel with no route of its own goes by message.send's route or the default; with neither, nowhere.
    const unrouted = sends === null ? planChannels.filter((channel) => !Object.hasOwn(byChannel, channel)) : [];
    return html`${unroutedLine(unrouted, '')}
    ${sends === null ? null : routed('by default', sends.plugin_id, plugins.value)}
    ${Object.entries(byChannel).map(([channel, route]) => routed(`on ${channelOf(channel)}`, route.plugin_id, plugins.value))}`;
}

/** The accounts card, read when it is drawn as the conversation's last card that reads, and on its Refresh. */
export function accountsCard(chat: Chat, index: number, card: AccountsCard, last: number | null, header: string): Html {
    const { held, stub } = drawn(chat, index, last, () => readAccounts(agentOf(chat)));
    return frame<AccountsRead>({
        chatId: chat.id,
        index,
        head: cardHead(header),
        action: 'card.accounts',
        kind: 'chat-accounts',
        held,
        stub,
        outside: (read) => outside(card, read),
        facts: runtimeFacts,
        recorded: false,
    });
}
