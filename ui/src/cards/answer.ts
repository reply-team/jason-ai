// Pure: the one object a card's tool answers with (its `structuredContent`), in the shape the page draws. The server
// writes it and the model reads the same object, so every field name the page reads is named here and nowhere else: a
// change of the server's shape is one edit of this module. What arrives is read defensively, field by field: a field
// that is missing or of another type is absent, and the card draws a dash where Desktop's Dashboard would.
import type { CampaignSummaryRow, ModeInForce } from '../api/types';

/** The seven cards the page draws, named by the tool that answers with them. */
export type CardName = 'today' | 'agent' | 'needs' | 'start' | 'agents' | 'plugins' | 'plugin';

const cardNames: readonly CardName[] = ['today', 'agent', 'needs', 'start', 'agents', 'plugins', 'plugin'];

/** One daily point of a series: the moment its day starts, and its count. */
export interface Point {
    start: string;
    value: number;
}

/** A count over the window, by day, with the last 24 hours and the 24 before them. */
export interface Series {
    total: number;
    series: Point[];
    trend: { last24h: number; prior24h: number } | null;
}

/** One row of "Waiting for your decision": an approval or a question, without its body. */
export interface WaitingRow {
    kind: 'approval' | 'question';
    id: string;
    /** The question's sentence; an approval carries none. */
    title: string | null;
    /** The operation an approval would run (`message.send`), which the page names in Desktop's words. */
    operation: string | null;
    /** The contact it is about: to whom a letter goes, whom a question concerns; often none for a question. */
    to: string | null;
    campaign: { id: string; name: string } | null;
    /** When it began to wait. */
    since: string | null;
}

/** A count over the window with its 24-hour trend, and no series; the count is null where the read holds none. */
export interface Total {
    total: number | null;
    trend: { last24h: number; prior24h: number } | null;
}

/** One of the journal's newest lines, as the server passes it: what Desktop's feed words it by, never what it says. */
export interface RecentLine {
    id: string;
    ts: string;
    kind: string;
    campaign_id: string;
    campaign_name: string | null;
    work_item_id: string | null;
    work_item_operation: string | null;
    work_item_role: string | null;
}

export interface TodayFacts {
    /** What waits; a list's `more` when it has a further page, so its count is a floor ("1000+"). */
    needs: { approvals: number; questions: number; approvalsMore: boolean; questionsMore: boolean } | null;
    contacted: Series | null;
    replied: Series | null;
    interested: Total | null;
    meetingsBooked: Total | null;
    bounced: number | null;
    waiting: WaitingRow[];
    /** The waiting items the answer did not list. */
    waitingMore: number;
    /** The journal's newest lines of the window, newest first; null where the read failed. */
    recent: RecentLine[] | null;
}

/** A refusal of one read as the runtime gave it: its code, its words, and whether it says asking again may work. */
export interface StartSaid {
    code: string | null;
    message: string | null;
    retryable: boolean | null;
    /** The failure's class, where the operation's own contract declares its code: transient, permanent, validation, ambiguous or blocked. */
    class: string | null;
    /** What the class means, in the server's own words: what a plugin's read carries in its words' place. */
    meaning: string | null;
}

/** A plugin as the Start card names it: its id, the name its manifest gives (null for none), its state. */
export interface StartPlugin {
    id: string;
    name: string | null;
    status: string | null;
    listed: boolean;
    /** Whether plugin.list lists message.send among its operations; null where the card did not say. */
    sends: boolean | null;
}

/** A problem the runtime names: its code and its words. */
export interface StartProblem {
    code: string | null;
    message: string | null;
}

/** Where one channel's sends go: the plugin and whether it can send now, or the route's own words where none is read. */
export interface StartSending {
    channel: string;
    plugin: StartPlugin | null;
    usable: boolean | null;
    problems: StartProblem[];
    said: StartSaid | null;
    /**
     * The account the sends go through, whichever plugin the route names: the profile its binding names, or null where it
     * names none and the plugin's binding takes one, so the sends go through whichever of its accounts is current; none
     * where the card names no account.
     */
    account: { profile: string | null } | null;
}

/** One account Jason reads for the campaign: Jason's status word (active, inactive, disconnected, other), the provider's own beside it. */
export interface StartAccount {
    name: string | null;
    address: string | null;
    status: string | null;
    vendorStatus: string | null;
}

