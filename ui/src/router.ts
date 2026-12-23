import { signal } from '@preact/signals-react';
import { splitTicket } from './api/session';
import { campaignIdsLimit } from './api/types';
import { parseStage, type Stage } from './screens/people/standing';

export type Tab = 'now' | 'planned' | 'done';
export type WorkItemFilters = {
    campaign?: string;
    contact?: string;
    kind?: 'ai_role' | 'provider_op';
    role?: string;
    /** One day, as YYYY-MM-DD, on the time the tab orders by: due on Planned, finished on Done. */
    on?: string;
    failed?: boolean;
};

export type PersonTab = 'timeline' | 'threads' | 'details' | 'sequences' | 'next' | 'research';
/** The tabs a person's address on People can name; Performance's panel names the first three only. */
const personTabs: readonly PersonTab[] = ['details', 'threads', 'sequences', 'next', 'research'];
export type PeopleFilters = {
    /** The search typed into the list: a name, company, title, part of a channel value or a custom field's value. */
    q?: string;
    campaign?: string;
    /** One of the counts of campaign.summary: the people it counts, wherever they stand so. */
    stage?: Stage;
    archived?: boolean;
};

/** A campaign's tabs on its page, in the order they are drawn; the first is where the browser shell opens one. */
export const campaignTabs = ['sequence', 'people', 'inbox', 'results', 'settings'] as const;
/** Every tab an agent's address can name: its page's, and its Chat, which is the console's and never the page's. */
export const agentTabs = ['chat', ...campaignTabs] as const;
export type CampaignTab = (typeof agentTabs)[number];

/**
 * The ONE place of the first-tab rule: the tab an agent opens on, whether its address names none, an older one, or it
 * is opened from the table, a link or a close. Sequence; in the console's Live, Chat (`loadMode` sets it as the page
 * loads). An address that names a tab opens it in either mode.
 */
export const firstCampaignTab: { value: CampaignTab } = { value: 'sequence' };
export type CampaignView = 'summary' | 'activity';
export type Period = 'today' | '7d' | '30d' | '90d';
export type CampaignFilters = {
    /** Find a campaign: any part of its name. */
    q?: string;
    archived?: boolean;
};

/** The counts of each view, by the names the runtime takes: a People tab's filter is one of its view's. */
export const summaryCounts = ['waiting', 'failed', 'working', 'new', 'idle', 'sequence', 'out', 'removed'] as const;
export const activityCounts = [
    'added',
    'worked_on',
    'contacted',
    'replied',
    'bounced',
    'opted_out',
    'removed',
] as const;
/** What Performance's tiles count: everyone something happened to, then each of Activity's counts. */
export const performanceCounts = ['people', ...activityCounts] as const;
export type ActivityCount = (typeof performanceCounts)[number];

const day = /^\d{4}-(0[1-9]|1[0-2])-(0[1-9]|[12]\d|3[01])$/;

export type Route =
    | { screen: 'attention'; kind?: 'approvals' | 'questions'; id?: string; decided?: true }
    | { screen: 'system' }
    | { screen: 'accounts' }
    /** The Plugins page, or one plugin's own page by its id. */
    | { screen: 'plugins'; id?: string }
    | { screen: 'settings' }
    | { screen: 'chat' }
    | { screen: 'workitems'; tab: Tab; id?: string; filters: WorkItemFilters }
    | { screen: 'people'; id?: string; tab: PersonTab; filters: PeopleFilters }
    | {
          screen: 'campaigns';
          id?: string;
          tab: CampaignTab;
          view: CampaignView;
          /** Activity's period; Summary has none, so it stays at the default there. */
          period: Period;
          filters: CampaignFilters;
          /** The People tab's count, one of the view's. */
          filter?: string;
      }
    | {
          screen: 'performance';
          /** The person open beside the list, on their tab. */
          id?: string;
          tab: PersonTab;
          period: Period;
          /** The campaigns chosen, in the order they were; none is every campaign not archived. */
          campaigns: string[];
          /** The tile whose people are listed; no list until one is chosen. */
          count?: ActivityCount;
          /** One bar's window, as the runtime answered it: the list then shows that bucket's people. */
          from?: string;
          to?: string;
      };

