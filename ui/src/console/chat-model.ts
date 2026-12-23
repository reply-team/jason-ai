// Pure: a chat as the page keeps it, and what each event of the desktop's does to it. The desktop runs the turn and
// keeps the conversation, what the page drew included; the page holds what it shows, and a conversation reopened is
// drawn from what the desktop kept by the same code as a live turn. A message the person sends while a turn runs
// waits here, one at a time, and nowhere else: it becomes the next turn when this one ends well. When the turn fails, or
// the moment the person stops it, the message is given back: into the box when the box is empty, and otherwise kept in
// sight as not sent. Two texts are never merged, and neither is dropped.
import type {
    DesktopChatEvent,
    DesktopChatMode,
    DesktopChatOptions,
    DesktopConversation,
    DesktopConversationRecord,
    DesktopEffort,
    DesktopFullAccessWhy,
    DesktopHost,
    DesktopKeptEntry,
    DesktopLineEntry,
    DesktopModel,
} from '../platform/desktop';
import { en, type MessageKey } from '../locale/en';
import { t } from '../platform/i18n';

/**
 * Why a card of a Full access turn asks, in the page's words for the case the desktop names: the tool's name, where the
 * case carries one, is the one part of the request the sentence holds, drawn as text. The value comes over the seam,
 * from a live card or a kept one, and a desktop may be newer than this page: a code the page has no sentence for, or a
 * value not in the shape it declares, is null, and the card is drawn without the line, as it was before there was one.
 */
export function fullAccessWhyWords(why: unknown): string | null {
    if (why === null || typeof why !== 'object' || Array.isArray(why)) return null;
    const { reason, tool, ...rest } = why as Record<string, unknown>;
    if (typeof reason !== 'string' || Object.keys(rest).length > 0) return null;
    const key = `fullAccess.why.${reason}`;
    if (!Object.hasOwn(en, key)) return null;
    const message = key as MessageKey;
    if (!en[message].includes('{tool}')) return tool === undefined ? t(message) : null;
    return typeof tool === 'string' && tool !== '' ? t(message, { tool }) : null;
}

export type Answer = 'allow' | 'always' | 'deny' | 'gone';

/** A step of the agent's: the desktop's plain words for it, and what it acted on, when it said. */
export interface Step {
    text: string;
    detail?: string;
}

export type Entry =
    | { kind: 'user'; text: string }
    /**
     * `plan`, when present: the desktop marked these words a Plan only turn's plan (`livePlan`). `at`, when present: the
     * moment the desktop kept them, ISO-8601 UTC, a card's moment (`choiceState`); an earlier desktop says none.
     */
    | { kind: 'text'; text: string; plan?: true; at?: string }
    | { kind: 'step'; step: Step }
    | {
          kind: 'permission';
          request: string;
          title: string;
          detail: string;
          /** What "always, in this chat" would cover, as the button prints it; null when it is not offered. */
          remember: string | null;
          answer: Answer | null;
          /** On a card of a Full access turn: why Full access asks, which the card says under its title. */
          why?: DesktopFullAccessWhy;
      }
    | { kind: 'error'; text: string }
    /** The campaigns a set-up turn made, for the person to pick the one this chat is about. */
    | { kind: 'pick'; campaignIds: string[] }
    /**
     * The set-up chat became the conversation of the campaign named: said in the page, not kept by the desktop. `ofTurn`
     * when the turn that made the campaign said it at its end, before its `done`; absent when the person picked the
     * campaign afterwards, which the desktop refuses while a turn runs. An export is no turn: the desktop takes a pick
     * while one runs, and no hand-over comes during one, so what arrives while the page exports is never marked.
     */
    | { kind: 'attached'; title: string; ofTurn?: true }
    /** The turn started a fresh session of the host, and why: said in the page, not kept by the desktop. */
    | { kind: 'fresh'; reason: 'host_changed' | 'not_found' }
    /** The person started the conversation fresh: said in the page, not kept by the desktop. */
    | { kind: 'afresh' }
    /**
     * A sentence the desktop said once, in its own words, not kept by the desktop. `folder` is the name of an ended Full
     * access folder the sentence points at, which its Open folder button opens; null for any other. `closed` once the
     * person closed it or the next answer began (`noteClosed`, `expired`): no longer drawn, it still locks a choice.
     */
    | { kind: 'notice'; text: string; folder: string | null; closed?: true }
    /**
     * What the desktop answered an `/export` with, where it wrote the file or why it did not: said in the page beside
     * the conversation, not kept by the desktop, and no part of the conversation, so it ends no card and no plan.
     * `closed` as a notice's.
     */
    | { kind: 'aside'; text: string; closed?: true }
    /** A line of the Feed, as the desktop kept it. */
    | { kind: 'line'; line: DesktopLineEntry }
    /** Where the Feed's catch-up read back fewer lines than were written while the window was closed. */
    | { kind: 'gap' };