/** One channel's accounts as sender.list read them, or its failure. */
export interface StartChannelAccounts {
    channel: string;
    /** listed, not_included or not_asked, as sender.list says what became of the channel. */
    state: string | null;
    items: StartAccount[];
    hasMore: boolean;
    said: StartSaid | null;
}

export interface StartFacts {
    campaign: { id: string; name: string | null; status: string | null } | null;
    /** The plan in the model's words. */
    plan: { who: string | null; offer: string | null; writtenAs: string | null; channels: string | null };
    sending: StartSending[];
    /** Null where no campaign was named, or where no provider is routed for it: accounts are read for a campaign. */
    accounts: StartChannelAccounts[] | null;
    /** Why the accounts were not asked for: no_provider where no route names a plugin for the agent's sends. */
    accountsUnread: string | null;
    /** What is left before Go, as the server read it: each fact true, false, or null where it is not known yet. */
    ready: { provider: boolean; providerName: string | null; account: boolean | null; draft: boolean };
    /** How messages go now: the agent's modes in force, or with no agent the installation's. */
    modes: { cold: ModeInForce; warm: ModeInForce } | null;
}

/** Where an agent's people stand now: `campaign.summary`'s row, in the API's own shape, which Desktop's words take. */
export type AgentNow = CampaignSummaryRow;

/** The last 30 days' totals of one agent, `campaign.activity`'s: one read, so all of them or none. */
export interface AgentMonth {
    contacted: number;
    replied: number;
    bounced: number;
    optedOut: number;
}

export interface AgentFacts {
    campaign: { id: string; name: string; status: string | null };
    now: AgentNow | null;
    month: AgentMonth | null;
    /** The daily points of Contacted and of Replied over the same 30 days; null where the series was not read. */
    contactedSeries: Point[] | null;
    repliedSeries: Point[] | null;
    /** Conversations judged so over the 30 days, as the Results tab counts them; null where the read failed. */
    interested: number | null;
    meetingsBooked: number | null;
    /** How a send to each kind of person is decided now; null where the runtime did not say. */
    modes: { cold: ModeInForce; warm: ModeInForce } | null;
    /** What waits in this agent; a list's `more` when it has a further page. */
    needs: { approvals: number; questions: number; approvalsMore: boolean; questionsMore: boolean } | null;
    waiting: WaitingRow[];
    waitingMore: number;
}

/** One agent of the Agents card: the list's row with its project's name, and numbers that are null where a read failed. */
export interface AgentsRow {
    id: string;
    /** The agent's name; its id where it has none. */
    name: string;
    /** The project's name, or its slug where the name was not read. */
    project: string | null;
    status: string;
    people: number | null;
    /** The people waiting on the person: the number the Agent report calls "Waiting on you". */
    waiting: number | null;
    /** Contacted and Replied over the window. */
    contacted: number | null;
    replied: number | null;
}

export interface AgentsFacts {
    /** The status the card was asked for; null for every agent. */
    status: string | null;
    /** Every agent not archived, as far as the list was read; null where it was not. */
    agents: number | null;
    /** The list had a further page: the counts are over its first and are said with a plus. */
    agentsMore: boolean;
    /** The people waiting on the person, in every agent. */
    waiting: number | null;
    contacted: number | null;
    replied: number | null;
    /** The count of agents of each status an agent has, in the order the filters stand; never archived. */
    statuses: { status: string; agents: number }[];
    /** The rows carried, in the card's order: up to 50, of the status asked for where one was. */
    rows: AgentsRow[];
    /** The days of the window Contacted and Replied are counted over. */
    days: number;
}

/** The runtime's refusal, as the server passed it on: its code and its words. */
export interface Refusal {
    code: string | null;
    message: string;
}

interface Common {
    summary: string;
    /** The moment the facts were read, as the server says it. */
    asOf: string | null;
    error: Refusal | null;
}

/** The doer of a decision, as the runtime names one: a person, a role or the runtime. */
export interface Actor {
    type: string | null;
    id: string | null;
}

