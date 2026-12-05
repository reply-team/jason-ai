import { describe, expect, it } from 'vitest';
import {
    Bridge,
    HostError,
    protocolVersion,
    type Handlers,
    type HostContext,
    type Port,
    type ToolResult,
} from './bridge';

/** A host's frame, as a test holds it: what the page posted, and a way to deliver what the host says. */
function host() {
    const sent: Record<string, unknown>[] = [];
    let receive: (message: unknown) => void = () => {};
    const port: Port = {
        post: (message) => sent.push(message as Record<string, unknown>),
        listen: (handler) => {
            receive = handler;
        },
    };
    return { port, sent, say: (message: unknown) => receive(message) };
}

const initialized = (sent: Record<string, unknown>[]) =>
    sent.filter((each) => each['method'] === 'ui/notifications/initialized');

async function started(handlers: Handlers = {}, context: HostContext = { theme: 'dark' }) {
    const frame = host();
    const bridge = new Bridge(frame.port, handlers);
    const starting = bridge.start();
    frame.say({
        jsonrpc: '2.0',
        id: frame.sent[0]!['id'],
        result: {
            protocolVersion,
            hostInfo: { name: 'host', version: '1' },
            hostCapabilities: { openLinks: {} },
            hostContext: context,
        },
    });
    await starting;
    return { ...frame, bridge };
}

describe('the handshake', () => {
    it('asks ui/initialize with the protocol version and the two display modes, then says it is initialized', async () => {
        const frame = host();
        const bridge = new Bridge(frame.port, {});
        const starting = bridge.start();
        expect(frame.sent).toEqual([
            {
                jsonrpc: '2.0',
                id: 1,
                method: 'ui/initialize',
                params: {
                    appInfo: { name: 'jason-cards', version: '1' },
                    appCapabilities: { availableDisplayModes: ['inline', 'fullscreen'] },
                    protocolVersion: '2026-01-26',
                },
            },
        ]);
        expect(initialized(frame.sent)).toEqual([]);
        frame.say({ jsonrpc: '2.0', id: 1, result: { hostContext: { theme: 'light' }, hostCapabilities: {} } });
        await starting;
        expect(frame.sent[1]).toEqual({ jsonrpc: '2.0', method: 'ui/notifications/initialized', params: {} });
        expect(bridge.hostContext.theme).toBe('light');
    });

    it('keeps what the host offers and tells the page its context', async () => {
        const contexts: HostContext[] = [];
        const { bridge } = await started(
            { context: (context) => contexts.push(context) },
            {
                theme: 'dark',
                availableDisplayModes: ['inline', 'fullscreen'],
            },
        );
        expect(bridge.hostCapabilities).toEqual({ openLinks: {} });
        expect(bridge.offers('fullscreen')).toBe(true);
        expect(bridge.offers('pip')).toBe(false);
        expect(contexts).toEqual([{ theme: 'dark', availableDisplayModes: ['inline', 'fullscreen'] }]);
    });

    it('follows the modes the host context names, and offers the pane where it names none', async () => {
        const named = await started({}, { theme: 'light', availableDisplayModes: ['inline'] });
        expect(named.bridge.offers('fullscreen')).toBe(false);
        const unnamed = await started({}, { theme: 'light' });
        expect(unnamed.bridge.offers('fullscreen')).toBe(true);
    });

    it('rejects when the host refuses it', async () => {
        const frame = host();
        const starting = new Bridge(frame.port, {}).start();
        frame.say({ jsonrpc: '2.0', id: 1, error: { code: -32600, message: 'no' } });
        await expect(starting).rejects.toEqual(new HostError(-32600, 'no'));
        expect(initialized(frame.sent)).toEqual([]);
    });
});

describe('whether the host takes a message', () => {
    /** The capabilities the Code tab of the desktop app answered the handshake with, as seen in the look. */
    const codeTab = {
        openLinks: {},
        serverResources: {},
        logging: {},
        sandbox: { csp: { connectDomains: [] } },
        updateModelContext: { text: {}, image: {} },
        message: { text: {} },
    };

    async function answeredWith(hostCapabilities: unknown) {
        const frame = host();
        const bridge = new Bridge(frame.port, {});
        const starting = bridge.start();
        frame.say({ jsonrpc: '2.0', id: 1, result: { hostCapabilities, hostContext: { theme: 'dark' } } });
        await starting;
        return bridge;
    }

    it('is yes in the Code tab, whose capabilities name message', async () => {
        expect((await answeredWith(codeTab)).takesMessages()).toBe(true);
    });

    it('is no only where the capabilities are known and lack it', async () => {
        const without = Object.fromEntries(Object.entries(codeTab).filter(([name]) => name !== 'message'));
        expect((await answeredWith(without)).takesMessages()).toBe(false);
        expect(new Bridge(host().port, {}).takesMessages()).toBe(true);
    });

    it('is reported only once the handshake named message: never assumed while it is under way', async () => {
        expect((await answeredWith(codeTab)).reportsMessages()).toBe(true);
        const without = Object.fromEntries(Object.entries(codeTab).filter(([name]) => name !== 'message'));
        expect((await answeredWith(without)).reportsMessages()).toBe(false);
        expect(new Bridge(host().port, {}).reportsMessages()).toBe(false);
    });
});

