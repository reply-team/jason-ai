// Pure: what the page's buttons do, and from whom the page takes a message. A press puts a sentence into the composer
// for the person to send as their own words, with the press's stamp after it, so a sentence is made of closed words and
// ids of the runtime's shape alone: no name, no title, no text any answer carries can reach it, and a value of another
// shape makes no sentence at all. The window, the bridge and the clock are handed in, so a Node test drives every press
// and the port.
import type { Port } from './bridge';
import { reviewSentence } from './agent-model';
import { agentsSentence, isAskable, newAgentSentence } from './agents-model';
import { moreSentence, openSentence } from './today-model';

/** A ULID as the runtime writes one: 26 characters of Crockford's base 32, in capitals. */
const ulid = '[0-9A-HJKMNP-TV-Z]{26}';

const shapes = {
    approval: new RegExp(`^apr_${ulid}$`),
    question: new RegExp(`^dec_${ulid}$`),
    campaign: new RegExp(`^cmp_${ulid}$`),
} as const;

export type IdKind = keyof typeof shapes;

/** Whether a value is an id of the runtime's shape for its kind: its prefix and a ULID, nothing before or after. */
export const isId = (kind: IdKind, value: unknown): value is string =>
    typeof value === 'string' && shapes[kind].test(value);

/** The cards Refresh asks for again, each by its own fixed sentence. */
const refreshed: Readonly<Record<string, { alone: string | null; agent: ((id: string) => string) | null }>> = {
    today: { alone: 'Show the Today card again.', agent: null },
    agent: { alone: null, agent: (id) => `Show the Agent report of the agent ${id} again.` },
    needs: {
        alone: 'Show the Needs you card again.',
        agent: (id) => `Show the Needs you card for the agent ${id} again.`,
    },
    start: { alone: 'Show the Start card again.', agent: (id) => `Show the Start card for the agent ${id} again.` },
    // The Agents card is asked for whole again, whatever status it shows: the agents strip's own words.
    agents: { alone: 'Show the Agents card again.', agent: null },
    // The Plugins card, by fixed words alone: no word of the catalog reaches a sentence.
    plugins: { alone: 'Show the Plugins card again.', agent: null },
};

/** All plugins on the card of one entry: the whole catalog, by fixed words, never the entry's id. */
export const allPluginsSentence = 'Show the Plugins card.';

/**
 * Install on the card of one entry: the person's yes to the plugin the last Plugin card drawn shows, by fixed words,
 * never the entry's id or any word of the catalog. The agent reads it as that yes, and asks which plugin where no Plugin
 * card was drawn.
 */
export const installPluginSentence = 'Install the plugin this card shows.';

/** A filter of the Agents card as the page keys it: `all`, or a status as the runtime writes one. */
const filterKey = /^[a-z][a-z_]{0,31}$/;

/** The sentence a press of `action` with these arguments puts into the composer; null where there is none to make. */
export function sentenceOf(action: string, args: readonly unknown[]): string | null {
    const [first, second] = args;
    switch (action) {
        case 'cards.open':
            return (first === 'approval' || first === 'question') && isId(first, second)
                ? openSentence({ kind: first, id: second })
                : null;
        case 'cards.review':
            return isId('campaign', first) ? reviewSentence(first) : null;
        case 'cards.more':
            if (args.length === 0) return moreSentence();
            return args.length === 1 && isId('campaign', first) ? moreSentence(first) : null;
        case 'cards.go':
            if (first === 'create' && args.length === 1) return 'Go: create this agent as proposed.';
            return first === 'start' && isId('campaign', second) ? `Go: start the agent ${second}.` : null;
        // More on the Agents card: the rows of a status beyond those carried. Open on a row and "All agents" move
        // inside the card's own frame and make no sentence.
        case 'cards.agents':
            return args.length === 1 && isAskable(first) ? agentsSentence(first) : null;
        // New agent in the Agents card's header: a new campaign set up with the person, a sentence of closed words.
        case 'cards.new':
            return args.length === 0 ? newAgentSentence : null;
        case 'cards.plugins':
            return args.length === 0 ? allPluginsSentence : null;
        case 'cards.install':
            return args.length === 0 ? installPluginSentence : null;
        case 'cards.refresh': {
            const card = typeof first === 'string' && Object.hasOwn(refreshed, first) ? refreshed[first]! : null;
            if (card === null) return null;
            if (args.length === 1) return card.alone;
            return args.length === 2 && isId('campaign', second) && card.agent !== null ? card.agent(second) : null;
        }
        default:
            return null;
    }
}