/** An approval the Needs you card opened whole. */
export interface OpenedApproval {
    kind: 'approval';
    id: string;
    operation: string | null;
    /** Why it waits for a person, as the runtime's reason code. */
    reason: string | null;
    campaign: { id: string; name: string } | null;
    since: string | null;
    /** The contact's name, as the list carries it. */
    to: string | null;
    /** The approval's preview as the runtime gives it, which the page reads in Desktop's own words. */
    preview: Readonly<Record<string, unknown>>;
    /** The letter an email send follows, as its work item holds it; null where it follows none or was not read. */
    followed: { subject: string | null; at: string | null } | null;
    /** Whether the card draws every highlight of it: only then can it be decided under the card. */
    whole: boolean;
    mark: string | null;
}

/** A question the Needs you card opened whole. */
export interface OpenedQuestion {
    kind: 'question';
    id: string;
    campaign: { id: string; name: string } | null;
    since: string | null;
    to: string | null;
    question: string | null;
    options: { label: string; detail: string | null }[];
    mark: string | null;
}

export interface NeedsFacts {
    /** The agent the card was asked for; null for every agent. */
    campaign: { id: string; name: string } | null;
    approvals: number | null;
    questions: number | null;
    approvalsMore: boolean;
    questionsMore: boolean;
    rows: WaitingRow[];
    notShown: number;
    opened: OpenedApproval | OpenedQuestion | null;
    /** The item the call named, when it no longer waits: what became of it and who settled it. */
    settled: { kind: 'approval' | 'question'; id: string; status: string | null; by: Actor | null } | null;
}

/** Where an entry of the plugin store's catalog stands: ready, planned and not installable yet, or a state not known. */
export type PluginState = 'ready' | 'coming_soon' | 'not_installable';

/** One entry of the catalog as the Plugins card lists it: never a version, a digest, stars or a command. */
export interface PluginRow {
    id: string;
    name: string;
    description: string | null;
    state: PluginState;
    kind: string | null;
    tags: string[];
    official: boolean;
    /** Whether it is placed here; null where what is placed was not read. */
    placed: boolean | null;
}

/** The Plugins card: the catalog's entries, and what is placed here. */
export interface PluginsFacts {
    /** Why the catalog was not read, in the CLI's words: offline, said plainly. */
    catalogError: Refusal | null;
    plugins: number | null;
    ready: number | null;
    comingSoon: number | null;
    notInstallable: number | null;
    skipped: number | null;
    placed: number | null;
    rows: PluginRow[];
    rowsMore: boolean;
    /** The plugins placed here that the catalog does not list; null where what is placed was not read. */
    elsewhere: { id: string; version: string | null }[] | null;
    /** Why what is placed here was not read. */
    placedUnread: string | null;
}

/** The card of one entry of the catalog. */
export interface PluginFacts {
    id: string | null;
    plugin: {
        id: string;
        name: string;
        description: string | null;
        state: PluginState;
        kind: string | null;
        tags: string[];
        official: boolean;
        author: string | null;
        category: string | null;
        version: string | null;
        digest: string | null;
        license: string | null;
        stars: number | null;
        installCommand: string | null;
    } | null;
    placed: boolean | null;
    placedVersion: string | null;
    placedUnread: string | null;
    /** The line that updates what is placed, where the catalog lists a newer version than the one placed; null otherwise. */
    updateCommand: string | null;
}

export type Answer =
    | (Common & { card: 'today'; today: TodayFacts })
    | (Common & { card: 'needs'; needs: NeedsFacts })
    | (Common & { card: 'agent'; agent: AgentFacts })
    | (Common & { card: 'start'; start: StartFacts })
    | (Common & { card: 'agents'; agents: AgentsFacts })
    | (Common & { card: 'plugins'; plugins: PluginsFacts })
    | (Common & { card: 'plugin'; plugin: PluginFacts });

type Bag = Readonly<Record<string, unknown>>;

const bag = (value: unknown): Bag | null =>
    typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Bag) : null;
const text = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null);
const count = (value: unknown): number | null =>
    typeof value === 'number' && Number.isFinite(value) && value >= 0 ? value : null;

function trendOf(value: unknown): Total['trend'] {
    const trend = bag(value);
    const last = count(trend?.['last_24h']);
    const prior = count(trend?.['prior_24h']);
    return last === null || prior === null ? null : { last24h: last, prior24h: prior };
}

/** A count and its trend; a null count keeps its trend, which the tile carries as the Dashboard's does. */
function totalOf(value: unknown): Total | null {
    const read = bag(value);
    return read === null ? null : { total: count(read['total']), trend: trendOf(read['trend']) };
}

