// The page's side of the MCP Apps protocol (version 2026-01-26): JSON-RPC 2.0 messages to and from the host that frames
// the page. Written by hand rather than taken from the SDK, whose page bundle is half a megabyte of a general client;
// the page needs a handshake, four notifications in and five requests out. Pure: the window is a port handed in, so a
// Node test drives the whole exchange.

export const protocolVersion = '2026-01-26';

/** Where messages go and come from: the host's frame in the page, a stand-in in a test. */
export interface Port {
    post(message: unknown): void;
    listen(receive: (message: unknown) => void): void;
}

/** What the host says of where the page is drawn; every field optional, merged as the host changes it. */
export interface HostContext {
    theme?: 'light' | 'dark';
    displayMode?: string;
    availableDisplayModes?: string[];
    [key: string]: unknown;
}

/** What the host offers the page; the page reads it only to leave out what it cannot do. */
export type HostCapabilities = Readonly<Record<string, unknown>>;

/** The tool's result, as the host passes it on: the MCP `CallToolResult`. */
export interface ToolResult {
    content?: unknown;
    structuredContent?: unknown;
    isError?: boolean;
    /** What the server put beside the answer for the page; the model is not handed it. */
    _meta?: unknown;
}

export interface Handlers {
    toolInput?: (input: Readonly<Record<string, unknown>>) => void;
    toolResult?: (result: ToolResult) => void;
    toolCancelled?: (reason: string | null) => void;
    /** The context after a change, merged whole: the page redraws from it. */
    context?: (context: HostContext) => void;
    teardown?: () => void;
}

export class HostError extends Error {
    constructor(
        readonly code: number,
        message: string,
    ) {
        super(message);
    }
}

type Bag = Record<string, unknown>;
const bag = (value: unknown): Bag | null =>
    typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Bag) : null;

/** The names the page's own act takes in a message: a text block, the content an array of blocks. */
export function messageParams(text: string): { role: 'user'; content: { type: 'text'; text: string }[] } {
    return { role: 'user', content: [{ type: 'text', text }] };
}

export class Bridge {
    private next = 1;
    private readonly pending = new Map<number, { resolve: (value: unknown) => void; reject: (error: Error) => void }>();
    private context: HostContext = {};
    /** Null until the host answers the handshake: what it offers is not known before. */
    private capabilities: HostCapabilities | null = null;

    constructor(
        private readonly port: Port,
        private readonly handlers: Handlers,
        private readonly app: { name: string; version: string } = { name: 'jason-cards', version: '1' },
    ) {
        // Listening starts before the handshake: the host sends the tool's input and result as soon as it is answered.
        port.listen((message) => this.receive(message));
    }

    get hostContext(): HostContext {
        return this.context;
    }

    get hostCapabilities(): HostCapabilities {
        return this.capabilities ?? {};
    }

    /**
     * Whether the host takes a message into its composer (`ui/message`). Its capabilities name that as `message`; a
     * steering button is hidden only where they are known and lack it, never while the handshake is under way.
     */
    takesMessages(): boolean {
        return this.capabilities === null || this.capabilities['message'] !== undefined;
    }

    /**
     * Whether the host's handshake named `message`: what a steering button assumes while the handshake is under way, a
     * whisper never does.
     */
    reportsMessages(): boolean {
        return this.capabilities !== null && this.capabilities['message'] !== undefined;
    }

    /**
     * Whether the host runs the server's own tools for the page (`tools/call`). Its capabilities name that as
     * `serverTools`; unlike a message, it is never assumed while the handshake is under way.
     */
    offersServerTools(): boolean {
        return this.capabilities !== null && this.capabilities['serverTools'] !== undefined;
    }

    /**
     * Whether the host takes what the page tells the model of its view (`ui/update-model-context`). Its capabilities name
     * that as `updateModelContext`; like the server's tools, it is never assumed while the handshake is under way.
     */
    takesModelContext(): boolean {
        return this.capabilities !== null && this.capabilities['updateModelContext'] !== undefined;
    }

    /**
     * Whether the page may ask for a display mode: where the host's context names its modes, only those; where it names
     * none, the page offers it and learns from the host's answer (a refused request takes the button away).
     */
    offers(mode: string): boolean {
        const named = this.context.availableDisplayModes;
        return named === undefined ? true : named.includes(mode);
    }