const tabs: readonly Tab[] = ['now', 'planned', 'done'];

/** The fragment's path, ignoring anything after `?` (the ticket travels there and never reaches the router). */
export function parseRoute(hash: string): Route {
    const [path = '', query = ''] = hash.replace(/^#/, '').split('?');
    const segments = path.split('/').filter((s) => s.length > 0);
    if (segments[0] === 'system') return { screen: 'system' };
    if (segments[0] === 'accounts') return { screen: 'accounts' };
    if (segments[0] === 'plugins') {
        const id = segments[1] ? decode(segments[1]) : null;
        return id !== null ? { screen: 'plugins', id } : { screen: 'plugins' };
    }
    if (segments[0] === 'settings') return { screen: 'settings' };
    if (segments[0] === 'chat') return { screen: 'chat' };
    if (segments[0] === 'workitems') return workItems(segments.slice(1), query);
    if (segments[0] === 'people') return people(segments.slice(1), query);
    if (segments[0] === 'campaigns') return campaigns(segments.slice(1), query);
    if (segments[0] === 'performance') return performance(segments.slice(1), query);
    const decided = new URLSearchParams(query).get('decided') === '1' ? { decided: true as const } : {};
    if (segments[0] === 'attention' && (segments[1] === 'approvals' || segments[1] === 'questions') && segments[2]) {
        const id = decode(segments[2]);
        if (id !== null) return { screen: 'attention', kind: segments[1], id, ...decided };
    }
    return { screen: 'attention', ...decided };
}

function workItems(segments: string[], query: string): Route {
    const tab = tabs.find((t) => t === segments[0]) ?? 'now';
    const id = tab === segments[0] && segments[1] ? decode(segments[1]) : null;
    const params = new URLSearchParams(query);
    const filters: WorkItemFilters = {};
    const campaign = params.get('campaign');
    if (campaign) filters.campaign = campaign;
    const contact = params.get('contact');
    if (contact) filters.contact = contact;
    const kind = params.get('kind');
    if (kind === 'ai_role' || kind === 'provider_op') filters.kind = kind;
    const role = params.get('role');
    if (role) filters.role = role;
    const on = params.get('on');
    if (on && day.test(on)) filters.on = on;
    if (params.get('failed') === '1') filters.failed = true;
    return id !== null ? { screen: 'workitems', tab, id, filters } : { screen: 'workitems', tab, filters };
}

function people(segments: string[], query: string): Route {
    const id = segments[0] ? decode(segments[0]) : null;
    const params = new URLSearchParams(query);
    const filters: PeopleFilters = {};
    const q = params.get('q');
    if (q) filters.q = q;
    const campaign = params.get('campaign');
    if (campaign) filters.campaign = campaign;
    const stage = parseStage(params.get('stage'));
    if (stage) filters.stage = stage;
    if (params.get('archived') === '1') filters.archived = true;
    if (id === null) return { screen: 'people', tab: 'timeline', filters };
    const tab = personTabs.find((each) => each === segments[1]) ?? 'timeline';
    return { screen: 'people', id, tab, filters };
}

function campaigns(segments: string[], query: string): Route {
    const id = segments[0] ? decode(segments[0]) : null;
    const params = new URLSearchParams(query);
    const view: CampaignView = params.get('view') === 'activity' ? 'activity' : 'summary';
    const filters: CampaignFilters = {};
    const q = params.get('q');
    if (q) filters.q = q;
    if (params.get('archived') === '1') filters.archived = true;
    const asked = params.get('period');
    const periodAsked: Period = asked === 'today' || asked === '30d' ? asked : '7d';
    if (id === null)
        return {
            screen: 'campaigns',
            tab: firstCampaignTab.value,
            view,
            period: view === 'activity' ? periodAsked : '7d',
            filters,
        };
    // An older address's Details opens Settings; its Timeline, any other tab or none opens the first.
    const named = segments[1] === 'details' ? 'settings' : segments[1];
    const tab: CampaignTab = agentTabs.find((each) => each === named) ?? firstCampaignTab.value;
    // The period belongs to the table's Activity view and to an agent's Results; anywhere else it is the default.
    const period: Period = view === 'activity' || tab === 'results' ? periodAsked : '7d';
    const at = { screen: 'campaigns' as const, id, tab, view, period, filters };
    if (tab !== 'people') return at;
    const filter = params.get('filter');
    const counts: readonly string[] = view === 'summary' ? summaryCounts : activityCounts;
    return filter && counts.includes(filter) ? { ...at, filter } : at;
}

const instant = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{3})?Z$/;