function seriesOf(value: unknown): Series | null {
    const read = bag(value);
    const total = count(read?.['total']);
    if (read === null || total === null) return null;
    const points = Array.isArray(read['series']) ? read['series'] : [];
    return {
        total,
        trend: trendOf(read['trend']),
        series: points.flatMap((each): Point[] => {
            const point = bag(each);
            const start = text(point?.['start']);
            const value = count(point?.['value']);
            return start === null || value === null ? [] : [{ start, value }];
        }),
    };
}

function rowOf(value: unknown): WaitingRow[] {
    const read = bag(value);
    const kind = read?.['kind'];
    const id = text(read?.['id']);
    if (read === null || id === null || (kind !== 'approval' && kind !== 'question')) return [];
    return [
        {
            kind,
            id,
            title: text(read['title']),
            operation: text(read['operation']),
            to: text(read['to']),
            campaign: campaignOf(read['campaign']),
            since: text(read['since']),
        },
    ];
}

function campaignOf(value: unknown): { id: string; name: string } | null {
    const campaign = bag(value);
    const id = text(campaign?.['id']);
    return id === null ? null : { id, name: text(campaign?.['name']) ?? id };
}

function actorOf(value: unknown): Actor | null {
    const actor = bag(value);
    return actor === null ? null : { type: text(actor['type']), id: text(actor['id']) };
}

function openedOf(value: unknown): OpenedApproval | OpenedQuestion | null {
    const read = bag(value);
    const id = text(read?.['id']);
    if (read === null || id === null) return null;
    const common = { id, campaign: campaignOf(read['campaign']), since: text(read['since']), to: text(read['to']) };
    const mark = text(read['mark']);
    if (read['kind'] === 'approval')
        return {
            kind: 'approval',
            ...common,
            operation: text(read['operation']),
            reason: text(read['reason']),
            preview: bag(read['preview']) ?? {},
            followed: bag(read['followed'])
                ? { subject: text(bag(read['followed'])?.['subject']), at: text(bag(read['followed'])?.['at']) }
                : null,
            whole: read['whole'] === true,
            mark,
        };
    if (read['kind'] === 'question')
        return {
            kind: 'question',
            ...common,
            question: text(read['question']),
            options: (Array.isArray(read['options']) ? (read['options'] as unknown[]) : []).flatMap((each) => {
                const option = bag(each);
                const label = text(option?.['label']);
                return label === null ? [] : [{ label, detail: text(option?.['detail']) }];
            }),
            mark,
        };
    return null;
}

function needsCardOf(read: Bag): NeedsFacts {
    const settled = bag(read['settled']);
    const settledId = text(settled?.['id']);
    const settledKind = settled?.['kind'];
    return {
        campaign: campaignOf(read['campaign']),
        approvals: count(read['approvals']),
        questions: count(read['questions']),
        approvalsMore: read['approvals_more'] === true,
        questionsMore: read['questions_more'] === true,
        rows: (Array.isArray(read['rows']) ? (read['rows'] as unknown[]) : []).flatMap(rowOf),
        notShown: count(read['not_shown']) ?? 0,
        opened: openedOf(read['opened']),
        settled:
            settled === null || settledId === null || (settledKind !== 'approval' && settledKind !== 'question')
                ? null
                : { kind: settledKind, id: settledId, status: text(settled['status']), by: actorOf(settled['by']) },
    };
}

function needsOf(value: unknown): TodayFacts['needs'] {
    const needs = bag(value);
    const approvals = count(needs?.['approvals']);
    const questions = count(needs?.['questions']);
    return approvals === null || questions === null
        ? null
        : {
              approvals,
              questions,
              approvalsMore: needs?.['approvals_more'] === true,
              questionsMore: needs?.['questions_more'] === true,
          };
}

function pointsOf(value: unknown): Point[] | null {
    if (!Array.isArray(value)) return null;
    return value.flatMap((each): Point[] => {
        const point = bag(each);
        const start = text(point?.['start']);
        const value = count(point?.['value']);
        return start === null || value === null ? [] : [{ start, value }];
    });
}

const standings = ['people', 'waiting', 'failed', 'working', 'new', 'idle', 'sequence', 'out', 'removed'] as const;

