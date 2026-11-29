// The page the host draws for every card: it shakes hands with the host, waits for the tool's result, and paints the
// card it names. Light or dark as the host says (the system's choice where it says nothing), as tall as its content so
// the conversation never holds a scroll inside a scroll, and moved into the pane on "Expand" where the host offers it.
import '../console/console.css';
import '../console/chat-cards.css';
import './cards.css';
import { define, listen } from '../console/actions';
import { paint } from '../console/html';
import { startLocale } from '../platform/i18n';
import { readAnswer, type Answer, type Refusal } from './answer';
import { Bridge, type HostContext, type ToolResult } from './bridge';
import { pageView } from './page';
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

const bridge = new Bridge(port, {
    toolResult: (result) => {
        answer = readAnswer(result.structuredContent);
        failure = answer === null ? { code: null, message: textOf(result) || 'The tool answered with no card.' } : null;
        refused = false;
        draw();
    },
    toolCancelled: (reason) => {
        failure = { code: null, message: reason ?? 'The call was cancelled.' };
        draw();
    },
    context: (context) => {
        theme(context);
        draw();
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
        }),
    );
}

/** The height the host names for the frame, its limit or its size; null where it names none. */
function heightLimit(): number | null {
    const dimensions = bridge.hostContext['containerDimensions'];
    if (typeof dimensions !== 'object' || dimensions === null) return null;
    const { maxHeight, height } = dimensions as { maxHeight?: unknown; height?: unknown };
    const limit = typeof maxHeight === 'number' ? maxHeight : typeof height === 'number' ? height : null;
    return limit !== null && limit > 0 ? limit : null;
}

/** Says the page's height whenever it changes, so the host fits the frame to the card and nothing scrolls inside it. */
function follow(): void {
    let said = '';
    new ResizeObserver(() => {
        // The card's own box, not the document's: a document is never shorter than its frame, so it could never shrink.
        const box = root.getBoundingClientRect();
        const size = { width: Math.ceil(box.width), height: Math.ceil(box.height) };
        // Where the host names a height and the card is taller, the line under an opened item says to read it whole.
        const limit = heightLimit();
        const over = limit !== null && size.height > limit && bridge.hostContext.displayMode !== 'fullscreen';
        if (over !== tall) {
            tall = over;
            draw();
        }
        const now = `${size.width}x${size.height}`;
        if (now === said) return;
        said = now;
        bridge.sizeChanged(size.width, size.height);
    }).observe(root);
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
});
for (const [name, press] of Object.entries(presses)) define(name, (args) => press(args));

startLocale();
theme({});
listen(root);
draw();
follow();
void bridge.start().catch(() => {
    failure = { code: null, message: 'The host did not answer the page.' };
    draw();
});
