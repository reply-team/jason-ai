import type { JournalEntry } from '../api/types';
import type {
    DesktopAccount,
    DesktopAccounts,
    DesktopAgentMade,
    DesktopCliRefusal,
    DesktopChatEvent,
    DesktopChatOptions,
    DesktopCommand,
    DesktopConversation,
    DesktopConversationRecord,
    DesktopLink,
    DesktopLoginTeams,
    DesktopOpenInAnswer,
    DesktopOpenInContinue,
    DesktopOpenInPlace,
    DesktopPluginCatalog,
    DesktopPluginInfo,
    DesktopPluginInstalled,
    DesktopPluginRemoved,
    DesktopPluginsUpdated,
    DesktopRefusal,
    DesktopReplyCopied,
    DesktopReplyDone,
    DesktopReplyOpened,
    DesktopReplyRefusal,
    DesktopSetup,
    DesktopUpdateItem,
    JasonDesktop,
} from '../platform/desktop';
import { JournalStream, type StreamSocket } from '../platform/journal-stream';
import { unseen } from '../console/chat-model';
import { fixtures } from './fixtures';
import pluginCatalogSource from '../../../dotnet/src/Jason.Cli/Plugins/PluginCatalog.cs?raw';

// A stand-in for Jason Desktop's seam, and for the journal stream, as the console's screen tests want them: every call
// recorded, every event the test's to send. Its conversations behave as the desktop's do: one per campaign, kept from
// their first turn, listed newest first, refused in the desktop's sentences and answered as a value, a turn running
// from its send to its `done`, and a pick taken only from the conversation's last one. The Feed is made on the first
// `chat.feed` and listed from then on; the lines handed to it are recorded, and what the desktop says of them is the
// test's to send (`emit` a `line`), as the desktop holds every line to shapes a recorded fixture's ids do not have.

/** Every effort level, as Claude Code's aliases take them. */
const every = ['low', 'medium', 'high', 'xhigh', 'max'] as const;

export const setupFound: DesktopSetup = {
    hosts: [
        {
            id: 'claude',
            label: 'Claude Code',
            kind: 'program',
            found: true,
            version: '2.1.300',
            drivesChat: true,
            install: null,
            belowFloor: null,
            fullAccess: null,
            autoEdit: null,
            runs: {
                window: {},
                tab: {
                    full_access: {
                        mode: 'ask_first',
                        why: "Full access is for Jason Desktop's own window, and this message came from a browser tab.",
                    },
                },
            },
            models: [
                { id: 'opus', label: 'Opus', efforts: [...every] },
                { id: 'sonnet', label: 'Sonnet', efforts: [...every] },
                { id: 'haiku', label: 'Haiku', efforts: [] },
            ],
            typedModel: true,
            modelsUnread: null,
            ownServers: [],
            runsRoles: null,
        },
        {
            id: 'codex',
            label: 'Codex',
            kind: 'program',
            found: false,
            version: null,
            drivesChat: true,
            install: 'codex',
            belowFloor: null,
            fullAccess: null,
            autoEdit:
                'Auto-edit runs on Claude Code only: Codex cannot ask before it acts, so on Codex the chat only reads and proposes.',
            runs: {
                window: {
                    auto_edit: {
                        mode: 'ask_first',
                        why: 'Auto-edit runs on Claude Code only: Codex cannot ask before it acts, so on Codex the chat only reads and proposes.',
                    },
                },
                tab: {
                    full_access: {
                        mode: 'ask_first',
                        why: "Full access is for Jason Desktop's own window, and this message came from a browser tab.",
                    },
                    auto_edit: {
                        mode: 'ask_first',
                        why: 'Auto-edit runs on Claude Code only: Codex cannot ask before it acts, so on Codex the chat only reads and proposes.',
                    },
                },
            },
            models: [{ id: 'gpt-6.1-sol', label: 'GPT-6.1 Sol', efforts: ['low', 'high'] }],
            typedModel: false,
            modelsUnread: null,
            ownServers: [],
            runsRoles: null,
        },
        {
            id: 'gemini',
            label: 'Gemini CLI',
            kind: 'program',
            found: true,
            version: '0.9.0',
            drivesChat: false,
            install: null,
            belowFloor: null,
            fullAccess: null,
            autoEdit: null,
            runs: { window: {}, tab: {} },
            models: [],
            typedModel: false,
            modelsUnread: null,
            ownServers: [],
            runsRoles: null,
        },
        {
            id: 'deepseek',
            label: 'DeepSeek',
            kind: 'provider',
            found: false,
            version: null,
            drivesChat: true,
            install: null,
            belowFloor: null,
            fullAccess: null,
            autoEdit: null,
            runs: {
                window: {},
                tab: {
                    full_access: {
                        mode: 'ask_first',
                        why: "Full access is for Jason Desktop's own window, and this message came from a browser tab.",
                    },
                },
            },
            models: [
                { id: 'deepseek-v4-pro', label: 'deepseek-v4-pro', efforts: ['low', 'high', 'max'] },
                { id: 'deepseek-flash', label: 'deepseek-flash', efforts: ['low', 'high', 'max'] },
            ],
            typedModel: false,
            modelsUnread: null,
            ownServers: [],
            runsRoles: null,
        },
    ],
    reply: {
        cli: { found: true, version: '0.21.0', install: null },
        signedIn: true,
        user: 'person@example.test',
        wired: true,
        accounts: [
            { id: 'acc_1', channel: 'email', name: 'Sales inbox', address: 'sales@example.test', status: 'connected' },
        ],
        absent: [],
        unread: [],
        pending: [],
        pendingUnread: [],
        notRead: [],
        belowMinimum: null,
        startCheck: 'ended',
    },
    runtimeVersion: '0.34.0',
    bundleVersion: '0.34.0',
    plugins: [
        {
            id: 'telegram',
            label: 'Telegram',
            description: 'Tells you when something waits.',
            target: { key: 'chat', label: 'Chat id' },
            tokenLabel: 'Bot token',
            serverLabel: null,
            note: null,
            configured: false,
            runtime: { valid: true, grants: 0 },
            binding: false,
        },
        {
            id: 'ntfy',
            label: 'ntfy',
            description: 'Tells a topic you follow when something waits.',
            target: { key: 'topic', label: 'Topic' },
            tokenLabel: null,
            serverLabel: 'Server (optional)',
            note: 'A server that needs a token takes it as the plugin README says.',
            configured: true,
            runtime: { valid: true, grants: 1 },
            binding: true,
        },
        {
            id: 'journal-forwarder',
            label: 'Journal forwarder',
            description: 'Sends each journal line to an address of yours.',
            target: { key: 'url', label: 'Receiver URL' },
            tokenLabel: 'Bearer token',
            serverLabel: null,
            note: null,
            configured: true,
            runtime: { valid: false, grants: 1 },
            binding: null,
        },
    ],
    versionsDiffer: null,
    settingsRefused: null,
};

