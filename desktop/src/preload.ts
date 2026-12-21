// The page's side of the desktop: `window.jasonDesktop`, and nothing else. A sandboxed preload may require only
// Electron, so the channel names are written here as they are in ipc.ts; a test holds the two lists together. No event
// object, no ipcRenderer and no Node reaches the page: each member passes its own arguments and returns the answer.

import { contextBridge, ipcRenderer, webUtils, type IpcRendererEvent } from 'electron';

type Handler = (...args: never[]) => void;

function subscribe(channel: string, handler: Handler): () => void {
    const listener = (_event: IpcRendererEvent, ...args: unknown[]) => (handler as (...values: unknown[]) => void)(...args);
    ipcRenderer.on(channel, listener);
    return () => {
        ipcRenderer.removeListener(channel, listener);
    };
}

const platform: 'darwin' | 'win32' | 'linux' = process.platform === 'darwin' || process.platform === 'win32' ? process.platform : 'linux';

const desktop = {
    platform,
    onCommand: (handler: Handler) => subscribe('jason:command', handler),
    chat: {
        send: (chatId: string, text: string, options: unknown) => ipcRenderer.invoke('jason:chat.send', chatId, text, options),
        stop: (chatId: string) => ipcRenderer.invoke('jason:chat.stop', chatId),
        answer: (chatId: string, requestId: string, decision: unknown) => ipcRenderer.invoke('jason:chat.answer', chatId, requestId, decision),
        onEvent: (handler: Handler) => subscribe('jason:chat.event', handler),
        list: () => ipcRenderer.invoke('jason:chat.list'),
        open: (chatId: string) => ipcRenderer.invoke('jason:chat.open', chatId),
        // Start's box adds the one word that marks a chat begun there; the Chats plus and a campaign send the campaign alone.
        create: (campaignId?: string | null, begun?: 'start') => (begun === undefined ? ipcRenderer.invoke('jason:chat.create', campaignId) : ipcRenderer.invoke('jason:chat.create', campaignId, begun)),
        createAgent: (clickId: string) => ipcRenderer.invoke('jason:chat.createAgent', clickId),
        remove: (chatId: string) => ipcRenderer.invoke('jason:chat.remove', chatId),
        restart: (chatId: string) => ipcRenderer.invoke('jason:chat.restart', chatId),
        attach: (chatId: string, campaignId: string) => ipcRenderer.invoke('jason:chat.attach', chatId, campaignId),
        rename: (chatId: string, title: string) => ipcRenderer.invoke('jason:chat.rename', chatId, title),
        setMode: (chatId: string, mode: string, host: string) => ipcRenderer.invoke('jason:chat.setMode', chatId, mode, host),
        openFolder: (name: string) => ipcRenderer.invoke('jason:chat.openFolder', name),
        feed: (lines: unknown, options?: unknown) => ipcRenderer.invoke('jason:chat.feed', lines, options),
        cardRefused: (chatId: string, kind: string, failure: string) => ipcRenderer.invoke('jason:chat.cardRefused', chatId, kind, failure),
        // Read here, from the file the page was given by a drop, and never through the main process: no channel carries it.
        // The one member answered here rather than through a channel, and so with no check of the origin (`src/ipc.ts`):
        // Electron reads a path only from a File, which a page holds only when the person dropped it there or picked it,
        // so a page learns the path of no file it was not given. Only a page served over http, as the runtime's is, is
        // answered at all; any other page the window holds is told none.
        pathOf: (file: File) => (location.protocol === 'http:' ? webUtils.getPathForFile(file) : ''),
    },
    theme: {
        get: () => ipcRenderer.invoke('jason:theme.get'),
        set: (choice: 'system' | 'light' | 'dark') => ipcRenderer.invoke('jason:theme.set', choice),
    },
    updates: {
        key: () => ipcRenderer.invoke('jason:updates.key'),
        item: () => ipcRenderer.invoke('jason:updates.item'),
        press: (label: string, options?: { ask?: boolean }) => ipcRenderer.invoke('jason:updates.press', label, options),
        onChanged: (handler: Handler) => subscribe('jason:updates.changed', handler),
    },
    dailyTrends: {
        get: () => ipcRenderer.invoke('jason:dailyTrends.get'),
        set: (on: boolean) => ipcRenderer.invoke('jason:dailyTrends.set', on),
    },
    mode: {
        get: () => ipcRenderer.invoke('jason:mode.get'),
        set: (mode: 'live' | 'demo') => ipcRenderer.invoke('jason:mode.set', mode),
        onPreparing: (handler: Handler) => subscribe('jason:mode.preparing', handler),
    },
    openIn: {
        targets: (campaignId?: string, chatId?: string) => ipcRenderer.invoke('jason:openIn.targets', campaignId, chatId),
        open: (target: string, campaignId?: string, options?: { keep?: boolean }) =>
            ipcRenderer.invoke('jason:openIn.open', target, campaignId, options),
        continueChat: (chatId: string) => ipcRenderer.invoke('jason:openIn.continueChat', chatId),
        changeJason: () => ipcRenderer.invoke('jason:openIn.changeJason'),
    },
    pairing: {
        paired: (tokenId: string) => ipcRenderer.invoke('jason:pairing.paired', tokenId),
    },
    links: {
        take: () => ipcRenderer.invoke('jason:links.take'),
        onOpen: (handler: Handler) => subscribe('jason:links.open', handler),
    },
    setup: {
        status: () => ipcRenderer.invoke('jason:setup.status'),
        // An account goes on the channel only where the page names one, after the member's own arguments.
        connectReply: (account?: unknown) => (account === undefined ? ipcRenderer.invoke('jason:setup.connectReply') : ipcRenderer.invoke('jason:setup.connectReply', account)),
        connectReplyWithKey: (key: string, account?: unknown) => (account === undefined ? ipcRenderer.invoke('jason:setup.connectReplyWithKey', key) : ipcRenderer.invoke('jason:setup.connectReplyWithKey', key, account)),
        setProviderKey: (providerId: string, key: string) => ipcRenderer.invoke('jason:setup.setProviderKey', providerId, key),
        installProgram: (programId: string) => ipcRenderer.invoke('jason:setup.installProgram', programId),
        useProgram: (programId: string) => ipcRenderer.invoke('jason:setup.useProgram', programId),
        configurePlugin: (pluginId: string, values: unknown) => ipcRenderer.invoke('jason:setup.configurePlugin', pluginId, values),
        disconnectPlugin: (pluginId: string) => ipcRenderer.invoke('jason:setup.disconnectPlugin', pluginId),
        installPlugin: (pluginId: string) => ipcRenderer.invoke('jason:setup.installPlugin', pluginId),
        // An id goes on the channel only where the page names one: none is every package the release publishes.
        updatePlugins: (pluginId?: string) => (pluginId === undefined ? ipcRenderer.invoke('jason:setup.updatePlugins') : ipcRenderer.invoke('jason:setup.updatePlugins', pluginId)),
        removePlugin: (pluginId: string) => ipcRenderer.invoke('jason:setup.removePlugin', pluginId),
        pluginCatalog: () => ipcRenderer.invoke('jason:setup.pluginCatalog'),
        pluginInfo: (pluginId: string) => ipcRenderer.invoke('jason:setup.pluginInfo', pluginId),
        replyConnect: (channel: 'email' | 'linkedin', options: unknown, account?: unknown) =>
            account === undefined ? ipcRenderer.invoke('jason:setup.replyConnect', channel, options) : ipcRenderer.invoke('jason:setup.replyConnect', channel, options, account),
        replyReconnect: (channel: 'email' | 'linkedin', senderId: string, options?: unknown, account?: unknown) =>
            account === undefined ? ipcRenderer.invoke('jason:setup.replyReconnect', channel, senderId, options) : ipcRenderer.invoke('jason:setup.replyReconnect', channel, senderId, options, account),
        replyLimits: (senderId: string, daily?: number, account?: unknown) =>
            account === undefined ? ipcRenderer.invoke('jason:setup.replyLimits', senderId, daily) : ipcRenderer.invoke('jason:setup.replyLimits', senderId, daily, account),
        replyPause: (senderId: string, account?: unknown) => (account === undefined ? ipcRenderer.invoke('jason:setup.replyPause', senderId) : ipcRenderer.invoke('jason:setup.replyPause', senderId, account)),
        replyResume: (senderId: string, account?: unknown) => (account === undefined ? ipcRenderer.invoke('jason:setup.replyResume', senderId) : ipcRenderer.invoke('jason:setup.replyResume', senderId, account)),
        replyUnblock: (senderId: string, account?: unknown) => (account === undefined ? ipcRenderer.invoke('jason:setup.replyUnblock', senderId) : ipcRenderer.invoke('jason:setup.replyUnblock', senderId, account)),
        replyDelete: (channel: 'email' | 'linkedin', senderId: string, options?: unknown, account?: unknown) =>
            account === undefined ? ipcRenderer.invoke('jason:setup.replyDelete', channel, senderId, options) : ipcRenderer.invoke('jason:setup.replyDelete', channel, senderId, options, account),
        makeDefault: (account: unknown) => ipcRenderer.invoke('jason:setup.makeDefault', account),
        chooseTeam: (account: unknown, teamId: string) => ipcRenderer.invoke('jason:setup.chooseTeam', account, teamId),
        addAccount: (name: string) => ipcRenderer.invoke('jason:setup.addAccount', name),
        signOut: (account: unknown) => ipcRenderer.invoke('jason:setup.signOut', account),
        removeAccount: (account: unknown) => ipcRenderer.invoke('jason:setup.removeAccount', account),
        keepChange: (account: unknown) => ipcRenderer.invoke('jason:setup.keepChange', account),
        changeTeam: (account: unknown, teamId?: string) =>
            teamId === undefined ? ipcRenderer.invoke('jason:setup.changeTeam', account) : ipcRenderer.invoke('jason:setup.changeTeam', account, teamId),
        cancelSignIn: (account: unknown) => ipcRenderer.invoke('jason:setup.cancelSignIn', account),
        onChanged: (handler: Handler) => subscribe('jason:setup.changed', handler),
    },
};

/** What the preload exposes, for the test that holds it to the page's declaration; a type only, so nothing is exported. */
export type DesktopPreload = typeof desktop;

contextBridge.exposeInMainWorld('jasonDesktop', desktop);