function nowOf(value: unknown, campaignId: string): AgentNow | null {
    const now = bag(value);
    if (now === null) return null;
    const read: Partial<Record<(typeof standings)[number], number>> = {};
    for (const key of standings) {
        const n = count(now[key]);
        if (n === null) return null;
        read[key] = n;
    }
    return {
        campaign_id: campaignId,
        ...(read as Record<(typeof standings)[number], number>),
        sequence_linked: now['sequence_linked'] === true,
    };
}

function modeOf(value: unknown): ModeInForce | null {
    const mode = bag(value);
    const word = text(mode?.['mode']);
    return word === null ? null : { mode: word, source: text(mode?.['source']) ?? '' };
}

function agentOf(read: Bag): AgentFacts {
    const campaign = bag(read['campaign']);
    const id = text(campaign?.['id']) ?? '';
    const month = bag(read['last_30_days']);
    const contacted = bag(month?.['contacted']);
    const replied = bag(month?.['replied']);
    const totals = {
        contacted: count(contacted?.['total']),
        replied: count(replied?.['total']),
        bounced: count(month?.['bounced']),
        optedOut: count(month?.['opted_out']),
    };
    const modes = bag(read['send_modes']);
    const cold = modeOf(modes?.['cold']);
    const warm = modeOf(modes?.['warm']);
    const waiting = bag(read['waiting']);
    const rows = Array.isArray(waiting?.['rows']) ? (waiting['rows'] as unknown[]) : [];
    return {
        campaign: { id, name: text(campaign?.['name']) ?? id, status: text(campaign?.['status']) },
        now: nowOf(read['now'], id),
        month:
            totals.contacted === null || totals.replied === null || totals.bounced === null || totals.optedOut === null
                ? null
                : {
                      contacted: totals.contacted,
                      replied: totals.replied,
                      bounced: totals.bounced,
                      optedOut: totals.optedOut,
                  },
        contactedSeries: pointsOf(contacted?.['series']),
        repliedSeries: pointsOf(replied?.['series']),
        interested: count(month?.['interested']),
        meetingsBooked: count(month?.['meetings_booked']),
        modes: cold === null || warm === null ? null : { cold, warm },
        needs: needsOf(waiting),
        waiting: rows.flatMap(rowOf),
        waitingMore: count(waiting?.['not_shown']) ?? 0,
    };
}

function recentOf(value: unknown): RecentLine[] | null {
    if (!Array.isArray(value)) return null;
    return value.flatMap((each): RecentLine[] => {
        const line = bag(each);
        const id = text(line?.['id']);
        const ts = text(line?.['ts']);
        const kind = text(line?.['kind']);
        const campaignId = text(line?.['campaign_id']);
        if (line === null || id === null || ts === null || kind === null || campaignId === null) return [];
        return [
            {
                id,
                ts,
                kind,
                campaign_id: campaignId,
                campaign_name: text(line['campaign_name']),
                work_item_id: text(line['work_item_id']),
                work_item_operation: text(line['work_item_operation']),
                work_item_role: text(line['work_item_role']),
            },
        ];
    });
}

function todayOf(read: Bag): TodayFacts {
    const needs = bag(read['needs']);
    const approvals = count(needs?.['approvals']);
    const questions = count(needs?.['questions']);
    const waiting = bag(read['waiting']);
    const rows = Array.isArray(waiting?.['rows']) ? (waiting['rows'] as unknown[]) : [];
    return {
        needs:
            approvals === null || questions === null
                ? null
                : {
                      approvals,
                      questions,
                      approvalsMore: needs?.['approvals_more'] === true,
                      questionsMore: needs?.['questions_more'] === true,
                  },
        contacted: seriesOf(read['contacted']),
        replied: seriesOf(read['replied']),
        interested: totalOf(read['interested']),
        meetingsBooked: totalOf(read['meetings_booked']),
        bounced: totalOf(read['bounced'])?.total ?? null,
        waiting: rows.flatMap(rowOf),
        waitingMore: count(waiting?.['not_shown']) ?? 0,
        recent: recentOf(read['recent']),
    };
}

const flag = (value: unknown): boolean | null => (typeof value === 'boolean' ? value : null);
const list = (value: unknown): unknown[] => (Array.isArray(value) ? value : []);

function saidOf(value: unknown): StartSaid | null {
    const said = bag(value);
    return said === null
        ? null
        : {
              code: text(said['code']),
              message: text(said['message']),
              retryable: flag(said['retryable']),
              class: text(said['class']),
              meaning: text(said['meaning']),
          };
}