/** An instant as the runtime writes one, and a real one: it reads back as written, so 30 February is not. */
function moment(text: string | null): Date | null {
    if (!text || !instant.test(text)) return null;
    const date = new Date(text);
    return !Number.isNaN(date.getTime()) && date.toISOString().slice(0, 19) === text.slice(0, 19) ? date : null;
}

/** A bar's window: two real instants, the first before the second. */
function barWindow(from: string | null, to: string | null): { from: string; to: string } | null {
    const start = moment(from);
    const end = moment(to);
    return start && end && start < end ? { from: from!, to: to! } : null;
}

function performance(segments: string[], query: string): Route {
    const id = segments[0] ? decode(segments[0]) : null;
    const params = new URLSearchParams(query);
    const asked = params.get('period');
    const period: Period = asked === 'today' || asked === '30d' || asked === '90d' ? asked : '7d';
    const campaigns = [...new Set(params.getAll('campaign').filter((c) => c.length > 0))].slice(0, campaignIdsLimit);
    const at: Extract<Route, { screen: 'performance' }> = { screen: 'performance', tab: 'timeline', period, campaigns };
    const count = performanceCounts.find((c) => c === params.get('count'));
    if (count) {
        at.count = count;
        const bar = barWindow(params.get('from'), params.get('to'));
        if (bar) Object.assign(at, bar);
    }
    if (id === null) return at;
    const tab: PersonTab = segments[1] === 'details' || segments[1] === 'threads' ? segments[1] : 'timeline';
    return { ...at, id, tab };
}

/** The Performance address in a fixed key order, its defaults left out; the campaigns as one key each. */
function performanceQuery(route: Extract<Route, { screen: 'performance' }>): string {
    const parts: string[] = [];
    if (route.period !== '7d') parts.push(`period=${route.period}`);
    for (const campaign of route.campaigns) parts.push(`campaign=${encodeURIComponent(campaign)}`);
    if (route.count) parts.push(`count=${route.count}`);
    if (route.count && route.from && route.to)
        parts.push(`from=${encodeURIComponent(route.from)}`, `to=${encodeURIComponent(route.to)}`);
    return parts.length > 0 ? `?${parts.join('&')}` : '';
}

/** The Campaigns address in a fixed key order, its defaults left out. */
function campaignQuery(route: Extract<Route, { screen: 'campaigns' }>): string {
    const parts: string[] = [];
    if (route.view === 'activity') parts.push('view=activity');
    if ((route.view === 'activity' || (route.id !== undefined && route.tab === 'results')) && route.period !== '7d')
        parts.push(`period=${route.period}`);
    if (route.filters.q) parts.push(`q=${encodeURIComponent(route.filters.q)}`);
    if (route.filters.archived) parts.push('archived=1');
    if (route.filter) parts.push(`filter=${route.filter}`);
    return parts.length > 0 ? `?${parts.join('&')}` : '';
}

