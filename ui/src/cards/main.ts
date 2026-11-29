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
import { Bridge, type HostContext, type Port, type ToolResult } from './bridge';
import { pageView } from './page';
import { reviewSentence } from './agent-model';
import { goOf } from './start-model';
import { moreSentence, openSentence } from './today-model';

const root = document.getElementById('card')!;
const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;

let answer: Answer | null = null;
let failure: Refusal | null = null;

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

const port: Port = {
    post: (message) => window.parent.postMessage(message, '*'),
    listen: (receive) =>
        window.addEventListener('message', (event) => {
            if (event.source === window.parent) receive(event.data);
        }),
};

const bridge = new Bridge(port, {
    toolResult: (result) => {
        answer = readAnswer(result.structuredContent);
        failure = answer === null ? { code: null, message: textOf(result) || 'The tool answered with no card.' } : null;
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
            canExpand: bridge.offers('fullscreen'),
            canSend: bridge.takesMessages(),
            now: Date.now(),
            zone: typeof context['timeZone'] === 'string' ? context['timeZone'] : zone,
        }),
    );
}

/** Says the page's height whenever it changes, so the host fits the frame to the card and nothing scrolls inside it. */
function follow(): void {
    let said = '';
    new ResizeObserver(() => {
        // The card's own box, not the document's: a document is never shorter than its frame, so it could never shrink.
        const box = root.getBoundingClientRect();
        const size = { width: Math.ceil(box.width), height: Math.ceil(box.height) };
        const now = `${size.width}x${size.height}`;
        if (now === said) return;
        said = now;
        bridge.sizeChanged(size.width, size.height);
    }).observe(root);
}

define('cards.expand', () => {
    void bridge.requestDisplayMode('fullscreen').then(
        (mode) => {
            if (mode !== null) {
                bridge.hostContext.displayMode = mode;
                theme(bridge.hostContext);
                draw();
            }
        },
        () => {},
    );
});
define('cards.open', ([kind, id]) => {
    if ((kind === 'approval' || kind === 'question') && typeof id === 'string')
        void bridge.sendMessage(openSentence({ kind, id })).catch(() => {});
});
define('cards.review', ([campaignId]) => {
    if (typeof campaignId === 'string') void bridge.sendMessage(reviewSentence(campaignId)).catch(() => {});
});
define('cards.more', ([id, name]) => {
    // A card asked for one agent asks for the rest of that agent's items, never every agent's.
    const campaign = typeof id === 'string' ? { id, name: typeof name === 'string' ? name : id } : null;
    void bridge.sendMessage(moreSentence(campaign)).catch(() => {});
});
define('cards.go', () => {
    // Go is drawn only where it is true; its sentence is read again from the same answer.
    const sentence = answer?.card === 'start' ? goOf(answer.start).sentence : null;
    if (sentence !== null) void bridge.sendMessage(sentence).catch(() => {});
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
