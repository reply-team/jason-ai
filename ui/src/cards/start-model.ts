// Pure: what the Start card says of its answer. The proposal's labels, the sending lines, the account rows, the draft's
// status and how messages go are the words Jason Desktop's plan card, accounts card and status card write, taken from
// the pure modules that keep them apart from markup; only what is left before Go, the line for an agent not yet created
// or with no provider yet, the Reply account each channel goes through, the line for a channel whose accounts were read
// through another route, and the sentence Go puts into the composer are the card's own. Every fact is Jason's own, as
// the server read it from the runtime: the provider's program is the connect strip's, under the card.
import { accountsWord, channelOf, isReady, statusWord } from '../console/accounts-words';
import { modesInForce, statusSentence } from '../console/card-model';
import {
    canSendLine,
    cannotSendLine,
    noPluginLine,
    pluginLinePrefix,
    sendWordsOf,
    whoseWords,
} from '../console/sending-words';
import { pluginLabel } from '../console/unavailable-model';
import type { StartFacts, StartPlugin, StartProblem, StartSending } from './answer';
import { isId } from './press';

/** The plan's rows, in Desktop's labels and order; a row only where the model gave words. */
export function planRows(facts: StartFacts): [string, string][] {
    const { who, offer, writtenAs, channels } = facts.plan;
    const rows: [string, string | null][] = [
        ['Who', who],
        ['What we offer', offer],
        ['Written as', writtenAs],
        ['Channels', channels],
    ];
    return rows.filter((row): row is [string, string] => row[1] !== null);
}

const named = (plugin: StartPlugin): string => pluginLabel(plugin.id, plugin.name);

/**
 * Whether the card offers the first steps at all: an allowlist of two states, no agent yet and a draft. Every other
 * status (active, paused, archived, or one the runtime adds later) gets no Before Go, no proposal and no button: resuming
 * is the person's own word, which the card neither offers nor words.
 */
export const isStartable = (facts: StartFacts): boolean => facts.campaign === null || facts.campaign.status === 'draft';

/** Whether the card draws the proposal: plan words were passed, and the agent is not already running. */
export const showsProposal = (facts: StartFacts): boolean => isStartable(facts) && planRows(facts).length > 0;

/** One fact of what is left before Go: done or not, and its words. */
export interface ReadyFact {
    done: boolean;
    text: string;
}

/** A plugin a route names that cannot be used now: never said as no provider, which would send the person to connect one. */
const unusablePlugin = (facts: StartFacts): StartPlugin | null =>
    facts.sending.find((each) => each.plugin !== null && each.usable === false)?.plugin ?? null;

/** Whether a channel a usable plugin sends had its accounts read through another route: none of them is listed. */
const sentElsewhere = (facts: StartFacts): boolean =>
    (facts.accounts ?? []).some(
        (each) =>
            each.sameAccount === false &&
            facts.sending.some((sends) => sends.channel === each.channel && sends.usable === true),
    );

/**
 * What is left before Go, as three facts each with a tick or a dash: a provider is connected (named by its manifest),
 * an account can send, the draft is on record. None for an agent already running.
 */
export function readyFacts(facts: StartFacts): ReadyFact[] {
    if (!isStartable(facts)) return [];
    const { provider, providerName, account, draft } = facts.ready;
    const unusable = unusablePlugin(facts);
    return [
        provider
            ? { done: true, text: `${providerName ?? 'A provider'} is connected` }
            : unusable !== null
              ? { done: false, text: `${unusable.name ?? unusable.id} cannot be used now` }
              : { done: false, text: 'No provider is connected yet' },
        account === true
            ? { done: true, text: 'An account can send' }
            : {
                  done: false,
                  text:
                      account === null
                          ? 'Accounts are read once there is a draft agent'
                          : sentElsewhere(facts)
                            ? 'No account listed here can send'
                            : 'No account can send yet',
              },
        draft ? { done: true, text: 'The draft is on record' } : { done: false, text: 'No draft is on record yet' },
    ];
}