function problemsOf(value: unknown): StartProblem[] {
    return list(value).flatMap((each) => {
        const problem = bag(each);
        return problem === null ? [] : [{ code: text(problem['code']), message: text(problem['message']) }];
    });
}

function sendingOf(value: unknown): StartSending[] {
    const channel = text(bag(value)?.['channel']);
    const read = bag(value);
    if (read === null || channel === null) return [];
    const plugin = bag(read['plugin']);
    const pluginId = text(plugin?.['id']);
    return [
        {
            channel,
            plugin:
                pluginId === null
                    ? null
                    : {
                          id: pluginId,
                          name: text(plugin?.['name']),
                          status: text(plugin?.['status']),
                          listed: plugin?.['listed'] !== false,
                          sends: flag(plugin?.['sends']),
                      },
            usable: flag(read['usable']),
            problems: problemsOf(read['problems']),
            said: saidOf(read['said']),
            account: accountOf(read['account']),
        },
    ];
}

function accountOf(value: unknown): { profile: string | null } | null {
    const account = bag(value);
    return account === null ? null : { profile: text(account['profile']) };
}

function channelAccountsOf(value: unknown): StartChannelAccounts[] {
    const read = bag(value);
    const channel = text(read?.['channel']);
    if (read === null || channel === null) return [];
    return [
        {
            channel,
            state: text(read['state']),
            items: list(read['items']).flatMap((each): StartAccount[] => {
                const item = bag(each);
                return item === null
                    ? []
                    : [
                          {
                              name: text(item['name']),
                              address: text(item['address']),
                              status: text(item['status']),
                              vendorStatus: text(item['vendor_status']),
                          },
                      ];
            }),
            hasMore: read['has_more'] === true,
            said: saidOf(read['said']),
        },
    ];
}

function startOf(read: Bag): StartFacts {
    const campaign = bag(read['campaign']);
    const campaignId = text(campaign?.['id']);
    const plan = bag(read['plan']);
    const ready = bag(read['ready']);
    const modes = bag(read['send_modes']);
    const cold = modeOf(modes?.['cold']);
    const warm = modeOf(modes?.['warm']);
    return {
        campaign:
            campaignId === null
                ? null
                : { id: campaignId, name: text(campaign?.['name']), status: text(campaign?.['status']) },
        plan: {
            who: text(plan?.['who']),
            offer: text(plan?.['offer']),
            writtenAs: text(plan?.['written_as']),
            channels: text(plan?.['channels']),
        },
        sending: list(read['sending']).flatMap(sendingOf),
        accounts: Array.isArray(read['accounts']) ? read['accounts'].flatMap(channelAccountsOf) : null,
        accountsUnread: text(read['accounts_unread']),
        ready: {
            provider: bag(ready?.['provider'])?.['connected'] === true,
            providerName: text(bag(ready?.['provider'])?.['name']),
            account: flag(ready?.['account']),
            draft: ready?.['draft'] === true,
        },
        modes: cold === null || warm === null ? null : { cold, warm },
    };
}

/** An agent the Agents card lists: one with an id and a status, never an archived one. */
function agentsRowOf(value: unknown): AgentsRow[] {
    const read = bag(value);
    const id = text(read?.['id']);
    const status = text(read?.['status']);
    if (read === null || id === null || status === null || status === 'archived') return [];
    const project = bag(read['project']);
    return [
        {
            id,
            name: text(read['name']) ?? id,
            project: text(project?.['name']),
            status,
            people: count(read['people']),
            waiting: count(read['waiting']),
            contacted: count(read['contacted']),
            replied: count(read['replied']),
        },
    ];
}

function agentsCardOf(read: Bag): AgentsFacts {
    return {
        status: text(read['status']),
        agents: count(read['agents']),
        agentsMore: read['agents_more'] === true,
        waiting: count(read['waiting']),
        contacted: count(read['contacted']),
        replied: count(read['replied']),
        statuses: list(read['statuses']).flatMap((each) => {
            const status = text(bag(each)?.['status']);
            const agents = count(bag(each)?.['agents']);
            return status === null || agents === null || status === 'archived' ? [] : [{ status, agents }];
        }),
        rows: list(read['rows']).flatMap(agentsRowOf),
        days: count(bag(read['window'])?.['days']) ?? 30,
    };
}