export interface Chat {
    /** The conversation's id, the desktop's, which every turn of it carries. */
    id: string;
    title: string;
    campaignId: string | null;
    /** Whether it is the Feed, the person's main chat, which keeps its name and is never handed over. */
    main: boolean;
    /**
     * Present, and true, for an agent's conversation the desktop made with its campaign at a click on New GTM agent:
     * while nothing is in it, it asks Start's question (`asksStart`).
     */
    madeAtClick?: true;
    /**
     * Present, and true, for a chat about no campaign the desktop says was begun from the Plugins page to find a plugin:
     * while nothing is in it, it draws the line that asks what the person wants Jason to work with (`opensForPlugin`),
     * and for as long as it is about no campaign the line at its top says what it is for.
     */
    forPlugin?: true;
    /** The host the next turn runs on: a `DesktopHost.id`, or null when none that drives the chat was found. */
    host: string | null;
    /** The model the next turn names, as the host takes it; null for the host's own. */
    model: string | null;
    /** The effort the next turn names, where its model takes it; null for the host's own. */
    effort: DesktopEffort | null;
    /** Whether the person chose to type a model's full name, on a host that takes one. */
    typing: boolean;
    entries: Entry[];
    /** How many of its entries were read from the desktop's record when the page opened it; 0 for a chat made here. */
    reopened: number;
    running: boolean;
    /** What is typed in the message box. */
    draft: string;
    /**
     * The words sent while the turn runs, which wait for its end and go together as the next turn: each message sent
     * meanwhile is added under the one before, a blank line between. Null when none waits.
     */
    waiting: string | null;
    /** Whether the person asked the running turn to stop. */
    stopping: boolean;
    /** The message the turn's end made the next turn, until the page has handed it to the desktop. */
    outbox: string | null;
    /** The running turn's words when they were the waiting message, given back if that turn fails. */
    resent: string | null;
    /**
     * The words of an `/export` the desktop answers now, which is no turn: given back if it is refused. Null when none
     * runs.
     */
    exporting: string | null;
    /** How many of the oldest entries the desktop let go to keep the conversation within its size. */
    dropped: number;
    /** Whether the person asked to remove the conversation and has not yet said again. */
    removing: boolean;
    /** The name typed while the person renames the conversation; null when no rename is open. */
    renaming: string | null;
    /**
     * The conversation's access mode as the desktop holds it: from its record, from `chat.setMode`'s answer and from
     * `mode` events, never from what the page asked for. The line that says Full access is on is drawn from this.
     */
    mode: DesktopChatMode;
    /**
     * What the person did with the chat's plan card in this page: approving it (the desktop asked, no answer yet),
     * approved, or kept planning; null when they did neither. Never kept: a reopened page reads the desktop's mark alone.
     */
    plan: 'approving' | 'approved' | 'kept' | null;
    /**
     * The host the chat's last turn was sent to, as the desktop kept it (`chosen`); null before any. A plan is the answer
     * of that host's session alone: another host's session never saw it (`livePlan`).
     */
    turnHost: string | null;
}

/** How much of a set-up chat's first message names it, as the desktop names it. */
const titleLength = 60;

/**
 * What a title never shows, as the desktop drops it: every control and format character, the two separators, and
 * every default-ignorable code point.
 */
export const unseen = /[\p{Cc}\p{Cf}\p{Default_Ignorable_Code_Point}\u2028\u2029]/gu;

/** A set-up chat's title from the person's first message, as the desktop names it: its first sixty characters, on one line. */
function titleOf(text: string): string {
    const characters = Array.from(text.replace(/\s+/g, ' ').replace(unseen, '').trim());
    return characters.length === 0 ? 'New chat' : characters.slice(0, titleLength).join('');
}

export function newChat(id: string, host: string | null, campaign?: { id: string; name: string }): Chat {
    return {
        id,
        title: campaign ? campaign.name : 'New chat',
        campaignId: campaign?.id ?? null,
        main: false,
        host,
        model: null,
        effort: null,
        typing: false,
        entries: [],
        reopened: 0,
        running: false,
        draft: '',
        waiting: null,
        stopping: false,
        outbox: null,
        resent: null,
        exporting: null,
        dropped: 0,
        removing: false,
        renaming: null,
        mode: 'ask_first',
        plan: null,
        turnHost: null,
    };
}

/** What the desktop kept of a thing the page drew, as the page draws it; a kept card waits for nothing. */
function entryOf(entry: DesktopKeptEntry): Entry {
    switch (entry.kind) {
        case 'step':
            return {
                kind: 'step',
                step: entry.detail === undefined ? { text: entry.text } : { text: entry.text, detail: entry.detail },
            };
        case 'permission':
            return {
                kind: 'permission',
                request: '',
                title: entry.title,
                detail: entry.detail,
                remember: null,
                answer: entry.answer ?? 'gone',
                ...(entry.why === undefined ? {} : { why: entry.why }),
            };
        case 'pick':
            return { kind: 'pick', campaignIds: [...entry.campaignIds] };
        case 'line':
            return { kind: 'line', line: { ...entry } };
        case 'gap':
            return { kind: 'gap' };
        case 'text':
            return {
                kind: 'text',
                text: entry.text,
                ...(entry.plan === true ? { plan: true as const } : {}),
                ...(typeof entry.at === 'string' ? { at: entry.at } : {}),
            };
        default:
            return { kind: entry.kind, text: entry.text };
    }
}

/** A conversation the desktop kept, opened: what the page drew before, and no turn running. */
export function fromRecord(record: DesktopConversationRecord, host: string | null): Chat {
    const chosen = record.chosen;
    return {
        ...newChat(record.id, chosen?.host ?? host),
        model: chosen?.model ?? null,
        effort: chosen?.effort ?? null,
        title: record.title,
        campaignId: record.campaignId,
        main: record.main === true,
        ...(record.madeAtClick === true && record.campaignId !== null ? { madeAtClick: true as const } : {}),
        ...(record.forPlugin === true && record.campaignId === null && record.main !== true
            ? { forPlugin: true as const }
            : {}),
        entries: record.entries.map(entryOf),
        reopened: record.entries.length,
        dropped: record.dropped,
        // A turn of it runs: a page loaded again shows it running, with Stop, and its events follow.
        running: record.running,
        // A desktop of an earlier version keeps no mode: its chats run as Ask first.
        mode: record.mode ?? 'ask_first',
        turnHost: chosen?.host ?? null,
    };
}

/**
 * Whether the chat asks Start's question in its place: an agent's chat made at the click, with nothing in it yet, no
 * turn running and no message waiting. Its first message is the person's first minute, as Start's is, inside the agent.
 */
export const asksStart = (chat: Chat): boolean =>
    chat.madeAtClick === true && !chat.main && chat.entries.length === 0 && !chat.running && chat.waiting === null;

/**
 * Whether the chat draws the opening line of a chat begun to find a plugin in its place: one the desktop marked so, with
 * nothing in it yet, no turn running and no message waiting. The line is the page's own, never a message of the person's.
 */
export const opensForPlugin = (chat: Chat): boolean =>
    chat.forPlugin === true && !chat.main && chat.entries.length === 0 && !chat.running && chat.waiting === null;

/** What the plan card sends, as the person's message, once the chat is in Ask first. */
export const planGo = 'Go ahead with the plan in your last answer.';

