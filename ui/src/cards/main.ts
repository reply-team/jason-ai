// The page the host draws for every card: it shakes hands with the host, waits for the tool's result, and paints the
// card it names. Light or dark as the host says (the system's choice where it says nothing), as tall as its content so
// the conversation never holds a scroll inside a scroll, and moved into the pane on "Expand" where the host offers it.
// Between the Agents card and one agent's report it moves inside its own frame, from what the result carried.
import '../console/console.css';
import '../console/chat-cards.css';
import './cards.css';
import { define, listen } from '../console/actions';
import { paint } from '../console/html';
import { startLocale } from '../platform/i18n';
import { readAnswer, type Answer, type Refusal } from './answer';
import {
    bundleOf,
    lists,
    metaReached,
    moveCounter,
    openList,
    openReport,
    sinceRead,
    WHISPER,
    whispers,
    type Bundle,
    type Screen,
} from './agents-move';
import { Bridge, type HostContext, type ToolResult } from './bridge';
import { pageView } from './page';
import { frameFollower, heightLimit } from './frame';
import { freshView, REVEAL_FRESH, windowFit } from './fresh-view';
import { portOf, pressesOf } from './press';

const root = document.getElementById('card')!;
const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;

let answer: Answer | null = null;
let failure: Refusal | null = null;
/** The host refused the last press: one muted line says so until the next answer. */
let refused = false;
/** The host refused the pane: Expand is not drawn again. */
let expandRefused = false;
/** The card is taller than the height the host names. */
let tall = false;
/** The Agents card's filter chosen inside the card, until the next answer; null for the one the card was asked for. */
let filter: string | null = null;
/** What the last result carried to move in the frame: the Agents card and its rows' reports. */
let bundle: Bundle = { list: null, reports: new Map() };
/** The report on screen is the one the list carried: the list's read moment. */
let asOfList: string | null = null;
/** Every tool result and every press is the next move; a move inside the frame that resolves after a newer one is dropped. */
const moves = moveCounter();
/** The last tool result carried its _meta to the page. */
let reached = false;
/** The moment the last tool result's facts were read, as its own `as_of` says; null before the first, or where none. */
let resultRead: string | null = null;

/** The text blocks of a result, joined: what a host that reads text would show. */
function textOf(result: ToolResult): string {
    const blocks = Array.isArray(result.content) ? (result.content as unknown[]) : [];
    return blocks
        .map((block) =>
            typeof block === 'object' && block !== null && (block as { type?: unknown }).type === 'text'
                ? String((block as { text?: unknown }).text ?? '')
                : '',
        )
        .filter((each) => each !== '')
        .join('\n');
}

const port = portOf(window, (message) => window.parent.postMessage(message, '*'));

/**
 * The first result drawn brings the card into view where it is fresh, once the host has fitted the frame to the card
 * (the window as tall as the card's box, or as the height the host names), or at the bound; nothing else ever does, and a
 * move inside the card while it waits drops the wait.
 */
const fresh = freshView(
    REVEAL_FRESH,
    () => root.scrollIntoView({ block: 'nearest' }),
    windowFit(
        window,
        () => root.getBoundingClientRect().height,
        () => heightLimit(bridge.hostContext),
    ),
);

const bridge = new Bridge(port, {
    toolResult: (result) => {
        fresh.cancel();
        moves.next();
        answer = readAnswer(result.structuredContent);
        failure = answer === null ? { code: null, message: textOf(result) || 'The tool answered with no card.' } : null;
        refused = false;
        filter = null;
        bundle = bundleOf(result, answer);
        reached = metaReached(result);
        resultRead = answer?.asOf ?? null;
        asOfList = null;
        draw();
        fresh.resultDrawn(sinceRead(resultRead, Date.now()));
    },
    toolCancelled: (reason) => {
        fresh.cancel();
        moves.next();
        failure = { code: null, message: reason ?? 'The call was cancelled.' };
        draw();
    },
    context: (context) => {
        theme(context);
        draw();
        follower.contextChanged();
    },
});

function theme(context: HostContext): void {
    const element = document.documentElement;
    if (context.theme === 'light' || context.theme === 'dark') element.dataset['theme'] = context.theme;
    else delete element.dataset['theme'];
    element.dataset['mode'] = context.displayMode === 'fullscreen' ? 'fullscreen' : 'inline';
}

function draw(): void {
    const wide = bridge.hostContext.displayMode === 'fullscreen';
    const context = bridge.hostContext;
    paint(
        root,
        pageView({
            answer,
            failure,
            wide,
            canExpand: !expandRefused && bridge.offers('fullscreen'),
            canSend: bridge.takesMessages(),
            now: Date.now(),
            zone: typeof context['timeZone'] === 'string' ? context['timeZone'] : zone,
            refused,
            tall,
            filter,
            carried: new Set(bundle.reports.keys()),
            serverTools: bridge.offersServerTools(),
            canList: lists(bundle, bridge.offersServerTools()),
            asOfList,
        }),
    );
}

/**
 * Follows the frame: the page's size is said whenever its box changes, so the host fits the frame to the card and nothing
 * scrolls inside it; and whether the card is taller than the height the host names is measured by one function both when
 * the box changes and when the host's context does.
 */
const follower = frameFollower(
    // The card's own box, not the document's: a document is never shorter than its frame, so it could never shrink.
    { context: () => bridge.hostContext, box: () => root.getBoundingClientRect() },
    {
        size: (width, height) => bridge.sizeChanged(width, height),
        tall: (now) => {
            tall = now;
            draw();
        },
    },
);

function follow(): void {
    new ResizeObserver(() => follower.resized()).observe(root);
}

// Every press goes through the pure presses: a sentence of closed words and ids of the runtime's shape, or the pane.
const presses = pressesOf(bridge, {
    refused: () => {
        refused = true;
        draw();
    },
    expanded: (mode) => {
        bridge.hostContext.displayMode = mode;
        theme(bridge.hostContext);
        draw();
    },
    expandRefused: () => {
        expandRefused = true;
        draw();
    },
    filtered: (chosen) => {
        moves.next();
        filter = chosen;
        draw();
    },
    opened: (campaignId) => void openReport(bridge, bundle, campaignId, moves.next(), whisper()).then(show),
    listed: () => void openList(bridge, bundle, moves.next(), whisper()).then(show),
});

/** Whether a move a press makes now whispers the view it shows into the message box. */
function whisper(): boolean {
    return whispers(WHISPER, bridge.reportsMessages(), reached, sinceRead(resultRead, Date.now()));
}

/** A move inside the frame: what it shows, or nothing changed where there was nothing to show. */
function show(screen: Screen | null): void {
    fresh.cancel();
    if (screen === null) return;
    answer = screen.answer;
    asOfList = screen.asOfList;
    bundle = screen.bundle;
    failure = null;
    refused = false;
    draw();
}
// A press is a move inside the card: a card still waiting for its frame is not brought into view after it.
for (const [name, press] of Object.entries(presses))
    define(name, (args) => {
        fresh.cancel();
        return press(args);
    });

startLocale();
theme({});
listen(root);
draw();
follow();
void bridge.start().catch(() => {
    failure = { code: null, message: 'The host did not answer the page.' };
    draw();
});