const pluginStates: readonly PluginState[] = ['ready', 'coming_soon', 'not_installable'];

/** A state as the server writes it; any other word is a state this page does not know, never one to install. */
const pluginStateOf = (value: unknown): PluginState => pluginStates.find((each) => each === value) ?? 'not_installable';

const tagsOf = (value: unknown): string[] => list(value).flatMap((each) => (text(each) === null ? [] : [text(each)!]));

/** A refusal as a card carries one: its code and its sentence; null where it carries none. */
function refusalOf(value: unknown): Refusal | null {
    const read = bag(value);
    const message = text(read?.['message']);
    return read === null || message === null ? null : { code: text(read['code']), message };
}

function pluginRowOf(value: unknown): PluginRow[] {
    const read = bag(value);
    const id = text(read?.['id']);
    if (read === null || id === null) return [];
    return [
        {
            id,
            name: text(read['name']) ?? id,
            description: text(read['description']),
            state: pluginStateOf(read['state']),
            kind: text(read['kind']),
            tags: tagsOf(read['tags']),
            official: read['official'] === true,
            placed: flag(read['placed']),
        },
    ];
}

function pluginsOf(read: Bag): PluginsFacts {
    return {
        catalogError: refusalOf(read['catalog_error']),
        plugins: count(read['plugins']),
        ready: count(read['ready']),
        comingSoon: count(read['coming_soon']),
        notInstallable: count(read['not_installable']),
        skipped: count(read['skipped']),
        placed: count(read['placed']),
        rows: list(read['entries']).flatMap(pluginRowOf),
        rowsMore: read['entries_more'] === true,
        elsewhere: Array.isArray(read['elsewhere'])
            ? read['elsewhere'].flatMap((each) => {
                  const id = text(bag(each)?.['id']);
                  return id === null ? [] : [{ id, version: text(bag(each)?.['version']) }];
              })
            : null,
        placedUnread: text(read['placed_unread']),
    };
}

function pluginOf(read: Bag): PluginFacts {
    const plugin = bag(read['plugin']);
    const id = text(plugin?.['id']);
    const state = pluginStateOf(plugin?.['state']);
    const ready = state === 'ready';
    return {
        id: text(read['id']),
        plugin:
            plugin === null || id === null
                ? null
                : {
                      id,
                      name: text(plugin['name']) ?? id,
                      description: text(plugin['description']),
                      state,
                      kind: text(plugin['kind']),
                      tags: tagsOf(plugin['tags']),
                      official: plugin['official'] === true,
                      author: text(plugin['author']),
                      category: text(plugin['category']),
                      // What a package gives stands on a ready entry alone, whatever arrived.
                      version: ready ? text(plugin['version']) : null,
                      digest: ready ? text(plugin['digest']) : null,
                      license: ready ? text(plugin['license']) : null,
                      stars: ready && plugin['official'] !== true ? count(plugin['stars']) : null,
                      installCommand: ready ? text(plugin['install_command']) : null,
                  },
        placed: flag(read['placed']),
        placedVersion: text(read['placed_version']),
        placedUnread: text(read['placed_unread']),
        // An update is named for a package that is placed alone, whatever arrived.
        updateCommand: ready && flag(read['placed']) === true ? text(read['update_command']) : null,
    };
}

/** The answer a tool's result carries, or null for one that names no card the page draws. */
export function readAnswer(structured: unknown): Answer | null {
    const read = bag(structured);
    const card = read?.['card'];
    if (read === null || !cardNames.some((each) => each === card)) return null;
    const error = bag(read['error']);
    const common: Common = {
        summary: text(read['summary']) ?? '',
        asOf: text(read['as_of']),
        error:
            error === null
                ? null
                : { code: text(error['code']), message: text(error['message']) ?? text(read['summary']) ?? '' },
    };
    if (card === 'today') return { ...common, card, today: todayOf(read) };
    if (card === 'needs') return { ...common, card, needs: needsCardOf(read) };
    if (card === 'agent') return { ...common, card, agent: agentOf(read) };
    if (card === 'agents') return { ...common, card, agents: agentsCardOf(read) };
    if (card === 'plugins') return { ...common, card, plugins: pluginsOf(read) };
    if (card === 'plugin') return { ...common, card, plugin: pluginOf(read) };
    return { ...common, card: 'start', start: startOf(read) };
}