/** The People filters in a fixed key order, as the Work items ones are. */
function peopleQuery(filters: PeopleFilters): string {
    const parts: string[] = [];
    if (filters.q) parts.push(`q=${encodeURIComponent(filters.q)}`);
    if (filters.campaign) parts.push(`campaign=${encodeURIComponent(filters.campaign)}`);
    if (filters.stage) parts.push(`stage=${filters.stage}`);
    if (filters.archived) parts.push('archived=1');
    return parts.length > 0 ? `?${parts.join('&')}` : '';
}

/** The filters in a fixed key order, so one view has one address. */
function filterQuery(filters: WorkItemFilters): string {
    const parts: string[] = [];
    if (filters.campaign) parts.push(`campaign=${encodeURIComponent(filters.campaign)}`);
    if (filters.contact) parts.push(`contact=${encodeURIComponent(filters.contact)}`);
    if (filters.kind) parts.push(`kind=${filters.kind}`);
    if (filters.role) parts.push(`role=${encodeURIComponent(filters.role)}`);
    if (filters.on) parts.push(`on=${filters.on}`);
    if (filters.failed) parts.push('failed=1');
    return parts.length > 0 ? `?${parts.join('&')}` : '';
}

/** A malformed percent-escape is no id, not a page that never renders. */
function decode(segment: string): string | null {
    try {
        return decodeURIComponent(segment);
    } catch {
        return null;
    }
}

export function href(route: Route): string {
    if (route.screen === 'system') return '#/system';
    if (route.screen === 'accounts') return '#/accounts';
    if (route.screen === 'plugins') return route.id ? `#/plugins/${encodeURIComponent(route.id)}` : '#/plugins';
    if (route.screen === 'settings') return '#/settings';
    if (route.screen === 'chat') return '#/chat';
    if (route.screen === 'workitems') {
        const tab = route.tab !== 'now' || route.id ? `/${route.tab}` : '';
        const id = route.id ? `/${encodeURIComponent(route.id)}` : '';
        return `#/workitems${tab}${id}${filterQuery(route.filters)}`;
    }
    if (route.screen === 'people') {
        const id = route.id ? `/${encodeURIComponent(route.id)}` : '';
        const tab = route.id && route.tab !== 'timeline' ? `/${route.tab}` : '';
        return `#/people${id}${tab}${peopleQuery(route.filters)}`;
    }
    if (route.screen === 'campaigns') {
        const id = route.id ? `/${encodeURIComponent(route.id)}` : '';
        const tab = route.id && route.tab !== 'sequence' ? `/${route.tab}` : '';
        return `#/campaigns${id}${tab}${campaignQuery(route)}`;
    }
    if (route.screen === 'performance') {
        const id = route.id ? `/${encodeURIComponent(route.id)}` : '';
        const tab = route.id && route.tab !== 'timeline' ? `/${route.tab}` : '';
        return `#/performance${id}${tab}${performanceQuery(route)}`;
    }
    const decided = route.decided ? '?decided=1' : '';
    return route.kind && route.id
        ? `#/attention/${route.kind}/${encodeURIComponent(route.id)}${decided}`
        : `#/attention${decided}`;
}

export const route = signal<Route>(
    typeof location === 'undefined' ? { screen: 'attention' } : parseRoute(location.hash),
);

export function navigate(to: Route): void {
    route.value = to;
    if (typeof location !== 'undefined') location.hash = href(to);
}

/** Moves without a history entry: a filter changed is the same view, narrowed, not a place Back should return to. */
export function replace(to: Route): void {
    route.value = to;
    if (typeof history !== 'undefined') history.replaceState(null, '', href(to));
}

/** Goes where the page's address says. */
export function readAddress(): void {
    route.value = parseRoute(location.hash);
}

if (typeof addEventListener !== 'undefined') {
    addEventListener('hashchange', () => {
        // A pairing link opened in this page: the session takes the ticket out of the address, and decides where the page
        // goes (`Session.follow`).
        if (!splitTicket(location.hash).ticket) readAddress();
    });
}