/** The last moment a stamp's eight characters of base 36 can hold. */
const lastStamped = 36 ** 8 - 1;

/**
 * The press stamp for a press at `moment`, milliseconds since the epoch by the page's clock: a space, a tilde, and the
 * moment in base 36, eight characters, zeros in front; null for a moment of no such shape. Claude Code's plugin sends a
 * card's sentence from the message box only with a stamp it never saw before, made within a minute of its own clock, and
 * sends the sentence without it; `sentences-table.test.ts` holds this to the plugin's one form of it.
 */
export function stampOf(moment: number): string | null {
    if (!Number.isSafeInteger(moment) || moment < 0 || moment > lastStamped) return null;
    return ` ~${moment.toString(36).padStart(8, '0')}`;
}

/** A sentence with the stamp of a press at `moment` after it; the sentence alone where the moment makes no stamp. */
export const stamped = (sentence: string, moment: number): string => sentence + (stampOf(moment) ?? '');

/** What the presses need of the host: the two requests the page makes. */
export interface Host {
    sendMessage(text: string): Promise<unknown>;
    requestDisplayMode(mode: 'inline' | 'fullscreen'): Promise<string | null>;
}

/** What the page is told of a press's outcome, to draw it. */
export interface Outcomes {
    /** The host refused a sentence, or answered it as an error: nothing was put into the composer. */
    refused(): void;
    /** The host moved the page to this mode. */
    expanded(mode: string): void;
    /** The host refused the pane: Expand is taken away. */
    expandRefused(): void;
    /** A filter of the Agents card was chosen: the page draws its rows, and nothing is sent. */
    filtered(filter: string): void;
    /** Open on a row of the Agents card: the page shows that agent's report in its own frame, and nothing is sent. */
    opened(campaignId: string): void;
    /** "All agents" on a report: the page shows the Agents card in its own frame, and nothing is sent. */
    listed(): void;
}

const sentenceActions = [
    'cards.open',
    'cards.review',
    'cards.more',
    'cards.go',
    'cards.refresh',
    'cards.agents',
    'cards.new',
    'cards.plugins',
    'cards.install',
] as const;

/**
 * The page's presses by their action's name: a sentence where one can be made, stamped with the press's moment by `now`,
 * the page's clock; the pane on Expand.
 */
export function pressesOf(
    host: Host,
    said: Outcomes,
    now: () => number = () => Date.now(),
): Readonly<Record<string, (args: readonly unknown[]) => void>> {
    const send = (action: string) => (args: readonly unknown[]) => {
        const sentence = sentenceOf(action, args);
        if (sentence === null) return;
        void host.sendMessage(stamped(sentence, now())).then(
            (result) => {
                if (typeof result === 'object' && result !== null && (result as { isError?: unknown }).isError === true)
                    said.refused();
            },
            () => said.refused(),
        );
    };
    return {
        ...Object.fromEntries(sentenceActions.map((action) => [action, send(action)])),
        'cards.filter': (args) => {
            const [filter] = args;
            if (args.length === 1 && typeof filter === 'string' && filterKey.test(filter)) said.filtered(filter);
        },
        'cards.report': (args) => {
            const [campaignId] = args;
            if (args.length === 1 && isId('campaign', campaignId)) said.opened(campaignId);
        },
        'cards.list': (args) => {
            if (args.length === 0) said.listed();
        },
        'cards.expand': () => {
            void host.requestDisplayMode('fullscreen').then(
                (mode) => (mode === 'fullscreen' ? said.expanded(mode) : said.expandRefused()),
                () => said.expandRefused(),
            );
        },
    };
}

/** A window as the port reads it: its parent, and where a message arrives. */
export interface Framed {
    parent: unknown;
    addEventListener(type: 'message', listener: (event: { source: unknown; data: unknown }) => void): void;
}

/**
 * The page's port: messages go to the host with `post`, and a message is taken only where its source is the parent
 * window, the host's frame. The origin is not read: only that window can be the parent.
 */
export function portOf(view: Framed, post: (message: unknown) => void): Port {
    return {
        post,
        listen: (receive) =>
            view.addEventListener('message', (event) => {
                if (event.source === view.parent) receive(event.data);
            }),
    };
}