describe("whether the host runs the server's tools for the page", () => {
    async function answeredWith(hostCapabilities: unknown) {
        const frame = host();
        const bridge = new Bridge(frame.port, {});
        const starting = bridge.start();
        frame.say({ jsonrpc: '2.0', id: 1, result: { hostCapabilities, hostContext: {} } });
        await starting;
        return { ...frame, bridge };
    }

    it('is no in the Code tab, whose capabilities name no serverTools, and while the handshake is under way', async () => {
        expect(
            (
                await answeredWith({ message: { text: {} }, updateModelContext: { text: {} } })
            ).bridge.offersServerTools(),
        ).toBe(false);
        expect(new Bridge(host().port, {}).offersServerTools()).toBe(false);
    });

    it('is yes where they name serverTools, and a call is tools/call with the tool and its arguments', async () => {
        const { bridge, sent, say } = await answeredWith({ serverTools: {} });
        expect(bridge.offersServerTools()).toBe(true);
        const calling = bridge.callServerTool('show_agent', { campaign_id: 'cmp_1' });
        expect(sent.at(-1)).toEqual({
            jsonrpc: '2.0',
            id: 2,
            method: 'tools/call',
            params: { name: 'show_agent', arguments: { campaign_id: 'cmp_1' } },
        });
        say({ jsonrpc: '2.0', id: 2, result: { structuredContent: { card: 'agent' }, _meta: { m: 1 } } });
        await expect(calling).resolves.toEqual({ structuredContent: { card: 'agent' }, _meta: { m: 1 } });
    });

    it('refuses to call where the host does not offer it, asking it nothing', async () => {
        const { bridge, sent } = await answeredWith({ message: {} });
        const before = sent.length;
        await expect(bridge.callServerTool('show_agent', {})).rejects.toBeInstanceOf(HostError);
        expect(sent.length).toBe(before);
    });
});

describe('what the page tells the model', () => {
    async function answeredWith(hostCapabilities: unknown) {
        const frame = host();
        const bridge = new Bridge(frame.port, {});
        const starting = bridge.start();
        frame.say({ jsonrpc: '2.0', id: 1, result: { hostCapabilities, hostContext: {} } });
        await starting;
        return { ...frame, bridge };
    }

    it('says what is on screen as ui/update-model-context with one text block', async () => {
        const { bridge, sent } = await answeredWith({ updateModelContext: { text: {} } });
        void bridge.updateModelContext('The card shows the list of agents.');
        expect(sent.at(-1)).toEqual({
            jsonrpc: '2.0',
            id: 2,
            method: 'ui/update-model-context',
            params: { content: [{ type: 'text', text: 'The card shows the list of agents.' }] },
        });
    });

    it('says nothing while the handshake is under way: what the host takes is not assumed before it answers', async () => {
        const frame = host();
        const bridge = new Bridge(frame.port, {});
        void bridge.start();
        const before = frame.sent.length;
        expect(bridge.takesModelContext()).toBe(false);
        await bridge.updateModelContext('The card shows the list of agents.');
        expect(frame.sent.length).toBe(before);
        expect(frame.sent.some((each) => each['method'] === 'ui/update-model-context')).toBe(false);
    });

    it('says nothing where the capabilities are known and lack it', async () => {
        const { bridge, sent } = await answeredWith({ message: {} });
        const before = sent.length;
        await bridge.updateModelContext('The card shows the list of agents.');
        expect(sent.length).toBe(before);
    });
});