/** One Reply account as a desktop of this version answers it: a profile the Reply CLI holds, not signed in, unless told. */
export const replyAccount = (name: string, over: Partial<DesktopAccount> = {}): DesktopAccount => ({
    type: 'reply',
    name,
    default: false,
    defaultFor: [],
    held: true,
    followed: false,
    signedIn: false,
    user: null,
    team: null,
    senders: [],
    absent: [],
    unread: [],
    pending: [],
    pendingUnread: [],
    notRead: [],
    lastSignIn: null,
    change: null,
    ...over,
});

/**
 * A desktop of this version with these Reply accounts. The Reply state a page of an earlier version reads, and this page's
 * chat, is the default account's, or the profile `default`'s where none is the default, wired only for the default, as the
 * desktop answers it (`#reply` in the desktop's `setup.ts`) where its routes and its plugin list were read.
 */
export function withReplyAccounts(
    status: DesktopSetup,
    accounts: DesktopAccount[],
    over: Partial<DesktopAccounts> = {},
): DesktopSetup {
    const acting = accounts.find((each) => each.default) ?? accounts.find((each) => each.name === 'default');
    return {
        ...status,
        accounts: {
            accounts,
            notRead: [],
            noDefault: false,
            ...over,
        },
        reply: {
            ...status.reply,
            signedIn: acting?.signedIn ?? false,
            user: acting?.user ?? null,
            wired: acting?.default ?? false,
            accounts: acting?.senders ?? [],
            absent: acting?.absent ?? [],
            unread: acting?.unread ?? [],
            pending: acting?.pending ?? [],
            pendingUnread: acting?.pendingUnread ?? [],
            // The teams are this desktop's own fact, which a page of an earlier version knows none of.
            notRead: acting === undefined ? ['auth'] : acting.notRead.filter((fact) => fact === 'auth'),
        },
    };
}

const efforts: readonly string[] = ['low', 'medium', 'high', 'xhigh', 'max'];
const modelShape = /^[A-Za-z0-9][A-Za-z0-9._:[\]/-]{0,99}$/;

/**
 * Why the desktop refuses a send's model or effort before any host starts, in its own sentences; null when it takes
 * them: an effort outside the five words, a model the host neither lists nor takes typed, an effort the model named
 * does not take.
 */
function refusalOf(status: DesktopSetup, { host, model, effort }: DesktopChatOptions): string | null {
    if (effort !== undefined && !efforts.includes(effort))
        return 'That effort is not one the desktop passes to a host.';
    const listed = status.hosts.find((each) => each.id === host);
    const offer = listed?.models.find((each) => each.id === model);
    if (model !== undefined && offer === undefined && !(listed?.typedModel === true && modelShape.test(model)))
        return 'That model is not one this host offers.';
    if (effort !== undefined && !offer?.efforts.includes(effort)) return 'That effort is not one this model takes.';
    return null;
}

