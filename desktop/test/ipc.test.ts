import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';
import { eventChannels, handle, invokeChannels, refusalOf, RefusedSender, runtimeAway, type IpcRegistrar, type SenderFrame } from '../src/ipc.ts';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const origin = 'http://127.0.0.1:41234';
const top = (url: string): SenderFrame => ({ url, parent: null });

// ---- The origin check ----------------------------------------------------------------------------------------------

test('a call from the runtime’s page in the top frame is answered', () => {
    assert.equal(refusalOf(top(`${origin}/ui/#/connect`), origin), null);
});

test('a call from another origin is refused', () => {
    assert.equal(refusalOf(top('https://example.com/ui/'), origin), 'other_origin');
    assert.equal(refusalOf(top('http://127.0.0.1:9999/ui/'), origin), 'other_origin');
    assert.equal(refusalOf(top('http://localhost:41234/ui/'), origin), 'other_origin');
});

test('a call from a subframe is refused, even one at the runtime’s origin', () => {
    assert.equal(refusalOf({ url: `${origin}/ui/`, parent: { url: `${origin}/ui/` } }, origin), 'subframe');
});

test('a call from a file: page is refused', () => {
    assert.equal(refusalOf(top('file:///C:/app/shell/starting.html'), origin), 'other_origin');
    assert.equal(refusalOf(top('file:///C:/app/shell/starting.html'), 'null'), 'other_origin');
});

test('a call from a frame already gone, or while no runtime has an origin, is refused', () => {
    assert.equal(refusalOf(null, origin), 'no_frame');
    assert.equal(refusalOf(top(`${origin}/ui/`), null), 'no_runtime');
    assert.equal(refusalOf(top('not a url'), origin), 'other_origin');
});

test('a refused call never reaches its handler, and the refusal is told only the channel', () => {
    const registered = new Map<string, (event: { senderFrame: SenderFrame | null }, ...args: unknown[]) => unknown>();
    const ipc: IpcRegistrar = { handle: (channel, listener) => void registered.set(channel, listener) };
    const ran: unknown[][] = [];
    const refusals: [string, string][] = [];
    handle(ipc, 'setup.connectReplyWithKey', () => origin, (...args) => ran.push(args), (channel, why) => refusals.push([channel, why]));

    const listener = registered.get('jason:setup.connectReplyWithKey');
    assert.ok(listener);
    assert.throws(() => listener({ senderFrame: top('https://example.com/') }, 'planted-key'), RefusedSender);
    assert.throws(() => listener({ senderFrame: { url: `${origin}/ui/`, parent: {} } }, 'planted-key'), RefusedSender);
    assert.throws(() => listener({ senderFrame: top('file:///x.html') }, 'planted-key'), RefusedSender);
    assert.deepEqual(ran, []);
    assert.deepEqual(refusals, [
        ['jason:setup.connectReplyWithKey', 'other_origin'],
        ['jason:setup.connectReplyWithKey', 'subframe'],
        ['jason:setup.connectReplyWithKey', 'other_origin'],
    ]);
    listener({ senderFrame: top(`${origin}/ui/`) }, 'the-key');
    assert.deepEqual(ran, [['the-key']]);
});

test('while no runtime runs a call never reaches its handler either, and the page is told how to start Jason; any other sender is told what it always was', () => {
    let listener: ((event: { senderFrame: SenderFrame | null }, ...args: unknown[]) => unknown) | null = null;
    let running: string | null = null;
    let ran = 0;
    const refusals: string[] = [];
    handle({ handle: (_channel, each) => void (listener = each) }, 'chat.createAgent', () => running, () => ++ran, (_channel, why) => refusals.push(why));
    const ask = (senderFrame: SenderFrame | null) => () => listener!({ senderFrame }, 'a-click');

    assert.equal(runtimeAway, 'Jason is not running. Start it with jason runtime start in a terminal, then try again.');
    assert.throws(ask(top(`${origin}/ui/#/start`)), { message: runtimeAway });
    for (const other of [null, top('file:///x.html'), top('https://example.com/ui/'), top('not a url'), { url: `${origin}/ui/`, parent: {} }])
        assert.throws(ask(other), RefusedSender, other?.url);
    assert.equal(ran, 0);
    assert.deepEqual(refusals, ['no_runtime', 'no_frame', 'other_origin', 'other_origin', 'other_origin', 'subframe']);

    // The runtime back, on this port: the page is answered again, and a page of another port is a stranger's.
    running = origin;
    assert.equal(ask(top(`${origin}/ui/`))(), 1);
    assert.throws(ask(top('http://127.0.0.1:9999/ui/')), RefusedSender);
});

// ---- The seam the preload exposes ----------------------------------------------------------------------------------

interface Recorded {
    exposed: Map<string, unknown>;
    invoked: { channel: string; args: unknown[] }[];
    listening: string[];
    /** The files whose path the preload asked Electron for, by name. */
    paths: string[];
}