/** The plan card's line on Claude Code: what Approve and run does. */
export const planLine =
    'Approve and run leaves Plan only for Ask first and tells the AI to go ahead; whatever Ask first asks about still comes to you as a card.';

/** The plan card's line on Codex, in place of `planLine`: Codex runs Ask first read-only, and only Full access acts. */
export const codexPlanLine =
    'On Codex the approved plan still only reads: Codex runs Ask first read-only. To have it carried out, choose Full access or Claude Code for this chat.';

/** The plan card's line once it was approved in this page. */
export const planApproved = 'Approved: the chat is in Ask first.';

/** The plan card's line, with no buttons, while the chat is on another host than the one that made the plan. */
export const planOtherHost =
    'This plan came from another AI; the one this chat is on now never saw it. Ask for the plan again to approve it.';

/** Why the plan's go was not sent: the chat was in another mode by the time it was approved, as the desktop says it. */
export const planModeMoved = "The chat's mode changed before the plan was approved, so nothing was sent.";

/** The words with every plan's mark taken off; the same entries when none had one. */
function unplanned(entries: Entry[]): Entry[] {
    if (!entries.some((each) => each.kind === 'text' && each.plan === true)) return entries;
    return entries.map((each) => {
        if (each.kind !== 'text' || each.plan !== true) return each;
        const words = { ...each };
        delete words.plan;
        return words;
    });
}

/**
 * The chat in the mode the desktop says. Leaving Plan only ends its plan's card, as the desktop ends it, unless the
 * person's own approval of it is what leaves Plan only: that card stays, inert, saying it was approved.
 */
export function moded(chat: Chat, mode: DesktopChatMode): Chat {
    if (mode === 'plan_only' || chat.plan === 'approving' || chat.plan === 'approved') return { ...chat, mode };
    return { ...chat, mode, entries: unplanned(chat.entries), plan: null };
}

/**
 * Whether the chat's plan card may be approved now, with the go sent to `host`: its last entry is a plan the desktop
 * marked, the chat is still in Plan only, no turn runs, nothing waits to be sent, it is not the Feed, the person has
 * neither approved it nor kept planning, and `host` is the host that made it. Anything after the plan, a message, an
 * error or a note, makes it a plan of the past, but an export's answer beside the conversation does not (`lastEntryOf`); another host makes it one that host never saw (`planElsewhere`).
 */
export function livePlan(chat: Chat, host: string | null): boolean {
    return planStands(chat) && host !== null && host === chat.turnHost;
}

/** Whether the chat's plan would be live but `host` is not the host that made it: the card says to ask for it again. */
export function planElsewhere(chat: Chat, host: string | null): boolean {
    return planStands(chat) && host !== null && host !== chat.turnHost;
}

/**
 * The conversation's last entry: the last one that locks a choice (`locks`), so a line, a gap, a pick or an export's
 * sentence beside the conversation is not one that follows it.
 */
export function lastEntryOf(chat: Chat): Entry | undefined {
    for (let at = chat.entries.length - 1; at >= 0; at--) if (locksChoice(chat.entries[at]!)) return chat.entries[at];
    return undefined;
}

/** `livePlan` on whichever host. */
function planStands(chat: Chat): boolean {
    const last = lastEntryOf(chat);
    return (
        last?.kind === 'text' &&
        last.plan === true &&
        chat.mode === 'plan_only' &&
        !chat.running &&
        chat.waiting === null &&
        !chat.main &&
        chat.plan === null
    );
}

/**
 * What the question before a removal adds for a conversation with a folder of its own (`ownFolder`): the desktop moves
 * the folder to its ended place, where it is kept seven days; on Windows a folder a program has open stays where it is
 * until a later start moves it, and on macOS and Linux a terminal open in it is moved with it.
 */
export const removedFolder =
    "Its folder is kept seven days, in Jason's data directory under desktop/chat-full-ended. On Windows, a program that has it open keeps it where it is until a later start of Jason Desktop moves it; on macOS and Linux, a terminal open in it follows it there.";

/** What the line under the composer says while the desktop holds the chat in Full access. */
export const fullAccessLine =
    "Full access · the AI runs commands without asking, except those that name Jason's own settings, data or variables";

/**
 * What the line under the composer says while a chat's turn runs in Full access on Codex: in `exec` Codex never asks,
 * and with no sandbox nothing of Jason's holds it, the commands it cannot read included.
 */
export const codexFullAccessLine = 'Full access · Codex runs commands on this computer without asking, with no sandbox';

/**
 * What the menu says of a mode on Codex where it says other than on Claude Code: Codex in `exec` cannot ask, so its Ask
 * first reads and proposes, in its read-only sandbox and with the jason it runs confined, and its Full access runs with no
 * sandbox. The words claim no more than that holds. The other modes say what they say anywhere.
 */
export const codexModeSays: Readonly<Partial<Record<DesktopChatMode, string>>> = {
    ask_first: 'Reads and proposes. Codex cannot ask before it acts.',
    full_access: 'Runs commands on this computer without asking, with no sandbox.',
};

/** What the line under the composer says while the desktop holds the chat in Auto-edit. */
export const autoEditLine =
    "Auto-edit · the AI creates, moves, copies and removes files in the chat's own folder without asking; everything else is as in Ask first";

/**
 * What the line under the composer says while the chat's host is Codex on the person's sign-in, outside Full access: such
 * a Codex turn leaves the person's `config.toml` unread, so none of its MCP servers reach the chat, and neither does a provider or a profile
 * named there; a Full access turn reads it, and the line says so, so the mode is the one thing that decides it.
 */
export const codexConfigLine =
    'In this mode the chat does not read your Codex config.toml; Full access does. A provider or profile set there is not used here; connect a key on the Connect card.';

/**
 * What the line under the composer says while the chat's host is Codex, on the person's sign-in or on the OpenAI key,
 * outside Full access, system by system as it was seen. On Windows the desktop's check has shown Codex's elevated sandbox keeping the run
 * file from a command; on macOS and Linux nobody has looked, and a read-only command reads what the person can, so the
 * line there names the run token among what it can read. Neither says anything of the network or of acting for the
 * person, which nobody has seen; "read-only" is the mode the desktop runs Codex in.
 */