/** Go as the card offers it: the sentence its button puts into the composer, or the line of what is missing. */
export interface Go {
    sentence: string | null;
    missing: string | null;
}

/**
 * Go only where it is true: a draft that can start names the agent; no agent yet, with a proposal, takes the
 * proposal's sentence; a draft that cannot start yet says what is missing and has no button; an agent already running
 * has neither.
 */
export function goOf(facts: StartFacts): Go {
    if (!isStartable(facts)) return { sentence: null, missing: null };
    if (facts.campaign === null)
        return { sentence: planRows(facts).length > 0 ? 'Go: create this agent as proposed.' : null, missing: null };
    const { provider, account } = facts.ready;
    if (provider && account === true)
        // The agent by its id alone, and only an id of the runtime's shape: its name is free text, which the person would
        // send as their own words.
        return isId('campaign', facts.campaign.id)
            ? { sentence: `Go: start the agent ${facts.campaign.id}.`, missing: null }
            : { sentence: null, missing: null };
    const unusable = unusablePlugin(facts);
    if (!provider && unusable !== null)
        return {
            sentence: null,
            missing: `Go waits for ${unusable.name ?? unusable.id} to be usable${account === true ? '' : ', and for an account that can send'}.`,
        };
    const wanting = [provider ? null : 'a connected provider', account === true ? null : 'an account that can send'];
    return { sentence: null, missing: `Go waits for ${wanting.filter((each) => each !== null).join(' and ')}.` };
}

/** One line under Sending: a channel's state in Desktop's words, and each problem the runtime would name. */
export interface SendingLine {
    text: string;
    problems: StartProblem[];
}

/** Sending as the card draws it: the plugins named once, then each channel's own line. */
export interface SendingView {
    /** Each plugin the sends go through that the card has not named yet, with every channel it sends. */
    through: string[];
    lines: SendingLine[];
}

/**
 * Where each channel's messages go, in Desktop's plan card's words, naming each plugin once: where what is left before
 * Go already names the provider, Sending does not name it again. Then each channel: for an agent, whether it can send
 * now with each problem the claim would name; for none yet, the plugin's state where it is not valid; or that no plugin
 * is routed, a line standing alone. A route read that failed for another reason is said in the runtime's own words.
 */
export function sendingView(facts: StartFacts): SendingView {
    const whose = facts.campaign === null ? whoseWords.setup : whoseWords.agent;
    const said = new Set<string>();
    if (isStartable(facts) && facts.ready.provider && facts.ready.providerName !== null) {
        const first = facts.sending.find(
            (each) => each.plugin !== null && (each.plugin.name ?? each.plugin.id) === facts.ready.providerName,
        );
        if (first?.plugin) said.add(first.plugin.id);
    }
    const byPlugin = new Map<string, { plugin: StartPlugin; channels: string[] }>();
    for (const each of facts.sending) {
        if (each.plugin === null || said.has(each.plugin.id)) continue;
        const held = byPlugin.get(each.plugin.id) ?? { plugin: each.plugin, channels: [] };
        held.channels.push(sendWordsOf(each.channel));
        byPlugin.set(each.plugin.id, held);
    }
    const through = [...byPlugin.values()].map(
        ({ plugin, channels }) => `${pluginLinePrefix(channels.join(' and '))} ${named(plugin)}`,
    );
    const drawn: StartProblem[] = [];
    const lines = facts.sending.flatMap((each): SendingLine[] => {
        const what = sendWordsOf(each.channel);
        if (each.plugin === null) {
            const failed = each.said;
            // A route read that failed is a real failure: its sentence is said once, however many channels it failed.
            const fresh =
                failed !== null &&
                failed.code !== 'no_route' &&
                !drawn.some((had) => had.code === failed.code && had.message === failed.message);
            if (fresh) drawn.push({ code: failed.code, message: failed.message });
            return [{ text: noPluginLine(what, whose), problems: fresh ? [drawn[drawn.length - 1]!] : [] }];
        }
        if (facts.campaign !== null)
            return each.usable === null
                ? []
                : [{ text: each.usable ? canSendLine(what) : cannotSendLine(what), problems: each.problems }];
        return each.usable === false
            ? [
                  {
                      text: `${named(each.plugin)}: its state is ${each.plugin.status ?? 'not listed'}.`,
                      problems: each.problems,
                  },
              ]
            : [];
    });
    return { through, lines };
}