/** Runs the preload as Electron would, in a page of that protocol, with an Electron that records what it is asked. */
function runPreload(protocol = 'http:'): Recorded {
    const source = readFileSync(join(root, 'src', 'preload.ts'), 'utf8');
    const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } });
    const recorded: Recorded = { exposed: new Map(), invoked: [], listening: [], paths: [] };
    const electron = {
        contextBridge: { exposeInMainWorld: (name: string, api: unknown) => void recorded.exposed.set(name, api) },
        ipcRenderer: {
            invoke: (channel: string, ...args: unknown[]) => {
                recorded.invoked.push({ channel, args });
                return Promise.resolve();
            },
            on: (channel: string) => void recorded.listening.push(channel),
            removeListener: () => undefined,
        },
        webUtils: {
            getPathForFile: (file: { name: string }) => {
                recorded.paths.push(file.name);
                return `/dropped/${file.name}`;
            },
        },
    };
    const required = (name: string) => {
        if (name !== 'electron') throw new Error(`a sandboxed preload may require only electron, not ${name}`);
        return electron;
    };
    const module = { exports: {} };
    new Function('require', 'module', 'exports', 'process', 'location', outputText)(required, module, module.exports, { platform: 'win32' }, { protocol });
    return recorded;
}

function shape(value: unknown): unknown {
    if (typeof value === 'function') return 'function';
    if (typeof value === 'object' && value !== null) return Object.fromEntries(Object.entries(value).map(([key, inner]) => [key, shape(inner)]));
    return typeof value;
}

test('the preload exposes window.jasonDesktop with exactly the seam, and nothing else on the window', () => {
    const { exposed } = runPreload();
    assert.deepEqual([...exposed.keys()], ['jasonDesktop']);
    assert.deepEqual(shape(exposed.get('jasonDesktop')), {
        platform: 'string',
        onCommand: 'function',
        chat: {
            send: 'function',
            stop: 'function',
            answer: 'function',
            onEvent: 'function',
            list: 'function',
            open: 'function',
            create: 'function',
            begins: { 0: 'string', 1: 'string' },
            createAgent: 'function',
            remove: 'function',
            restart: 'function',
            attach: 'function',
            rename: 'function',
            setMode: 'function',
            openFolder: 'function',
            feed: 'function',
            cardRefused: 'function',
            pathOf: 'function',
        },
        theme: { get: 'function', set: 'function' },
        updates: { key: 'function', item: 'function', press: 'function', onChanged: 'function' },
        dailyTrends: { get: 'function', set: 'function' },
        mode: { get: 'function', set: 'function', onPreparing: 'function' },
        openIn: { targets: 'function', open: 'function', continueChat: 'function', changeJason: 'function' },
        pairing: { paired: 'function' },
        links: {
            take: 'function',
            onOpen: 'function',
        },
        setup: {
            status: 'function',
            connectReply: 'function',
            connectReplyWithKey: 'function',
            setProviderKey: 'function',
            installProgram: 'function',
            useProgram: 'function',
            installPlugin: 'function',
            updatePlugins: 'function',
            removePlugin: 'function',
            pluginCatalog: 'function',
            pluginInfo: 'function',
            replyConnect: 'function',
            replyReconnect: 'function',
            replyLimits: 'function',
            replyPause: 'function',
            replyResume: 'function',
            replyUnblock: 'function',
            replyDelete: 'function',
            makeDefault: 'function',
            chooseTeam: 'function',
            addAccount: 'function',
            signOut: 'function',
            removeAccount: 'function',
            keepChange: 'function',
            changeTeam: 'function',
            cancelSignIn: 'function',
            onChanged: 'function',
        },
    });
});

test('the preload says which words of beginning its chat.create takes, so a page draws a button for a chat begun elsewhere only where this desktop marks it', () => {
    const { exposed } = runPreload();
    const seam = exposed.get('jasonDesktop') as { chat: { begins: unknown } };
    assert.deepEqual(seam.chat.begins, ['start', 'plugin']);
});

test('a dropped file’s path is read in the preload for a page served over http alone: any other page is told none', () => {
    const asked = (protocol: string) => {
        const recorded = runPreload(protocol);
        const seam = recorded.exposed.get('jasonDesktop') as { chat: { pathOf(file: { name: string }): string } };
        return { path: seam.chat.pathOf({ name: 'a.txt' }), read: recorded.paths, invoked: recorded.invoked };
    };
    assert.deepEqual(asked('http:'), { path: '/dropped/a.txt', read: ['a.txt'], invoked: [] });
    for (const protocol of ['file:', 'https:', 'data:', 'about:', 'devtools:'])
        assert.deepEqual(asked(protocol), { path: '', read: [], invoked: [] }, protocol);
});

