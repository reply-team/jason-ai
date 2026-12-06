// Pure: the move between the Agents card and one agent's report inside the card's own frame. The Agents card's result
// carries, in its _meta, the report of each row it lists, and show_agent's carries the list and the same reports: the
// model is handed neither, and the page moves between them with no message sent. Where the host runs the server's
// own tools for the page, Open asks show_agent for a fresh report, falling back to the carried one. What the
// model is told of the view on screen is closed words and an id of the runtime's shape, never a name. With the whisper
// switched on, a move a press made says the same words into the message box too, for Claude Code's plugin to take out
// again and hand the model with the person's next prompt. The host is handed in, so a Node test drives every move.
import type { ToolResult } from './bridge';
import { readAnswer, type Answer } from './answer';
import { isId } from './press';

/** The keys of the result's _meta the cards' server writes: the rows' reports, and the list beside a report. */
export const reportsKey = 'jason/reports';
export const listKey = 'jason/agents';

/** What the page holds to move in its frame: the Agents card, and each carried report by its agent's id. */
export interface Bundle {
    readonly list: Answer | null;
    readonly reports: ReadonlyMap<string, Answer>;
}

/** What is on screen after a move; `asOfList` is the list's read moment where the report is the one the list carried. */
export interface Screen {
    readonly answer: Answer;
    readonly asOfList: string | null;
    readonly bundle: Bundle;
}

type Bag = Readonly<Record<string, unknown>>;
const bag = (value: unknown): Bag | null =>
    typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Bag) : null;

/** What the moves need of the host. */
export interface MoveHost {
    offersServerTools(): boolean;
    callServerTool(name: string, args: Record<string, unknown>): Promise<ToolResult>;
    updateModelContext(text: string): Promise<unknown>;
    /** Puts a text into the message box: the whisper. */
    sendMessage(text: string): Promise<unknown>;
}

/**
 * The whisper's one switch, the page's half of it. On, a move a press made in the frame (Open on a row of the Agents
 * card, All agents on a report) also puts the words the model is told into the message box, where Claude Code's plugin
 * empties the box of them unsent and keeps the view for the person's next prompt. Off, the page says nothing into the
 * box on a move. The plugin's half is `WHISPER` in `embedded/claude-code/hooks/bridge-core.ts`, held equal to this one
 * by a test: off, the plugin does nothing with a whisper either.
 */
export const WHISPER = true;

/**
 * How long after a tool result's facts were read a move within it may whisper: the plugin's own ten minutes, held equal
 * by a test. The card's call that read them arms the plugin a moment later, so past them the plugin no longer takes a
 * whisper of that card's out of the box, and one would stay in the person's box.
 */
export const whisperWindowMs = 600_000;

/**
 * Whether a move a press made whispers: the switch is on, the host's handshake named `message`, the tool result's
 * _meta reached the page, which only a host that hands the page the result whole does, and that result's facts were
 * read less than ten minutes ago (`sinceResultMs`, from `sinceRead`).
 */
export const whispers = (on: boolean, reportsMessages: boolean, reached: boolean, sinceResultMs: number): boolean =>
    on && reportsMessages && reached && sinceResultMs >= 0 && sinceResultMs < whisperWindowMs;

/**
 * How long before `now` a tool result's facts were read, by its own `as_of`: never by when the page drew it, so a result
 * the host hands the page again later, as when a conversation is reopened, is as old as it is. Endless where the result
 * names no moment.
 */
export function sinceRead(asOf: string | null, now: number): number {
    const at = asOf === null || asOf === '' ? Number.NaN : Date.parse(asOf);
    return Number.isNaN(at) ? Number.POSITIVE_INFINITY : now - at;
}

/** Whether a tool result carried its _meta to the page: an object, as the cards' server writes it. */
export const metaReached = (result: ToolResult): boolean => bag(result._meta) !== null;

/** What the model is told when one agent's report is on screen, and when the list is again. */
export const reportContext = (campaignId: string): string =>
    `The card shows the Agent report of the agent ${campaignId}.`;
export const listContext = 'The card shows the list of agents.';

/** An agent's report that is whole and is the one of this agent; null for anything else. */
function reportOf(value: unknown, campaignId: string): Answer | null {
    const read = readAnswer(value);
    return read !== null && read.card === 'agent' && read.error === null && read.agent.campaign.id === campaignId
        ? read
        : null;
}