export const codexReachWindows =
    'A Codex command can read your files, Jason’s data and settings among them, a plugin’s secret kept in settings.json too, but not the key Jason’s own commands use, its run token. Codex runs it read-only.';
export const codexReachElsewhere =
    'A Codex command can read your files, Jason’s data and settings among them, a plugin’s secret kept in settings.json too, and the key Jason’s own commands use, its run token. Codex runs it read-only.';

/** Pure: the line for the system the desktop says it runs on; one that says none is told the line that claims nothing. */
export function codexReachLine(platform: string | undefined): string {
    return platform === 'win32' ? codexReachWindows : codexReachElsewhere;
}

/** The hosts whose turns run on Codex: the person's sign-in, and the OpenAI key. */
export const codexHosts: ReadonlySet<string> = new Set(['codex', 'codex-api-key']);

/** Why Full access cannot be chosen on a host a desktop of an earlier version listed, which offers no modes. */
export const olderDesktop = 'This version of Jason Desktop does not offer Full access.';

/** Why Auto-edit cannot be chosen on a host a desktop of an earlier version listed. */
export const olderDesktopAutoEdit = 'This version of Jason Desktop does not offer Auto-edit.';

/** The modes as the menu beside the composer names them, in its order. */
const modeWords: Readonly<Record<DesktopChatMode, string>> = {
    ask_first: 'Ask first',
    plan_only: 'Plan only',
    auto_edit: 'Auto-edit',
    full_access: 'Full access',
};

/** Why the desktop refuses Auto-edit on Codex, in its words; with no host the menu says it too. */
const codexAutoEdit =
    'Auto-edit runs on Claude Code only: Codex cannot ask before it acts, so on Codex the chat only reads and proposes.';

/**
 * The menu's choices on the host the next turn runs on, narrow to wide after Ask first: each mode, and why it cannot be
 * chosen there, or null. Full access is disabled with the desktop's own reason: on a Claude Code too old for it, or while
 * the desktop does not offer it; Codex and no host say nothing against it. Auto-edit is disabled the same way, on Codex
 * and with no host; it has no version floor. The Feed is offered the same as any chat.
 */
export function modeChoices(
    host: DesktopHost | null,
): { mode: DesktopChatMode; label: string; disabled: string | null }[] {
    const full = host === null ? null : host.fullAccess;
    const edit = host === null ? codexAutoEdit : host.autoEdit;
    return (Object.keys(modeWords) as DesktopChatMode[]).map((mode) => ({
        mode,
        label: modeWords[mode],
        disabled: mode === 'full_access' ? full : mode === 'auto_edit' ? edit : null,
    }));
}

/**
 * The mode the next turn runs in, which the line under the composer, the menu's check and a tab's label draw, and the
 * desktop's sentence why when that is not the mode the chat keeps: as the desktop hands it for the host and for the place
 * the turn is sent from (`DesktopHost.runs`), deciding it as it decides the turn. Where it hands nothing, the chat's own
 * mode and no sentence: with no host, on a host that runs the mode as itself, and on a desktop of an earlier version.
 */
export function drawnMode(
    chat: Pick<Chat, 'mode'>,
    host: DesktopHost | null,
    place: 'window' | 'tab',
): { mode: DesktopChatMode; why: string | null } {
    const step = host?.runs[place][chat.mode];
    return step === undefined ? { mode: chat.mode, why: null } : { mode: step.mode, why: step.why };
}

/** How much each mode lets a turn do without asking, narrow to wide: the desktop's own order for stopping a turn. */
const breadth: Readonly<Record<DesktopChatMode, number>> = { plan_only: 0, ask_first: 1, auto_edit: 2, full_access: 3 };

/**
 * Whether a choice of mode stops the chat's running turn, as the desktop stops it: a choice narrower than the mode that
 * turn runs in (`drawnMode`), never the mode the chat keeps, so the checked mode stops nothing, Ask first on Codex in
 * Auto-edit among them. A mode word this page does not know is taken as Full access, the widest.
 */
export function choiceStops(
    chat: Pick<Chat, 'mode' | 'running'>,
    mode: DesktopChatMode,
    host: DesktopHost | null,
    place: 'window' | 'tab',
): boolean {
    const runsIn = drawnMode(chat, host, place).mode;
    return chat.running && (breadth[mode] ?? 3) < (breadth[runsIn] ?? 3);
}

/**
 * The hosts as the page reads them: a desktop of an earlier version, whose runtime serves this page, lists none of the
 * models a host offers, and such a host offers none here and takes no typed name; nor does it hand what a turn on a host
 * runs in, and such a host is read as handing nothing, so the chat's own mode is drawn.
 */
export function withModels(hosts: readonly DesktopHost[]): DesktopHost[] {
    return hosts.map((host) => {
        const given = host as Partial<
            Pick<DesktopHost, 'models' | 'typedModel' | 'modelsUnread' | 'fullAccess' | 'autoEdit' | 'runs'>
        >;
        return Array.isArray(given.models) &&
            typeof given.typedModel === 'boolean' &&
            given.modelsUnread !== undefined &&
            given.fullAccess !== undefined &&
            given.autoEdit !== undefined &&
            given.runs !== undefined
            ? host
            : {
                  ...host,
                  models: Array.isArray(given.models) ? given.models : [],
                  typedModel: given.typedModel === true,
                  modelsUnread: typeof given.modelsUnread === 'string' ? given.modelsUnread : null,
                  fullAccess:
                      typeof given.fullAccess === 'string' || given.fullAccess === null
                          ? given.fullAccess
                          : olderDesktop,
                  autoEdit:
                      typeof given.autoEdit === 'string' || given.autoEdit === null
                          ? given.autoEdit
                          : olderDesktopAutoEdit,
                  runs: given.runs ?? { window: {}, tab: {} },
              };
    });
}

/** What the model menu's last option stands for: the person types a model's full name. No model is named so. */
export const anotherModel = '-another';