/** A profile's name as a line draws it, as Jason Desktop's Accounts page does: plain text, cut to 40 characters. */
function profileWords(profile: string): string {
    const plain = profile
        .replace(/[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/gu, ' ')
        .replace(/ {2,}/g, ' ')
        .trim();
    const characters = [...plain];
    return characters.length > 40 ? `${characters.slice(0, 40).join('')}…` : plain;
}

/**
 * A Reply account as the connect strip under the card names it; where the route names no profile, the sends follow the
 * Reply CLI's current profile, which the card never reads, so it names none.
 */
const replyAccountWords = (account: { profile: string | null }): string =>
    account.profile === null
        ? 'whichever Reply account the Reply CLI is set to'
        : `Reply account “${profileWords(account.profile)}”`;

/** What the channels' messages are, with their verb: "email goes", "LinkedIn messages go", "email and LinkedIn messages go". */
const goesOf = (channels: string[]): string =>
    `${channels.map(sendWordsOf).join(' and ')} ${channels.length === 1 && channels[0] === 'email' ? 'goes' : 'go'}`;

/** Under Sending, the Reply account each channel's messages go through: the channels of one account on one line. */
export function sendingAccounts(facts: StartFacts): string[] {
    const whose = facts.campaign === null ? 'A new agent’s' : 'This agent’s';
    const byAccount = new Map<string, string[]>();
    for (const each of facts.sending) {
        if (each.plugin === null || each.replyAccount === null) continue;
        const words = replyAccountWords(each.replyAccount);
        byAccount.set(words, [...(byAccount.get(words) ?? []), each.channel]);
    }
    return [...byAccount].map(([words, channels]) => `${whose} ${goesOf(channels)} through ${words}.`);
}

/** What a channel's own accounts are called: mailboxes for email, LinkedIn accounts for LinkedIn. */
const kindOf = (channel: string): string =>
    channel === 'email' ? 'mailboxes' : channel === 'linkedin' ? 'LinkedIn accounts' : `${channel} accounts`;

/**
 * The line for a channel whose messages go through another route than the accounts were read through: the account or
 * plugin they go through, that its own are not listed here, and, for a Reply account, where they are shown.
 */
function notListed(channel: string, sends: StartSending | undefined): string {
    const said = goesOf([channel]);
    const subject = `${said.charAt(0).toUpperCase()}${said.slice(1)}`;
    if (sends?.replyAccount)
        return `${subject} through ${replyAccountWords(sends.replyAccount)}, whose ${kindOf(channel)} are not listed here: Jason Desktop’s Accounts page shows them.`;
    return sends?.plugin
        ? `${subject} through ${named(sends.plugin)}, whose ${kindOf(channel)} are not listed here.`
        : `${channelOf(channel)}: its ${kindOf(channel)} are not listed here.`;
}

/** One account row of the one grid: its channel, its name and address, Jason's status word, and the provider's own. */
export interface AccountRow {
    channel: string;
    name: string | null;
    address: string | null;
    status: string;
    ready: boolean;
    /** The provider's own word, only where Jason's is not active, its underscores drawn as spaces. */
    vendor: string | null;
}

/** The accounts as the card draws them: one grid, the lines that stand for a channel, or the one line instead. */
export interface AccountsView {
    rows: AccountRow[];
    /** A channel with no account, one the provider account lacks, one read in part, or one whose messages another account sends. */
    notes: string[];
    /** A real failure of the read, once where both channels failed alike: the runtime's code and its sentence. */
    failures: { code: string | null; message: string }[];
    /** The one calm line that stands for every channel: no provider yet, or no agent yet. */
    line: string | null;
}

/** Jason's status that means an account can send; inactive, disconnected and other are shown as given, with no tone. */
export const senderReadyStatus: ReadonlySet<string> = new Set(['active']);

/** What the card says where no campaign was named: accounts are read for an agent. */
export const accountsLater = 'Accounts are read for an agent: once a draft agent exists, its accounts show here.';

/** What the card says where no route names a plugin for the agent's sends: the normal state before set-up. */
export const noProviderYet =
    'No provider is connected for this agent yet: connect one with the buttons under this card.';

/** A profile link without its scheme; an address of any other shape as given. */
const withoutScheme = (address: string | null): string | null =>
    address === null ? null : address.replace(/^https?:\/\//i, '');

/** The provider's own word as data, with the one presentational change: its underscores drawn as spaces. */
const vendorWord = (word: string | null, status: string | null): string | null =>
    word === null || status === 'active' ? null : word.replace(/_/g, ' ');

/** The accounts of the agent: one grid for every channel, or the one line that stands for them. */
export function accountsView(facts: StartFacts): AccountsView {
    const view: AccountsView = { rows: [], notes: [], failures: [], line: null };
    if (facts.campaign === null) return { ...view, line: accountsLater };
    // Where sends go could not be read, that failure is Sending's to say, once: the accounts draw nothing of their own.
    if (facts.accountsUnread === 'route_unread') return view;
    if (facts.accountsUnread === 'no_provider' || facts.accounts === null) return { ...view, line: noProviderYet };
    for (const each of facts.accounts) {
        const heading = channelOf(each.channel);
        if (each.sameAccount === false) {
            view.notes.push(
                notListed(
                    each.channel,
                    facts.sending.find((sends) => sends.channel === each.channel),
                ),
            );
            continue;
        }
        if (each.said !== null) {
            // A plugin's read carries no words of the plugin's: its class's meaning stands in their place, in the server's words.
            const failure = {
                code: each.said.code,
                message:
                    each.said.message ??
                    (each.said.meaning === null
                        ? 'The accounts could not be read.'
                        : `The accounts could not be read: ${each.said.meaning}.`),
            };
            // The one read serves every channel: a failure they share is drawn once.
            if (!view.failures.some((had) => had.code === failure.code && had.message === failure.message))
                view.failures.push(failure);
            continue;
        }
        if (each.state === 'not_included') {
            view.notes.push(`${heading} is not in the provider account’s plan or role, so it lists none.`);
            continue;
        }
        for (const item of each.items)
            view.rows.push({
                channel: heading,
                name: item.name,
                address: withoutScheme(item.address),
                status: statusWord(item.status ?? ''),
                ready: isReady(item.status ?? '', senderReadyStatus),
                vendor: vendorWord(item.vendorStatus, item.status),
            });
        // Where the provider holds more than the pages read, the count takes a plus, as Desktop writes a count read in part.
        if (each.hasMore)
            view.notes.push(`${heading}: ${each.items.length}+ accounts; the provider holds more than the card lists.`);
        else if (each.items.length === 0) view.notes.push(`${heading}: ${accountsWord(0)}`);
    }
    return view;
}

/** "On record now": the draft's status in Desktop's sentence, or that no agent is created yet. */
export function recordLines(facts: StartFacts): string[] {
    if (facts.campaign === null) return ['No agent is created yet.'];
    return [facts.campaign.status === null ? 'Its status could not be read.' : statusSentence(facts.campaign.status)];
}

/** How messages go now, in the Agent report's words, from the send modes the server read. */
export const modesOf = (facts: StartFacts): { kind: string; mode: string }[] =>
    facts.modes === null ? [] : modesInForce(facts.modes);

/** The card's foot: it creates and sends nothing. */
export const createsNothing = 'This card creates and sends nothing.';
