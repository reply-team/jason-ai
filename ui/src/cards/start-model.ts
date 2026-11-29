// Pure: what the Start card says of its answer. The proposal's labels, the sending lines, the account rows and the
// draft's status are the words Jason Desktop's plan card and accounts card write, taken from the pure modules that keep
// them apart from markup; only the line for an agent not yet created, the words of a failure's class and the sentence Go
// puts into the composer are the card's own. Every fact is Jason's own, as the server read it from the runtime: the
// provider's program is the connect strip's, under the card.
import { accountsWord, channelOf, isReady, statusWord } from '../console/accounts-words';
import { statusSentence } from '../console/card-model';
import {
    canSendLine,
    cannotSendLine,
    noPluginLine,
    pluginLinePrefix,
    sendWordsOf,
    whoseWords,
} from '../console/sending-words';
import { pluginLabel } from '../console/unavailable-model';
import type { StartFacts, StartPlugin, StartProblem, StartSaid } from './answer';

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

/** The plugins the plan's sends go through, each once, by the name its manifest gives. */
function plugins(facts: StartFacts): StartPlugin[] {
    const seen = new Map<string, StartPlugin>();
    for (const each of facts.sending)
        if (each.plugin !== null && !seen.has(each.plugin.id)) seen.set(each.plugin.id, each.plugin);
    return [...seen.values()];
}

/** One channel's sending line: the plugin, whether it can send now, and each problem the runtime would name. */
export interface SendingLine {
    line: string;
    usable: string | null;
    problems: { code: string | null; message: string | null }[];
}

const asProblem = (said: StartSaid): StartProblem => ({ code: said.code, message: said.message });

/**
 * Where each channel's messages go, in Desktop's plan card's words: the plugin routed to send them and, for an agent,
 * whether it can send them now with each problem the claim would name; for none yet, the plugin the global routes name
 * and its state where it is not valid; or that no plugin is routed, with the route's own words where the runtime gave
 * them.
 */
export function sendingLines(facts: StartFacts): SendingLine[] {
    const whose = facts.campaign === null ? whoseWords.setup : whoseWords.agent;
    return facts.sending.map((each): SendingLine => {
        const what = sendWordsOf(each.channel);
        if (each.plugin === null) {
            return {
                line: noPluginLine(what, whose),
                usable: null,
                problems: each.said === null ? [] : [asProblem(each.said)],
            };
        }
        const line = `${pluginLinePrefix(what)} ${named(each.plugin)}`;
        if (facts.campaign !== null) {
            return {
                line,
                usable: each.usable === null ? null : each.usable ? canSendLine(what) : cannotSendLine(what),
                problems: each.problems,
            };
        }
        return {
            line,
            usable: each.usable === false ? `Its state: ${each.plugin.status ?? 'not listed'}.` : null,
            problems: each.usable === false ? each.problems : [],
        };
    });
}

/** One account row: the account's own name and address, Jason's status word, and the provider's own word beside it. */
export interface AccountRow {
    name: string | null;
    address: string | null;
    status: string;
    ready: boolean;
    vendor: string | null;
}

/** One channel's accounts as the card draws them: the heading, the rows, or the one line that stands instead. */
export interface AccountsPart {
    channel: string;
    heading: string;
    rows: AccountRow[];
    /** No account, or a channel the provider account lacks: a plain line. */
    note: string | null;
    /** The read failed: the runtime's code, and its words with whether it says asking again may work. */
    said: { code: string | null; message: string } | null;
}

/** Jason's status that means an account can send; inactive, disconnected and other are shown as given, with no tone. */
export const senderReadyStatus: ReadonlySet<string> = new Set(['active']);

/** What each failure class means for a read asked again, as the plugin contract defines the five. */
const classWords: Readonly<Record<string, string>> = {
    transient: 'Asking again later may work.',
    permanent: 'Asking again gives the same answer until what it names changes.',
    validation: 'The request itself was refused, and the same request is refused again.',
    ambiguous: 'No answer arrived, and a read changes nothing, so asking again simply reads again.',
    blocked: 'The provider refuses it until a person clears what it names.',
};

/**
 * What a failed read says of asking again: its class's meaning where the operation's contract declares the code, else
 * only whether the runtime marks it retryable.
 */
function againWords(said: StartSaid): string | null {
    if (said.class !== null && Object.hasOwn(classWords, said.class)) return classWords[said.class]!;
    if (said.retryable === null) return null;
    return said.retryable ? 'The runtime marks it retryable.' : 'The runtime marks it not retryable.';
}

/** The provider as an account row names it: the plugin the channel's sends go through, else the first the plan names. */
function providerFor(facts: StartFacts, channel: string): string {
    const plugin = facts.sending.find((each) => each.channel === channel)?.plugin ?? plugins(facts)[0] ?? null;
    return plugin === null ? 'the provider' : named(plugin);
}

/** Each channel's accounts, as the server read them for the campaign; null where no campaign was named. */
export function accountsPart(facts: StartFacts): AccountsPart[] | null {
    if (facts.accounts === null) return null;
    return facts.accounts.map((each): AccountsPart => {
        const heading = channelOf(each.channel);
        const provider = providerFor(facts, each.channel);
        if (each.said !== null) {
            const words = [each.said.message, againWords(each.said)].filter((word) => word !== null).join(' ');
            return {
                channel: each.channel,
                heading,
                rows: [],
                note: null,
                said: { code: each.said.code, message: words },
            };
        }
        if (each.state === 'not_included') {
            return {
                channel: each.channel,
                heading,
                rows: [],
                note: `${heading} is not in this ${provider} account’s plan or role, so it lists none.`,
                said: null,
            };
        }
        const rows = each.items.map((item): AccountRow => ({
            name: item.name,
            address: item.address,
            status: statusWord(item.status ?? ''),
            ready: isReady(item.status ?? '', senderReadyStatus),
            vendor: item.vendorStatus === null ? null : `At ${provider}: ${item.vendorStatus}`,
        }));
        // Where the provider holds more than the pages read, the count takes a plus, as Desktop writes a count it read in part.
        const note = each.hasMore
            ? `${rows.length}+ accounts: the provider holds more accounts than the card lists.`
            : rows.length === 0
              ? accountsWord(0)
              : null;
        return { channel: each.channel, heading, rows, note, said: null };
    });
}

/** What the card says where no campaign was named: accounts are read for an agent. */
export const accountsLater = 'Accounts are read for an agent: once a draft agent exists, its accounts show here.';

/** "On record now": the draft's status in Desktop's sentence, or that no agent is created yet. */
export function recordLines(facts: StartFacts): string[] {
    if (facts.campaign === null) return ['No agent is created yet.'];
    return [facts.campaign.status === null ? 'Its status could not be read.' : statusSentence(facts.campaign.status)];
}

/** What "Go" puts into the composer for the person to send. */
export const goSentence = (facts: StartFacts): string =>
    facts.campaign === null ? 'Go: set up the agent as planned.' : `Go: start ${facts.campaign.id} as planned.`;
