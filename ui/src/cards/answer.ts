// Pure: the one object a card's tool answers with (its `structuredContent`), in the shape the page draws. The server
// writes it and the model reads the same object, so every field name the page reads is named here and nowhere else: a
// change of the server's shape is one edit of this module. What arrives is read defensively, field by field: a field
// that is missing or of another type is absent, and the card draws a dash where Desktop's Dashboard would.

/** The four cards the page draws, named by the tool that answers with them. */
export type CardName = 'today' | 'agent' | 'needs' | 'start';

const cardNames: readonly CardName[] = ['today', 'agent', 'needs', 'start'];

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

/** A count over the window with its 24-hour trend, and no series. */
export interface Total {
    total: number;
    trend: { last24h: number; prior24h: number } | null;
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
}

/** A refusal of one read as the runtime gave it: its code, its words, and whether it says asking again may work. */
export interface StartSaid {
    code: string | null;
    message: string | null;
    retryable: boolean | null;
    /** The failure's class, where the operation's own contract declares its code: transient, permanent, validation, ambiguous or blocked. */
    class: string | null;
}

/** A plugin as the Start card names it: its id, the name its manifest gives (null for none), its state. */
export interface StartPlugin {
    id: string;
    name: string | null;
    status: string | null;
    listed: boolean;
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
    /** Null where no campaign was named: accounts are read for a campaign. */
    accounts: StartChannelAccounts[] | null;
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

export type Answer =
    | (Common & { card: 'today'; today: TodayFacts })
    | (Common & { card: 'start'; start: StartFacts })
    | (Common & { card: Exclude<CardName, 'today' | 'start'> });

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

function totalOf(value: unknown): Total | null {
    const read = bag(value);
    const total = count(read?.['total']);
    return read === null || total === null ? null : { total, trend: trendOf(read['trend']) };
}

function seriesOf(value: unknown): Series | null {
    const read = bag(value);
    const total = totalOf(value);
    if (read === null || total === null) return null;
    const points = Array.isArray(read['series']) ? read['series'] : [];
    return {
        ...total,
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
    const campaign = bag(read['campaign']);
    const campaignId = text(campaign?.['id']);
    return [
        {
            kind,
            id,
            title: text(read['title']),
            operation: text(read['operation']),
            to: text(read['to']),
            campaign: campaignId === null ? null : { id: campaignId, name: text(campaign?.['name']) ?? campaignId },
            since: text(read['since']),
        },
    ];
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
                      },
            usable: flag(read['usable']),
            problems: problemsOf(read['problems']),
            said: saidOf(read['said']),
        },
    ];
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
    if (card === 'start') return { ...common, card, start: startOf(read) };
    return { ...common, card: card as Exclude<CardName, 'today' | 'start'> };
}
