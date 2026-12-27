// Pure: what the page's buttons do, and from whom the page takes a message. A press puts a sentence into the composer
// for the person to send as their own words, with the press's stamp after it, so a sentence is made of closed words and
// ids of the runtime's shape alone: no name, no title, no text any answer carries can reach it, and a value of another
// shape makes no sentence at all. The window, the bridge and the clock are handed in, so a Node test drives every press
// and the port.
import type { Port } from './bridge';
import { openSentence } from './today-model';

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

/** A filter of the Agents card as the page keys it: `all`, or a status as the runtime writes one. */
const filterKey = /^[a-z][a-z_]{0,31}$/;

/**
 * The sentence a press of `action` with these arguments puts into the composer; null where there is none to make. Open on
 * a row of what waits is the one press that makes one: every other button of a card that sends a sentence stands on a
 * strip under it, where a press is the person's own message.
 */
export function sentenceOf(action: string, args: readonly unknown[]): string | null {
    const [first, second] = args;
    switch (action) {
        case 'cards.open':
            return (first === 'approval' || first === 'question') && isId(first, second)
                ? openSentence({ kind: first, id: second })
                : null;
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
        'cards.open': send('cards.open'),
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