test('each member of the seam calls the channel ipc.ts checks, with its own arguments only: an account where the page names one, and none where it does not', () => {
    const recorded = runPreload();
    const outbound = { type: 'reply', name: 'outbound' };
    const api = recorded.exposed.get('jasonDesktop') as Record<string, Record<string, (...args: unknown[]) => unknown>>;
    const calls: [string, unknown[]][] = [
        ['chat.send', ['c1', 'hello', { host: 'claude' }]],
        ['chat.stop', ['c1']],
        ['chat.answer', ['c1', 'r1', { allow: true, always: false }]],
        ['chat.list', []],
        ['chat.open', ['conv_01']],
        ['chat.create', ['cmp_01']],
        ['chat.createAgent', ['0b5c1e4f-1d7a-4c3e-9f6b-2a8d4e6f8a10']],
        ['chat.remove', ['conv_01']],
        ['chat.restart', ['conv_01']],
        ['chat.attach', ['conv_01', 'cmp_01']],
        ['chat.rename', ['conv_01', 'Mine']],
        ['chat.setMode', ['conv_01', 'plan_only', 'claude']],
        ['chat.openFolder', ['01JD0000000000000000000000-1788000000000']],
        ['chat.feed', [[], { catchUp: true }]],
        ['chat.cardRefused', ['conv_01', 'choice', 'schema']],
        ['links.take', []],
        ['pairing.paired', ['uit_01JD0000000000000000000002']],
        ['theme.get', []],
        ['theme.set', ['dark']],
        ['updates.key', []],
        ['updates.item', []],
        ['updates.press', ['Restart Jason and Its Runtime to Install 0.48.6', { ask: true }]],
        ['dailyTrends.get', []],
        ['dailyTrends.set', [false]],
        ['mode.get', []],
        ['mode.set', ['demo']],
        ['openIn.targets', ['cmp_01', 'conv_01']],
        ['openIn.open', ['vscode', 'cmp_01', { keep: false }]],
        ['openIn.continueChat', ['conv_01']],
        ['openIn.changeJason', []],
        ['setup.status', []],
        ['setup.connectReply', [outbound]],
        ['setup.connectReplyWithKey', ['k']],
        ['setup.setProviderKey', ['deepseek', 'k']],
        ['setup.installProgram', ['claude']],
        ['setup.useProgram', ['codex']],
        ['setup.installPlugin', ['hubspot']],
        ['setup.updatePlugins', []],
        ['setup.removePlugin', ['slack']],
        ['setup.pluginCatalog', []],
        ['setup.pluginInfo', ['hubspot']],
        ['setup.replyConnect', ['email', { provider: 'gmail', copy: true }, outbound]],
        ['setup.replyReconnect', ['linkedin', '34', { copy: false }]],
        ['setup.replyLimits', ['12', 200, outbound]],
        ['setup.replyPause', ['34', outbound]],
        ['setup.replyResume', ['34']],
        ['setup.replyUnblock', ['12', outbound]],
        ['setup.replyDelete', ['linkedin', '34', { force: true }, outbound]],
        ['setup.makeDefault', [outbound]],
        ['setup.chooseTeam', [outbound, '9']],
        ['setup.addAccount', ['Made-up Ops']],
        ['setup.signOut', [outbound]],
        ['setup.removeAccount', [outbound]],
        ['setup.keepChange', [outbound]],
        ['setup.changeTeam', [outbound, '9']],
        ['setup.cancelSignIn', [outbound]],
    ];
    for (const [member, args] of calls) {
        const [group, name] = member.split('.') as [string, string];
        void api[group]?.[name]?.(...args);
    }
    assert.deepEqual(
        recorded.invoked,
        calls.map(([member, args]) => ({ channel: invokeChannels[member as keyof typeof invokeChannels], args })),
    );
    assert.deepEqual(Object.keys(invokeChannels).sort(), calls.map(([member]) => member).sort());

    (api as unknown as { onCommand: (handler: () => void) => () => void }).onCommand(() => undefined);
    void api.chat?.onEvent?.(() => undefined);
    void api.setup?.onChanged?.(() => undefined);
    void api.links?.onOpen?.(() => undefined);
    void api.mode?.onPreparing?.(() => undefined);
    void api.updates?.onChanged?.(() => undefined);
    assert.deepEqual(recorded.listening, [eventChannels.command, eventChannels['chat.event'], eventChannels['setup.changed'], eventChannels['links.open'], eventChannels['mode.preparing'], eventChannels['updates.changed']]);
});

test('Update names a plugin on the channel only where the page names one: with none, every package the release publishes', () => {
    const recorded = runPreload();
    const api = recorded.exposed.get('jasonDesktop') as { setup: { updatePlugins(pluginId?: string): unknown } };
    void api.setup.updatePlugins();
    void api.setup.updatePlugins('slack');
    assert.deepEqual(recorded.invoked, [
        { channel: invokeChannels['setup.updatePlugins'], args: [] },
        { channel: invokeChannels['setup.updatePlugins'], args: ['slack'] },
    ]);
});
