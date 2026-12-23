/**
 * The IPC the page may use, and the one place a handler for it is registered. Every call is answered only when it came
 * from the top frame of a page at the runtime's loopback origin; a subframe, another origin, a `file:` page or a frame
 * already gone is refused before the handler runs.
 */

import { loopbackOrigin } from './descriptor.ts';

/** The calls the page makes, by the member of `window.jasonDesktop` that makes them. */
export const invokeChannels = {
    'setup.status': 'jason:setup.status',
    'setup.connectReply': 'jason:setup.connectReply',
    'setup.connectReplyWithKey': 'jason:setup.connectReplyWithKey',
    'setup.setProviderKey': 'jason:setup.setProviderKey',
    'setup.installProgram': 'jason:setup.installProgram',
    'setup.useProgram': 'jason:setup.useProgram',
    'setup.installPlugin': 'jason:setup.installPlugin',
    'setup.updatePlugins': 'jason:setup.updatePlugins',
    'setup.removePlugin': 'jason:setup.removePlugin',
    'setup.pluginCatalog': 'jason:setup.pluginCatalog',
    'setup.pluginInfo': 'jason:setup.pluginInfo',
    'setup.replyConnect': 'jason:setup.replyConnect',
    'setup.replyReconnect': 'jason:setup.replyReconnect',
    'setup.replyLimits': 'jason:setup.replyLimits',
    'setup.replyPause': 'jason:setup.replyPause',
    'setup.replyResume': 'jason:setup.replyResume',
    'setup.replyUnblock': 'jason:setup.replyUnblock',
    'setup.replyDelete': 'jason:setup.replyDelete',
    'setup.makeDefault': 'jason:setup.makeDefault',
    'setup.chooseTeam': 'jason:setup.chooseTeam',
    'setup.addAccount': 'jason:setup.addAccount',
    'setup.signOut': 'jason:setup.signOut',
    'setup.removeAccount': 'jason:setup.removeAccount',
    'setup.keepChange': 'jason:setup.keepChange',
    'setup.changeTeam': 'jason:setup.changeTeam',
    'setup.cancelSignIn': 'jason:setup.cancelSignIn',
    'theme.get': 'jason:theme.get',
    'theme.set': 'jason:theme.set',
    'updates.key': 'jason:updates.key',
    'updates.item': 'jason:updates.item',
    'updates.press': 'jason:updates.press',
    'dailyTrends.get': 'jason:dailyTrends.get',
    'dailyTrends.set': 'jason:dailyTrends.set',
    'mode.get': 'jason:mode.get',
    'mode.set': 'jason:mode.set',
    'chat.send': 'jason:chat.send',
    'chat.stop': 'jason:chat.stop',
    'chat.answer': 'jason:chat.answer',
    'chat.list': 'jason:chat.list',
    'chat.open': 'jason:chat.open',
    'chat.create': 'jason:chat.create',
    'chat.createAgent': 'jason:chat.createAgent',
    'chat.remove': 'jason:chat.remove',
    'chat.restart': 'jason:chat.restart',
    'chat.attach': 'jason:chat.attach',
    'chat.rename': 'jason:chat.rename',
    'chat.setMode': 'jason:chat.setMode',
    'chat.openFolder': 'jason:chat.openFolder',
    'chat.feed': 'jason:chat.feed',
    'chat.cardRefused': 'jason:chat.cardRefused',
    'openIn.targets': 'jason:openIn.targets',
    'openIn.open': 'jason:openIn.open',
    'openIn.continueChat': 'jason:openIn.continueChat',
    'openIn.changeJason': 'jason:openIn.changeJason',
    'links.take': 'jason:links.take',
    'pairing.paired': 'jason:pairing.paired',
} as const;

/** What the desktop sends the page. */
export const eventChannels = {
    command: 'jason:command',
    'chat.event': 'jason:chat.event',
    'setup.changed': 'jason:setup.changed',
    'links.open': 'jason:links.open',
    'mode.preparing': 'jason:mode.preparing',
    'updates.changed': 'jason:updates.changed',
} as const;

export type InvokeMember = keyof typeof invokeChannels;

/** The part of a sender's frame the check reads: Electron's `WebFrameMain` has both. */
export interface SenderFrame {
    url: string;
    parent: unknown;
}

export type Refusal = 'no_frame' | 'subframe' | 'other_origin' | 'no_runtime';

/**
 * Why a sender is refused, or null when it is the runtime's page in the top frame. While no runtime runs there is no
 * origin to hold a page to, so every sender is refused: a page of the loopback address as `no_runtime`, which the window's
 * own page is, and any other as it always is.
 */
export function refusalOf(frame: SenderFrame | null | undefined, origin: string | null): Refusal | null {
    if (!frame) return 'no_frame';
    if (frame.parent !== null && frame.parent !== undefined) return 'subframe';
    let url: URL;
    try {
        url = new URL(frame.url);
    } catch {
        return 'other_origin';
    }
    // A file: page's origin is the string "null", and an origin the runtime never had is null here: neither matches.
    if (origin === null) return loopbackOrigin(frame.url) === null ? 'other_origin' : 'no_runtime';
    if (url.protocol !== 'http:' || url.origin !== origin) return 'other_origin';
    return null;
}

/** The registration surface of Electron's `ipcMain` that this module uses. */
export interface IpcRegistrar {
    handle(channel: string, listener: (event: { senderFrame: SenderFrame | null }, ...args: unknown[]) => unknown): void;
}

/** A member's handler, as it is registered: the arguments the page sent, and its answer. */
type Handler = (...args: unknown[]) => unknown;

/** What any act says while no runtime runs: that Jason is stopped, and how it is started again. */
export const runtimeAway = 'Jason is not running. Start it with jason runtime start in a terminal, then try again.';

export class RefusedSender extends Error {
    constructor() {
        super('This window may not ask that.');
    }
}

/**
 * Registers the handler for one member. `origin` is read on every call, because the runtime can restart on another
 * port; `refused` is told the channel, so the refusal can be logged without anything the sender sent.
 */
export function handle(
    ipc: IpcRegistrar,
    member: InvokeMember,
    origin: () => string | null,
    handler: Handler,
    refused: (channel: string, why: Refusal) => void,
): void {
    const channel = invokeChannels[member];
    ipc.handle(channel, (event, ...args) => {
        const why = refusalOf(event.senderFrame, origin());
        if (why !== null) {
            refused(channel, why);
            throw why === 'no_runtime' ? new Error(runtimeAway) : new RefusedSender();
        }
        return handler(...args);
    });
}