/** Another host: its own model and effort, until the person chooses others. */
export const hostChosen = (chat: Chat, host: string): Chat => ({
    ...chat,
    host,
    model: null,
    effort: null,
    typing: false,
});

/**
 * The chat as it stands on the host its next turn runs on: as it is on the host it names; on another, that host's own
 * model and effort, so a model is never sent to a host it was not chosen on; one that names no host yet takes it.
 */
export const onHost = (chat: Chat, host: string): Chat =>
    chat.host === host ? chat : chat.host === null ? { ...chat, host } : hostChosen(chat, host);

/** The effort chosen kept when the model takes it too, else the host's own. */
const effortFor = (effort: DesktopEffort | null, offer: DesktopModel | undefined): DesktopEffort | null =>
    effort !== null && offer?.efforts.includes(effort) ? effort : null;

/** A choice in the model menu: the host's own (''), a model the host offers, or `anotherModel` to type one. */
export function modelChosen(chat: Chat, host: DesktopHost, value: string): Chat {
    if (value === '') return { ...chat, host: host.id, model: null, effort: null, typing: false };
    if (value === anotherModel) return { ...chat, host: host.id, model: null, effort: null, typing: true };
    return {
        ...chat,
        host: host.id,
        model: value,
        effort: effortFor(
            chat.effort,
            host.models.find((each) => each.id === value),
        ),
        typing: false,
    };
}

/** A model's full name as the person types it; the turn takes it trimmed. */
export const modelTyped = (chat: Chat, text: string): Chat => ({
    ...chat,
    model: text === '' ? null : text,
    effort: null,
});

/** A choice in the effort menu: the host's own ('') or one of the levels. */
export const effortChosen = (chat: Chat, value: DesktopEffort | ''): Chat => ({
    ...chat,
    effort: value === '' ? null : value,
});

/**
 * What the box shows of the chat's model on a host: the host's model it names, if any; whether the person types one;
 * and a model the host no longer offers and takes no typed name for, which is shown as kept and sent as it is.
 */
export function modelView(
    chat: Chat,
    host: DesktopHost,
): { offer: DesktopModel | null; typing: boolean; kept: string | null } {
    const name = chat.model?.trim() ?? '';
    const offer = host.models.find((each) => each.id === name) ?? null;
    const typing = host.typedModel && (chat.typing || (name !== '' && offer === null));
    return { offer, typing, kept: !host.typedModel && name !== '' && offer === null ? name : null };
}

/** What a turn is sent with: the host, the model when one is named, and the effort when that model takes it. */
export function turnOptions(chat: Chat, host: DesktopHost): DesktopChatOptions {
    const model = chat.model?.trim() ?? '';
    const offer = host.models.find((each) => each.id === model);
    // A model the host no longer offers, and takes no typed name for, is not one the desktop takes: the host's own goes.
    if (model === '' || (offer === undefined && !host.typedModel)) return { host: host.id };
    const effort = effortFor(chat.effort, offer);
    return effort === null ? { host: host.id, model } : { host: host.id, model, effort };
}

/** Whether the send waits: "Another model" is chosen and no name is typed yet. */
export function sendHeld(chat: Chat, host: DesktopHost): boolean {
    return modelView(chat, host).typing && (chat.model?.trim() ?? '') === '';
}

/** The person picked the campaign a set-up chat is about, and the desktop made it that campaign's conversation. */
export const pickedFor = (chat: Chat, conversation: DesktopConversation): Chat => ({
    ...chat,
    campaignId: conversation.campaignId,
    title: conversation.title,
});

/**
 * Whether a message is an export, which the desktop answers by writing the conversation to a file and starts no turn
 * for: its first word is `/export` alone, as the desktop reads it (`exportName`, desktop/src/chat-export.ts).
 */
export const isExport = (text: string): boolean => /^\/export(?=[\s\u0085]|$)/.test(text.trim());

/** What the chat says to an export the person did not type in the message box, as the desktop says it too. */
export const exportTypeIt = 'Type /export in the message box yourself.';

/**
 * An export that did not come from the message box, a card's option or a card's field: it is sent as nothing, and the
 * chat says so beside the conversation, where it ends no card and no plan.
 */
export const exportNotTyped = (chat: Chat): Chat => ({
    ...chat,
    entries: [...chat.entries, { kind: 'aside', text: exportTypeIt }],
});

/**
 * The person's words go into the chat and its turn starts; the first words of a chat give it its title. `resent` says
 * the words were the waiting message, which the turn gives back if it fails. An export is no message of the
 * conversation: it adds no entry and gives no title, and waits for the desktop's answer as a turn does.
 */
export function said(chat: Chat, text: string, resent = false): Chat {
    if (isExport(text)) return { ...chat, running: true, resent: resent ? text : null, exporting: text };
    const first = chat.campaignId === null && !chat.main && !chat.entries.some((each) => each.kind === 'user');
    return {
        ...chat,
        title: first ? titleOf(text) : chat.title,
        entries: [...chat.entries, { kind: 'user', text }],
        running: true,
        resent: resent ? text : null,
        exporting: null,
    };
}