describe('what the host sends', () => {
    it('hands on the tool input and the tool result, even when they arrive before the handshake ends', () => {
        const inputs: unknown[] = [];
        const results: ToolResult[] = [];
        const frame = host();
        new Bridge(frame.port, {
            toolInput: (input) => inputs.push(input),
            toolResult: (result) => results.push(result),
        });
        frame.say({
            jsonrpc: '2.0',
            method: 'ui/notifications/tool-input',
            params: { arguments: { campaign: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01' } },
        });
        frame.say({
            jsonrpc: '2.0',
            method: 'ui/notifications/tool-result',
            params: { content: [{ type: 'text', text: 'two wait' }], structuredContent: { card: 'today' } },
        });
        expect(inputs).toEqual([{ campaign: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01' }]);
        expect(results).toEqual([
            { content: [{ type: 'text', text: 'two wait' }], structuredContent: { card: 'today' } },
        ]);
    });

    it('merges a change of context into what it holds', async () => {
        const contexts: HostContext[] = [];
        const { say, bridge } = await started(
            { context: (context) => contexts.push({ ...context }) },
            {
                theme: 'light',
                displayMode: 'inline',
            },
        );
        say({ jsonrpc: '2.0', method: 'ui/notifications/host-context-changed', params: { theme: 'dark' } });
        expect(bridge.hostContext).toEqual({ theme: 'dark', displayMode: 'inline' });
        expect(contexts.at(-1)).toEqual({ theme: 'dark', displayMode: 'inline' });
    });

    it('answers a teardown with an empty result, after telling the page', async () => {
        let tornDown = false;
        const { say, sent } = await started({ teardown: () => (tornDown = true) });
        say({ jsonrpc: '2.0', id: 'td-1', method: 'ui/resource-teardown', params: { reason: 'closed' } });
        expect(tornDown).toBe(true);
        expect(sent.at(-1)).toEqual({ jsonrpc: '2.0', id: 'td-1', result: {} });
    });

    it('answers a ping, and refuses a request it does not know', async () => {
        const { say, sent } = await started();
        say({ jsonrpc: '2.0', id: 7, method: 'ping' });
        expect(sent.at(-1)).toEqual({ jsonrpc: '2.0', id: 7, result: {} });
        say({ jsonrpc: '2.0', id: 8, method: 'tools/call', params: {} });
        expect(sent.at(-1)).toEqual({
            jsonrpc: '2.0',
            id: 8,
            error: { code: -32601, message: 'Method not found: tools/call' },
        });
    });

    it('ignores what is not JSON-RPC 2.0, and an answer to nothing it asked', async () => {
        const results: ToolResult[] = [];
        const { say, sent } = await started({ toolResult: (result) => results.push(result) });
        const before = sent.length;
        say('hello');
        say({ method: 'ui/notifications/tool-result', params: {} });
        say({ jsonrpc: '2.0', id: 99, result: {} });
        expect(results).toEqual([]);
        expect(sent).toHaveLength(before);
    });
});

describe('what the page asks', () => {
    it('puts a sentence into the composer as a user message whose content is an array of blocks', async () => {
        const { bridge, say, sent } = await started();
        const sending = bridge.sendMessage('Open the question q_1 in the Needs you card.');
        const asked = sent.at(-1)!;
        expect(asked).toEqual({
            jsonrpc: '2.0',
            id: 2,
            method: 'ui/message',
            params: { role: 'user', content: [{ type: 'text', text: 'Open the question q_1 in the Needs you card.' }] },
        });
        say({ jsonrpc: '2.0', id: 2, result: {} });
        await expect(sending).resolves.toEqual({});
    });

    it('asks for the pane and says which mode the host set', async () => {
        const { bridge, say, sent } = await started();
        const moving = bridge.requestDisplayMode('fullscreen');
        expect(sent.at(-1)).toEqual({
            jsonrpc: '2.0',
            id: 2,
            method: 'ui/request-display-mode',
            params: { mode: 'fullscreen' },
        });
        say({ jsonrpc: '2.0', id: 2, result: { mode: 'fullscreen' } });
        await expect(moving).resolves.toBe('fullscreen');
    });

    it('says its size as a notification', async () => {
        const { bridge, sent } = await started();
        bridge.sizeChanged(640, 412);
        expect(sent.at(-1)).toEqual({
            jsonrpc: '2.0',
            method: 'ui/notifications/size-changed',
            params: { width: 640, height: 412 },
        });
    });

    it('rejects a request the host refused, with its code and words', async () => {
        const { bridge, say } = await started();
        const sending = bridge.sendMessage('x');
        say({ jsonrpc: '2.0', id: 2, error: { code: -32000, message: 'The person declined.' } });
        await expect(sending).rejects.toEqual(new HostError(-32000, 'The person declined.'));
    });
});