export interface StubDesktop extends JasonDesktop {
    calls: { name: string; args: unknown[] }[];
    emit(chatId: string, event: DesktopChatEvent): void;
    /** Sends a command from the desktop's menu or shortcuts, as the main process does. */
    command(name: DesktopCommand): void;
    changed(): void;
    status: DesktopSetup;
    /** The theme the desktop keeps, as `theme.get` answers it; null when it was never told one. */
    themeKept: 'system' | 'light' | 'dark' | null;
    /** Whether the desktop keeps the daily trends shown, as `dailyTrends.get` answers it; null when never told. */
    dailyTrendsKept: boolean | null;
    /** What `updates.item` answers: the desktop's version and its update item; a test changes it with `updateMoved`. */
    updateKept: DesktopUpdateItem;
    /** Moves the update item on, as the desktop does as an update goes, and says so through `updates.onChanged`. */
    updateMoved(next: DesktopUpdateItem): void;
    /**
     * The mode this run is on, as `mode.get` answers it; Live unless a test says Demo. `mode.set` keeps the mode it is
     * given and answers null, as the desktop does before it starts again, or a refusal the test set by name.
     */
    modeKept: 'live' | 'demo';
    /** The sentence `mode.get` answers when a test says the demo could not be opened; null otherwise. */
    modeUnopened: string | null;
    /** Whether `mode.get` says the demo's sample is being made; false unless a test says it is. */
    modePreparing: boolean;
    /** Says the sample is being made, or is ready, as the main process does through `mode.onPreparing`. */
    preparing(on: boolean): void;
    /**
     * What `openIn.targets` answers: the places this computer has, the default and the folder's name. `openIn.open` of a
     * place keeps it as the default (Copy path excepted, and an opening asked with `keep: false`), as the desktop does, and
     * answers null or the refusal a test set.
     * It carries no Change Jason itself unless a test sets `changeJason`, which `openIn.changeJason` answers with null or
     * the refusal a test set, changing no default.
     */
    openInKept: DesktopOpenInAnswer;
    /**
     * By the chat's id, the entry `openIn.targets` adds when the page names that chat: none unless a test gives one, as
     * the desktop offers it only for a chat whose session a plain turn named. `openIn.continueChat` answers null or the
     * refusal a test set, and changes no default.
     */
    openInContinue: Map<string, DesktopOpenInContinue>;
    /** Where each file a test drops is on this computer, which `chat.pathOf` answers; any other file is on none. */
    paths: Map<File, string>;
    /**
     * Calls the test refuses, by name, with the sentence: a chat call answers it as a value (`{ refused }`), as the
     * desktop does; a setup call rejects with it.
     */
    refuse: Map<string, string>;
    /** The conversations the stand-in has, by id, as the desktop's records hold them. */
    kept: Map<string, DesktopConversationRecord>;
    /** A campaign's name, as the desktop reads it from the runtime when it makes that campaign's conversation. */
    names: Map<string, string>;
    /**
     * The campaign the next new click on New GTM agent makes, as the runtime answers the desktop's create; a click id
     * asked again gives the agent it made back. A draft named "New agent 1" unless a test names another.
     */
    agentCampaign: { id: string; name: string };
    /** Keeps a conversation as a desktop that kept it before this window opened. */
    keep(record: Partial<DesktopConversationRecord> & { id: string }): DesktopConversationRecord;
    /**
     * What each of the Reply card's acts answers, by its name (`setup.replyConnect` and so on), in place of the stand-in's
     * own: a link opened, an act done, a limit of 500. A list is answered one by one, its last kept for the rest.
     */
    actAnswers: Map<string, ReplyAnswer | ReplyAnswer[]>;
    /**
     * What each of the Plugins page's members answers, by its name (`setup.installPlugin`, `setup.updatePlugins`,
     * `setup.removePlugin`, `setup.pluginCatalog`, `setup.pluginInfo`), in place of the stand-in's own: the JSON the CLI
     * printed, a body or the envelope of a refusal. A list is answered one by one, its last kept for the rest. A sentence
     * set in `refuse` rejects instead, as the desktop does where the CLI printed no JSON.
     */
    pluginAnswers: Map<string, PluginAnswer | PluginAnswer[]>;
    /** The link the desktop holds for the page's first `links.take`, as a cold start leaves one; null for none. */
    held: DesktopLink | null;
    /** Sends a link to the page, as the desktop does once the page has taken its links. */
    link(target: DesktopLink): void;
}

/** What one of the Plugins page's members answers the page: what the CLI printed. */
export type PluginAnswer =
    | DesktopPluginInstalled
    | DesktopPluginsUpdated
    | DesktopPluginRemoved
    | DesktopPluginCatalog
    | DesktopPluginInfo
    | DesktopCliRefusal;

/**
 * The catalog's address as the CLI says it read the catalog from: taken from the CLI's one constant, the one place the
 * code writes it (ProductAddressTests), so no second copy could name another.
 */
const catalogAddress = /Uri Default \{ get; \} = new\("([^"]+)"\)/.exec(pluginCatalogSource)![1]!;