/** What an event of the desktop's does to the chat it belongs to. */
export function received(chat: Chat, event: DesktopChatEvent): Chat {
    switch (event.kind) {
        case 'step': {
            const step: Step =
                event.detail === undefined ? { text: event.text } : { text: event.text, detail: event.detail };
            return expired({ ...chat, entries: [...chat.entries, { kind: 'step', step }] });
        }
        case 'text': {
            const entry: Entry =
                typeof event.at === 'string'
                    ? { kind: 'text', text: event.text, at: event.at }
                    : { kind: 'text', text: event.text };
            return expired({ ...chat, entries: [...chat.entries, entry] });
        }
        case 'permission':
            return expired({
                ...chat,
                entries: [
                    ...chat.entries,
                    {
                        kind: 'permission',
                        request: event.request,
                        title: event.title,
                        detail: event.detail,
                        remember: event.remember,
                        answer: null,
                        ...(event.why === undefined ? {} : { why: event.why }),
                    },
                ],
            });
        case 'permission_gone':
            return answered(chat, event.request, 'gone');
        case 'attached':
            return {
                ...chat,
                campaignId: event.campaignId,
                title: event.title,
                entries: [
                    ...chat.entries,
                    chat.running && chat.exporting === null
                        ? { kind: 'attached', title: event.title, ofTurn: true }
                        : { kind: 'attached', title: event.title },
                ],
            };
        case 'fresh':
            return { ...chat, entries: [...chat.entries, { kind: 'fresh', reason: event.reason }] };
        case 'pick':
            return { ...chat, entries: [...chat.entries, { kind: 'pick', campaignIds: [...event.campaignIds] }] };
        case 'notice':
            // While an export runs, a sentence that names no folder is its answer: beside the conversation.
            if (chat.exporting !== null && event.folder === undefined)
                return { ...chat, entries: [...chat.entries, { kind: 'aside', text: event.text }] };
            return {
                ...chat,
                entries: [...chat.entries, { kind: 'notice', text: event.text, folder: event.folder ?? null }],
            };
        case 'renamed':
            return { ...chat, title: event.title };
        case 'mode':
            return moded(chat, event.mode);
        // A line never starts a turn: it goes into the thread, and nothing else of the chat changes.
        case 'line': {
            const last = chat.entries.at(-1);
            const entry: Entry = { kind: 'line', line: { ...event.line } };
            if (event.folded && last?.kind === 'line')
                return { ...chat, entries: [...chat.entries.slice(0, -1), entry] };
            return { ...chat, entries: [...chat.entries, entry] };
        }
        case 'gap':
            return { ...chat, entries: [...chat.entries, { kind: 'gap' }] };
        case 'done': {
            // An export ended: no turn did, so no plan ends; a refusal is said beside the conversation, and its words go
            // back to the box, once, above what is typed there.
            if (chat.exporting !== null) {
                if (event.error !== null) return exportRefused(chat, chat.exporting, event.error);
                const over = ended(chat);
                return chat.waiting !== null ? { ...over, waiting: null, outbox: chat.waiting } : over;
            }
            // A turn ended: every earlier plan is a plan of the past, and this turn's last words are its plan when the
            // desktop says so. The Feed has none.
            const words = unplanned(chat.entries);
            const last = words.at(-1);
            const entries =
                event.plan === true && !chat.main && last?.kind === 'text'
                    ? [...words.slice(0, -1), { ...last, plan: true as const }]
                    : words;
            const over = ended({ ...chat, entries, plan: null });
            if (event.error === null)
                return chat.waiting !== null ? { ...over, waiting: null, outbox: chat.waiting } : over;
            return givenBackAfterFailure(chat, {
                ...over,
                entries: [...over.entries, { kind: 'error', text: event.error }],
            });
        }
    }
}

/**
 * The notices and asides said before the person's last message, closed: what the next answer of the conversation does
 * as it begins, and every end of its turn does where it gave none (`ended`), the desktop's, a turn it refused or failed
 * to start, an export's, so none outlives the turn after the one it spoke of. Each stays in the thread, closed, and still
 * locks a choice said before it.
 */
function expired(chat: Chat): Chat {
    let last = -1;
    chat.entries.forEach((each, at) => {
        if (each.kind === 'user') last = at;
    });
    if (!chat.entries.some((each, at) => at < last && closable(each))) return chat;
    return {
        ...chat,
        entries: chat.entries.map((each, at) =>
            at < last && closable(each) ? { ...each, closed: true as const } : each,
        ),
    };
}

/** A notice or an aside still drawn. */
const closable = (entry: Entry): entry is Extract<Entry, { kind: 'notice' | 'aside' }> =>
    (entry.kind === 'notice' || entry.kind === 'aside') && entry.closed !== true;

/** The notice or aside at `index` closed, as its close control does; any other entry, or none there, leaves the chat. */
export function noteClosed(chat: Chat, index: number): Chat {
    const entry = chat.entries[index];
    if (entry === undefined || !closable(entry)) return chat;
    return {
        ...chat,
        entries: chat.entries.map((each, at) => (at === index ? { ...entry, closed: true as const } : each)),
    };
}

/** Words joined as one message: each trimmed, the empty ones left out, a blank line between. */
export const joined = (words: readonly (string | null | undefined)[]): string =>
    words
        .map((each) => each?.trim() ?? '')
        .filter((each) => each !== '')
        .join('\n\n');

/** Words given back to the person: into the box, above whatever is typed there, a blank line between; none is lost. */
function givenBack(chat: Chat, text: string): Chat {
    if (!chat.draft.trim()) return { ...chat, draft: text };
    return { ...chat, draft: joined([text, chat.draft]) };
}

/** The waiting message, when one waits for the turn's end, taken out of waiting and given back. */
function released(chat: Chat): Chat {
    if (chat.waiting === null) return chat;
    return givenBack({ ...chat, waiting: null }, chat.waiting);
}

/**
 * A failed turn gives back the waiting message, which is nowhere else, and above it the turn's own words when they were
 * a waiting message: the box holds them in the order they were written, then what is typed there.
 */
function givenBackAfterFailure(before: Chat, after: Chat): Chat {
    const back = released({ ...after, waiting: before.waiting });
    return before.resent === null ? back : givenBack(back, before.resent);
}

/** What is typed in the box. */
export const typed = (chat: Chat, text: string): Chat => ({ ...chat, draft: text });