/** The bundle a result carries: the entry answer when it is the list, else the list in _meta; and every report kept. */
export function bundleOf(result: ToolResult, entry: Answer | null): Bundle {
    const meta = bag(result._meta);
    const carried = readAnswer(meta?.[listKey]);
    const list = entry?.card === 'agents' ? entry : carried?.card === 'agents' ? carried : null;
    const reports = new Map<string, Answer>();
    for (const [key, value] of Object.entries(bag(meta?.[reportsKey]) ?? {})) {
        if (!isId('campaign', key)) continue;
        const report = reportOf(value, key);
        if (report !== null) reports.set(key, report);
    }
    return { list, reports };
}

/** Whether a row draws Open: its report is carried, or the host runs the server's tools for the page. */
export const opens = (bundle: Bundle, campaignId: unknown, serverTools: boolean): boolean =>
    isId('campaign', campaignId) && (serverTools || bundle.reports.has(campaignId));

/** Whether a report draws "All agents": the list is carried, or the host runs the server's tools for the page. */
export const lists = (bundle: Bundle, serverTools: boolean): boolean => bundle.list !== null || serverTools;

/**
 * The page's moves in order: every tool result and every press takes the next, and a move that resolves after a newer
 * one is dropped, so a late answer never replaces a newer screen nor tells the model an older id last.
 */
export function moveCounter(): { next(): () => boolean } {
    let latest = 0;
    return {
        next() {
            const mine = ++latest;
            return () => mine === latest;
        },
    };
}

/**
 * Tells the model what is on screen, and where the move whispers, says it into the message box too; a host that
 * refuses either changes nothing on the page.
 */
function tell(host: MoveHost, text: string, whisper: boolean): void {
    void host.updateModelContext(text).catch(() => {});
    if (whisper) void host.sendMessage(text).catch(() => {});
}

/** A tool's result read only where the call went through and answered: never an error result. */
async function called(host: MoveHost, name: string, args: Record<string, unknown>): Promise<ToolResult | null> {
    if (!host.offersServerTools()) return null;
    try {
        const result = await host.callServerTool(name, args);
        return result.isError === true ? null : result;
    } catch {
        return null;
    }
}

/**
 * Open on a row: a fresh report where the host runs the server's tools, else, or when that fails, the carried one; null,
 * telling the model nothing and whispering nothing, where the move is no longer the latest when it resolves.
 */
export async function openReport(
    host: MoveHost,
    bundle: Bundle,
    campaignId: unknown,
    latest: () => boolean = () => true,
    whisper = false,
): Promise<Screen | null> {
    if (!isId('campaign', campaignId)) return null;
    let screen: Screen | null = null;
    const fresh = await called(host, 'show_agent', { campaign_id: campaignId });
    const answer = fresh === null ? null : reportOf(fresh.structuredContent, campaignId);
    if (fresh !== null && answer !== null) {
        // A fresh report's own bundle is the newer read; what it lacks, the bundle held keeps.
        const renewed = bundleOf(fresh, answer);
        screen = {
            answer,
            asOfList: null,
            bundle: {
                list: renewed.list ?? bundle.list,
                reports: renewed.reports.size > 0 ? renewed.reports : bundle.reports,
            },
        };
    } else {
        const carried = bundle.reports.get(campaignId);
        if (carried !== undefined) screen = { answer: carried, asOfList: carried.asOf, bundle };
    }
    if (!latest()) return null;
    if (screen !== null) tell(host, reportContext(campaignId), whisper);
    return screen;
}

/**
 * "All agents" on a report: the carried list, else the list show_agents gives where the host runs the server's tools;
 * null, telling the model nothing and whispering nothing, where the move is no longer the latest when it resolves.
 */
export async function openList(
    host: MoveHost,
    bundle: Bundle,
    latest: () => boolean = () => true,
    whisper = false,
): Promise<Screen | null> {
    let screen: Screen | null = null;
    if (bundle.list !== null) screen = { answer: bundle.list, asOfList: null, bundle };
    else {
        const fresh = await called(host, 'show_agents', {});
        const answer = fresh === null ? null : readAnswer(fresh.structuredContent);
        if (fresh !== null && answer?.card === 'agents' && answer.error === null)
            screen = { answer, asOfList: null, bundle: bundleOf(fresh, answer) };
    }
    if (!latest()) return null;
    if (screen !== null) tell(host, listContext, whisper);
    return screen;
}