/** The catalog the stand-in answers unless a test names another: one ready entry and one coming soon. */
export const stubCatalog: DesktopPluginCatalog = {
    catalog: catalogAddress,
    generated_at: '2026-12-20T10:00:00Z',
    plugins: [
        { id: 'hubspot', name: 'HubSpot', state: 'ready', kind: 'crm', tags: ['crm'] },
        { id: 'salesforce', name: 'Salesforce', state: 'coming_soon', kind: 'crm', tags: ['crm'] },
    ],
    skipped: 0,
};

/** What one of the Reply card's acts answers the page. */
export type ReplyAnswer =
    | DesktopReplyOpened
    | DesktopReplyCopied
    | DesktopReplyDone
    | DesktopReplyRefusal
    | { daily: number | null }
    | DesktopLoginTeams;

/**
 * A stand-in for the desktop, as the window really is: it opens on the start screen and sends no command by itself.
 * `newChat` has it send the menu's New chat command as the console starts, which opens a chat; `chatDesktop` is that.
 */
export function stubDesktop(status: DesktopSetup = setupFound, options: { newChat?: boolean } = {}): StubDesktop {
    const chatHandlers = new Set<(chatId: string, event: DesktopChatEvent) => void>();
    const changeHandlers = new Set<() => void>();
    const preparingHandlers = new Set<(on: boolean) => void>();
    const commandHandlers = new Set<(command: DesktopCommand) => void>();
    const linkHandlers = new Set<(link: DesktopLink) => void>();
    const updateHandlers = new Set<() => void>();
    const calls: { name: string; args: unknown[] }[] = [];
    const paths = new Map<File, string>();
    const refuse = new Map<string, string>();
    const actAnswers = new Map<string, ReplyAnswer | ReplyAnswer[]>();
    const pluginAnswers = new Map<string, PluginAnswer | PluginAnswer[]>();
    /** A Plugins page member: recorded, refused as the test set, else answered as the test named or as the CLI would. */
    const onPlugins =
        <T extends PluginAnswer>(name: string, made: (...args: unknown[]) => T) =>
        (...args: unknown[]): Promise<T | DesktopCliRefusal> => {
            calls.push({ name, args });
            const reason = refuse.get(name);
            if (reason !== undefined) return Promise.reject(new Error(reason));
            const named = pluginAnswers.get(name);
            const answer = Array.isArray(named) ? (named.length > 1 ? named.shift() : named[0]) : named;
            return Promise.resolve((answer ?? made(...args)) as T | DesktopCliRefusal);
        };
    /** An act: recorded, and answered as the test named, else as the desktop answers it done. */
    const acting =
        <T extends ReplyAnswer>(name: string, made: (...args: unknown[]) => T) =>
        (...args: unknown[]): Promise<T> => {
            calls.push({ name, args });
            const named = actAnswers.get(name);
            const answer = Array.isArray(named) ? (named.length > 1 ? named.shift() : named[0]) : named;
            return Promise.resolve((answer ?? made(...args)) as T);
        };
    const opened = (channel: unknown, kind: 'connect' | 'reconnect'): DesktopReplyOpened => ({
        opened: true,
        channel: channel === 'linkedin' ? 'linkedin' : 'email',
        kind,
        linkKind: 'connection_link',
        expiresAt: null,
        pendingId: kind === 'connect' ? 51 : null,
    });
    /** A link answer: copied where the page asked for a copy, else opened. */
    const linked = (
        channel: unknown,
        kind: 'connect' | 'reconnect',
        options: unknown,
    ): DesktopReplyOpened | DesktopReplyCopied => {
        const link = opened(channel, kind);
        const copy = typeof options === 'object' && options !== null && (options as { copy?: unknown }).copy === true;
        if (!copy) return link;
        const { channel: on, expiresAt, pendingId } = link;
        return { copied: true, channel: on, kind, linkKind: 'connection_link', expiresAt, pendingId };
    };
    const done = (): DesktopReplyDone => ({ done: true });
    const call =
        (name: string) =>
        (...args: unknown[]): Promise<void> => {
            calls.push({ name, args });
            const reason = refuse.get(name);
            return reason === undefined ? Promise.resolve() : Promise.reject(new Error(reason));
        };
    /** A chat call: a refusal the test set, or one the call itself makes, answered as a value. */
    const answering =
        <T>(name: string, value: (...args: unknown[]) => T | DesktopRefusal) =>
        (...args: unknown[]): Promise<T | DesktopRefusal> => {
            calls.push({ name, args });
            const reason = refuse.get(name);
            return Promise.resolve(reason !== undefined ? { refused: reason } : value(...args));
        };
    // The conversations, as the desktop keeps them: one per campaign, any number of set-up chats.
    const kept = new Map<string, DesktopConversationRecord>();
    /** The conversations sent to, or kept before the window opened: the ones the list says. */
    const listed = new Set<string>();
    /** By conversation, the campaigns its last pick named. */
    const picks = new Map<string, string[]>();
    const names = new Map<string, string>([['cmp_1', 'Spring']]);
    /** The conversations a person renamed, whose name a hand-over keeps. */
    const namedByPerson = new Set<string>();
    let made = 0;
    let moment = Date.parse('2026-11-11T10:00:00.000Z');
    const now = () => new Date((moment += 1000)).toISOString();
    const notKept = { refused: 'That conversation is not one this desktop keeps.' };
    const answeringStill = (act: string) => ({
        refused: `This conversation is still answering. Wait for it to finish, or stop it, then ${act}.`,
    });
    const summaryOf = ({
        id,
        campaignId,
        main,
        title,
        updatedAt,
        running,
        mode,
        ownFolder,
        madeAtClick,
    }: DesktopConversationRecord): DesktopConversation => ({
        id,
        campaignId,
        ...(main === true ? { main } : {}),
        title,
        updatedAt,
        running,
        mode,
        ...(ownFolder === true ? { ownFolder } : {}),
        ...(madeAtClick === true ? { madeAtClick } : {}),
    });
    /** By click id, the conversation that click's agent was made with. */
    const clicks = new Map<string, string>();
    const keep = (record: Partial<DesktopConversationRecord> & { id: string }): DesktopConversationRecord => {
        const full: DesktopConversationRecord = {
            campaignId: null,
            title: 'New chat',
            updatedAt: '2026-11-11T00:00:00.000Z',
            running: false,
            mode: 'ask_first',
            entries: [],
            dropped: 0,
            chosen: null,
            ...record,
        };
        kept.set(full.id, full);
        listed.add(full.id);
        const pick = [...full.entries].reverse().find((entry) => entry.kind === 'pick');
        if (pick?.kind === 'pick') picks.set(full.id, pick.campaignIds);
        return full;
    };
    const own = (id: unknown): DesktopConversationRecord | undefined =>
        typeof id === 'string' ? kept.get(id) : undefined;
    const stub: StubDesktop = {
        platform: 'win32',
        theme: { get: () => Promise.resolve(stub.themeKept), set: call('theme.set') },
        updates: {
            key: () => Promise.resolve(null),
            item: () => Promise.resolve(structuredClone(stub.updateKept)),
            press: call('updates.press'),
            onChanged(handler) {
                updateHandlers.add(handler);
                return () => updateHandlers.delete(handler);
            },
        },
        dailyTrends: {
            get: () => Promise.resolve(stub.dailyTrendsKept),
            set: (on: boolean) => {
                stub.dailyTrendsKept = on;
                return call('dailyTrends.set')(on);
            },
        },
        mode: {
            get: () =>
                Promise.resolve({ mode: stub.modeKept, unopened: stub.modeUnopened, preparing: stub.modePreparing }),
            // A word that is neither mode is rejected, as the desktop rejects it, before anything is kept.
            set: (mode: unknown) =>
                mode === 'live' || mode === 'demo'
                    ? answering('mode.set', () => {
                          stub.modeKept = mode;
                          return null;
                      })(mode)
                    : Promise.reject(new Error('That is not a mode.')),
            onPreparing(handler) {
                preparingHandlers.add(handler);
                return () => preparingHandlers.delete(handler);
            },
        },
        openIn: {
            targets: answering('openIn.targets', (_campaignId, chatId) => {
                const offered = typeof chatId === 'string' ? stub.openInContinue.get(chatId) : undefined;
                return structuredClone(
                    offered === undefined ? stub.openInKept : { ...stub.openInKept, continue: offered },
                );
            }),
            open: answering('openIn.open', (target, _campaignId, options) => {
                const kept = (options as { keep?: boolean } | undefined)?.keep !== false;
                if (target !== 'copy' && kept) stub.openInKept.default = target as DesktopOpenInPlace;
                return null;
            }),
            continueChat: answering('openIn.continueChat', () => null),
            changeJason: answering('openIn.changeJason', () => null),
        },
        pairing: { paired: call('pairing.paired') },
        calls,
        refuse,
        actAnswers,
        pluginAnswers,
        status,
        themeKept: null,
        dailyTrendsKept: null,
        updateKept: { version: '0.48.5', item: { label: 'Check for Updates…', enabled: true }, said: null },
        updateMoved: (next) => {
            stub.updateKept = next;
            updateHandlers.forEach((handler) => handler());
        },
        modeKept: 'live',
        modeUnopened: null,
        modePreparing: false,
        openInKept: {
            places: [
                { id: 'claude', label: 'Claude Code' },
                { id: 'codex', label: 'Codex' },
                { id: 'terminal', label: '' },
                { id: 'vscode', label: 'VS Code' },
                { id: 'zed', label: 'Zed' },
                { id: 'files', label: '' },
                { id: 'copy', label: '' },
            ],
            default: 'claude',
            folder: 'Jason',
        },
        openInContinue: new Map(),
        paths,
        kept,
        names,
        agentCampaign: { id: 'cmp_3', name: 'New agent 1' },
        keep,
        held: null,
        link: (target) => linkHandlers.forEach((handler) => handler(target)),
        links: {
            take: () => {
                calls.push({ name: 'links.take', args: [] });
                const held = stub.held;
                stub.held = null;
                return Promise.resolve(held);
            },
            onOpen(handler) {
                linkHandlers.add(handler);
                return () => linkHandlers.delete(handler);
            },
        },
        onCommand(handler) {
            commandHandlers.add(handler);
            if (options.newChat === true) queueMicrotask(() => handler('chat.new'));
            return () => commandHandlers.delete(handler);
        },
        chat: {
            send: answering('chat.send', (id, _text, options) => {
                const record = own(id);
                if (!record) return notKept;
                // The desktop refuses what it does not pass to a host with a `done` that says why, and keeps nothing.
                const { host, model, effort } = options as DesktopChatOptions;
                // A send approved for one mode is refused, as the desktop refuses it, while the chat is in another.
                const approvedFor = (options as DesktopChatOptions).mode;
                const why =
                    approvedFor !== undefined && approvedFor !== record.mode
                        ? "The chat's mode changed before the plan was approved, so nothing was sent."
                        : refusalOf(stub.status, options as DesktopChatOptions);
                if (why !== null) {
                    chatHandlers.forEach((handler) => handler(record.id, { kind: 'done', error: why }));
                    return null;
                }
                // What the desktop keeps of a send: the host, the model and the effort it named.
                record.chosen = { host, model: model ?? null, effort: effort ?? null };
                record.running = true;
                record.updatedAt = now();
                listed.add(record.id);
                return null;
            }),
            stop: call('chat.stop'),
            answer: call('chat.answer'),
            onEvent(handler) {
                chatHandlers.add(handler);
                return () => chatHandlers.delete(handler);
            },
            // The list refuses nothing: one that fails, as a test sets in `refuse`, rejects.
            list: (): Promise<DesktopConversation[]> => {
                calls.push({ name: 'chat.list', args: [] });
                const reason = refuse.get('chat.list');
                if (reason !== undefined) return Promise.reject(new Error(reason));
                return Promise.resolve(
                    [...kept.values()]
                        .filter((each) => listed.has(each.id))
                        .sort((a, b) =>
                            a.updatedAt < b.updatedAt ? 1 : a.updatedAt > b.updatedAt ? -1 : a.id < b.id ? 1 : -1,
                        )
                        .map(summaryOf),
                );
            },
            open: answering('chat.open', (id) => {
                const record = own(id);
                return record ? structuredClone(record) : notKept;
            }),
            create: answering('chat.create', (campaignId): DesktopConversation => {
                const campaign = typeof campaignId === 'string' ? campaignId : null;
                const existing = [...kept.values()].find((each) => campaign !== null && each.campaignId === campaign);
                if (existing) return summaryOf(existing);
                const id = `conv_01JD${String(++made).padStart(22, '0')}`;
                const title = campaign === null ? 'New chat' : (names.get(campaign) ?? campaign);
                // As the desktop makes every new chat: in Full access, with a folder of its own.
                const record = keep({
                    id,
                    campaignId: campaign,
                    title,
                    updatedAt: now(),
                    mode: 'full_access',
                    ownFolder: true,
                });
                // Made and never sent to: the window's that made it, not yet listed.
                listed.delete(id);
                return summaryOf(record);
            }),
            // As the desktop answers a click: the campaign made, and its conversation kept at once and marked made at it.
            createAgent: answering('chat.createAgent', (clickId): DesktopAgentMade => {
                const earlier = typeof clickId === 'string' ? clicks.get(clickId) : undefined;
                const known = earlier === undefined ? undefined : kept.get(earlier);
                if (known?.campaignId)
                    return { conversation: summaryOf(known), campaign: { id: known.campaignId, name: known.title } };
                const { id: campaignId, name } = stub.agentCampaign;
                names.set(campaignId, name);
                const record = keep({
                    id: `conv_01JD${String(++made).padStart(22, '0')}`,
                    campaignId,
                    title: name,
                    updatedAt: now(),
                    mode: 'full_access',
                    ownFolder: true,
                    madeAtClick: true,
                });
                if (typeof clickId === 'string') clicks.set(clickId, record.id);
                return { conversation: summaryOf(record), campaign: { id: campaignId, name } };
            }),
            remove: answering('chat.remove', (id) => {
                const record = own(id);
                if (!record) return notKept;
                if (record.running) return answeringStill('remove it');
                kept.delete(record.id);
                listed.delete(record.id);
                return null;
            }),
            restart: answering('chat.restart', (id) => {
                const record = own(id);
                if (!record) return notKept;
                if (record.running) return answeringStill('start it fresh');
                if (listed.has(record.id)) record.updatedAt = now();
                return null;
            }),
            attach: answering('chat.attach', (id, campaignId) => {
                const record = own(id);
                if (!record) return notKept;
                if (record.running) return answeringStill('choose its agent');
                if (record.campaignId !== null) return { refused: 'This conversation is already about an agent.' };
                if ([...kept.values()].some((each) => each.campaignId === campaignId))
                    return { refused: 'That agent has its conversation already. Open it from the agent.' };
                if (!(picks.get(record.id) ?? []).includes(campaignId as string))
                    return { refused: 'That agent is not one this chat made. Open it from the agent.' };
                record.campaignId = campaignId as string;
                // A name a person gave stays, as the desktop keeps it.
                if (!namedByPerson.has(record.id))
                    record.title = names.get(campaignId as string) ?? (campaignId as string);
                record.updatedAt = now();
                // The desktop says the hand-over before it answers.
                stub.emit(record.id, { kind: 'attached', campaignId: record.campaignId, title: record.title });
                return summaryOf(record);
            }),
            rename: answering('chat.rename', (id, title) => {
                const record = own(id);
                if (!record) return notKept;
                if (!listed.has(record.id))
                    return { refused: 'Send this chat a message first; then it can be renamed.' };
                if (typeof title === 'string' && title.length > 10_000)
                    return { refused: 'That name is too long. Keep it to a short line.' };
                // As the desktop cleans it: one line, nothing unseen, cut at sixty characters, never in one.
                const line =
                    typeof title === 'string'
                        ? title.replace(/\s+/g, ' ').replace(unseen, '').replace(/\s+/g, ' ').trim()
                        : '';
                const name = Array.from(line).slice(0, 60).join('');
                if (name === '') return { refused: 'A name needs at least one character that shows.' };
                record.title = name;
                namedByPerson.add(record.id);
                record.updatedAt = now();
                // The desktop says the new title before it answers.
                stub.emit(record.id, { kind: 'renamed', title: name });
                return summaryOf(record);
            }),
            setMode: answering('chat.setMode', (id, mode, host) => {
                const record = own(id);
                if (!record) return notKept;
                if (mode !== 'ask_first' && mode !== 'plan_only' && mode !== 'auto_edit' && mode !== 'full_access')
                    return { refused: 'That is not a mode of the chat.' };
                if (mode === record.mode) return summaryOf(record);
                // Full access is refused on a host where it cannot apply, as the desktop does; elsewhere it asks nothing.
                const listed = stub.status.hosts.find((each) => each.id === host);
                if (mode === 'full_access' && (listed === undefined || listed.fullAccess !== null))
                    return { refused: listed?.fullAccess ?? 'That is not an AI host this desktop knows.' };
                // So is Auto-edit, with no box to answer.
                if (mode === 'auto_edit' && (listed === undefined || listed.autoEdit !== null))
                    return { refused: listed?.autoEdit ?? 'That is not an AI host this desktop knows.' };
                record.mode = mode;
                // The desktop says the change before it answers.
                stub.emit(record.id, { kind: 'mode', mode });
                return summaryOf(record);
            }),
            openFolder: answering('chat.openFolder', (name) => {
                // As the desktop does: only the name of a folder it keeps is opened.
                return typeof name === 'string' && /^(?:conv_)?[0-9A-HJKMNP-TV-Z]{26}-[0-9]{10,16}$/.test(name)
                    ? null
                    : { refused: 'That is not a folder the desktop keeps.' };
            }),
            feed: answering('chat.feed', (): DesktopConversation => {
                const feed =
                    [...kept.values()].find((each) => each.main === true) ??
                    keep({ id: 'conv_01JDFEED000000000000000000', main: true, title: 'Feed', updatedAt: now() });
                return summaryOf(feed);
            }),
            // What the desktop logs of a card that did not draw: recorded, and answered as the desktop answers it.
            cardRefused: (...args: unknown[]): Promise<null> => {
                calls.push({ name: 'chat.cardRefused', args });
                return Promise.resolve(null);
            },
            pathOf: (file: File): string => {
                calls.push({ name: 'chat.pathOf', args: [file.name] });
                return paths.get(file) ?? '';
            },
        },
        setup: {
            status: () => {
                calls.push({ name: 'setup.status', args: [] });
                const reason = refuse.get('setup.status');
                return reason === undefined ? Promise.resolve(stub.status) : Promise.reject(new Error(reason));
            },
            connectReply: call('setup.connectReply'),
            connectReplyWithKey: call('setup.connectReplyWithKey'),
            setProviderKey: call('setup.setProviderKey'),
            installProgram: call('setup.installProgram'),
            useProgram: call('setup.useProgram'),
            configurePlugin: call('setup.configurePlugin'),
            disconnectPlugin: call('setup.disconnectPlugin'),
            installPlugin: onPlugins('setup.installPlugin', (id): DesktopPluginInstalled => ({
                id: String(id),
                version: '1.0.0',
                directory: `~/.jason/plugins/${String(id)}`,
                digest: 'sha256:0000',
                files: 3,
                placed: 'new',
                load: 'activated',
                status: 'valid',
                problems: [],
            })),
            updatePlugins: onPlugins('setup.updatePlugins', (): DesktopPluginsUpdated => ({
                release: '0.52.5',
                plugins: [],
            })),
            removePlugin: onPlugins('setup.removePlugin', (id): DesktopPluginRemoved => ({
                id: String(id),
                directory: `~/.jason/plugins/${String(id)}`,
                removed: true,
                load: 'activated',
            })),
            pluginCatalog: onPlugins('setup.pluginCatalog', () => stubCatalog),
            pluginInfo: onPlugins('setup.pluginInfo', (id): DesktopPluginInfo | DesktopCliRefusal => {
                const entry = stubCatalog.plugins.find((each) => each.id === id);
                if (entry === undefined)
                    return {
                        error: {
                            code: 'plugin_not_in_catalog',
                            message: `The plugin catalog has no plugin ${String(id)}.`,
                            retryable: false,
                        },
                    };
                const ready = entry.state === 'ready';
                return {
                    catalog: stubCatalog.catalog,
                    ...entry,
                    description: `${entry.name}, as the catalog describes it.`,
                    author: 'Reply',
                    source_type: 'official',
                    category: entry.kind,
                    version: ready ? '1.0.0' : null,
                    digest: ready ? 'sha256:0000' : null,
                    license: ready ? 'MIT' : null,
                    stars: null,
                    repo: null,
                    path: null,
                    url: null,
                    operations: [],
                    capabilities: null,
                    install_command: ready ? `jason plugin install ${entry.id}` : null,
                };
            }),
            replyConnect: acting('setup.replyConnect', (channel, options) => linked(channel, 'connect', options)),
            replyReconnect: acting('setup.replyReconnect', (channel, _id, options) =>
                linked(channel, 'reconnect', options),
            ),
            replyLimits: acting('setup.replyLimits', () => ({ daily: 500 })),
            replyPause: acting('setup.replyPause', done),
            replyResume: acting('setup.replyResume', done),
            replyUnblock: acting('setup.replyUnblock', done),
            replyDelete: acting('setup.replyDelete', done),
            makeDefault: acting('setup.makeDefault', done),
            chooseTeam: acting('setup.chooseTeam', done),
            addAccount: acting('setup.addAccount', done),
            signOut: acting('setup.signOut', done),
            removeAccount: acting('setup.removeAccount', done),
            keepChange: acting('setup.keepChange', done),
            changeTeam: acting('setup.changeTeam', (_account, teamId) =>
                teamId === undefined ? { teams: [] } : done(),
            ),
            cancelSignIn: acting('setup.cancelSignIn', done),
            onChanged(handler) {
                changeHandlers.add(handler);
                return () => changeHandlers.delete(handler);
            },
        },
        emit: (chatId, event) => {
            // What the desktop keeps of an event: the turn's end, and the pick its turn made.
            const record = kept.get(chatId);
            if (record && event.kind === 'pick') picks.set(chatId, [...event.campaignIds]);
            if (record && event.kind === 'done') {
                record.running = false;
                record.updatedAt = now();
            }
            chatHandlers.forEach((handler) => handler(chatId, event));
        },
        changed: () => changeHandlers.forEach((handler) => handler()),
        preparing: (on) => {
            stub.modePreparing = on;
            preparingHandlers.forEach((handler) => handler(on));
        },
        command: (name) => commandHandlers.forEach((handler) => handler(name)),
    };
    return stub;
}