/** The single quotes PowerShell reads: the plain one and the typographic ones, U+2018 to U+201B. */
const singleQuotes = /['\u2018\u2019\u201a\u201b]/;

/** What double quotes do not keep as it is, in PowerShell or in Bash: `$`, a backtick, and a double quote of any kind. */
const unsafeInDouble = /[$`"\u201c\u201d\u201e]/;

/**
 * A path quoted so that a shell reads it back whole. On macOS and Linux, a path from the root: in single quotes, inside
 * which every sign is taken as it is, a quote written as one closed, escaped and opened again. On Windows the path may
 * meet PowerShell, the system's shell, or Git Bash, the shell of Claude Code there, and in neither do single quotes
 * expand a `$` or a backtick, nor do they lose the backslashes of a UNC path, as Bash's double quotes do; so a name with
 * no single quote goes in single quotes. A name with one, typographic ones among them, goes in double quotes, which both
 * shells read back as it is while it holds no `$`, backtick or double quote and is not a UNC path. Beyond that, for a
 * quote together with one of these, no form serves both: the quotes are doubled as PowerShell reads them, and Bash reads
 * that name back wrong.
 */
function quotedPath(path: string): string {
    if (path.startsWith('/')) return `'${path.split("'").join("'\\''")}'`;
    if (singleQuotes.test(path) && !unsafeInDouble.test(path) && !path.startsWith('\\\\')) return `"${path}"`;
    return `'${path.replace(/['\u2018\u2019\u201a\u201b]/g, '$&$&')}'`;
}

/**
 * The box's text with the paths of files dropped on it put in at the caret, or over the words selected, as a terminal
 * puts them: each quoted (`quotedPath`), a space between two, a space before them where a word ends at the caret and one
 * after them where no space follows; and the caret's place, after them.
 */
export function withPaths(
    text: string,
    start: number,
    end: number,
    paths: readonly string[],
): { text: string; caret: number } {
    const before = text.slice(0, start);
    const after = text.slice(end);
    const lead = before === '' || /\s$/.test(before) ? '' : ' ';
    const put = lead + paths.map(quotedPath).join(' ') + (/^\s/.test(after) ? '' : ' ');
    return { text: before + put + after, caret: before.length + put.length };
}

/** A caret a drop left to place: after the paths, in the box of the conversation `key`, once it shows `text`. */
export interface DropCaret {
    key: string;
    text: string;
    at: number;
}

/**
 * Where the caret goes as the box of the conversation `key` shows `text`: after the dropped paths where it shows the text
 * they were put in; nowhere for another conversation's box, nor for a text they never reached, as where the conversation
 * was gone before they went in, so a later word typed takes no caret meant for them.
 */
export const dropCaretAt = (left: DropCaret | null, key: string, text: string): number | null =>
    left !== null && left.key === key && left.text === text ? left.at : null;

/** What the box says when no dropped file's path could be read, and when some could not. */
export const noPathDropped = "A dropped file's path could not be read here; type or paste it instead.";
export const somePathsDropped = "Some dropped files' paths could not be read here; type or paste theirs.";

/**
 * The box's text added to the waiting message, under it with a blank line between, and the box cleared: what is sent
 * while a message already waits goes with it. A box with nothing in it changes nothing.
 */
export function queued(chat: Chat): Chat {
    if (!chat.draft.trim()) return chat;
    return { ...chat, waiting: joined([chat.waiting, chat.draft]), draft: '' };
}

/**
 * The box's text sent while the turn runs: it waits for the turn's end (`queued`). While the person asked the turn to
 * stop nothing changes and the text stays in the box.
 */
export function kept(chat: Chat): Chat {
    if (!chat.running || chat.stopping) return chat;
    return queued(chat);
}

/** The waiting message taken back into the box; only into an empty one, so no word typed there is overwritten. */
export function takenBack(chat: Chat): Chat {
    if (chat.waiting === null || chat.draft.trim()) return chat;
    return { ...chat, waiting: null, draft: chat.waiting };
}

/**
 * Everything not sent goes back to the box, in the order it was written: the words the person sent (`sent`), the
 * message that waited after them, then whatever is in the box. For a send nothing could take, so no word is dropped.
 */
export function everyWordBack(chat: Chat, sent?: string): Chat {
    if (chat.waiting === null && (sent === undefined || !sent.trim())) return chat;
    return { ...chat, waiting: null, draft: joined([sent, chat.waiting, chat.draft]) };
}

/**
 * The person asked the running turn to stop. A stopped turn ends with the same `done` as a good one, so the waiting
 * message is given back now, before the desktop is asked, and the end finds nothing to send: every word goes into the
 * box (`everyWordBack`), the waiting message above what is typed there, so the box is the one place unsent words live.
 */
export const stopAsked = (chat: Chat): Chat => (chat.running ? everyWordBack({ ...chat, stopping: true }) : chat);

/** The page handed the turn's end's message to the desktop. */
export const handed = (chat: Chat): Chat => ({ ...chat, outbox: null });

/** A turn that ended, by any road: every request it still held is gone with it, and so is what an earlier turn said. */
function ended(chat: Chat): Chat {
    const over = expired(chat);
    return {
        ...over,
        running: false,
        stopping: false,
        resent: null,
        exporting: null,
        entries: over.entries.map((each) =>
            each.kind === 'permission' && each.answer === null ? { ...each, answer: 'gone' } : each,
        ),
    };
}

/**
 * A request answered, or no longer held: the first of the two stands, so an answer the person gave stays shown when
 * the desktop says afterwards that the request no longer waits.
 */
export function answered(chat: Chat, request: string, answer: Answer): Chat {
    return {
        ...chat,
        entries: chat.entries.map((each) =>
            each.kind === 'permission' && each.request === request && each.answer === null ? { ...each, answer } : each,
        ),
    };
}

/** A request the desktop refused an answer to: whatever the page showed, it no longer waits. */
export const lost = (chat: Chat, request: string): Chat => ({
    ...chat,
    entries: chat.entries.map((each) =>
        each.kind === 'permission' && each.request === request ? { ...each, answer: 'gone' } : each,
    ),
});

/**
 * A turn the desktop refused to start, or a stop it refused: the chat says why, in the desktop's words, and waits for
 * the person again, with what waited given back as a failed turn gives it back.
 */
export function failed(chat: Chat, error: string): Chat {
    if (chat.exporting !== null) return exportRefused(chat, chat.exporting, error);
    const over = ended(chat);
    return givenBackAfterFailure(chat, {
        ...over,
        outbox: null,
        entries: [...over.entries, { kind: 'error', text: error }],
    });
}

/**
 * An export refused, by the desktop's answer or by the send itself: said beside the conversation, where it ends no card
 * and no plan, and its words given back to the box, once, above what is typed there.
 */