    /** The handshake: `ui/initialize`, the host's answer kept, then `ui/notifications/initialized`. */
    async start(): Promise<void> {
        const result = bag(
            await this.request('ui/initialize', {
                appInfo: this.app,
                appCapabilities: { availableDisplayModes: ['inline', 'fullscreen'] },
                protocolVersion,
            }),
        );
        this.capabilities = bag(result?.['hostCapabilities']) ?? {};
        this.context = { ...(bag(result?.['hostContext']) ?? {}) };
        this.notify('ui/notifications/initialized', {});
        this.handlers.context?.(this.context);
    }

    /** Puts a sentence into the composer for the person to send; the host may ask them first. */
    sendMessage(text: string): Promise<unknown> {
        return this.request('ui/message', messageParams(text));
    }

    /** Calls one of the server's tools through the host; refused, asking nothing, where the host does not offer it. */
    async callServerTool(name: string, args: Record<string, unknown>): Promise<ToolResult> {
        if (!this.offersServerTools()) throw new HostError(-32601, 'The host runs no server tools for the page.');
        return (bag(await this.request('tools/call', { name, arguments: args })) ?? {}) as ToolResult;
    }

    /** Tells the model what the page shows now, replacing what it said before; nothing where the host does not take it. */
    async updateModelContext(text: string): Promise<unknown> {
        if (!this.takesModelContext()) return null;
        return this.request('ui/update-model-context', { content: [{ type: 'text', text }] });
    }

    /** Asks to be drawn inline or in the pane; the host answers with the mode it set. */
    async requestDisplayMode(mode: 'inline' | 'fullscreen'): Promise<string | null> {
        const result = bag(await this.request('ui/request-display-mode', { mode }));
        const set = result?.['mode'];
        return typeof set === 'string' ? set : null;
    }

    /** The page's size after a change, so the host fits the frame to it. */
    sizeChanged(width: number, height: number): void {
        this.notify('ui/notifications/size-changed', { width, height });
    }

    request(method: string, params: unknown): Promise<unknown> {
        const id = this.next++;
        return new Promise((resolve, reject) => {
            this.pending.set(id, { resolve, reject });
            this.port.post({ jsonrpc: '2.0', id, method, params });
        });
    }

    private notify(method: string, params: unknown): void {
        this.port.post({ jsonrpc: '2.0', method, params });
    }

    private answer(id: unknown, outcome: { result: unknown } | { error: { code: number; message: string } }): void {
        this.port.post({ jsonrpc: '2.0', id, ...outcome });
    }

    private receive(message: unknown): void {
        const read = bag(message);
        if (read === null || read['jsonrpc'] !== '2.0') return;
        const method = read['method'];
        const id = read['id'];
        if (typeof method !== 'string') {
            if (typeof id === 'number') this.settle(id, read);
            return;
        }
        const params = bag(read['params']) ?? {};
        if (id !== undefined && id !== null) {
            this.answerRequest(id, method);
            return;
        }
        switch (method) {
            case 'ui/notifications/tool-input':
                this.handlers.toolInput?.(bag(params['arguments']) ?? {});
                return;
            case 'ui/notifications/tool-result':
                this.handlers.toolResult?.(params as ToolResult);
                return;
            case 'ui/notifications/tool-cancelled':
                this.handlers.toolCancelled?.(typeof params['reason'] === 'string' ? params['reason'] : null);
                return;
            case 'ui/notifications/host-context-changed':
                this.context = { ...this.context, ...params };
                this.handlers.context?.(this.context);
                return;
        }
    }

    /** The host's requests: teardown and ping are answered; any other is refused, as JSON-RPC says. */
    private answerRequest(id: unknown, method: string): void {
        if (method === 'ui/resource-teardown') {
            this.handlers.teardown?.();
            this.answer(id, { result: {} });
        } else if (method === 'ping') {
            this.answer(id, { result: {} });
        } else {
            this.answer(id, { error: { code: -32601, message: `Method not found: ${method}` } });
        }
    }

    private settle(id: number, read: Bag): void {
        const waiting = this.pending.get(id);
        if (waiting === undefined) return;
        this.pending.delete(id);
        const error = bag(read['error']);
        if (error !== null)
            waiting.reject(
                new HostError(
                    typeof error['code'] === 'number' ? error['code'] : -32603,
                    typeof error['message'] === 'string' ? error['message'] : 'The host refused.',
                ),
            );
        else waiting.resolve(read['result']);
    }
}