export interface StubStream {
    stream: JournalStream;
    /** The address and protocols of every connection the stream opened. */
    opened: { url: string; protocols: string[] }[];
    open(): void;
    send(line: JournalEntry): void;
    /** Closes the connection as a runtime that went away does. */
    close(): void;
}

export function stubStream(): StubStream {
    let socket: StreamSocket | null = null;
    const opened: { url: string; protocols: string[] }[] = [];
    const stream = new JournalStream({
        origin: 'http://127.0.0.1:7781',
        token: () => 'tok',
        open: (url, protocols) => {
            opened.push({ url, protocols });
            socket = { onopen: null, onmessage: null, onclose: null, close: () => undefined };
            return socket;
        },
        later: (run, delay) => setTimeout(run, delay),
        cancel: (handle) => clearTimeout(handle as ReturnType<typeof setTimeout>),
        reachable: () => Promise.resolve(true),
    });
    return {
        stream,
        opened,
        open: () => socket?.onopen?.(),
        send: (line) => socket?.onmessage?.({ data: JSON.stringify(line) }),
        close: () => socket?.onclose?.(),
    };
}

/**
 * A line as the stream sends it, which is an entry of `journal.list`: a recorded one, with only the fields a row needs
 * changed.
 */
export const journalLine = (fields: Partial<JournalEntry>): JournalEntry => ({
    ...fixtures['journal.list/oli'].response.items[0]!,
    ...fields,
});

/** A stand-in for a desktop whose person chose New chat as the window opened: the tests of a chat start from one. */
export const chatDesktop = (status: DesktopSetup = setupFound): StubDesktop => stubDesktop(status, { newChat: true });