function exportRefused(chat: Chat, words: string, error: string): Chat {
    const over = ended(chat);
    return givenBack(
        released({ ...over, outbox: null, entries: [...over.entries, { kind: 'aside', text: error }] }),
        words,
    );
}

/** Something the desktop refused, said in the chat in its words; a turn that runs goes on. */
export const told = (chat: Chat, error: string): Chat => ({
    ...chat,
    entries: [...chat.entries, { kind: 'error', text: error }],
});

/** The person asked to start the conversation fresh, and the desktop did. */
export const afresh = (chat: Chat): Chat => ({ ...chat, entries: [...chat.entries, { kind: 'afresh' }] });

/** The steps between two messages fold into one line; the last group stays open while the turn runs. */
export type Shown = { kind: 'steps'; steps: Step[]; open: boolean } | Exclude<Entry, { kind: 'step' }>;

export function shown(chat: Chat): Shown[] {
    const out: Shown[] = [];
    let steps: Step[] = [];
    const flush = (open: boolean) => {
        if (steps.length) out.push({ kind: 'steps', steps, open });
        steps = [];
    };
    for (const entry of chat.entries) {
        if (entry.kind === 'step') {
            steps.push(entry.step);
            continue;
        }
        flush(false);
        out.push(entry);
    }
    flush(chat.running);
    return out;
}

/**
 * Whether an entry of a kind that follows a choice locks it: anything of the person's or the AI's, and anything the
 * desktop says of the conversation's own turns and session. The journal's own entries in the Feed and a pick do not: a
 * choice in the Feed would die within seconds of a line, and one that ends a set-up turn would never be live. Nor does
 * the hand-over a set-up turn says at its end (`locksChoice`), for the same reason.
 */
const locks: Readonly<Record<Entry['kind'], boolean>> = {
    user: true,
    text: true,
    step: true,
    permission: true,
    error: true,
    notice: true,
    aside: false,
    attached: true,
    fresh: true,
    afresh: true,
    pick: false,
    line: false,
    gap: false,
};

/**
 * Whether an entry, following a choice, locks it: by its kind (`locks`), but the chat made a campaign's conversation by
 * the turn that asked the choice does not. Every turn begins with the person's message, which locks, so a hand-over
 * marked `ofTurn` never stands between a choice and a later turn; one the person picked afterwards locks as before. In
 * that agent's chat a person's act on the agent at or after the choice's moment still locks it (`choiceState`).
 */
export const locksChoice = (entry: Entry): boolean =>
    entry.kind === 'attached' ? entry.ofTurn !== true : locks[entry.kind];

/** The journal's kinds of a person's acts on an agent that lock the agent's choice asked before them. */
export const actKinds = [
    'campaign_started',
    'campaign_paused',
    'approval_approved',
    'approval_rejected',
    'decision_answered',
] as const;

/**
 * Whether a journal line is an act of a person on the campaign at or after a moment, as `journal.list`'s `since` keeps
 * it: one of the five kinds, with a person as its actor. A role's, an attempt's and the runtime's own lines are not, and
 * neither is a person named from inside a run, which the runtime records as that run's.
 */
export function personActed(
    line: { kind: string; campaign_id: string | null; ts: string; actor?: { type: string } | null },
    campaignId: string,
    since: string,
): boolean {
    return (
        line.campaign_id === campaignId &&
        line.actor?.type === 'human' &&
        (actKinds as readonly string[]).includes(line.kind) &&
        Date.parse(line.ts) >= Date.parse(since)
    );
}

/** What is known of a person's acts on the agent since a card's moment: being read, none, one, or not known. */
export type ActsRead = 'reading' | 'clear' | 'acted' | 'unread';

/**
 * A choice as it stands: live; standing but not to be pressed now (a turn runs, a message waits, no host drives the
 * chat, or the person's acts are still being read); answered by one of its labels or
 * in the person's own words; locked by another entry; locked by an act of the person's on the agent; or locked because
 * whether it still stands could not be read.
 */
export type ChoiceState =
    | { state: 'live' }
    | { state: 'idle' }
    | { state: 'chosen'; label: string }
    | { state: 'own_words' }
    | { state: 'locked' }
    | { state: 'acted' }
    | { state: 'unread' }
    | { state: 'reopened' };

/**
 * The state of the choice held by the text entry at `index`, with `labels` its options. The first locking entry after it
 * decides: a message of the person's marks the label it equals, both trimmed, or says they answered in their own words;
 * any other locks it with no mark. Nothing after it, in an agent's chat it is locked by a person's act on that agent at
 * or after the entry's moment (`acts`, read for that moment), and drawn locked when the entry has no moment or the read
 * failed: an unknown state never leaves a live button. `maySend` says a host drives the chat.
 * A choice read from the desktop's record when the page opened the chat, with nothing after it, is drawn locked: the
 * record keeps no notice, no campaign attached and no session started fresh, so what locked it may be gone from it. An
 * act of the person's during the turn, before the moment the words were kept, does not lock it.
 */
export function choiceState(
    chat: Chat,
    index: number,
    labels: readonly string[],
    acts: { at: string; read: ActsRead } | null,
    maySend: boolean,
): ChoiceState {
    const entry = chat.entries[index];
    const next = chat.entries.slice(index + 1).find(locksChoice);
    if (next?.kind === 'user') {
        const said = next.text.trim();
        const label = labels.find((each) => each.trim() === said);
        return label === undefined ? { state: 'own_words' } : { state: 'chosen', label };
    }
    if (next !== undefined) return { state: 'locked' };
    if (index < chat.reopened) return { state: 'reopened' };
    if (chat.campaignId !== null && !chat.main) {
        const at = entry?.kind === 'text' ? entry.at : undefined;
        if (at === undefined) return { state: 'unread' };
        if (acts?.at === at && acts.read === 'acted') return { state: 'acted' };
        if (acts?.at === at && acts.read === 'unread') return { state: 'unread' };
        if (acts?.at !== at || acts.read !== 'clear') return { state: 'idle' };
    }
    if (chat.running || chat.waiting !== null || !maySend) return { state: 'idle' };
    return { state: 'live' };
}
